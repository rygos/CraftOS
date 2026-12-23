part of 'profile_store.dart';

typedef _DeliveryAuthority = ({
  String session,
  String request,
  int revision,
  int issued,
  int expires,
  int lockEpoch,
  String witness,
  String boot,
});

typedef _DeliveryObservation = ({
  _StoredAttendance stored,
  _DeliveryAuthority authority,
  OfflineClock sampled,
  int remaining,
});

void _requireDeliveryOwner(
  DeviceQueue queue, _ProfileGate gate, PersonalOnlineSession login,
  OrderRequest cancellation, int generation,
) {
  DeviceQueue._checkPending(gate);
  if (!identical(gate.onlineOwner, login) ||
      login.offlineSelectionGeneration(queue) != generation ||
      cancellation.isCancelled) {
    throw const OfflineUnavailable();
  }
}

_DeliveryObservation _observeAttendance(
  DeviceQueue queue, _ProfileGate gate, PersonalOnlineSession login,
  OrderRequest cancellation, int generation, Database db, OfflineClock sampled, String id,
) {
  _requireDeliveryOwner(queue,gate,login,cancellation,generation);
  final stored = _AttendanceCaptureStore.read(db,queue.scope,queue.origin,id);
  final row = queue._binding(db);
  final session = row['grant_session'];
  final request = row['request'];
  final revision = row['revision'];
  final issued = row['issued'];
  final expires = row['expires'];
  final epoch = row['lock_epoch'];
  final witness = row['continuity'];
  final remaining = row['remaining'];
  if (session is! String || !validOfflineId(session) || session != login.sessionId ||
      request is! String || !validOfflineId(request) ||
      revision is! int || revision < stored.capture.operation.captureRevision ||
      revision > 9007199254740991 ||
      issued is! int || expires is! int || expires <= issued ||
      sampled.utc.microsecondsSinceEpoch < issued ||
      sampled.utc.microsecondsSinceEpoch >= expires ||
      epoch is! int || epoch < 0 ||
      witness is! String || witness.length != 64 ||
      !RegExp(r'^[0-9a-f]{64}$').hasMatch(witness) ||
      remaining is! int || remaining <= 0 ||
      remaining > const Duration(hours:720).inMicroseconds) {
    throw const OfflineUnavailable();
  }
  final recorded = AttendanceInstant.utc(DateTime.fromMicrosecondsSinceEpoch(issued,isUtc:true));
  final expiry = AttendanceInstant.utc(DateTime.fromMicrosecondsSinceEpoch(expires,isUtc:true));
  if (expiry.date.difference(recorded.date) > const Duration(hours:720)) {
    throw const OfflineUnavailable();
  }
  return (
    stored:stored,
    authority:(
      session:session,request:request,revision:revision,
      issued:issued,expires:expires,lockEpoch:epoch,
      witness:witness,boot:sampled.boot,
    ),
    sampled:sampled,remaining:remaining,
  );
}

bool _sameMarker(Map<String,Object?> a, Map<String,Object?> b) =>
    a.length == b.length && a.keys.every((key) => b.containsKey(key) && a[key] == b[key]);

/// Typed native input, created only by the active protected attempt.
/// No caller construction, raw message/domain, key material or bearer.
final class AttendanceNativeSignInput {
  AttendanceNativeSignInput._(this.scope, this.session, this.revision, this.digest,
      Uint8List witness, this.boot, this.observedUtc, this.observedUptime,
      this.remaining) : _witness = Uint8List.fromList(witness);
  final DeviceProfile scope;
  final String session, digest, boot;
  final int revision, observedUtc, observedUptime, remaining;
  final Uint8List _witness;
  Uint8List get witnessBytes => Uint8List.fromList(_witness);
}

/// A short-lived capability minted privately inside DeviceQueue's active
/// key-memory callback. Only PersonalOnlineSession receives this concrete
/// object; no external capture, grant callback, or signer can construct it.
final class AttendanceDeliveryAttempt {
  AttendanceDeliveryAttempt._(
    this._queue,this._gate,this._store,this._key,this._owner,this.cancellation,
    this._generation,this._initial,
  ) : _lifetime = _gate.active;
  final DeviceQueue _queue;
  final _ProfileGate _gate;
  final ProfileStore _store;
  final Uint8List _key;
  final PersonalOnlineSession _owner;
  final int _generation;
  final _DeliveryObservation _initial;
  final Future<void>? _lifetime;
  final OrderRequest cancellation;
  bool _active = true;
  bool _confirmed = false;

