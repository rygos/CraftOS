part of 'profile_store.dart';

/// Serializes native access, online requests and known authorization loss in
/// this app isolate. The pending seal can be committed using the active native
/// key, before the awaiting operation is permitted to return to its caller.
final class _ProfileGate {
  Future<void>? active;
  Future<void>? locking;
  bool pending = false;
  bool persisted = false;
  void Function()? seal;
  PersonalOnlineSession? onlineOwner;
  int attendanceViewEpoch = 0;
  final attendanceViewEvents = StreamController<void>.broadcast(sync: true);

  void hideAttendanceView() {
    attendanceViewEpoch++;
    attendanceViewEvents.add(null);
  }
}

/// One exact, previously admitted typed attendance operation. No generic
/// queue row or caller-created acknowledgement can construct this view.
final class OwnAttendanceReadback {
  OwnAttendanceReadback._(this.operationId, this._status, this._gate,
      this._epoch, this._elapsed, this._lifetime, this._queue, this._owner,
      this._generation, this._cancellation);

  final String operationId;
  final QueueStatus _status;
  final _ProfileGate _gate;
  final int _epoch;
  final Stopwatch _elapsed;
  final Duration _lifetime;
  final DeviceQueue _queue;
  final PersonalOnlineSession _owner;
  final int _generation;
  final OrderRequest _cancellation;

  // A short conservative presentation bound, not a local grant or proof of
  // a continuously observed device clock. No timestamps or receipt data.
  Duration get remainingViewTime => _gate.attendanceViewEpoch == _epoch &&
      !_gate.pending && identical(_gate.onlineOwner, _owner) &&
      _owner.offlineSelectionGeneration(_queue) == _generation &&
      !_cancellation.isCancelled
      ? _lifetime - _elapsed.elapsed : Duration.zero;

  QueueStatus? get status => remainingViewTime > Duration.zero ? _status : null;
}

/// The resulting receipt is local access only; never server write permission.
final class DeviceQueue {
  DeviceQueue(this.scope, this.origin);
  final DeviceProfile scope;
  final Uri origin;
  final OfflineDevice _device = OfflineDevice();
  static final _gates = <DeviceProfile, _ProfileGate>{};
  _ProfileGate get _gate => _gates.putIfAbsent(scope, _ProfileGate.new);

  /// A no-data invalidation signal for a short-lived attendance display.
  /// Every operation (including recheck/renew) invalidates earlier views.
  Stream<void> get attendanceViewInvalidations => _gate.attendanceViewEvents.stream;

  Future<T> _run<T>(Future<T> Function(_ProfileGate) action) async {
    final gate = _gate;
    if (gate.active != null || gate.pending || !validOfflineOrigin(origin)) {
      throw const OfflineUnavailable();
    }
    final done = Completer<void>();
    gate.active = done.future;
    gate.hideAttendanceView();
    try {
      final result = await action(gate);
      _checkPending(gate);
      return result;
    } finally {
      gate.seal = null;
      gate.active = null;
      done.complete();
      // A server loss can occur inside an active HTTPS operation. Only
      // await its seal after releasing the gate, never while it waits on us.
      final locking = gate.locking;
      if (locking != null) await locking;
    }
  }

  static void _persistPending(_ProfileGate gate) {
    if (gate.pending && !gate.persisted && gate.seal != null) {
      gate.seal!();
      gate.persisted = true;
    }
  }

  static void _checkPending(_ProfileGate gate) {
    if (!gate.pending) return;
    _persistPending(gate);
    throw const OfflineUnavailable();
  }

  Future<T> _withStore<T>(
    _ProfileGate gate,
    Future<T> Function(ProfileStore, Uint8List, DeviceProof?) action, {
    DeviceChallenge? challenge,
    bool create = false,
  }) => _device.withKey(
    scope,
    (directory, key, proof) async {
      final store = ProfileStore(directory);
      if (store._file.existsSync()) gate.seal = () => _lock(store, key);
      try {
        if (store._file.existsSync()) {
          store._access(scope.profile, key, (db) {
            db.execute('BEGIN IMMEDIATE');
            _binding(db);
            final upgraded = _upgradeIntentColumns(db);
            final binding = _binding(db);
            // Old profiles have no durable proof of the issuing session.
            // Never infer it from a new login or from directory scope.
            if (upgraded ||
                ((binding['remaining'] as int) > 0 &&
                    !_validGrantSession(binding['grant_session']))) {
              _seal(db);
            }
            db.execute('COMMIT');
          }, create: false);
        }
        _checkPending(gate);
        return await action(store, key, proof);
      } finally {
        // An observed 401 can cancel the active HTTPS request before the
        // native invalidation completes. Commit its pending seal while this
        // callback still owns the key, even when action throws. Do not await
        // the native loss task here: it waits for _run to release the gate.
        try {
          _persistPending(gate);
        } catch (_) {
          // Keep the original operation failure and pending gate. _finishLock
          // still handles native denial or an encrypted fallback after release.
        } finally {
          gate.seal = null;
        }
      }
    },
    challenge: challenge,
    create: create,
  );

  Future<String> _witness({bool rotate=false}) async =>
      (await _device.continuity(scope,rotate:rotate))
        .map((byte)=>byte.toRadixString(16).padLeft(2,'0')).join();

  Future<void> _matchWitness(_ProfileGate gate,String expected) async {
    final actual = await _witness();
    _checkPending(gate);
    if (actual != expected) throw const OfflineUnavailable();
  }

