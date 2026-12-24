import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:crypto/crypto.dart' show sha256;
import 'package:sqlite3/sqlite3.dart';

import 'unavailable_device.dart' if (dart.library.ui) 'device_access.dart';
import '../auth/personal_session.dart';
import '../orders/assigned_orders.dart';
import 'offline_identity.dart';
import 'online_receipt.dart';
import 'own_attendance.dart';

part 'media_spool.dart';
part 'offline_queue.dart';
part 'authorized_queue.dart';
part 'attendance_capture.dart';
part 'attendance_delivery.dart';

typedef OfflineProfile = ({
  String tenant,
  String company,
  String user,
  String device,
});

/// Trusted samples must include suspend time and survive app restarts.
/// A process-local Stopwatch is not a boot clock.
typedef OfflineClock = ({DateTime utc, String boot, Duration uptime});

final class OfflineUnavailable implements Exception {
  const OfflineUnavailable();
}

/// A single profile in a caller-provided private directory. No network, account
/// selection or key storage. Neither a handle nor a raw database error escapes.
final class ProfileStore {
  ProfileStore(Directory privateDirectory)
    : _file = File.fromUri(privateDirectory.absolute.uri.resolve('offline.db'));

  final File _file;

  /// Only for a fresh directory after online authorization. Never replaces a
  /// previous database or renews a grant on open.
  void create({
    required OfflineProfile profile,
    required Uint8List key,
    required OfflineClock issued,
    required Duration validity,
    required String sample,
  }) {
    if (!_valid(issued) || validity <= Duration.zero) {
      throw const OfflineUnavailable();
    }
    _access(profile, key, create: true, (db) {
      db.execute('BEGIN IMMEDIATE');
      db.execute('''
        CREATE TABLE grant_state (
          id INTEGER PRIMARY KEY CHECK(id = 1),
          tenant TEXT NOT NULL, company TEXT NOT NULL,
          account TEXT NOT NULL, device TEXT NOT NULL,
          boot TEXT NOT NULL, last_utc INTEGER NOT NULL,
          last_uptime INTEGER NOT NULL, remaining INTEGER NOT NULL
        ) STRICT
      ''');
      db.execute('INSERT INTO grant_state VALUES (1, ?, ?, ?, ?, ?, ?, ?, ?)', [
        profile.tenant,
        profile.company,
        profile.user,
        profile.device,
        issued.boot,
        issued.utc.microsecondsSinceEpoch,
        issued.uptime.inMicroseconds,
        validity.inMicroseconds,
      ]);
      db.execute('CREATE TABLE sample (value TEXT NOT NULL) STRICT');
      db.execute('INSERT INTO sample VALUES (?)', [sample]);
      db.execute('COMMIT');
    });
  }

  /// Every read consumes elapsed time and commits the new upper bound before
  /// returning data. No reusable session can outlive the grant.
  String read({
    required OfflineProfile profile,
    required Uint8List key,
    required OfflineClock now,
  }) {
    return _authorized(
      profile,
      key,
      () => now,
      (db) => db.select('SELECT value FROM sample').single['value'] as String,
    );
  }

  T _authorized<T>(
    OfflineProfile profile,
    Uint8List key,
    OfflineClock Function() clock,
    T Function(Database) operation,
  ) {
    return _access(profile, key, create: false, (db) {
      db.execute('BEGIN IMMEDIATE');
      if (_bound(db)) throw const OfflineUnavailable();
      // Sample after acquiring the writer lock. A second sample protects the
      // commit if access expired while the operation was in progress.
      _advance(db, profile, clock());
      db.execute('SAVEPOINT pending_change');
      final result = operation(db);
      _advance(db, profile, clock(), undoChange: true);
      db.execute('COMMIT');
      return result;
    });
  }

  static void _advance(
    Database db,
    OfflineProfile profile,
    OfflineClock now, {
    bool undoChange = false,
  }) {
    final row = db
        .select(
          '''
      SELECT boot, last_utc, last_uptime, remaining FROM grant_state
      WHERE id = 1 AND tenant = ? AND company = ? AND account = ? AND device = ?
    ''',
          [profile.tenant, profile.company, profile.user, profile.device],
        )
        .single;
    final remaining = _remaining(row, now);
    if (remaining <= 0) {
      if (undoChange) db.execute('ROLLBACK TO pending_change');
      db.execute('UPDATE grant_state SET remaining = 0 WHERE id = 1');
      if (_bound(db)) {
        db.execute(
          'UPDATE offline_binding SET lock_epoch = lock_epoch + 1, intent_request = NULL, intent_session = NULL, intent_expected = NULL, intent_epoch = NULL, intent_witness = NULL WHERE id = 1',
        );
      }
      db.execute('COMMIT');
      throw const OfflineUnavailable();
    }
    db.execute(
      '''
      UPDATE grant_state SET last_utc = ?, last_uptime = ?, remaining = ?
      WHERE id = 1
    ''',
      [now.utc.microsecondsSinceEpoch, now.uptime.inMicroseconds, remaining],
    );
  }

