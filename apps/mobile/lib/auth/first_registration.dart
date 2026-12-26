part of 'personal_session.dart';

/// None of these observations is an offline authorization. In particular a
/// lost reply must not lead to a second POST, even from another login.
enum FirstRegistrationResult { unavailable, unresolved, verifiedButLocked }

/// Only this library can construct one of these fixed-domain commands.
/// No caller-supplied message, signature, private key or bearer is accepted.
final class FirstRegistrationCommand {
  FirstRegistrationCommand._(Map<String, Object> values)
    : fields = Map.unmodifiable(values);
  final Map<String, Object> fields;
}

final class _FirstRegistration {
  _FirstRegistration(this.intent);

  final OwnDeviceEnrollmentIntent intent;
  OwnDeviceProfilePage get page => intent._page;
  PersonalOnlineSession get owner => page._owner;
  OrderRequest get cancellation => intent._cancellation;
  _OwnDirectoryScope get scope => page._scope;
  final device = OfflineDevice();
  static const protocol = 'personal-first-use-v1';
  static const deadline = Duration(seconds: 30);
  bool _mayHaveEffects = false;
  bool _interrupted = false;
  Future<void>? _interruption;
  bool _finished = false;
  bool _posted = false;
  OfflineClock? _last;
  Duration _spent = Duration.zero;
  Duration? _budget;
  Duration? _personalLimit;

  Map<String, Object> get _identity => {
    'origin': owner.origin.origin,
    'tenantId': scope.tenant,
    'companyId': scope.company,
    'userId': scope.account,
    'membershipId': scope.membership,
    'sessionId': scope.session,
    'deviceId': intent._device,
    'requestId': intent._request,
  };

  bool get _occupied =>
      owner._offlineQueues.keys.any(intent._sameOwner) ||
      owner._pendingBindings.values.any(intent._sameOwner);

  void _check() {
    if (_finished ||
        _interrupted ||
        !intent._selected ||
        !identical(owner._latestDirectoryRead, page._observation) ||
        !identical(owner._firstUseInFlight, cancellation) ||
        !owner._requests.contains(cancellation) ||
        _occupied ||
        page._after != null ||
        page._next != null ||
        page._heads.isNotEmpty ||
        scope.session != owner.sessionId ||
        scope.tenant != page._selection.tenantId ||
        scope.company != page._selection.companyId) {
      throw const OfflineUnavailable();
    }
  }

  // A pre-existing, separate device-bound reservation must survive any
  // failed cleanup. Interrupt never deletes, rolls back, unlocks or retries.
  Future<void> _interrupt() => _interruption ??= _interruptOnce();

  Future<void> _interruptOnce() async {
    if (_finished) return;
    _interrupted = true;
    if (!_mayHaveEffects) return;
    try {
      await firstRegistrationDevice(
        FirstRegistrationCommand._({
          'protocol': protocol,
          'step': 'interrupt',
          ..._identity,
        }),
      ).timeout(deadline);
    } catch (_) {
      // An unanswered interruption cannot convert uncertainty to success.
    }
  }

  Future<void> _sample() async {
    _check();
    final now = await device.clock().timeout(deadline);
    _check();
    // A suspend-aware clock can reveal time an application stopwatch
    // missed. It can shorten but never extend the original personal login.
    final limit = _personalLimit ??= owner._lifetime - owner._elapsed.elapsed;
    final previous = _last;
    if (previous != null) {
      final wall = now.utc.difference(previous.utc);
      final elapsed = now.uptime - previous.uptime;
      if (now.boot != previous.boot || wall.isNegative || elapsed.isNegative) {
        throw const OfflineUnavailable();
      }
      // Accumulate the larger cost for EACH interval. Alternating stalls in
      // one clock must never extend the original window.
      final used = wall > elapsed ? wall : elapsed;
      if (used >= limit - _spent ||
          used >= (_budget ?? Duration(hours: page._hours)) - _spent) {
        throw const OfflineUnavailable();
      }
      _spent += used;
    }
    _last = now;
  }