  Future<String> _existingWitness(_ProfileGate gate,ProfileStore store,Uint8List key) async {
    try {
      final binding = store._access(scope.profile,key,_binding,create:false);
      final recorded = binding['continuity'];
      if (recorded is! String || recorded.length != 64) { throw const OfflineUnavailable(); }
      await _matchWitness(gate,recorded);
      return recorded;
    } catch (_) {
      _lockAndRemember(gate,store,key);
      rethrow;
    }
  }

  Future<PersonalOfflineGrantAuthority> _bind(
    _ProfileGate gate, PersonalOnlineSession login, {
    OrderRequest? cancellation,
  }) async {
    try {
      final authority = await login.bindOfflineQueue(this, cancellation ?? OrderRequest());
      _checkPending(gate);
      authority.requireCurrent();
      gate.onlineOwner = login;
      return authority;
    } on PersonalSessionException {
      throw const OfflineOnlineFailure(authoritative: false);
    } on OfflineUnavailable {
      throw const OfflineOnlineFailure(authoritative: false);
    }
  }

  void _startProfileLoss() {
    // The active operation cannot await a seal which itself waits for the
    // operation to release its gate. _run awaits it after releasing the gate.
    unawaited(lockForReauthorization().catchError((Object _) {}));
  }

  /// An observed 401/logout can seal only the profile still bound to that
  /// exact owner. Late loss of an older login cannot seal a renewed grant.
  Future<void> lockForSessionLoss(PersonalOnlineSession owner) async {
    if (!identical(_gate.onlineOwner, owner)) return;
    await lockForReauthorization();
  }

  /// New enrollment only, or an exact replay of an already-installed active
  /// receipt. Existing profiles cannot acquire a new revision through this API.
  Future<void> authorize(
    PersonalOnlineSession login,
    DeviceChallenge challenge, {
    bool create = false,
  }) => _run((gate) async {
    if (login.origin.origin != origin.origin ||
        login.sessionId != challenge.session) {
      throw const OfflineUnavailable();
    }
    // A replay must first prove the exact existing local issuance, without
    // asking native code for another signature. This also handles a fresh
    // process where the issuing session is unknown until SQLCipher opens.
    if (!create) {
      await _withStore(gate,(store,key,_) async {
        final binding=store._access(scope.profile,key,_binding,create:false);
        if (binding['remaining'] as int <= 0 ||
            binding['grant_session'] != login.sessionId ||
            challenge.revision != (binding['revision'] as int) - 1 ||
            challenge.request != binding['request']) {
          throw const OfflineUnavailable();
        }
        await _existingWitness(gate,store,key);
      });
    }
    final previousOwner=gate.onlineOwner;
    final PersonalOfflineGrantAuthority bound;
    try {
      bound = await _bind(gate, login);
    } on OfflineOnlineFailure catch (failure) {
      if (!create && failure.authoritative) _startProfileLoss();
      throw const OfflineUnavailable();
    } catch (_) {
      throw const OfflineUnavailable();
    }
    try {
      final enrollmentWitness = create ? await _witness(rotate:true) : null;
      _checkPending(gate);
      bound.requireCurrent();
      await _withStore(
        gate,
        (store, key, proof) async {
          if (proof == null) throw const OfflineUnavailable();
          final exists = store._file.existsSync();
          if (create && exists) throw const OfflineUnavailable();
          Row? before;
          final String witness;
          if (exists) {
            witness = await _existingWitness(gate,store,key);
            final binding = store._access(
              scope.profile,
              key,
              _binding,
              create: false,
            );
            before = binding;
            if (binding['remaining'] as int <= 0 ||
                binding['grant_session'] != login.sessionId ||
                challenge.revision != (binding['revision'] as int) - 1 ||
                challenge.request != binding['request']) {
              throw const OfflineUnavailable();
            }
          } else {
            // A lost initial response cannot silently re-enroll an existing
            // native device with no committed local binding.
            if (!create || enrollmentWitness == null || challenge.revision != 0) {
              throw const OfflineUnavailable();
            }
            witness = enrollmentWitness;
          }
          final OnlineReceipt receipt;
          try {
            receipt = await OnlineReceipt.issue(
              bound,
              scope,
              _device,
              challenge,
              proof,
            );
          } on OfflineOnlineFailure catch (failure) {
            if (failure.authoritative) {
              _startProfileLoss();
              if (exists) _lockAndRemember(gate,store,key);
            }
            rethrow;
          } on OfflineUnavailable {
            if (exists) _lockAndRemember(gate,store,key);
            rethrow;
          }
          await _matchWitness(gate,witness);
          bound.requireCurrent();
          store._access(scope.profile, key, (db) {
            db.execute('BEGIN IMMEDIATE');
            if (!exists) {
              _create(db, receipt,witness);
            } else {
              final binding = _binding(db);
              if (before == null ||
                  before['revision'] != binding['revision'] ||
                  before['lock_epoch'] != binding['lock_epoch'] ||
                  before['grant_session'] != binding['grant_session'] ||
                  binding['grant_session'] != receipt.session ||
                  binding['continuity'] != witness ||
                  binding['revision'] != receipt.revision ||
                  binding['request'] != receipt.request ||
                  binding['issued'] != receipt.issued.microsecondsSinceEpoch ||
                  binding['expires'] != receipt.expires.microsecondsSinceEpoch) {
                throw const OfflineUnavailable();
              }
              ProfileStore._advance(db, scope.profile, receipt.observed);
              db.execute(
                'UPDATE grant_state SET remaining = MIN(remaining, ?) WHERE id = 1',
                [receipt.remaining.inMicroseconds],
              );
            }
            db.execute('COMMIT');
          }, create: !exists);
          if (!exists) gate.seal = () => _lock(store, key);
          _checkPending(gate);
        },
        challenge: challenge,
        create: create,
      );
    } catch (_) {
      if (create && !gate.pending && identical(gate.onlineOwner,login)) {
        gate.onlineOwner=previousOwner;
      }
      throw const OfflineUnavailable();
    }
  });

