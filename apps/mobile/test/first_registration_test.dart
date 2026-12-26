import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:crypto/crypto.dart' show sha256;
import 'package:flutter_test/flutter_test.dart';

import 'fixtures/first_registration_lab.dart';
import 'personal_session_test.dart' show Fixture, deviceReply, id;

typedef _Attempt = ({
  PersonalOnlineSession owner,
  AssignedOrderSession selection,
  OwnDeviceProfilePage page,
  OwnDeviceEnrollmentIntent intent,
  OrderRequest read,
  OrderRequest cancel,
});

const _denied = FirstRegistrationResult.unavailable;
const _unknown = FirstRegistrationResult.unresolved;
const _locked = FirstRegistrationResult.verifiedButLocked;
const _budget = Duration(hours: 72);

final class _Scenario {
  _Scenario(this.server, this.lab);
  final Fixture server;
  final FirstUseLab lab;
  final owners = <PersonalOnlineSession>[];
  int posts = 0;
  int issuer = 8;
  int status = 200;
  bool loseReply = false;
  bool duplicate = false;
  bool holdReply = false;
  final received = Completer<void>();
  final resume = Completer<void>();
  void Function(Map<String, dynamic>)? change;

  Future<_Attempt> start({int session = 8, bool existing = false}) async {
    server.syntheticSession = session;
    final owner = await server.login();
    owners.add(owner);
    await owner.tenants();
    await owner.companies(id(4));
    final selection = owner.selectCompany(id(6));
    final read = OrderRequest(), cancel = OrderRequest();
    server.devicesReply = deviceReply(existing ? [20] : [], session: session);
    final page = await owner.ownDeviceProfiles(cancellation: read);
    final intent = owner.prepareOwnDeviceEnrollment(
      page,
      cancellation: cancel,
    )!;
    return (
      owner: owner,
      selection: selection,
      page: page,
      intent: intent,
      read: read,
      cancel: cancel,
    );
  }

  Future<void> issue(HttpRequest req) async {
    posts++;
    expect(req.method, 'POST');
    expect(req.uri.hasQuery, isFalse);
    expect(lab.phase, 'dispatched');
    final path = req.uri.pathSegments;
    final candidate = path[path.length - 2];
    expect(
      req.uri.path,
      '/api/v1/tenants/${id(4)}/identity/companies/${id(6)}/offline-access/$candidate/authorizations',
    );
    expect(server.origin.scheme, 'https');
    final body = jsonDecode(await utf8.decoder.bind(req).join()) as Map;
    expect(body.keys.toSet(), {
      'requestId',
      'revision',
      'publicKey',
      'signature',
    });
    expect(body['revision'], 0);
    expect(body['requestId'] == lab.request, isTrue);
    expect(
      sha256.convert(base64Decode(body['publicKey'] as String)).toString() ==
          lab.evidence['keyDigest'],
      isTrue,
    );
    expect(
      base64Decode(body['signature'] as String).length,
      inInclusiveRange(8, 72),
    );
    final object = <String, dynamic>{
      'scope': deviceReply([], session: issuer)['scope'],
      'requestId': lab.request,
      'serverTime': '2026-12-01T10:00:01Z',
      'grant': <String, dynamic>{
        'deviceId': candidate,
        'revision': 1,
        'state': 'active',
        'recordedAt': '2026-12-01T10:00:01Z',
        'expiresAt': '2026-12-04T10:00:01Z',
      },
    };
    if (!received.isCompleted) received.complete();
    if (holdReply) await resume.future;
    if (loseReply) {
      (await req.response.detachSocket(writeHeaders: false)).destroy();
      return;
    }
    req.response.statusCode = status;
    if (status == 302) req.response.headers.set('Location', '/redirected');
    change?.call(object);
    final encoded = jsonEncode(object);
    req.response.write(
      duplicate ? encoded.replaceFirst('{', '{"requestId":null,') : encoded,
    );
  }
}

