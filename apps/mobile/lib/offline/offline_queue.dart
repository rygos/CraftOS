part of 'profile_store.dart';

enum OperationKind { time, material, report, money }

enum QueueStatus { pending, acknowledged, conflict }

/// The ID is local to the enclosing profile. A retry must reproduce the
/// original version, kind and payload, even after a terminal response.
final class OfflineOperation {
  const OfflineOperation(this.id, this.version, this.kind, this.payload);

  final String id;
  final int version;
  final OperationKind kind;
  final String payload;

  bool _matches(OfflineOperation other) =>
      id == other.id &&
      version == other.version &&
      kind == other.kind &&
      payload == other.payload;
}

final class ServerSnapshot {
  const ServerSnapshot(this.version, this.payload);

  final int version;
  final String payload;
}

final class QueueItem {
  const QueueItem(this.profile, this.operation, this.status, this.server);

  final OfflineProfile profile;
  final OfflineOperation operation;
  final QueueStatus status;
  final ServerSnapshot? server;
}

/// The only database path is ProfileStore._authorized. The single profile
/// bound to the database is checked before any queue schema or data access.
extension OfflineQueue on ProfileStore {
  List<QueueItem> entries(
    OfflineProfile profile,
    Uint8List key,
    OfflineClock Function() clock,
  ) => _authorized(profile, key, clock, (db) {
    _ensureQueue(db);
    return db
        .select('SELECT * FROM offline_queue ORDER BY sequence')
        .map((row) => _item(profile, row))
        .toList(growable: false);
  });

  QueueItem enqueue(
    OfflineProfile profile,
    Uint8List key,
    OfflineClock Function() clock,
    OfflineOperation operation,
  ) => _authorized(profile, key, clock, (db) {
    if (operation.id.trim().isEmpty ||
        operation.version < 0 ||
        operation.payload.isEmpty) {
      throw const OfflineUnavailable();
    }
    _ensureQueue(db);
    db.execute(
      '''
          INSERT INTO offline_queue(operation_id, version, kind, payload)
          VALUES (?, ?, ?, ?) ON CONFLICT(operation_id) DO NOTHING
        ''',
      [operation.id, operation.version, operation.kind.name, operation.payload],
    );
    return _original(db, profile, operation);
  });

  /// Only a matching response can close a pending attempt. A conflict stays
  /// open for manual review. Neither terminal state permits overwriting data.
  QueueItem recordResponse(
    OfflineProfile profile,
    Uint8List key,
    OfflineClock Function() clock,
    QueueItem response,
  ) => _authorized(profile, key, clock, (db) {
    final server = response.server;
    if (profile != response.profile ||
        response.status == QueueStatus.pending ||
        server == null ||
        server.version < 0 ||
        server.payload.isEmpty) {
      throw const OfflineUnavailable();
    }
    if (response.status == QueueStatus.acknowledged &&
        (server.version < response.operation.version ||
            server.payload != response.operation.payload)) {
      throw const OfflineUnavailable();
    }
    _ensureQueue(db);
    final current = _original(db, profile, response.operation);
    if (current.status == QueueStatus.pending) {
      db.execute(
        '''
            UPDATE offline_queue SET status = ?, server_version = ?, server_payload = ?
            WHERE operation_id = ? AND status = 'pending'
          ''',
        [
          response.status.name,
          server.version,
          server.payload,
          response.operation.id,
        ],
      );
      return _original(db, profile, response.operation);
    }
    if (current.status != response.status ||
        current.server?.version != server.version ||
        current.server?.payload != server.payload) {
      throw const OfflineUnavailable();
    }
    return current;
  });

  static QueueItem _original(
    Database db,
    OfflineProfile profile,
    OfflineOperation operation,
  ) {
    final row = db.select(
      'SELECT * FROM offline_queue WHERE operation_id = ?',
      [operation.id],
    ).single;
    final current = _item(profile, row);
    if (!current.operation._matches(operation)) {
      throw const OfflineUnavailable();
    }
    return current;
  }

  static QueueItem _item(OfflineProfile profile, Row row) => QueueItem(
    profile,
    OfflineOperation(
      row['operation_id'] as String,
      row['version'] as int,
      OperationKind.values.byName(row['kind'] as String),
      row['payload'] as String,
    ),
    QueueStatus.values.byName(row['status'] as String),
    row['server_version'] == null
        ? null
        : ServerSnapshot(
            row['server_version'] as int,
            row['server_payload'] as String,
          ),
  );

  // Additive on first authorized use, including files created before the queue.
  static void _ensureQueue(Database db) => db.execute('''
    CREATE TABLE IF NOT EXISTS offline_queue (
      sequence INTEGER PRIMARY KEY,
      operation_id TEXT NOT NULL UNIQUE,
      version INTEGER NOT NULL,
      kind TEXT NOT NULL,
      payload TEXT NOT NULL,
      status TEXT NOT NULL DEFAULT 'pending',
      server_version INTEGER,
      server_payload TEXT,
      CHECK ((status = 'pending' AND server_version IS NULL AND server_payload IS NULL)
          OR (status IN ('acknowledged', 'conflict') AND server_version IS NOT NULL AND server_payload IS NOT NULL))
    ) STRICT
  ''');
}