  /// Deliberate new authorization: first durably seal the old local grant,
  /// then create a fresh personal login, observe the authenticated remote head
  /// (possibly newer after lost response), and persist the new issuance intent
  /// before sending the native proof. Earlier requests cannot reopen this lock.
  Future<PersonalOnlineSession> renew({
    required String handle,
    required String password,
    required String request,
    String? code,
  }) => _run((gate) async {
    if (!validOfflineId(request)) throw const OfflineUnavailable();
    final witness = await _witness(rotate:true);
    _checkPending(gate);
    final before = await _withStore(gate, (store, key, _) async {
      _lockAndRemember(gate,store,key);
      return store._access(scope.profile, key, _binding, create: false);
    });
    _checkPending(gate);
    final oldOwner = gate.onlineOwner;
    gate.onlineOwner = null;
    // Retire locally, never revoke the prior capture session merely to renew.
    if (oldOwner?.origin.origin == origin.origin) oldOwner?.invalidate();
    final PersonalOnlineSession login;
    try {
      login = await PersonalOnlineSession.signIn(
        origin, handle:handle, password:password, code:code,
        cancellation:OrderRequest(),
      );
    } catch (_) {
      throw const OfflineUnavailable();
    }
    try {
      _checkPending(gate);
      if (before['grant_session'] == login.sessionId) throw const OfflineUnavailable();
      String? cursor;
      var found = false;
      for (var page = 0; page < 64; page++) {
        final choices = await login.tenants(after: cursor);
        if (choices.choices.any((choice) => choice.id == scope.profile.tenant)) {
          found = true;
          break;
        }
        cursor = choices.next;
        if (cursor == null) break;
      }
      if (!found) throw const OfflineUnavailable();
      final companies = await login.companies(scope.profile.tenant);
      if (!companies.any((company) => company.id == scope.profile.company)) {
        throw const OfflineUnavailable();
      }
      login.selectCompany(scope.profile.company);
      final authority = await _bind(gate,login);
      _checkPending(gate);
      final head = await readDeviceHead(authority, scope);
      _checkPending(gate);
      final localRevision = before['revision'] as int;
      final localIssued = before['issued'] as int;
      final localExpires = before['expires'] as int;
      final headIssued = head.issued.microsecondsSinceEpoch;
      if (head.state == 'revoked' || head.expires == null ||
          head.server.isBefore(head.issued) ||
          head.revision < localRevision ||
          (head.revision == localRevision &&
              (headIssued != localIssued || head.expires!.microsecondsSinceEpoch != localExpires)) ||
          (head.revision > localRevision && headIssued <= localIssued) ||
          head.revision >= 9223372036854775807) {
        throw const OfflineUnavailable();
      }
      final challenge = (
        session: login.sessionId,
        request: request,
        revision: head.revision,
      );
      await _withStore(gate, (store, key, proof) async {
        if (proof == null) throw const OfflineUnavailable();
        await _matchWitness(gate,witness);
        authority.requireCurrent();
        store._access(scope.profile, key, (db) {
          db.execute('BEGIN IMMEDIATE');
          final old = _binding(db);
          if (old['revision'] != before['revision'] ||
              old['grant_session'] != before['grant_session'] ||
              old['lock_epoch'] != before['lock_epoch'] ||
              old['remaining'] != 0) {
            throw const OfflineUnavailable();
          }
          db.execute(
            '''
                  UPDATE offline_binding
                  SET intent_request=?, intent_session=?, intent_expected=?, intent_epoch=?, intent_witness=?
                  WHERE id=1
                ''',
            [request, login.sessionId, challenge.revision, old['lock_epoch'],witness],
          );
          db.execute('COMMIT');
        }, create: false);
        _checkPending(gate);
        final receipt = await OnlineReceipt.issue(
          authority,
          scope,
          _device,
          challenge,
          proof,
        );
        await _matchWitness(gate,witness);
        authority.requireCurrent();
        store._access(scope.profile, key, (db) {
          db.execute('BEGIN IMMEDIATE');
          final old = _binding(db);
          if (old['revision'] != before['revision'] ||
              old['grant_session'] != before['grant_session'] ||
              old['lock_epoch'] != before['lock_epoch'] ||
              old['remaining'] != 0 ||
              old['intent_request'] != request ||
              old['intent_session'] != login.sessionId ||
              old['intent_expected'] != challenge.revision ||
              old['intent_epoch'] != old['lock_epoch'] ||
              old['intent_witness'] != witness ||
              receipt.session != login.sessionId ||
              receipt.revision != challenge.revision + 1 ||
              receipt.issued.microsecondsSinceEpoch <= localIssued ||
              !receipt.issued.isAfter(head.issued)) {
            throw const OfflineUnavailable();
          }
          db.execute(
            '''
                UPDATE offline_binding SET revision=?, request=?, issued=?, expires=?, continuity=?, grant_session=?,
                  intent_request=NULL, intent_session=NULL, intent_expected=NULL, intent_epoch=NULL, intent_witness=NULL
                WHERE id=1
              ''',
            [
              receipt.revision,
              receipt.request,
              receipt.issued.microsecondsSinceEpoch,
              receipt.expires.microsecondsSinceEpoch,
              witness,
              receipt.session,
            ],
          );
          db.execute(
            'UPDATE grant_state SET boot=?, last_utc=?, last_uptime=?, remaining=? WHERE id=1',
            [
              receipt.observed.boot,
              receipt.observed.utc.microsecondsSinceEpoch,
              receipt.observed.uptime.inMicroseconds,
              receipt.remaining.inMicroseconds,
            ],
          );
          db.execute('COMMIT');
        }, create: false);
        _checkPending(gate);
      }, challenge: challenge);
      _checkPending(gate);
      return login;
    } catch (_) {
      login.invalidate();
      throw const OfflineUnavailable();
    }
  });