Future<void> _case(Future<void> Function(_Scenario s) check) async {
  final fixture = await Fixture.create();
  final lab = FirstUseLab(fixture.directory)..install();
  final s = _Scenario(fixture, lab);
  fixture.firstRegistration = s.issue;
  try {
    await fixture.trusted(() => check(s));
    expect(lab.calls, isNot(contains('forbidden')));
    expect(fixture.deviceMethods, everyElement('GET'));
    expect(
      fixture.paths.where((p) => p.endsWith('/authorizations')),
      hasLength(s.posts),
    );
    expect(fixture.paths, isNot(contains('/redirected')));
  } finally {
    if (!s.resume.isCompleted) s.resume.complete();
    for (final owner in s.owners) {
      owner.invalidate();
    }
    lab.close();
    await fixture.close();
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  test(
    'no native support, no identity sent, no POST and no retry',
    () => _case((s) async {
      s.lab.supports = false;
      final a = await s.start();
      expect(s.lab.calls, isEmpty);
      expect(await a.intent.confirmFirstRegistration(), _denied);
      expect(a.intent.candidateDeviceId, isNull);
      expect(await a.intent.confirmFirstRegistration(), _denied);
      expect(s.lab.calls, ['probe']);
      expect(s.lab.count, 0);
      expect(s.posts, 0);
      expect(a.owner.isValid, isTrue);
    }),
  );

  test(
    'an unregistered native channel denies before scope, clock or issuance',
    () => _case((s) async {
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(firstUseChannel, null);
      final a = await s.start();
      expect(await a.intent.confirmFirstRegistration(), _denied);
      expect(s.lab.calls, isEmpty);
      expect(s.lab.samples, 0);
      expect(s.lab.count, 0);
      expect(s.posts, 0);
      expect(a.owner.isValid, isTrue);
    }),
  );

  for (final failed in [true, false]) {
    test(
      'a later directory read supersedes the empty page (failed: $failed)',
      () => _case((s) async {
        final a = await s.start();
        s.server.devicesReply = failed ? null : deviceReply([20]);
        final refreshed = a.owner.ownDeviceProfiles(
          cancellation: OrderRequest(),
        );
        if (failed) {
          await expectLater(
            refreshed,
            throwsA(isA<PersonalSessionException>()),
          );
        } else {
          expect((await refreshed).count, 1);
        }
        expect(await a.intent.confirmFirstRegistration(), _denied);
        expect(s.lab.calls, isEmpty);
        expect(s.posts, 0);
      }),
    );
  }

  for (final event in ['invalidate', 'refresh']) {
    test(
      'selection $event interrupts before the held key operation can run',
      () => _case((s) async {
        final a = await s.start();
        s.lab.hold = 'create';
        final run = a.intent.confirmFirstRegistration();
        await s.lab.entered.future.timeout(const Duration(seconds: 4));
        if (event == 'invalidate') {
          a.selection.invalidate();
        } else {
          await a.owner.ownDeviceProfiles(cancellation: OrderRequest());
        }
        await pumpEventQueue();
        expect(s.lab.interrupted, hasLength(1));
        s.lab.resume.complete();
        expect(await run, _unknown);
        expect(s.lab.phase, 'confirmed');
        expect(s.lab.creations, 0);
        expect(s.posts, 0);
      }),
    );
  }

  test(
    'read-only denial has no effects even on a new personal login',
    () => _case((s) async {
      s.lab.occupied = true;
      for (final session in [8, 9]) {
        final a = await s.start(session: session);
        expect(await a.intent.confirmFirstRegistration(), _denied);
        a.owner.invalidate();
        s.lab.reopen();
        expect(s.lab.count, 0);
        expect(s.lab.occupied, isTrue);
        expect(s.lab.interrupted, isEmpty);
      }
      expect(s.lab.calls, ['probe', 'vacancy', 'probe', 'vacancy']);
      expect(s.lab.creations, 0);
      expect(s.posts, 0);
    }),
  );

  test(
    'uncertain reservation remains blocked after reopen and a new login',
    () => _case((s) async {
      final a = await s.start();
      s.lab.hold = 'reserve';
      final run = a.intent.confirmFirstRegistration();
      await s.lab.entered.future.timeout(const Duration(seconds: 4));
      a.cancel.cancel();
      await pumpEventQueue();
      expect(s.lab.phase, 'blocked');
      final original = s.lab.request;
      s.lab.resume.complete();
      expect(await run, _unknown);
      a.owner.invalidate();
      s.lab.hold = null;
      s.lab.reopen();
      final fresh = await s.start(session: 9);
      expect(await fresh.intent.confirmFirstRegistration(), _unknown);
      expect(s.lab.calls.where((step) => step == 'reserve'), hasLength(1));
      expect(s.lab.phase, 'blocked');
      expect(s.lab.request == original, isTrue);
      expect(s.lab.privateEvidence, isTrue);
      expect(s.lab.creations, 0);
      expect(s.posts, 0);
    }),
  );

  test(
    'a provisional candidate cannot enter the ordinary queue binding path',
    () => _case((s) async {
      final a = await s.start();
      final queue = DeviceQueue((
        profile: (
          tenant: id(4),
          company: id(6),
          user: id(10),
          device: a.intent.candidateDeviceId!,
        ),
        membership: id(11),
      ), s.server.origin);
      Future<void> closed() async {
        final seen = s.server.paths.length;
        await expectLater(
          a.owner.bindOfflineQueue(queue, OrderRequest()),
          throwsA(isA<OfflineUnavailable>()),
        );
        expect(s.server.paths.length, seen);
      }

      await closed();
      expect(await a.intent.confirmFirstRegistration(), _locked);
      await closed();
      expect(s.posts, 1);
      expect(s.lab.evidence['remaining'], 0);
    }),
  );

  for (final held in ['create', 'directory']) {
    test(
      'same-scope queue binding and first use exclude each other during $held',
      () => _case((s) async {
        final a = await s.start();
        final other = DeviceQueue((
          profile: (
            tenant: id(4),
            company: id(6),
            user: id(10),
            device: id(20),
          ),
          membership: id(11),
        ), s.server.origin);
        if (held == 'create') {
          s.lab.hold = 'create';
          final run = a.intent.confirmFirstRegistration();
          await s.lab.entered.future.timeout(const Duration(seconds: 4));
          final reads = s.server.deviceMethods.length;
          await expectLater(
            a.owner.bindOfflineQueue(other, OrderRequest()),
            throwsA(isA<OfflineUnavailable>()),
          );
          expect(s.server.deviceMethods.length, reads);
          s.lab.resume.complete();
          expect(await run, _locked);
          expect(s.lab.creations, 1);
          expect(s.posts, 1);
        } else {
          s.server.arrived = Completer<void>();
          s.server.release = Completer<void>();
          final binding = a.owner.bindOfflineQueue(other, OrderRequest());
          await s.server.arrived!.future.timeout(const Duration(seconds: 4));
          try {
            expect(await a.intent.confirmFirstRegistration(), _denied);
            expect(s.lab.calls, isEmpty);
          } finally {
            s.server.release!.complete();
          }
          final bound = await binding;
          expect(bound.scope == other.scope, isTrue);
          expect(s.lab.creations, 0);
          expect(s.posts, 0);
        }
      }),
    );
  }

  test(
    'suspend consumes the personal login budget before a key effect',
    () => _case((s) async {
      s.server.lifetime = const Duration(minutes: 1);
      s.lab.beforeClock = (i) {
        if (i == 3) s.lab.uptime += const Duration(minutes: 1).inMicroseconds;
      };
      final a = await s.start();
      expect(await a.intent.confirmFirstRegistration(), _unknown);
      expect(s.lab.phase, 'confirmed');
      expect(s.lab.creations, 0);
      expect(s.posts, 0);
    }),
  );

  test(
    'the exact remaining server microsecond is spent before committing',
    () => _case((s) async {
      s.change = (reply) {
        reply['serverTime'] = '2026-12-04T10:00:00.999999Z';
      };
      s.lab.beforeClock = (i) {
        if (i == 7) s.lab.uptime++;
      };
      final a = await s.start();
      expect(await a.intent.confirmFirstRegistration(), _unknown);
      expect(s.lab.phase, 'dispatched');
      expect(s.lab.samples, 7);
      expect(s.lab.creations, 1);
      expect(s.posts, 1);
    }),
  );

  for (final index in [2, 5, 6]) {
    test(
      'the 72h directory budget is exhausted before sending at sample $index',
      () => _case((s) async {
        s.lab.beforeClock = (n) {
          if (n == index) s.lab.uptime += _budget.inMicroseconds;
        };
        final a = await s.start();
        expect(await a.intent.confirmFirstRegistration(), _unknown);
        expect(s.lab.samples, index);
        expect(s.lab.creations, index == 2 ? 0 : 1);
        expect(s.posts, 0);
        expect(s.lab.phase, index == 2 ? 'reserved' : 'dispatched');
      }),
    );
  }

  test(
    'an actual unanswered HTTPS request times out with no automatic retry',
    () => _case((s) async {
      s.holdReply = true;
      final a = await s.start();
      final run = a.intent.confirmFirstRegistration();
      await s.received.future.timeout(const Duration(seconds: 4));
      expect(await run, _unknown);
      s.resume.complete();
      expect(s.lab.phase, 'dispatched');
      expect(s.lab.calls, isNot(contains('seal')));
      expect(await a.intent.confirmFirstRegistration(), _denied);
      a.owner.invalidate();
      s.lab.reopen();
      final other = await s.start(session: 9);
      expect(await other.intent.confirmFirstRegistration(), _unknown);
      expect(s.lab.creations, 1);
      expect(s.posts, 1);
    }),
  );

  test(
    'existing rows or an old page cannot lead to first use',
    () => _case((s) async {
      final known = await s.start(existing: true);
      expect(await known.intent.confirmFirstRegistration(), _denied);
      final stale = await s.start();
      stale.owner.selectCompany(id(6));
      expect(await stale.intent.confirmFirstRegistration(), _denied);
      final canceled = await s.start();
      canceled.cancel.cancel();
      expect(await canceled.intent.confirmFirstRegistration(), _denied);
      expect(s.lab.calls, isEmpty);
      expect(s.posts, 0);
    }),
  );

  test(
    'an empty directory and no local file still require positive provenance',
    () => _case((s) async {
      s.lab.provenUnused = false;
      final a = await s.start();
      expect(await a.intent.confirmFirstRegistration(), _denied);
      expect(s.lab.calls, ['probe', 'vacancy']);
      expect(s.lab.count, 0);
      expect(s.lab.creations, 0);
      expect(s.posts, 0);
    }),
  );

  for (final delayed in [false, true]) {
    test(
      'existing encrypted pending work is byte-stable (raced: $delayed)',
      () => _case((s) async {
        final a = await s.start();
        final profile = (
          tenant: id(4),
          company: id(6),
          user: id(10),
          device: id(20),
        );
        final random = Random.secure();
        final key = Uint8List.fromList(
          List.generate(32, (_) => random.nextInt(256)),
        );
        final store = ProfileStore(s.server.directory);
        final file = File.fromUri(s.server.directory.uri.resolve('offline.db'));
        const op = OfflineOperation(
          'pending',
          7,
          OperationKind.time,
          'unsent-synthetic-marker',
        );
        final now = (
          utc: DateTime.utc(2031),
          uptime: Duration.zero,
          boot: 'test-boot',
        );
        Future<FirstRegistrationResult>? started;
        try {
          if (delayed) {
            s.lab.hold = 'reserve';
            started = a.intent.confirmFirstRegistration();
            await s.lab.entered.future.timeout(const Duration(seconds: 4));
          }
          store.create(
            profile: profile,
            key: key,
            issued: now,
            validity: _budget,
            sample: 'existing-private-data',
          );
          expect(
            store.enqueue(profile, key, () => now, op).status,
            QueueStatus.pending,
          );
          final raw = file.readAsBytesSync();
          expect(latin1.decode(raw).contains(op.payload), isFalse);
          if (delayed) s.lab.resume.complete();
          expect(
            await (started ?? a.intent.confirmFirstRegistration()),
            delayed ? _unknown : _denied,
          );
          expect(
            sha256.convert(file.readAsBytesSync()) == sha256.convert(raw),
            isTrue,
          );
          final original = store.entries(profile, key, () => now).single;
          expect(original.status, QueueStatus.pending);
          expect(original.operation.payload == op.payload, isTrue);
          expect(original.operation.id == op.id, isTrue);
          expect(s.lab.creations, 0);
          expect(s.posts, 0);
          expect(a.owner.isValid, isTrue);
        } finally {
          key.fillRange(0, key.length, 0);
        }
      }),
    );
  }

  test(
    'empty directory cannot replace occupied local data',
    () => _case((s) async {
      s.lab.occupied = true;
      final a = await s.start();
      expect(await a.intent.confirmFirstRegistration(), _denied);
      expect(s.lab.count, 0);
      expect(s.lab.creations, 0);
      expect(s.posts, 0);
      expect(a.owner.isValid, isTrue);
      expect(s.lab.occupied, isTrue);
    }),
  );

  test(
    'one exact POST and independent sealed readback never open a queue',
    () => _case((s) async {
      s.lab.beforeClock = (index) {
        // Alternating apparent wall and monotonic stalls. The sealed evidence
        // must consume every interval from the first pre-reservation sample.
        if (index.isEven) {
          s.lab.wall += 100;
        } else {
          s.lab.uptime += 50;
        }
      };
      final a = await s.start();
      final first = a.intent.confirmFirstRegistration();
      expect(a.intent.isCurrent, isFalse);
      expect(await a.intent.confirmFirstRegistration(), _denied);
      expect(await first, _locked);
      expect(s.lab.calls, [
        'probe',
        'vacancy',
        'reserve',
        'presence',
        'create',
        'dispatch',
        'seal',
        'inspect',
      ]);
      expect(s.lab.samples, 9);
      expect(s.lab.creations, 1);
      expect(s.posts, 1);
      s.lab.reopen();
      expect(s.lab.phase, 'sealed');
      expect(s.lab.privateEvidence, isTrue);
      expect(s.lab.evidence['spent'], 450);
      expect(s.lab.evidence['remaining'], 0);
      expect(a.owner.isValid, isTrue);
      expect(
        a.owner.prepareOwnDeviceEnrollment(
          a.page,
          cancellation: OrderRequest(),
        ),
        isNull,
      );
      expect(await a.intent.confirmFirstRegistration(), _denied);
      expect(s.posts, 1);
    }),
  );

  test(
    'two empty observations race at reserve and only one wins',
    () => _case((s) async {
      final one = await s.start();
      final two = await s.start(session: 9);
      s.lab.hold = 'reserve';
      final delayed = one.intent.confirmFirstRegistration();
      await s.lab.entered.future.timeout(const Duration(seconds: 4));
      s.lab.hold = null;
      s.issuer = 9;
      expect(await two.intent.confirmFirstRegistration(), _locked);
      final original = s.lab.request;
      s.lab.resume.complete();
      expect(await delayed, _unknown);
      s.lab.reopen();
      expect(s.lab.phase, 'sealed');
      expect(s.lab.request == original, isTrue);
      expect(s.lab.count, 1);
      expect(s.lab.creations, 1);
      expect(s.posts, 1);
    }),
  );

  test(
    'cancellation within the read-only local precheck leaves no effect',
    () => _case((s) async {
      final a = await s.start();
      s.lab.hold = 'vacancy';
      final run = a.intent.confirmFirstRegistration();
      await s.lab.entered.future.timeout(const Duration(seconds: 4));
      a.cancel.cancel();
      await pumpEventQueue();
      s.lab.resume.complete();
      expect(await run, _denied);
      s.lab.reopen();
      expect(s.lab.count, 0);
      expect(s.lab.samples, 0);
      expect(s.lab.interrupted, isEmpty);
      expect(s.lab.creations, 0);
      expect(s.posts, 0);
    }),
  );

  test(
    'two logins compete for one owner key, not per candidate or session',
    () => _case((s) async {
      final one = await s.start();
      final two = await s.start(session: 9);
      s.lab.hold = 'presence';
      final running = one.intent.confirmFirstRegistration();
      await s.lab.entered.future.timeout(const Duration(seconds: 3));
      expect(await two.intent.confirmFirstRegistration(), _unknown);
      expect(s.lab.count, 1);
      expect(s.lab.creations, 0);
      s.lab.resume.complete();
      expect(await running, _locked);
      expect(s.lab.count, 1);
      expect(s.lab.creations, 1);
      expect(s.posts, 1);
    }),
  );

  for (final step in [
    'reserve',
    'presence',
    'create',
    'dispatch',
    'seal',
    'inspect',
  ]) {
    test(
      'interrupt $step before effects and deny a late completion',
      () => _case((s) async {
        s.lab.hold = step;
        final a = await s.start();
        final run = a.intent.confirmFirstRegistration();
        await s.lab.entered.future.timeout(const Duration(seconds: 4));
        if (step == 'presence') {
          a.owner.selectCompany(id(6));
        } else if (step == 'create') {
          a.read.cancel();
        } else {
          a.cancel.cancel();
        }
        await pumpEventQueue();
        expect(s.lab.interrupted, hasLength(1));
        s.lab.resume.complete();
        expect(await run, _unknown);
        expect(
          s.lab.phase,
          {
            'reserve': 'blocked',
            'presence': 'reserved',
            'create': 'confirmed',
            'dispatch': 'created',
            'seal': 'dispatched',
            'inspect': 'sealed',
          }[step],
        );
        expect(
          s.lab.creations,
          ['reserve', 'presence', 'create'].contains(step) ? 0 : 1,
        );
        expect(s.posts, ['seal', 'inspect'].contains(step) ? 1 : 0);
        expect(a.owner.isValid, isTrue);
        expect(await a.intent.confirmFirstRegistration(), _denied);
      }),
    );
  }

  test(
    'native background loss alone denies creation before a Dart callback',
    () => _case((s) async {
      s.lab.hold = 'create';
      final a = await s.start();
      final run = a.intent.confirmFirstRegistration();
      await s.lab.entered.future.timeout(const Duration(seconds: 3));
      s.lab.foreground = false;
      s.lab.resume.complete();
      expect(await run, _unknown);
      expect(s.lab.creations, 0);
      expect(s.posts, 0);
      expect(a.owner.isValid, isTrue);
    }),
  );

  for (final phase in ['reserved', 'dispatched', 'response', 'sealed']) {
    test(
      'lost $phase survives reopen and a fresh login without another POST',
      () => _case((s) async {
        s.lab.failAfterReserve = phase == 'reserved';
        s.lab.failAfterDispatch = phase == 'dispatched';
        s.loseReply = phase == 'response';
        s.lab.failAfterCommit = phase == 'sealed';
        final a = await s.start();
        expect(await a.intent.confirmFirstRegistration(), _unknown);
        final sent = ['response', 'sealed'].contains(phase) ? 1 : 0;
        expect(s.posts, sent);
        final original = s.lab.request;
        a.owner.invalidate();
        s.lab.reopen();
        expect(s.lab.phase, phase == 'response' ? 'dispatched' : phase);
        final other = await s.start(session: 9);
        expect(await other.intent.confirmFirstRegistration(), _unknown);
        expect(s.lab.request == original, isTrue);
        expect(s.lab.count, 1);
        expect(s.lab.creations, phase == 'reserved' ? 0 : 1);
        expect(s.posts, sent);
        expect(s.lab.privateEvidence, isTrue);
      }),
    );
  }

  test(
    'canceled real HTTPS response cannot seal or revive the original login',
    () => _case((s) async {
      s.holdReply = true;
      final a = await s.start();
      final run = a.intent.confirmFirstRegistration();
      await s.received.future.timeout(const Duration(seconds: 4));
      a.owner.invalidate();
      s.resume.complete();
      expect(await run, _unknown);
      expect(s.posts, 1);
      expect(s.lab.phase, 'dispatched');
      expect(s.lab.calls, isNot(contains('seal')));
      expect(a.owner.isValid, isFalse);
    }),
  );

  for (final status in [302, 401, 409, 503]) {
    test(
      'status $status is never a result, redirect or retry',
      () => _case((s) async {
        s.status = status;
        final a = await s.start();
        expect(await a.intent.confirmFirstRegistration(), _unknown);
        expect(a.owner.isValid, status != 401);
        expect(await a.intent.confirmFirstRegistration(), _denied);
        expect(s.posts, 1);
        expect(s.lab.phase, 'dispatched');
      }),
    );
  }

  for (final field in [
    'tenantId',
    'companyId',
    'membershipId',
    'userId',
    'sessionId',
    'deviceId',
    'requestId',
    'revision',
    'state',
    'recordedAt',
    'expiresAt',
    'serverTime',
    'extra',
    'duplicate',
  ]) {
    test(
      'strict receipt rejects $field without a partial local commit',
      () => _case((s) async {
        s.change = (reply) {
          final grant = reply['grant'] as Map;
          switch (field) {
            case 'deviceId':
              grant[field] = id(41);
            case 'revision':
              grant[field] = 2;
            case 'state':
              grant[field] = 'expired';
            case 'recordedAt':
              grant[field] = '2026-12-01T10:00:02Z';
            case 'expiresAt':
              grant[field] = '2026-12-04T10:00:02Z';
            case 'serverTime':
              reply[field] = grant['expiresAt'];
            case 'extra':
              reply['other'] = false;
            case 'duplicate':
              s.duplicate = true;
            case 'requestId':
              reply[field] = id(45);
            default:
              (reply['scope'] as Map)[field] = id(43);
          }
        };
        final a = await s.start();
        expect(await a.intent.confirmFirstRegistration(), _unknown);
        expect(s.posts, 1);
        expect(s.lab.phase, 'dispatched');
        expect(a.owner.isValid, isTrue);
      }),
    );
  }

  for (final phase in ['create', 'dispatch', 'seal', 'inspect']) {
    test(
      'mismatched key or continuity evidence at $phase stays locked',
      () => _case((s) async {
        s.lab.alter = (step, data) {
          if (step == phase) {
            if (phase == 'create') {
              data['publicKey'] = 'invalid';
            } else if (phase == 'dispatch') {
              data['keyDigest'] = 'wrong';
            } else {
              data['continuityDigest'] = 'wrong';
            }
          }
        };
        final a = await s.start();
        expect(await a.intent.confirmFirstRegistration(), _unknown);
        expect(s.posts, ['create', 'dispatch'].contains(phase) ? 0 : 1);
        if (s.lab.phase == 'sealed') expect(s.lab.evidence['remaining'], 0);
      }),
    );
  }

  for (final index in [7, 8, 9]) {
    test(
      'budget reaches zero at sample $index and never grants access',
      () => _case((s) async {
        s.lab.beforeClock = (n) {
          if (n == 2) s.lab.wall += 2;
          if (n == index) s.lab.uptime += _budget.inMicroseconds - 2;
        };
        final a = await s.start();
        expect(await a.intent.confirmFirstRegistration(), _unknown);
        expect(s.posts, 1);
        expect(s.lab.phase, index == 7 ? 'dispatched' : 'sealed');
        if (index > 7) expect(s.lab.evidence['remaining'], 0);
      }),
    );
  }

  for (final condition in ['wall', 'uptime', 'boot']) {
    test(
      'clock loss $condition before dispatch means no POST',
      () => _case((s) async {
        s.lab.beforeClock = (n) {
          if (n != 5) return;
          if (condition == 'wall') s.lab.wall--;
          if (condition == 'uptime') s.lab.uptime--;
          if (condition == 'boot') s.lab.boot = 'changed';
        };
        final a = await s.start();
        expect(await a.intent.confirmFirstRegistration(), _unknown);
        expect(s.posts, 0);
        expect(s.lab.phase, 'dispatched');
      }),
    );
  }
}