  Future<Map<Object?, Object?>> _step(
    String step,
    String expected, {
    Map<String, Object> evidence = const {},
    Set<String> extra = const {},
  }) async {
    _check();
    final fields = <String, Object>{
      'protocol': protocol,
      'step': step,
      ..._identity,
      ...evidence,
    };
    final result = await firstRegistrationDevice(
      FirstRegistrationCommand._(fields),
    ).timeout(deadline);
    _check();
    if (result is! Map<Object?, Object?> ||
        !(result['ack'] == expected ||
            (step == 'vacancy' && result['ack'] == 'blocked')) ||
        result.length != fields.length + extra.length + 1 ||
        !extra.every(result.containsKey) ||
        fields.entries.any(
          (item) =>
              result[item.key].runtimeType != item.value.runtimeType ||
              result[item.key] != item.value,
        )) {
      throw const OfflineUnavailable();
    }
    return result;
  }

  // The server verifies ECDSA over its existing typed revision-zero domain.
  // A returned signing key must be an uncompressed P-256 SPKI, never a raw
  // key, an arbitrary public format or a replacement between phases.
  static const _spki = <int>[
    0x30,
    0x59,
    0x30,
    0x13,
    0x06,
    0x07,
    0x2a,
    0x86,
    0x48,
    0xce,
    0x3d,
    0x02,
    0x01,
    0x06,
    0x08,
    0x2a,
    0x86,
    0x48,
    0xce,
    0x3d,
    0x03,
    0x01,
    0x07,
    0x03,
    0x42,
    0x00,
    0x04,
  ];

  Future<({Map<String, Object> evidence, Map<String, Object> body})>
  _proof() async {
    final response = await _step(
      'create',
      'created-once',
      evidence: {'revision': 0},
      extra: {'publicKey', 'signature', 'continuityDigest'},
    );
    final key = response['publicKey'];
    final signature = response['signature'];
    final witness = response['continuityDigest'];
    if (key is! Uint8List ||
        key.length != 91 ||
        _spki.indexed.any((entry) => key[entry.$1] != entry.$2) ||
        key.skip(_spki.length).every((byte) => byte == 0) ||
        signature is! Uint8List ||
        signature.length < 8 ||
        signature.length > 72 ||
        signature.first != 0x30 ||
        signature[1] != signature.length - 2 ||
        witness is! String ||
        witness.length != 64 ||
        !RegExp(r'^[0-9a-f]{64}$').hasMatch(witness) ||
        witness == '0' * 64) {
      throw const OfflineUnavailable();
    }
    return (
      evidence: <String, Object>{
        'keyDigest': sha256.convert(key).toString(),
        'continuityDigest': witness,
      },
      body: <String, Object>{
        'requestId': intent._request,
        'revision': 0,
        'publicKey': base64Encode(key),
        'signature': base64Encode(signature),
      },
    );
  }

  Future<Map<String, Object>> _issue(Map<String, Object> body) async {
    _check();
    if (_posted) throw const OfflineUnavailable();
    _posted = true;
    final reply = await _send(
      owner.origin,
      Uri(
        path:
            '/api/v1/tenants/${scope.tenant}/identity/companies/'
            '${scope.company}/offline-access/${intent._device}/authorizations',
      ),
      cancellation,
      access: owner._access!,
      method: 'POST',
      body: body,
      limit: 32768,
      strictBody: true,
      beforeWrite: _sample,
      checkWrite: _check,
      statusObserved: (status) {
        if (status == 401) unawaited(owner._knownLoss());
      },
    );
    _check();
    final receipt = _json(reply, {'scope', 'requestId', 'serverTime', 'grant'});
    final id = _object(receipt['scope'], {
      'tenantId',
      'companyId',
      'userId',
      'membershipId',
      'sessionId',
    });
    final head = _deviceHead(receipt['grant']);
    final observed = offlineUtc(receipt['serverTime']);
    final expires = head.expires;
    if (id.entries.any((field) => _identity[field.key] != field.value) ||
        receipt['requestId'] != intent._request ||
        head.device != intent._device ||
        head.revision != 1 ||
        head.state != 'active' ||
        expires == null ||
        head.issued.isBefore(page._observedAt) ||
        !_consistentDirectoryTime(head, observed) ||
        expires.difference(head.issued) != Duration(hours: page._hours)) {
      throw const OfflineUnavailable();
    }
    _budget = expires.difference(observed);
    if (_spent >= _budget!) throw const OfflineUnavailable();
    return {
      'revision': head.revision,
      'issuedUtc': head.issued.microsecondsSinceEpoch,
      'expiresUtc': expires.microsecondsSinceEpoch,
      'observedUtc': observed.microsecondsSinceEpoch,
    };
  }