  /// Diagnostic only. No queue registration, clock advancement, migration,
  /// renewal or business-data access. Existing owner loss is still handled
  /// by the ordinary gate/session machinery.
  Future<bool> inspectExistingSelection(OwnDeviceInspection choice) =>
      _inspectExistingSelection(choice, activate: false);

  /// Only the one-shot capability for an already registered exact owner
  /// can enter the guarded, nonextending clock-budget transaction.
  Future<bool> activateBoundSelection(OwnDeviceInspection choice) =>
      _inspectExistingSelection(choice, activate: true);

  Future<bool> _inspectExistingSelection(OwnDeviceInspection choice,
      {required bool activate}) => _run((gate) async {
    void current() {
      choice.requireCurrent(this);
      if (gate.pending || !choice.allowsOwner(gate.onlineOwner) ||
          (activate && (!choice.isBoundQueue(this) ||
              !choice.isBoundOwner(gate.onlineOwner)))) {
        throw const OfflineUnavailable();
      }
    }

    current();
    if (activate) choice.consumeActivation(this);
    return _device.withKey(scope, (directory, key, proof) async {
      current();
      if (proof != null) throw const OfflineUnavailable();
      final store = ProfileStore(directory);

      Map<String, Object?> metadata(Database db) {
        current();
          const bindingColumns = {
            'id', 'membership', 'origin', 'revision', 'request', 'issued',
            'expires', 'grant_session', 'lock_epoch', 'intent_request',
            'intent_session', 'intent_expected', 'intent_epoch',
            'continuity', 'intent_witness',
          };
          const grantColumns = {
            'id', 'tenant', 'company', 'account', 'device', 'boot',
            'last_utc', 'last_uptime', 'remaining',
          };
          // Check both actual main-schema objects before any data-table
          // count or projection. A view or virtual/shadow table can advertise
          // familiar column names but is not our ordinary STRICT table.
          final objects = db.select('PRAGMA main.table_list');
          bool ordinary(String table) {
            final master = db.select(
              'SELECT type FROM main.sqlite_master WHERE name = ? COLLATE BINARY',
              [table],
            );
            final matches = objects.where((row) =>
                row['schema'] == 'main' && row['name'] == table);
            return master.length == 1 && master.single['type'] == 'table' &&
                matches.length == 1 && matches.single['type'] == 'table' &&
                matches.single['strict'] == 1 && matches.single['wr'] == 0;
          }
          if (!ordinary('offline_binding') || !ordinary('grant_state')) {
            throw const OfflineUnavailable();
          }
          bool exact(String table, Set<String> expected) {
            final columns = db.select('PRAGMA main.table_xinfo($table)');
            final names = columns.map((row) => row['name']).toSet();
            return columns.length == expected.length &&
                columns.every((row) => row['hidden'] == 0) &&
                names.length == expected.length &&
                expected.every(names.contains) &&
                db.select('SELECT count(*) AS n FROM main.$table').single['n'] == 1;
          }
          if (!exact('offline_binding', bindingColumns) ||
              !exact('grant_state', grantColumns)) {
            throw const OfflineUnavailable();
          }
          final binding = _binding(db);
          final clock = db.select(
            'SELECT boot,last_utc,last_uptime,remaining FROM grant_state WHERE id=1',
          ).single;
          final revision = binding['revision'];
          final issued = binding['issued'];
          final expires = binding['expires'];
          final request = binding['request'];
          final witness = binding['continuity'];
          final epoch = binding['lock_epoch'];
          final remaining = clock['remaining'];
          final lastUtc = clock['last_utc'];
          final lastUptime = clock['last_uptime'];
          final boot = clock['boot'];
          if (binding['grant_session'] != choice.session ||
              revision is! int || revision <= 0 ||
              issued is! int || expires is! int || expires <= issued ||
              !choice.matchesHead(revision, issued, expires) ||
              request is! String || !validOfflineId(request) ||
              witness is! String || witness.length != 64 ||
              !RegExp(r'^[0-9a-f]{64}$').hasMatch(witness) ||
              epoch is! int || epoch < 0 ||
              remaining is! int || remaining <= 0 ||
              remaining > const Duration(hours: 720).inMicroseconds ||
              remaining > expires - issued ||
              lastUtc is! int || lastUptime is! int || lastUptime < 0 ||
              boot is! String || boot.trim().isEmpty ||
              ['intent_request','intent_session','intent_expected',
                'intent_epoch','intent_witness'].any((name) => binding[name] != null)) {
            throw const OfflineUnavailable();
          }
          return {...binding, ...clock};
      }

      bool exactWriterSchema(Database db) {
        final objects = db.select(
          "SELECT type,name,sql FROM main.sqlite_master WHERE tbl_name='grant_state' COLLATE NOCASE",
        );
        if (objects.length != 1 || objects.single['type'] != 'table' ||
            objects.single['name'] != 'grant_state') {
          return false;
        }
        final sql = objects.single['sql'];
        String normalized(String ddl) =>
            ddl.trim().replaceAll(RegExp(r'\s+'), ' ');
        return sql is String &&
            normalized(sql) == normalized(_grantStateSchema) &&
            db.select('PRAGMA main.index_list(grant_state)').isEmpty &&
            db.select('PRAGMA main.foreign_key_list(grant_state)').isEmpty;
      }

      Map<String, Object?> snapshot() {
        current();
        return store._inspectReadOnly(key, (db) {
          if (activate && !exactWriterSchema(db)) {
            throw const OfflineUnavailable();
          }
          return metadata(db);
        });
      }

      bool same(Map<String, Object?> left, Map<String, Object?> right) =>
          left.length == right.length &&
          left.entries.every((entry) => right[entry.key] == entry.value);

      final initial = snapshot();
      current();
      // Only a proven exact already-bound activation may install the
      // existing active-key known-loss fallback. Read-only inspection never
      // installs it; stale navigation alone does not set pending.
      if (activate) gate.seal = () => _lock(store, key);
      try {
      final witness = initial['continuity'] as String;
      Future<void> matchWitness() async {
        current();
        final actual = await _witness();
        current();
        if (actual != witness) throw const OfflineUnavailable();
      }

      Future<OfflineClock> sample() async {
        await matchWitness();
        current();
        final clock = await _device.clock();
        current();
        await matchWitness();
        current();
        return clock;
      }

      int remaining(OfflineClock now) {
        final wall = now.utc.microsecondsSinceEpoch - (initial['last_utc'] as int);
        final elapsed = now.uptime.inMicroseconds - (initial['last_uptime'] as int);
        if (!ProfileStore._valid(now) || initial['boot'] != now.boot ||
            wall < 0 || elapsed < 0) {
          return 0;
        }
        return (initial['remaining'] as int) - (wall > elapsed ? wall : elapsed);
      }

      final before = await sample();
      current();
      if (remaining(before) <= 0) throw const OfflineUnavailable();
      final Duration serverBudget;
      try {
        serverBudget = await choice.freshRemaining(this);
      } catch (_) {
        // An explicitly observed current denial is not a navigation failure.
        // Preserve the registered gate's ordinary durable loss handling.
        if (activate && choice.observedKnownLoss &&
            choice.isBoundQueue(this) && choice.isBoundOwner(gate.onlineOwner)) {
          _startProfileLoss();
        }
        rethrow;
      }
      current();
      final after = await sample();
      current();
      final wall = after.utc.difference(before.utc);
      final elapsed = after.uptime - before.uptime;
      if (before.boot != after.boot || wall.isNegative || elapsed.isNegative ||
          remaining(after) <= 0 || serverBudget <= (wall > elapsed ? wall : elapsed)) {
        throw const OfflineUnavailable();
      }
      final finalSnapshot = snapshot();
      if (!same(initial, finalSnapshot)) {
        throw const OfflineUnavailable();
      }
      current();
      if (!activate) return true;

      // No new grant or queue publication. Only the exact existing clock
      // state may be shortened after fresh server and native proof.
      store._requireRegularWithoutSidecars();
      final db = store._open(scope.profile, key, create: false);
      final outerSeal = gate.seal;
      // A concurrent known loss must wait for this writer to roll back;
      // do not open a second writer on the same connection's held lock.
      gate.seal = null;
      try {
        db.execute('PRAGMA busy_timeout = 0');
        db.execute('BEGIN IMMEDIATE');
        current();
        store._requireRegularWithoutSidecars();

        if (!exactWriterSchema(db) || !same(initial, metadata(db))) {
          throw const OfflineUnavailable();
        }
        final finalClock = await sample();
        current();
        final finalWall = finalClock.utc.difference(before.utc);
        final finalElapsed = finalClock.uptime - before.uptime;
        if (finalClock.boot != after.boot || finalClock.utc.isBefore(after.utc) ||
            finalClock.uptime < after.uptime ||
            finalWall.isNegative || finalElapsed.isNegative) {
          throw const OfflineUnavailable();
        }
        final local = remaining(finalClock);
        final remote = (serverBudget -
            (finalWall > finalElapsed ? finalWall : finalElapsed)).inMicroseconds;
        final budget = local < remote ? local : remote;
        if (budget <= 0 || !exactWriterSchema(db) || !same(initial, metadata(db))) {
          throw const OfflineUnavailable();
        }
        current();
        db.execute(
          'UPDATE main.grant_state SET last_utc=?,last_uptime=?,remaining=? WHERE id=1',
          [finalClock.utc.microsecondsSinceEpoch, finalClock.uptime.inMicroseconds,
            budget],
        );
        final expected = <String,Object?>{
          ...initial,
          'last_utc': finalClock.utc.microsecondsSinceEpoch,
          'last_uptime': finalClock.uptime.inMicroseconds,
          'remaining': budget,
        };
        if (db.select('SELECT changes() AS n').single['n'] != 1 ||
            !same(expected, metadata(db))) {
          throw const OfflineUnavailable();
        }
        current();
        db.execute('COMMIT');
        return true;
      } finally {
        // Any denial before COMMIT rolls back when the connection closes.
        // Existing known-loss locking waits for the gate and retains its
        // normal durable seal path; this code never installs a new owner.
        try {
          db.close();
        } finally {
          gate.seal = outerSeal;
        }
      }
      } finally {
        if (activate) {
          try {
            _persistPending(gate);
          } catch (_) {
            // Same existing fallback contract as _withStore: native loss
            // remains pending and _finishLock can use its encrypted path.
          } finally {
            gate.seal = null;
          }
        }
      }
    }, create: false);
  });