  static bool _valid(OfflineClock clock) =>
      clock.utc.isUtc &&
      clock.boot.trim().isNotEmpty &&
      clock.uptime >= Duration.zero;

  static int _remaining(Row row, OfflineClock now) {
    if (!_valid(now) || row['boot'] != now.boot) return 0;
    final wall = now.utc.microsecondsSinceEpoch - (row['last_utc'] as int);
    final elapsed = now.uptime.inMicroseconds - (row['last_uptime'] as int);
    final remaining = row['remaining'] as int;
    if (wall < 0 || elapsed < 0 || remaining <= 0) return 0;
    // The faster clock wins. A paused or slow wall clock cannot extend access.
    return remaining - (elapsed > wall ? elapsed : wall);
  }

  // The Dart runtime may resolve a missing native asset to platform SQLite.
  // Check before provisioning a file and again on the actual connection.
  static void _requireCipher(Database db) {
    if (db.select('PRAGMA cipher_version').single['cipher_version'] !=
        '4.21.0 community') {
      throw const OfflineUnavailable();
    }
  }

  static bool _bound(Database db) => db
      .select(
        "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'offline_binding'",
      )
      .isNotEmpty;

  Database _open(
    OfflineProfile profile,
    Uint8List key, {
    required bool create,
  }) {
    try {
      if (key.length != 32 ||
          [
            profile.tenant,
            profile.company,
            profile.user,
            profile.device,
          ].any((id) => id.trim().isEmpty)) {
        throw const OfflineUnavailable();
      }
      if (create) {
        final probe = sqlite3.openInMemory();
        try {
          _requireCipher(probe);
        } finally {
          probe.close();
        }
        _file.createSync(exclusive: true);
      }
      if (FileSystemEntity.typeSync(_file.path, followLinks: false) !=
          FileSystemEntityType.file) {
        throw const OfflineUnavailable();
      }
      final db = sqlite3.open(_file.path, mode: OpenMode.readWrite);
      try {
        _requireCipher(db);
        // SQLCipher raw key syntax. No arbitrary SQL input, tracing or error
        // forwarding. The caller owns the key and its disposal.
        final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
        db.execute('PRAGMA key = "x\'$hex\'"');
        db.execute('PRAGMA busy_timeout = 5000');
        db.select('SELECT count(*) FROM sqlite_master');
        if (db.select('PRAGMA cipher_status').single['cipher_status'] != '1') {
          throw const OfflineUnavailable();
        }
        // The separate, immutable typed-capture marker references its exact
        // queue row. Enforce that relation on every authenticated connection.
        db.execute('PRAGMA foreign_keys = ON');
        if (db.select('PRAGMA foreign_keys').single['foreign_keys'] != 1) {
          throw const OfflineUnavailable();
        }
        db.execute('PRAGMA temp_store = MEMORY');
        if (db.select('PRAGMA journal_mode').single['journal_mode'] !=
            'delete') {
          throw const OfflineUnavailable();
        }
        return db;
      } catch (_) {
        db.close();
        rethrow;
      }
    } catch (_) {
      // Native exceptions can contain SQL text, bound values and file paths.
      throw const OfflineUnavailable();
    }
  }

  // Inspection only: never open readWrite, create a file, recover a journal,
  // upgrade a schema, or access business data. PRAGMA key configures only
  // this SQLCipher connection.
  T _inspectReadOnly<T>(Uint8List key, T Function(Database) use) {
    Database? db;
    void regularFileWithoutSidecars() {
      if (FileSystemEntity.typeSync(_file.path, followLinks: false) !=
          FileSystemEntityType.file ||
          ['-journal', '-wal', '-shm'].any((suffix) =>
              FileSystemEntity.typeSync('${_file.path}$suffix',
                  followLinks: false) != FileSystemEntityType.notFound)) {
        throw const OfflineUnavailable();
      }
    }

    try {
      regularFileWithoutSidecars();
      if (key.length != 32) throw const OfflineUnavailable();
      final connection = sqlite3.open(_file.path, mode: OpenMode.readOnly);
      db = connection;
      _requireCipher(connection);
      final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      connection.execute('PRAGMA key = "x\'$hex\'"');
      connection.select('SELECT count(*) FROM sqlite_master');
      if (connection.select('PRAGMA cipher_status').single['cipher_status'] != '1' ||
          connection.select('PRAGMA journal_mode').single['journal_mode'] != 'delete') {
        throw const OfflineUnavailable();
      }
      connection.execute('BEGIN');
      final result = use(connection);
      connection.execute('ROLLBACK');
      regularFileWithoutSidecars();
      return result;
    } catch (_) {
      throw const OfflineUnavailable();
    } finally {
      db?.close();
    }
  }

  T _access<T>(
    OfflineProfile profile,
    Uint8List key,
    T Function(Database) use, {
    required bool create,
  }) {
    final db = _open(profile, key, create: create);
    try {
      return use(db);
    } catch (_) {
      throw const OfflineUnavailable();
    } finally {
      db.close();
    }
  }
}