  AttendanceCaptureBinding get capture => _initial.stored.capture;
  bool belongsTo(PersonalOnlineSession owner) =>
      _active && _lifetime != null && identical(_lifetime,_gate.active) &&
      identical(_owner,owner);

  void _requireActive() {
    if (!belongsTo(_owner)) throw const OfflineUnavailable();
    _requireDeliveryOwner(_queue,_gate,_owner,cancellation,_generation);
  }

  _DeliveryObservation _checked(Database db, OfflineClock sampled) {
    _requireActive();
    final now = _observeAttendance(_queue,_gate,_owner,cancellation,_generation,
        db,sampled,capture.operation.operationId);
    if (now.authority != _initial.authority ||
        !_sameMarker(now.stored.marker,_initial.stored.marker) ||
        !now.stored.item.operation._matches(_initial.stored.item.operation) ||
        now.stored.item.status != QueueStatus.pending ||
        now.stored.item.server != null) {
      // A local attempt is no longer the same grant/row. Do not seal a
      // possibly newer valid grant merely because this attempt is stale.
      throw const OfflineUnavailable();
    }
    return now;
  }

  Future<_DeliveryObservation> _fresh() {
    _requireActive();
    if (!_confirmed) throw const OfflineUnavailable();
    return _queue._shortTransaction(_gate,_store,_key,_checked,
      beforeCommit:_requireActive);
  }

  Future<void> _sealObservedCurrentLoss() async {
    // The negative directory observation was about the initial current
    // grant. Check the installed identity again under the writer lock;
    // a replaced local grant is not the one we observed as denied.
    if (_gate.pending || !identical(_gate.onlineOwner,_owner)) return;
    try {
      await _queue._shortTransaction(_gate,_store,_key,(db,sampled) {
        final row = _queue._binding(db);
        final observed = _initial.authority;
        if (identical(_gate.onlineOwner,_owner) &&
            row['grant_session'] == observed.session &&
            row['request'] == observed.request &&
            row['revision'] == observed.revision &&
            row['issued'] == observed.issued && row['expires'] == observed.expires &&
            row['lock_epoch'] == observed.lockEpoch &&
            row['continuity'] == observed.witness && sampled.boot == observed.boot) {
          _queue._startProfileLoss();
          DeviceQueue._checkPending(_gate);
        }
      });
    } catch (_) {
      // A pending/failed seal remains fail-closed in the existing gate.
      // A different local grant is deliberately not rewritten here.
    }
  }

  Future<void> _observeServerGrant(OrderRequest request, OfflineClock before) async {
    _requireActive();
    // Fresh authenticated current personal directory scope/head, not an
    // earlier capture scope or a caller-provided context. No DB transaction
    // spans HTTPS.
    final authority = await _queue._bind(_gate,_owner,cancellation:request);
    final receipt = await recheckOnlineReceipt(authority,_queue.scope,
        _queue._device,before,cancellation:request);
    await _queue._shortTransaction(_gate,_store,_key,(db,sampled) {
      final current = _checked(db,sampled);
      final actual = current.authority;
      if (receipt.revision != actual.revision ||
          receipt.issued.microsecondsSinceEpoch != actual.issued ||
          receipt.expires.microsecondsSinceEpoch != actual.expires) {
        // Local snapshot is still exact, but the authenticated current
        // device head has changed. This IS current authority loss.
        throw const OfflineOnlineFailure(authoritative:true);
      }
      db.execute('UPDATE grant_state SET remaining=MIN(remaining, ?) WHERE id=1',
          [receipt.remaining.inMicroseconds]);
    }, beforeCommit:_requireActive);
  }

  Future<void> _confirmServerGrant() async {
    try {
      await _observeServerGrant(cancellation,_initial.sampled);
      _confirmed = true;
    } on OfflineOnlineFailure catch (failure) {
      if (failure.authoritative) await _sealObservedCurrentLoss();
      rethrow;
    }
  }