  Future<void> recheck(PersonalOnlineSession login) => _run((gate) async {
    if (login.origin.origin != origin.origin) throw const OfflineUnavailable();
    await _withStore(gate, (store, key, _) async {
      final before = store._access(scope.profile, key, _binding, create: false);
      // A new directory scope alone cannot prove the original issuing login.
      // Refuse the unrelated observation without revoking a still-valid
      // offline grant; deliberate fresh renewal is a separate operation.
      if (before['grant_session'] != login.sessionId) {
        throw const OfflineUnavailable();
      }
      try {
        final witness = await _existingWitness(gate,store,key);
        final sampled = await _device.clock();
        final authority = await _bind(gate, login);
        final receipt = await recheckOnlineReceipt(authority, scope, _device, sampled);
        await _matchWitness(gate,witness);
        authority.requireCurrent();
        store._access(scope.profile, key, (db) {
          db.execute('BEGIN IMMEDIATE');
          final old = _binding(db);
          if (old['continuity'] != witness ||
              old['grant_session'] != before['grant_session'] ||
              old['grant_session'] != login.sessionId ||
              old['lock_epoch'] != before['lock_epoch'] ||
              old['revision'] != receipt.revision ||
              old['issued'] != receipt.issued.microsecondsSinceEpoch ||
              old['expires'] != receipt.expires.microsecondsSinceEpoch) {
            _seal(db);
            db.execute('COMMIT');
            throw const OfflineUnavailable();
          }
          ProfileStore._advance(db, scope.profile, receipt.observed);
          db.execute(
            'UPDATE grant_state SET remaining=MIN(remaining, ?) WHERE id=1',
            [receipt.remaining.inMicroseconds],
          );
          db.execute('COMMIT');
        }, create: false);
      } on OfflineOnlineFailure catch (failure) {
        if (failure.authoritative) {
          _startProfileLoss();
          _lockAndRemember(gate,store,key);
        }
        rethrow;
      } on OfflineUnavailable {
        _lockAndRemember(gate,store,key);
        rethrow;
      }
      _checkPending(gate);
    });
  });