  Future<FirstRegistrationResult> run() async {
    if (owner._firstUseInFlight != null || !owner._requests.add(cancellation)) {
      return FirstRegistrationResult.unavailable;
    }
    owner._firstUseInFlight = cancellation;
    final done = Completer<void>();
    unawaited(
      Future.any<void>([
        page._selection.invalidated,
        page._cancellation.cancelled,
        cancellation.cancelled,
        done.future,
      ]).then((_) {
        if (!_finished) {
          cancellation.cancel();
          unawaited(_interrupt());
        }
      }),
    );
    try {
      _check();
      // Read-only and anonymous. Both current native implementations refuse
      // the unsupported operation. No profile, key or request is sent to them.
      final capability = await firstRegistrationDevice(
        FirstRegistrationCommand._({'protocol': protocol, 'step': 'probe'}),
      ).timeout(deadline);
      _check();
      if (capability != 'exclusive-protected-intent-v1') {
        return FirstRegistrationResult.unavailable;
      }
      // This operation is a read-only absence proof, separate from the
      // protected compare-and-insert. Existing data never enters reserve.
      final vacancy = await _step('vacancy', 'unused');
      if (vacancy['ack'] == 'blocked') {
        return FirstRegistrationResult.unresolved;
      }
      await _sample();
      _check();
      _mayHaveEffects = true;
      await _step('reserve', 'reserved-unused');
      await _sample();
      // Local user presence alone cannot provision or sign. Recheck the
      // original selection after the dialog, before the first key effect.
      await _step('presence', 'confirmed');
      await _sample();
      final proof = await _proof();
      await _sample();
      await _step('dispatch', 'marked-once', evidence: proof.evidence);
      await _sample();
      final grant = await _issue(proof.body);
      await _sample();
      final sample = _last!;
      final sealed = <String, Object>{
        ...proof.evidence,
        ...grant,
        'boot': sample.boot,
        'utc': sample.utc.microsecondsSinceEpoch,
        'uptime': sample.uptime.inMicroseconds,
        'spent': _spent.inMicroseconds,
        'remaining': 0,
      };
      await _step('seal', 'sealed', evidence: sealed);
      await _sample();
      // Pass only the identity. The device must read back the actual sealed
      // evidence independently rather than echoing a proposed local write.
      final stored = await _step(
        'inspect',
        'read-sealed',
        extra: sealed.keys.toSet(),
      );
      if (sealed.entries.any(
        (item) =>
            stored[item.key].runtimeType != item.value.runtimeType ||
            stored[item.key] != item.value,
      )) {
        throw const OfflineUnavailable();
      }
      await _sample();
      _check();
      return FirstRegistrationResult.verifiedButLocked;
    } catch (_) {
      await _interrupt();
      return _mayHaveEffects
          ? FirstRegistrationResult.unresolved
          : FirstRegistrationResult.unavailable;
    } finally {
      _finished = true;
      done.complete();
      owner._firstUseInFlight = null;
      owner._requests.remove(cancellation);
    }
  }
}