  /// A delivery-specific rejection can mean a revoked historical capture
  /// while the current grant is valid. Observe just the same current device
  /// once, using a fresh authenticated directory read. No delivery retry.
  Future<void> recheckAfterDenied() async {
    final current = await _fresh();
    _requireActive();
    // The attendance parent's cancellation is still registered by its TLS
    // sender. The directory uses its own single-request cancellation linked
    // to that parent, so no concurrent request shares the same handle.
    final child = OrderRequest();
    unawaited(cancellation.cancelled.then((_) => child.cancel()));
    try {
      await _observeServerGrant(child,current.sampled);
    } on OfflineOnlineFailure catch (failure) {
      if (failure.authoritative) await _sealObservedCurrentLoss();
      // An indeterminate transport check is not a confirmed current loss.
      // The original forbidden delivery remains pending in either case.
    } finally {
      child.cancel();
    }
  }

  Future<AttendanceGrantContext> revalidate() async {
    final current = await _fresh();
    _requireActive();
    return AttendanceGrantContext(
      scope:_queue.scope,origin:_queue.origin.origin,
      session:current.authority.session,revision:current.authority.revision,
      expiresAt:DateTime.fromMicrosecondsSinceEpoch(current.authority.expires,isUtc:true),
      active:true,bootContinuous:true,
    );
  }

  Future<AttendanceDeliveryProof> sign(AttendanceSigningRequest request) async {
    final observation = await _fresh();
    _requireActive();
    final current = observation.authority;
    if (request.scope != _queue.scope ||
        request.session != current.session ||
        request.currentRevision != current.revision ||
        request.operationDigest != capture.operation.digest) {
      throw const OfflineUnavailable();
    }
    final witness = Uint8List.fromList([
      for (var index=0; index<current.witness.length; index+=2)
        int.parse(current.witness.substring(index,index+2),radix:16),
    ]);
    final input = AttendanceNativeSignInput._(
      _queue.scope,current.session,current.revision,capture.operation.digest,
      witness,current.boot,observation.sampled.utc.microsecondsSinceEpoch,
      observation.sampled.uptime.inMicroseconds,observation.remaining,
    );
    final AttendanceDeliveryProof proof;
    try {
      proof = await _queue._device.signAttendanceDelivery(input,cancellation);
    } catch (_) {
      // Credential cancellation is not equivalent to current authority loss.
      // If still in context, actually recheck local witness/time so a proven
      // expired or lost grant is sealed, not merely a failed signature.
      if (!cancellation.isCancelled && _owner.isValid) await _fresh();
      throw const OfflineUnavailable();
    }
    await _fresh();
    _requireActive();
    return proof;
  }

  /// Called only by the owning fixed TLS sender on this privately minted
  /// capability. Its cancellation remains registered through this commit.
  Future<QueueItem> commitVerifiedReceipt(AttendanceReceipt receipt) async {
    _requireActive();
    if (!_confirmed) throw const OfflineUnavailable();
    return _queue._shortTransaction(_gate,_store,_key,(db,sampled) {
      final now = _checked(db,sampled);
      final plan = receipt.planFor(now.stored.item);
      final original = plan.expectedOriginal;
      // Only a verified exact 200/201 receipt returned by the owning
      // PersonalOnlineSession can reach this private commit. A generic
      // ProfileStore.recordResponse is deliberately never used.
      db.execute('''
        UPDATE offline_queue SET status=?,server_version=?,server_payload=?
        WHERE operation_id=? AND status='pending' AND version=? AND kind=? AND payload=?
      ''', [
        receipt.state.name,receipt.version,receipt.canonicalReceipt,
        original.id,original.version,original.kind.name,original.payload,
      ]);
      final stored = _AttendanceCaptureStore.read(
        db,_queue.scope,_queue.origin,original.id,
      );
      if (!_sameMarker(stored.marker,now.stored.marker) ||
          !stored.item.operation._matches(original) ||
          stored.item.status != receipt.state ||
          stored.item.server?.version != receipt.version ||
          stored.item.server?.payload != receipt.canonicalReceipt) {
        throw const OfflineUnavailable();
      }
      // The enclosing short transaction performs the second actual native
      // clock/witness check BEFORE committing this change. A loss then rolls
      // the status and receipt back together, preserving the original row.
      return stored.item;
    }, beforeCommit:_requireActive);
  }
}