  static const _grantStateSchema = '''
      CREATE TABLE grant_state (
        id INTEGER PRIMARY KEY CHECK(id = 1),
        tenant TEXT NOT NULL, company TEXT NOT NULL,
        account TEXT NOT NULL, device TEXT NOT NULL,
        boot TEXT NOT NULL, last_utc INTEGER NOT NULL,
        last_uptime INTEGER NOT NULL, remaining INTEGER NOT NULL
      ) STRICT
    ''';

  void _create(Database db, OnlineReceipt receipt,String witness) {
    db.execute(_grantStateSchema);
    final p = scope.profile;
    db.execute('INSERT INTO grant_state VALUES (1, ?, ?, ?, ?, ?, ?, ?, ?)', [
      p.tenant,
      p.company,
      p.user,
      p.device,
      receipt.observed.boot,
      receipt.observed.utc.microsecondsSinceEpoch,
      receipt.observed.uptime.inMicroseconds,
      receipt.remaining.inMicroseconds,
    ]);
    db.execute('''
      CREATE TABLE offline_binding (
        id INTEGER PRIMARY KEY CHECK(id = 1),
        membership TEXT NOT NULL, origin TEXT NOT NULL,
        revision INTEGER NOT NULL, request TEXT NOT NULL,
        issued INTEGER NOT NULL, expires INTEGER NOT NULL,
        grant_session TEXT NOT NULL,
        lock_epoch INTEGER NOT NULL DEFAULT 0,
        intent_request TEXT, intent_session TEXT,
        intent_expected INTEGER, intent_epoch INTEGER,
        continuity TEXT NOT NULL, intent_witness TEXT
      ) STRICT
    ''');
    db.execute(
      '''
      INSERT INTO offline_binding(id,membership,origin,revision,request,issued,expires,continuity,grant_session)
      VALUES (1, ?, ?, ?, ?, ?, ?, ?, ?)
    ''',
      [
        scope.membership,
        origin.origin,
        receipt.revision,
        receipt.request,
        receipt.issued.microsecondsSinceEpoch,
        receipt.expires.microsecondsSinceEpoch,
        witness,
        receipt.session,
      ],
    );
  }

  Row _binding(Database db) {
    final p = scope.profile;
    return db
        .select(
          '''
      SELECT b.*, g.remaining FROM offline_binding b JOIN grant_state g ON g.id = b.id
      WHERE b.id = 1 AND b.membership = ? AND b.origin = ?
        AND g.tenant = ? AND g.company = ? AND g.account = ? AND g.device = ?
    ''',
          [
            scope.membership,
            origin.origin,
            p.tenant,
            p.company,
            p.user,
            p.device,
          ],
        )
        .single;
  }

  // Some existing paths explicitly seal while the active key is held.
  // Remember a successful pending seal just as _persistPending does, so
  // exceptional callback finalization does not advance the epoch again.
  void _lockAndRemember(_ProfileGate gate, ProfileStore store, Uint8List key) {
    if (gate.pending && gate.persisted) return;
    _lock(store,key);
    if (gate.pending) gate.persisted = true;
  }

  void _lock(ProfileStore store, Uint8List key) {
    store._access(scope.profile, key, (db) {
      db.execute('BEGIN IMMEDIATE');
      _binding(db);
      _upgradeIntentColumns(db);
      _seal(db);
      db.execute('COMMIT');
    }, create: false);
  }

  static bool _validGrantSession(Object? value) =>
      value is String && validOfflineId(value);

