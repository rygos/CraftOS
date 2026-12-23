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
}

/// The resulting receipt is local access only; never server write permission.
final class DeviceQueue {
  DeviceQueue(this.scope, this.origin);
  final DeviceProfile scope;
  final Uri origin;
  final OfflineDevice _device = OfflineDevice();
  static final _gates = <DeviceProfile, _ProfileGate>{};
  _ProfileGate get _gate => _gates.putIfAbsent(scope, _ProfileGate.new);

  Future<T> _run<T>(Future<T> Function(_ProfileGate) action) async {
    final gate = _gate;
    if (gate.active != null || gate.pending || !validOfflineOrigin(origin)) {
      throw const OfflineUnavailable();
    }
    final done = Completer<void>();
    gate.active = done.future;
    try {
      final result = await action(gate);
      _checkPending(gate);
      return result;
    } finally {
      gate.seal = null;
      gate.active = null;
      done.complete();
    }
  }

  static void _checkPending(_ProfileGate gate) {
    if (!gate.pending) return;
    if (!gate.persisted && gate.seal != null) {
      gate.seal!();
      gate.persisted = true;
    }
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
            if (_upgradeIntentColumns(db)) _seal(db);
            db.execute('COMMIT');
          }, create: false);
        }
        _checkPending(gate);
        return await action(store, key, proof);
      } finally {
        gate.seal = null;
      }
    },
    challenge: challenge,
    create: create,
  );

  /// New enrollment only, or an exact replay of an already-installed active
  /// receipt. Existing profiles cannot acquire a new revision through this API.
  Future<void> authorize(
    OfflineLogin login,
    DeviceChallenge challenge, {
    bool create = false,
  }) => _run((gate) async {
    if (login.origin.origin != origin.origin ||
        login.session != challenge.session) {
      throw const OfflineUnavailable();
    }
    await _withStore(
      gate,
      (store, key, proof) async {
        if (proof == null) throw const OfflineUnavailable();
        final exists = store._file.existsSync();
        if (create && exists) throw const OfflineUnavailable();
        Row? before;
        if (exists) {
          final binding = store._access(
            scope.profile,
            key,
            _binding,
            create: false,
          );
          before = binding;
          if (binding['remaining'] as int <= 0 ||
              challenge.revision != (binding['revision'] as int) - 1 ||
              challenge.request != binding['request']) {
            throw const OfflineUnavailable();
          }
        } else if (challenge.revision != 0) {
          throw const OfflineUnavailable();
        }
        final OnlineReceipt receipt;
        try {
          receipt = await OnlineReceipt.issue(
            login,
            scope,
            _device,
            challenge,
            proof,
          );
        } on OfflineOnlineFailure catch (failure) {
          if (exists && failure.authoritative) _lock(store, key);
          rethrow;
        } on OfflineUnavailable {
          if (exists) _lock(store, key);
          rethrow;
        }
        _checkPending(gate);
        store._access(scope.profile, key, (db) {
          db.execute('BEGIN IMMEDIATE');
          if (!exists) {
            _create(db, receipt);
          } else {
            final binding = _binding(db);
            if (before == null ||
                before['revision'] != binding['revision'] ||
                before['lock_epoch'] != binding['lock_epoch'] ||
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
  });

  /// Deliberate new authorization: first durably seal the old local grant,
  /// then create a fresh personal login, observe the authenticated remote head
  /// (possibly newer after lost response), and persist the new issuance intent
  /// before sending the native proof. Earlier requests cannot reopen this lock.
  Future<void> renew({
    required String handle,
    required String password,
    required String device,
    required String request,
    String? code,
  }) => _run((gate) async {
    if (!validOfflineId(request)) throw const OfflineUnavailable();
    final before = await _withStore(gate, (store, key, _) async {
      _lock(store, key);
      return store._access(scope.profile, key, _binding, create: false);
    });
    _checkPending(gate);
    final login = await OfflineLogin.signIn(
      origin,
      handle: handle,
      password: password,
      device: device,
      code: code,
    );
    _checkPending(gate);
    final head = await readDeviceHead(login, scope);
    _checkPending(gate);
    if (head.state == 'revoked' ||
        head.server.isBefore(head.issued) ||
        head.revision < (before['revision'] as int) ||
        head.revision >= 9223372036854775807) {
      throw const OfflineUnavailable();
    }
    final challenge = (
      session: login.session,
      request: request,
      revision: head.revision,
    );
    await _withStore(gate, (store, key, proof) async {
      if (proof == null) throw const OfflineUnavailable();
      store._access(scope.profile, key, (db) {
        db.execute('BEGIN IMMEDIATE');
        final old = _binding(db);
        if (old['revision'] != before['revision'] ||
            old['lock_epoch'] != before['lock_epoch'] ||
            old['remaining'] != 0) {
          throw const OfflineUnavailable();
        }
        db.execute(
          '''
                UPDATE offline_binding
                SET intent_request=?, intent_session=?, intent_expected=?, intent_epoch=?
                WHERE id=1
              ''',
          [request, login.session, challenge.revision, old['lock_epoch']],
        );
        db.execute('COMMIT');
      }, create: false);
      _checkPending(gate);
      final receipt = await OnlineReceipt.issue(
        login,
        scope,
        _device,
        challenge,
        proof,
      );
      _checkPending(gate);
      store._access(scope.profile, key, (db) {
        db.execute('BEGIN IMMEDIATE');
        final old = _binding(db);
        if (old['revision'] != before['revision'] ||
            old['lock_epoch'] != before['lock_epoch'] ||
            old['remaining'] != 0 ||
            old['intent_request'] != request ||
            old['intent_session'] != login.session ||
            old['intent_expected'] != challenge.revision ||
            old['intent_epoch'] != old['lock_epoch'] ||
            receipt.revision != challenge.revision + 1 ||
            !receipt.issued.isAfter(head.issued)) {
          throw const OfflineUnavailable();
        }
        db.execute(
          '''
              UPDATE offline_binding SET revision=?, request=?, issued=?, expires=?,
                intent_request=NULL, intent_session=NULL, intent_expected=NULL, intent_epoch=NULL
              WHERE id=1
            ''',
          [
            receipt.revision,
            receipt.request,
            receipt.issued.microsecondsSinceEpoch,
            receipt.expires.microsecondsSinceEpoch,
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
  });

  Future<void> recheck(OfflineLogin login) => _run((gate) async {
    if (login.origin.origin != origin.origin) throw const OfflineUnavailable();
    await _withStore(gate, (store, key, _) async {
      try {
        final receipt = await recheckOnlineReceipt(login, scope, _device);
        _checkPending(gate);
        store._access(scope.profile, key, (db) {
          db.execute('BEGIN IMMEDIATE');
          final old = _binding(db);
          if (old['revision'] != receipt.revision ||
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
        if (failure.authoritative) _lock(store, key);
        rethrow;
      } on OfflineUnavailable {
        _lock(store, key);
        rethrow;
      }
      _checkPending(gate);
    });
  });

  void _create(Database db, OnlineReceipt receipt) {
    db.execute('''
      CREATE TABLE grant_state (
        id INTEGER PRIMARY KEY CHECK(id = 1),
        tenant TEXT NOT NULL, company TEXT NOT NULL,
        account TEXT NOT NULL, device TEXT NOT NULL,
        boot TEXT NOT NULL, last_utc INTEGER NOT NULL,
        last_uptime INTEGER NOT NULL, remaining INTEGER NOT NULL
      ) STRICT
    ''');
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
        lock_epoch INTEGER NOT NULL DEFAULT 0,
        intent_request TEXT, intent_session TEXT,
        intent_expected INTEGER, intent_epoch INTEGER
      ) STRICT
    ''');
    db.execute(
      '''
      INSERT INTO offline_binding(id,membership,origin,revision,request,issued,expires)
      VALUES (1, ?, ?, ?, ?, ?, ?)
    ''',
      [
        scope.membership,
        origin.origin,
        receipt.revision,
        receipt.request,
        receipt.issued.microsecondsSinceEpoch,
        receipt.expires.microsecondsSinceEpoch,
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

  void _lock(ProfileStore store, Uint8List key) {
    store._access(scope.profile, key, (db) {
      db.execute('BEGIN IMMEDIATE');
      _binding(db);
      _upgradeIntentColumns(db);
      _seal(db);
      db.execute('COMMIT');
    }, create: false);
  }

  // The earlier, unpublished draft had no durable issuance-intent columns.
  // Upgrade atomically under the same key and force fresh authorization.
  static bool _upgradeIntentColumns(Database db) {
    final names = db
        .select('PRAGMA table_info(offline_binding)')
        .map((row) => row['name'])
        .toSet();
    const columns = {
      'intent_request': 'TEXT',
      'intent_session': 'TEXT',
      'intent_expected': 'INTEGER',
      'intent_epoch': 'INTEGER',
    };
    final present = columns.keys.where(names.contains).length;
    if (present == columns.length) return false;
    if (present != 0) throw const OfflineUnavailable();
    for (final column in columns.entries) {
      db.execute(
        'ALTER TABLE offline_binding ADD COLUMN ${column.key} ${column.value}',
      );
    }
    return true;
  }

  static void _seal(Database db) {
    db.execute('UPDATE grant_state SET remaining=0 WHERE id=1');
    db.execute('''
      UPDATE offline_binding SET lock_epoch=lock_epoch+1,
        intent_request=NULL, intent_session=NULL, intent_expected=NULL, intent_epoch=NULL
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
    gate.persisted = false;
    final task = _finishLock(gate);
    gate.locking = task;
    return task.whenComplete(() {
      gate.locking = null;
    });
  }

  Future<void> _finishLock(_ProfileGate gate) async {
    if (gate.seal != null) {
      try {
        gate.seal!();
        gate.persisted = true;
      } catch (_) {
        // Keep the intent pending and retry after the active operation ends.
      }
    }
    await gate.active;
    if (!gate.persisted) {
      await _device.withKey(scope, (directory, key, _) async {
        _lock(ProfileStore(directory), key);
        gate.persisted = true;
      });
    }
    gate.pending = false;
    gate.persisted = false;
  }

  Future<T> _use<T>(T Function(Database) operation) => _run(
    (gate) => _withStore(gate, (store, key, _) async {
      final db = store._open(scope.profile, key, create: false);
      var savepoint = false;
      try {
        db.execute('PRAGMA busy_timeout = 0');
        db.execute('BEGIN IMMEDIATE');
        _binding(db);
        gate.seal = () {
          if (savepoint) db.execute('ROLLBACK TO pending_change');
          _seal(db);
          db.execute('COMMIT');
        };
        Future<OfflineClock> clock() async {
          final OfflineClock now;
          try {
            now = await _device.clock();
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

        ProfileStore._advance(db, scope.profile, await clock());
        db.execute('SAVEPOINT pending_change');
        savepoint = true;
        final result = operation(db);
        ProfileStore._advance(
          db,
          scope.profile,
          await clock(),
          undoChange: true,
        );
        db.execute('COMMIT');
        return result;
      } finally {
        gate.seal = null;
        db.close();
      }
    }),
  );

  Future<List<QueueItem>> entries() => _use((db) {
    OfflineQueue._ensureQueue(db);
    return db
        .select('SELECT * FROM offline_queue ORDER BY sequence')
        .map((row) => OfflineQueue._item(scope.profile, row))
        .toList(growable: false);
  });

  Future<QueueItem> enqueue(OfflineOperation operation) => _use((db) {
    if (operation.id.trim().isEmpty ||
        operation.version < 0 ||
        operation.payload.isEmpty) {
      throw const OfflineUnavailable();
    }
    OfflineQueue._ensureQueue(db);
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
