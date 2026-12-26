import 'package:flutter_test/flutter_test.dart';

import 'fixtures/first_use_trace.dart';

const _material = (key: 51, witness: 52);
const _start = 1000000;
const _expires = _start + 100000;
const _stopped = Review.stoppedBeforeEffects;
const _unknown = Review.preserveUnconfirmed;
const _closed = Review.keepBindingClosed;
const _complete = Review.completeEvidence;

Scope _scope({
  int origin = 1,
  int tenant = 2,
  int company = 3,
  int account = 4,
  int membership = 5,
  int issuer = 6,
}) => (
  origin: origin,
  tenant: tenant,
  company: company,
  account: account,
  membership: membership,
  issuer: issuer,
);

Intent _intent({
  Scope? scope,
  int owner = 7,
  int generation = 8,
  int selection = 9,
  int page = 10,
  int? after,
  int cancel = 11,
  int candidate = 21,
  int request = 22,
  int expected = 0,
}) => (
  selection: (
    scope: scope ?? _scope(),
    owner: owner,
    generation: generation,
    selection: selection,
    firstPage: page,
    after: after,
    cancel: cancel,
  ),
  candidate: candidate,
  request: request,
  expectedRevision: expected,
);

Head _head({
  int device = 21,
  int revision = 1,
  int issued = _start,
  int expires = _expires,
  int observed = _start + 1000,
  bool active = true,
}) => (
  device: device,
  revision: revision,
  issued: issued,
  expires: expires,
  observed: observed,
  active: active,
);

Receipt _receipt({Scope? scope, int request = 22, Head? head}) =>
    (scope: scope ?? _scope(), request: request, head: head ?? _head());

Binding _binding({
  Scope? scope,
  int request = 22,
  int device = 21,
  int revision = 1,
  int issued = _start,
  int expires = _expires,
  int remaining = _expires - (_start + 1000) - 20,
  Material material = _material,
}) => (
  scope: scope ?? _scope(),
  request: request,
  device: device,
  revision: revision,
  issued: issued,
  expires: expires,
  remaining: remaining,
  material: material,
);

Observation _event(
  Step step, {
  Intent? intent,
  bool current = true,
  Material material = _material,
  int witness = 52,
  Scope? directoryScope,
  Head? head,
  Receipt? receipt,
  Binding? binding,
  int elapsed = 20,
  bool stableClock = true,
}) => Observation(
  step,
  intent ?? _intent(),
  current: current,
  material:
      const {
        Step.nativeReturned,
        Step.proofChecked,
        Step.dispatchRecorded,
        Step.sent,
        Step.existingProofChecked,
        Step.replaySent,
        Step.witnessRechecked,
        Step.beforeCommit,
        Step.readBack,
        Step.ownerRechecked,
      }.contains(step)
      ? material
      : null,
  witness: [Step.continuityReturned, Step.nativeStarted].contains(step)
      ? witness
      : null,
  directoryScope: step == Step.exactDirectoryHead
      ? directoryScope ?? _scope()
      : null,
  head: step == Step.exactDirectoryHead
      ? head ?? _head(observed: _start + 500)
      : null,
  receipt: step == Step.receipt ? receipt ?? _receipt() : null,
  binding: [Step.beforeCommit, Step.readBack].contains(step)
      ? binding ?? _binding()
      : null,
  elapsed: elapsed,
  stableClock: stableClock,
);

const _lostReply = {
  Step.replyLost,
  Step.explicitReconciliation,
  Step.exactDirectoryHead,
  Step.existingProofChecked,
  Step.replaySent,
};

List<Observation> _trace({
  bool lost = false,
  Observation? replace,
  Step? omit,
}) => [
  for (final step in Step.values)
    if (step != omit && (lost || !_lostReply.contains(step)))
      if (replace != null && replace.step == step) replace else _event(step),
];

Review _judge(List<Observation> trace) => review(_intent(), _start, trace);