  // The earlier binding schemas lacked durable issuance intent, witness,
  // or committed session. Upgrade atomically under the same key and seal.
  // The new nullable column on a legacy row is intentional: it is unknown
  // until a fully validated explicit new grant commits, never backfilled.
  static bool _upgradeIntentColumns(Database db) {
    final names = db.select('PRAGMA table_info(offline_binding)')
        .map((row)=>row['name']).toSet();
    const old = {'intent_request':'TEXT','intent_session':'TEXT',
      'intent_expected':'INTEGER','intent_epoch':'INTEGER'};
    const witness = {'continuity':'TEXT','intent_witness':'TEXT'};
    final prior = old.keys.where(names.contains).length;
    final current = witness.keys.where(names.contains).length;
    final hasSession = names.contains('grant_session');
    if (prior == old.length && current == witness.length) {
      if (hasSession) return false;
      db.execute('ALTER TABLE offline_binding ADD COLUMN grant_session TEXT');
      return true;
    }
    if (hasSession || (prior != 0 && prior != old.length) || current != 0) {
      throw const OfflineUnavailable();
    }
    for (final column in {...old,...witness}.entries) {
      if (!names.contains(column.key)) {
        db.execute('ALTER TABLE offline_binding ADD COLUMN ${column.key} ${column.value}');
      }
    }
    db.execute('ALTER TABLE offline_binding ADD COLUMN grant_session TEXT');
    return true;
  }

  static void _seal(Database db) {
    db.execute('UPDATE grant_state SET remaining=0 WHERE id=1');
    db.execute('''
      UPDATE offline_binding SET lock_epoch=lock_epoch+1,
        intent_request=NULL, intent_session=NULL, intent_expected=NULL, intent_epoch=NULL, intent_witness=NULL
      WHERE id=1
    ''');
  }

  /// A known loss is mandatory even if an operation is waiting for HTTPS or
  /// native time. Persist through the active key/transaction where possible.
  /// If the native key cannot be opened, pending stays true and no operation
  /// can return until an explicit retry of this seal succeeds.
  Future<void> lockForReauthorization() {
    final gate = _gate;
    final existing = gate.locking;
    if (existing != null) return existing;
    gate.pending = true;
    gate.hideAttendanceView();
    gate.persisted = false;
    final task = _finishLock(gate);
    gate.locking = task;
    return task.whenComplete(() {
      gate.locking = null;
    });
  }

  Future<void> _finishLock(_ProfileGate gate) async {
    var nativeDenied = false;
    try {
      await _device.invalidateContinuity(scope);
      nativeDenied = true;
    } on OfflineUnavailable {
      // If the independent stores could not confirm invalidation, the
      // already-held encrypted database remains a second durable boundary.
    }
    if (!gate.persisted && gate.seal != null) {
      try {
        gate.seal!();
        gate.persisted = true;
      } catch (_) {}
    }
    await gate.active;
    if (!nativeDenied && !gate.persisted) {
      await _device.withKey(scope, (directory, key, _) async {
        _lock(ProfileStore(directory), key);
        gate.persisted = true;
      });
    }
    gate.pending = false;
    gate.persisted = false;
  }

  Future<T> _use<T>(T Function(Database) operation) =>
      _useWithSample((db, _) => operation(db));

  Future<T> _useWithSample<T>(T Function(Database, OfflineClock) operation) =>
      _run((gate) => _withStore(gate, (store, key, _) =>
          _shortTransaction(gate, store, key, operation)));

  // Each protected operation has its own short SQLCipher writer transaction.
  // Never call a network endpoint or open a confirmation dialog in operation.
  // Restore the enclosing key-memory seal after closing the connection, so
  // a known loss during a separate prompt/HTTPS wait still seals the profile.
  Future<T> _shortTransaction<T>(
    _ProfileGate gate, ProfileStore store, Uint8List key,
    T Function(Database, OfflineClock) operation, {
    void Function()? beforeCommit,
    void Function(Database)? inspectBeforeCommit,
  }) async {
    _checkPending(gate);
    final outerSeal = gate.seal;
    final db = store._open(scope.profile, key, create: false);
    var savepoint = false;
    try {
      db.execute('PRAGMA busy_timeout = 0');
      db.execute('BEGIN IMMEDIATE');
      final binding = _binding(db);
      gate.seal = () {
        if (savepoint) db.execute('ROLLBACK TO pending_change');
        _seal(db);
        db.execute('COMMIT');
      };
      Future<OfflineClock> clock() async {
        final OfflineClock now;
        try {
          final recorded = binding['continuity'];
          if (recorded is! String || recorded.length != 64) { throw const OfflineUnavailable(); }
          await _matchWitness(gate,recorded);
          now = await _device.clock();
          await _matchWitness(gate,recorded);
        } catch (_) {
          if (!gate.persisted) {
            gate.seal!();
            gate.persisted = gate.pending;
          }
          throw const OfflineUnavailable();
        }
        _checkPending(gate);
        return now;
      }

      final sampled = await clock();
      ProfileStore._advance(db, scope.profile, sampled);
      db.execute('SAVEPOINT pending_change');
      savepoint = true;
      final result = operation(db, sampled);
      ProfileStore._advance(
        db,
        scope.profile,
        await clock(),
        undoChange: true,
      );
      beforeCommit?.call();
      inspectBeforeCommit?.call(db);
      db.execute('COMMIT');
      return result;
    } finally {
      gate.seal = outerSeal;
      db.close();
    }
  }

  /// Admit only a new own attendance recording from the actual installed
  /// offline grant. No caller-supplied scope, grant or capture timestamp,
  /// no native signature, network delivery or terminal acknowledgement.
  Future<QueueItem> captureOwnAttendance({
    required String operationId,
    required AttendanceInstant start,
    required AttendanceInstant end,
    required List<AttendanceInterval> intervals,
  }) async {
    if (!validOfflineId(operationId) ||
        intervals.isEmpty || intervals.length > 128) {
      throw const OfflineUnavailable();
    }
    final original = List<AttendanceInterval>.unmodifiable(intervals);
    return _useWithSample((db, sampled) => _AttendanceCaptureStore.admit(
      db, scope, origin, _binding(db), sampled,
      operationId, start, end, original,
    ));
  }

