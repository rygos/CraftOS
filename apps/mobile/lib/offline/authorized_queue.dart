part of 'profile_store.dart';

/// Explicit online enrollment or reauthorization of the same encrypted profile.
/// The resulting receipt is local access only; never a server write permission.
final class DeviceQueue {
  DeviceQueue(this.scope, this.origin);
  final DeviceProfile scope;
  final Uri origin;
  final OfflineDevice _device = OfflineDevice();
  static final _busy = <String>{};

  Future<void> authorize(
    OfflineLogin login,
    DeviceChallenge challenge, {
    bool create = false,
  }) async {
    if (!validOfflineOrigin(origin) ||
        login.origin.origin != origin.origin ||
        login.session != challenge.session) {
      throw const OfflineUnavailable();
    }
    await _device.withKey(
      scope,
      (directory, key, proof) async {
        final store = ProfileStore(directory);
        final path = store._file.path;
        if (!_busy.add(path)) throw const OfflineUnavailable();
        try {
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
            final revision = binding['revision'] as int;
            if (challenge.revision != revision &&
                challenge.revision != revision - 1) {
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
          store._access(scope.profile, key, (db) {
            db.execute('BEGIN IMMEDIATE');
            if (!exists) {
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
              db.execute(
                'INSERT INTO grant_state VALUES (1, ?, ?, ?, ?, ?, ?, ?, ?)',
                [
                  p.tenant,
                  p.company,
                  p.user,
                  p.device,
                  receipt.observed.boot,
                  receipt.observed.utc.microsecondsSinceEpoch,
                  receipt.observed.uptime.inMicroseconds,
                  receipt.remaining.inMicroseconds,
                ],
              );
              db.execute('''
              CREATE TABLE offline_binding (
                id INTEGER PRIMARY KEY CHECK(id = 1),
                membership TEXT NOT NULL, origin TEXT NOT NULL,
                revision INTEGER NOT NULL, request TEXT NOT NULL,
                issued INTEGER NOT NULL, expires INTEGER NOT NULL,
                lock_epoch INTEGER NOT NULL DEFAULT 0
              ) STRICT
            ''');
              db.execute(
                'INSERT INTO offline_binding VALUES (1, ?, ?, ?, ?, ?, ?, 0)',
                [
                  scope.membership,
                  origin.origin,
                  receipt.revision,
                  receipt.request,
                  receipt.issued.microsecondsSinceEpoch,
                  receipt.expires.microsecondsSinceEpoch,
                ],
              );
              db.execute('COMMIT');
              return;
            }
            final binding = _binding(db);
            final old = binding['revision'] as int;
            if (before == null ||
                before['revision'] != old ||
                before['lock_epoch'] != binding['lock_epoch']) {
              throw const OfflineUnavailable();
            }
            if (receipt.revision == old) {
              if (binding['request'] != receipt.request ||
                  binding['issued'] != receipt.issued.microsecondsSinceEpoch ||
                  binding['expires'] !=
                      receipt.expires.microsecondsSinceEpoch) {
                throw const OfflineUnavailable();
              }
              ProfileStore._advance(db, scope.profile, receipt.observed);
              db.execute(
                'UPDATE grant_state SET remaining = MIN(remaining, ?) WHERE id = 1',
                [receipt.remaining.inMicroseconds],
              );
            } else {
              if (old != challenge.revision ||
                  receipt.issued.microsecondsSinceEpoch <=
                      (binding['issued'] as int)) {
                throw const OfflineUnavailable();
              }
              db.execute(
                'UPDATE offline_binding SET revision = ?, request = ?, issued = ?, expires = ? WHERE id = 1',
                [
                  receipt.revision,
                  receipt.request,
                  receipt.issued.microsecondsSinceEpoch,
                  receipt.expires.microsecondsSinceEpoch,
                ],
              );
              db.execute(
                'UPDATE grant_state SET boot = ?, last_utc = ?, last_uptime = ?, remaining = ? WHERE id = 1',
                [
                  receipt.observed.boot,
                  receipt.observed.utc.microsecondsSinceEpoch,
                  receipt.observed.uptime.inMicroseconds,
                  receipt.remaining.inMicroseconds,
                ],
              );
            }
            db.execute('COMMIT');
          }, create: !exists);
        } finally {
          _busy.remove(path);
        }
      },
      challenge: challenge,
      create: create,
    );
  }

  Future<void> recheck(OfflineLogin login) async {
    if (!validOfflineOrigin(origin) || login.origin.origin != origin.origin) {
      throw const OfflineUnavailable();
    }
    await _device.withKey(scope, (directory, key, _) async {
      final store = ProfileStore(directory);
      final path = store._file.path;
      if (!_busy.add(path)) throw const OfflineUnavailable();
      try {
        try {
          final receipt = await recheckOnlineReceipt(login, scope, _device);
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
      } finally {
        _busy.remove(path);
      }
    });
  }

  Row _binding(Database db) {
    final p = scope.profile;
    return db
        .select(
          '''
      SELECT b.* FROM offline_binding b JOIN grant_state g ON g.id = b.id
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
      _seal(db);
      db.execute('COMMIT');
    }, create: false);
  }

  static void _seal(Database db) {
    db.execute('UPDATE grant_state SET remaining = 0 WHERE id = 1');
    db.execute(
      'UPDATE offline_binding SET lock_epoch = lock_epoch + 1 WHERE id = 1',
    );
  }

  Future<OfflineClock> _clockOrSeal(Database db, {bool undo = false}) async {
    try {
      return await _device.clock();
    } catch (_) {
      if (undo) db.execute('ROLLBACK TO pending_change');
      _seal(db);
      db.execute('COMMIT');
      throw const OfflineUnavailable();
    }
  }

  /// Known current authorization or assignment loss seals access; it does not
  /// acknowledge, delete or rewrite any queued business operation.
  Future<void> lockForReauthorization() =>
      _device.withKey(scope, (directory, key, _) async {
        final store = ProfileStore(directory);
        if (!_busy.add(store._file.path)) throw const OfflineUnavailable();
        try {
          _lock(store, key);
        } finally {
          _busy.remove(store._file.path);
        }
      });

  Future<T> _use<T>(T Function(Database) operation) =>
      _device.withKey(scope, (directory, key, _) async {
        final store = ProfileStore(directory);
        final path = store._file.path;
        if (!_busy.add(path)) throw const OfflineUnavailable();
        Database? opened;
        try {
          final db = opened = store._open(scope.profile, key, create: false);
          // Another isolate or process may own the writer lock. Fail closed
          // instead of blocking the native-clock callback in our own isolate.
          db.execute('PRAGMA busy_timeout = 0');
          db.execute('BEGIN IMMEDIATE');
          _binding(db);
          ProfileStore._advance(db, scope.profile, await _clockOrSeal(db));
          db.execute('SAVEPOINT pending_change');
          final result = operation(db);
          ProfileStore._advance(
            db,
            scope.profile,
            await _clockOrSeal(db, undo: true),
            undoChange: true,
          );
          db.execute('COMMIT');
          return result;
        } finally {
          opened?.close();
          _busy.remove(path);
        }
      });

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
      INSERT INTO offline_queue(operation_id, version, kind, payload)
      VALUES (?, ?, ?, ?) ON CONFLICT(operation_id) DO NOTHING
    ''',
      [operation.id, operation.version, operation.kind.name, operation.payload],
    );
    return OfflineQueue._original(db, scope.profile, operation);
  });
}