void main() {
  test('only complete, ordered and current evidence closes the review', () {
    for (final lost in [false, true]) {
      final trace = _trace(lost: lost);
      expect(_judge(trace), _complete);
      for (final (n, observation) in trace.indexed) {
        final step = observation.step;
        final before = trace.take(n).toList();
        final stopped =
            n <= trace.indexWhere((e) => e.step == Step.markerWriteStarted)
            ? _stopped
            : n <= trace.indexWhere((e) => e.step == Step.beforeCommit)
            ? _unknown
            : _closed;
        // A crash or cancel at *any* boundary includes late callbacks.
        expect(_judge(before), stopped, reason: 'interrupted before $step');
        expect(
          _judge(_trace(lost: lost, replace: _event(step, current: false))),
          stopped,
          reason: 'cancelled at $step',
        );
        expect(
          _judge([...before, observation, ...trace.skip(n)]),
          isNot(_complete),
          reason: 'duplicate $step',
        );
        expect(
          _judge(_trace(lost: lost, omit: step)),
          isNot(_complete),
          reason: 'missing $step',
        );
      }
    }
  });

  test(
    'no automatic preparation, replacement or use of an existing profile',
    () {
      expect(
        review(_intent(), _start, _trace(), alreadyPrepared: true),
        _stopped,
      );
      for (final invalid in [
        _intent(after: 42),
        _intent(page: 0),
        _intent(candidate: 0),
        _intent(request: 0),
        _intent(request: 21),
        _intent(expected: 1),
      ]) {
        expect(
          review(invalid, _start, [
            for (final event in _trace()) _event(event.step, intent: invalid),
          ]),
          _stopped,
        );
      }
      for (final step in [
        Step.firstPage,
        Step.explicitPreparation,
        Step.explicitConfirmation,
        Step.emptyLocalSlot,
      ]) {
        expect(_judge(_trace(omit: step)), _stopped);
      }
    },
  );

  final foreignScopes = [
    _scope(origin: 12),
    _scope(tenant: 12),
    _scope(company: 12),
    _scope(account: 12),
    _scope(membership: 12),
    _scope(issuer: 12),
  ];
  test('owner, selection, cancellation and request stay fixed throughout', () {
    for (final step in Step.values) {
      for (final changed in [
        for (final scope in foreignScopes) _intent(scope: scope),
        _intent(owner: 12),
        _intent(generation: 12),
        _intent(selection: 12),
        _intent(page: 12),
        _intent(after: 12),
        _intent(cancel: 12),
        _intent(candidate: 12),
        _intent(request: 12),
        _intent(expected: 1),
      ]) {
        expect(
          _judge(_trace(lost: true, replace: _event(step, intent: changed))),
          isNot(_complete),
          reason: 'substitution at $step',
        );
      }
    }
  });

  test(
    'an orphan, moved witness or different key cannot acquire a receipt',
    () {
      for (final step in [Step.continuityReturned, Step.nativeStarted]) {
        expect(_judge(_trace(replace: _event(step, witness: 53))), _unknown);
      }
      for (final step in [
        Step.nativeReturned,
        Step.proofChecked,
        Step.dispatchRecorded,
        Step.sent,
        Step.existingProofChecked,
        Step.replaySent,
        Step.witnessRechecked,
        Step.beforeCommit,
        Step.readBack,
        Step.ownerRechecked,
      ]) {
        for (final material in [
          (key: 99, witness: 52),
          (key: 51, witness: 99),
        ]) {
          expect(
            _judge(
              _trace(lost: true, replace: _event(step, material: material)),
            ),
            isNot(_complete),
            reason: 'wrong native evidence at $step',
          );
        }
      }
    },
  );

  final impossible = [
    _head(device: 99),
    _head(revision: 0),
    _head(revision: 2),
    _head(active: false),
    _head(issued: _start - 1),
    _head(observed: _start - 1),
    _head(observed: _expires),
    _head(observed: _expires + 1),
    _head(expires: _start + const Duration(hours: 720).inMicroseconds + 1),
  ];
  test(
    'no directory, foreign receipt, rollback or expired reply proves issuance',
    () {
      for (final receipt in [
        for (final scope in foreignScopes) _receipt(scope: scope),
        _receipt(request: 99),
        for (final head in impossible) _receipt(head: head),
      ]) {
        expect(
          _judge(_trace(replace: _event(Step.receipt, receipt: receipt))),
          _unknown,
        );
      }
      final received = _trace(lost: true)
          .takeWhile((e) => e.step != Step.receipt)
          .toList();
      expect(_judge(received), _unknown);
      expect(_judge([...received, _event(Step.exactDirectoryHead)]), _unknown);
    },
  );

  test('lost response requires a deliberate, exact, still-live replay without extension', () {
    for (final head in [
      ...impossible,
      _head(issued: _start + 1),
      _head(expires: _expires - 1),
      _head(observed: _start + 1001),
    ]) {
      expect(
        _judge(
          _trace(
            lost: true,
            replace: _event(Step.exactDirectoryHead, head: head),
          ),
        ),
        _unknown,
      );
    }
    for (final scope in foreignScopes) {
      expect(
        _judge(
          _trace(
            lost: true,
            replace: _event(Step.exactDirectoryHead, directoryScope: scope),
          ),
        ),
        _unknown,
      );
    }
    final lost = _trace(lost: true)
        .takeWhile((e) => e.step != Step.explicitReconciliation)
        .toList();
    expect(_judge(lost), _unknown);
    for (final step in [
      Step.firstPage,
      Step.nativeStarted,
      Step.sent,
      Step.replaySent,
    ]) {
      expect(_judge([...lost, _event(step), ..._trace()]), _unknown);
    }
    final replay = _trace(lost: true).takeWhile((e) => e.step != Step.receipt);
    expect(
      _judge([...replay, _event(Step.replyLost), ..._trace(lost: true)]),
      _unknown,
    );
  });

  test('the first send and every recovery step retain the original clock', () {
    for (final step in [Step.sent, ..._lostReply]) {
      for (final event in [
        _event(step, stableClock: false),
        _event(step, elapsed: -1),
        _event(step, elapsed: 21), // a later step falls back to 20
        _event(step, elapsed: _expires - _start),
      ]) {
        expect(
          _judge(_trace(lost: true, replace: event)),
          _unknown,
          reason: 'clock at $step',
        );
      }
    }
    expect(
      _judge(_trace(replace: _event(Step.sent, stableClock: false))),
      _unknown,
    );
  });

  test('elapsed time, clock loss and interruption keep a binding closed', () {
    const budget = _expires - (_start + 1000);
    for (final step in [
      Step.receipt,
      Step.witnessRechecked,
      Step.beforeCommit,
      Step.commitAcknowledged,
      Step.readBack,
      Step.ownerRechecked,
    ]) {
      for (final event in [
        _event(step, stableClock: false),
        _event(step, elapsed: -1),
        _event(step, elapsed: budget),
        _event(step, elapsed: budget + 1),
      ]) {
        expect(
          _judge(_trace(replace: event)),
          isNot(_complete),
          reason: '$step',
        );
      }
    }
    expect(
      _judge(_trace(replace: _event(Step.ownerRechecked, elapsed: 19))),
      _closed,
    );
    expect(
      _judge(_trace(replace: _event(Step.ownerRechecked, elapsed: budget - 1))),
      _complete,
    );
  });

  test('proposed and durable binding must match every authenticated value', () {
    for (final wrong in [
      for (final scope in foreignScopes) _binding(scope: scope),
      _binding(request: 43),
      _binding(device: 43),
      _binding(revision: 2),
      _binding(issued: _start + 1),
      _binding(expires: _expires + 1),
      _binding(remaining: 0),
      _binding(remaining: _expires - (_start + 1000) - 19),
      _binding(material: (key: 99, witness: 52)),
      _binding(material: (key: 51, witness: 99)),
    ]) {
      expect(
        _judge(_trace(replace: _event(Step.beforeCommit, binding: wrong))),
        _unknown,
      );
      expect(
        _judge(_trace(replace: _event(Step.readBack, binding: wrong))),
        _closed,
      );
    }
  });

  test(
    'no restart, new login or late callback can continue an old attempt',
    () {
      final trace = _trace(lost: true);
      for (final boundary in [
        Step.markerDurable,
        Step.nativeReturned,
        Step.sent,
        Step.replyLost,
        Step.receipt,
        Step.beforeCommit,
        Step.commitAcknowledged,
        Step.readBack,
      ]) {
        final prefix = trace
            .takeWhile((event) => event.step != boundary)
            .toList();
        for (final changed in [
          _intent(owner: 99),
          _intent(scope: _scope(issuer: 99)),
        ]) {
          final suffix = [
            for (final event in trace.skip(prefix.length))
              _event(event.step, intent: changed),
          ];
          expect(
            _judge([...prefix, ...suffix]),
            isNot(_complete),
            reason: '$boundary',
          );
        }
        expect(
          _judge([
            ...prefix,
            _event(boundary, current: false),
            ...trace.skip(prefix.length),
          ]),
          isNot(_complete),
          reason: 'late success at $boundary',
        );
      }
    },
  );
}