  /// Only a previously admitted immutable typed row, through its actual
  /// owning personal session and existing profile gate. The staged native
  /// sign channel has no platform dispatcher until paired security review.
  Future<QueueItem> deliverOwnAttendance({
    required String operationId,
    required PersonalOnlineSession login,
    required OrderRequest cancellation,
  }) => _run((gate) async {
    if (!validOfflineId(operationId)) throw const OfflineUnavailable();
    final generation = login.offlineSelectionGeneration(this);
    if (generation == null) throw const OfflineUnavailable();
    _requireDeliveryOwner(this, gate, login, cancellation,generation);
    return _withStore(gate, (store,key,_) async {
      final original = await _shortTransaction(gate,store,key,(db,sampled) =>
          _observeAttendance(this,gate,login,cancellation,generation,db,sampled,operationId),
          beforeCommit:()=>_requireDeliveryOwner(this,gate,login,cancellation,generation));
      _requireDeliveryOwner(this,gate,login,cancellation,generation);
      // A retained, exactly verified terminal result needs no new POST or
      // signature. It still requires the current protected local grant.
      if (original.stored.item.status != QueueStatus.pending) {
        return original.stored.item;
      }
      final attempt = AttendanceDeliveryAttempt._(
        this,gate,store,key,login,cancellation,generation,original,
      );
      try {
        await attempt._confirmServerGrant();
        return await login.deliverOwnAttendance(attempt);
      } finally {
        attempt._active = false;
      }
    });
  });

  // The online screen must prove the same bound session and selection both
  // before unlocking the profile and immediately before the local commit.
  // This is a stricter caller of the existing capture kernel, not new authority.
  Future<OwnAttendanceReadback> _selectedAttendance({
    required PersonalOnlineSession login,
    required int generation,
    required OrderRequest cancellation,
    required String operationId,
    AttendanceInstant? start,
    AttendanceInstant? end,
    List<AttendanceInterval>? intervals,
  }) {
    final elapsed = Stopwatch()..start();
    return _run((gate) async {
      if (!validOfflineId(operationId)) throw const OfflineUnavailable();
      _requireDeliveryOwner(this, gate, login, cancellation, generation);
      final epoch = gate.attendanceViewEpoch;
      var lifetime = Duration.zero;
      final stored = await _withStore(gate, (store, key, _) =>
          _shortTransaction(gate, store, key, (db, sampled) {
            _requireDeliveryOwner(this, gate, login, cancellation, generation);
            final binding = _binding(db);
            if (binding['grant_session'] != login.sessionId) {
              throw const OfflineUnavailable();
            }
            if (start != null && end != null && intervals != null) {
              _AttendanceCaptureStore.admit(
                db, scope, origin, binding, sampled,
                operationId, start, end, intervals,
              );
            }
            return _observeAttendance(
              this, gate, login, cancellation, generation, db, sampled, operationId,
            ).stored;
          }, inspectBeforeCommit: (db) {
            _requireDeliveryOwner(this, gate, login, cancellation, generation);
            final remaining = db.select(
              'SELECT remaining FROM grant_state WHERE id=1',
            ).single['remaining'];
            if (remaining is! int || remaining <= 0) {
              throw const OfflineUnavailable();
            }
            // Final protected clock sample already advanced the grant state.
            // Subtract the entire operation's monotonic elapsed time via the
            // readback getter and cap presentation to five seconds.
            lifetime = Duration(microseconds:
                remaining < 5000000 ? remaining : 5000000);
          }));
      return OwnAttendanceReadback._(stored.capture.operation.operationId,
          stored.item.status, gate, epoch, elapsed, lifetime,
          this, login, generation, cancellation);
    });
  }

  /// Read exactly one typed capture for the already bound personal selection.
  /// The independent marker, original bytes and canonical receipt must agree.
  Future<OwnAttendanceReadback> readOwnAttendance({
    required PersonalOnlineSession login,
    required int generation,
    required OrderRequest cancellation,
    required String operationId,
  }) => _selectedAttendance(login: login, generation: generation,
      cancellation: cancellation, operationId: operationId);

  /// Restricted screen entry: same immutable admission as offline capture,
  /// with additional bound-owner/selection checks. No generic queue operation.
  Future<OwnAttendanceReadback> captureOwnAttendanceForSelection({
    required PersonalOnlineSession login,
    required int generation,
    required OrderRequest cancellation,
    required String operationId,
    required AttendanceInstant start,
    required AttendanceInstant end,
    required List<AttendanceInterval> intervals,
  }) {
    if (intervals.isEmpty || intervals.length > 128) {
      throw const OfflineUnavailable();
    }
    return _selectedAttendance(login: login, generation: generation,
      cancellation: cancellation, operationId: operationId, start: start,
      end: end, intervals: List<AttendanceInterval>.unmodifiable(intervals));
  }

  Future<List<QueueItem>> entries() => _use((db) =>
      _AttendanceCaptureStore.entries(db,scope,origin));

  Future<QueueItem> enqueue(OfflineOperation operation) => _use((db) {
    if (operation.id.trim().isEmpty ||
        operation.version < 0 ||
        operation.payload.isEmpty) {
      throw const OfflineUnavailable();
    }
    OfflineQueue._ensureQueue(db);
    // The generic path cannot retrieve or replace an admitted typed capture,
    // even if its caller happens to reproduce the original JSON bytes.
    if (_AttendanceCaptureStore.exists(db, operation.id)) {
      throw const OfflineUnavailable();
    }
    db.execute(
      '''
      INSERT INTO offline_queue(operation_id,version,kind,payload)
      VALUES (?,?,?,?) ON CONFLICT(operation_id) DO NOTHING
    ''',
      [operation.id, operation.version, operation.kind.name, operation.payload],
    );
    return OfflineQueue._original(db, scope.profile, operation);
  });
}
