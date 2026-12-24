part of 'profile_store.dart';

typedef _StoredAttendance = ({
  AttendanceCaptureBinding capture,
  QueueItem item,
  Map<String, Object?> marker,
});

/// Separate admission evidence for new typed attendance rows. Generic queue
/// JSON (including identical-looking historical JSON) is never this evidence.
/// The only creation path is DeviceQueue's existing protected writer gate.
final class _AttendanceCaptureStore {
  static const _table = '''
CREATE TABLE attendance_capture (
  operation_id TEXT NOT NULL PRIMARY KEY,
  digest TEXT NOT NULL CHECK(length(digest)=64 AND digest NOT GLOB '*[^0-9A-F]*'),
  origin TEXT NOT NULL,
  membership TEXT NOT NULL,
  capture_session TEXT NOT NULL,
  capture_request TEXT NOT NULL,
  capture_revision INTEGER NOT NULL CHECK(capture_revision BETWEEN 1 AND 9007199254740991),
  issued INTEGER NOT NULL,
  expires INTEGER NOT NULL,
  captured_at INTEGER NOT NULL,
  boot TEXT NOT NULL,
  uptime INTEGER NOT NULL CHECK(uptime>=0),
  lock_epoch INTEGER NOT NULL CHECK(lock_epoch>=0),
  witness_hash TEXT NOT NULL CHECK(length(witness_hash)=64 AND witness_hash NOT GLOB '*[^0-9a-f]*'),
  CHECK(issued<=captured_at AND captured_at<expires),
  FOREIGN KEY(operation_id) REFERENCES offline_queue(operation_id)
    ON UPDATE RESTRICT ON DELETE RESTRICT
) STRICT''';
  static const _noUpdate = '''
CREATE TRIGGER attendance_capture_no_update
BEFORE UPDATE ON attendance_capture
BEGIN SELECT RAISE(ABORT, 'immutable attendance capture'); END''';
  static const _noDelete = '''
CREATE TRIGGER attendance_capture_no_delete
BEFORE DELETE ON attendance_capture
BEGIN SELECT RAISE(ABORT, 'immutable attendance capture'); END''';
  static const _definitions = {
    'attendance_capture': ('table', _table),
    'attendance_capture_no_update': ('trigger', _noUpdate),
    'attendance_capture_no_delete': ('trigger', _noDelete),
  };
  static final _lowerHash = RegExp(r'^[0-9a-f]{64}$');
  static String _normalized(String sql) =>
      sql.replaceAll(RegExp(r'\s+'), ' ').trim();

  static bool _schema(
    Database db, {
    required bool create,
    bool verifyRelations = false,
  }) {
    final rows = db.select('''
      SELECT name,type,tbl_name,sql FROM sqlite_master
      WHERE name COLLATE NOCASE IN ('attendance_capture','attendance_capture_no_update',
        'attendance_capture_no_delete')
        OR (type='trigger' AND tbl_name COLLATE NOCASE IN ('attendance_capture','offline_queue'))
    ''');
    if (rows.isEmpty) {
      if (!create) return false;
      db.execute(_table);
      db.execute(_noUpdate);
      db.execute(_noDelete);
      // Verify the actual installed schema, not just the requested SQL.
      return _schema(db, create: false, verifyRelations: verifyRelations);
    }
    if (rows.length != _definitions.length ||
        db.select('PRAGMA foreign_keys').single['foreign_keys'] != 1) {
      throw const OfflineUnavailable();
    }
    for (final row in rows) {
      final expected = _definitions[row['name']];
      final sql = row['sql'];
      if (expected == null ||
          row['type'] != expected.$1 ||
          row['tbl_name'] != 'attendance_capture' ||
          sql is! String ||
          _normalized(sql) != _normalized(expected.$2)) {
        throw const OfflineUnavailable();
      }
    }
    if (verifyRelations &&
        db.select('PRAGMA foreign_key_check(attendance_capture)').isNotEmpty) {
      throw const OfflineUnavailable();
    }
    return true;
  }

  static bool exists(Database db, String id) {
    if (!_schema(db, create: false)) return false;
    return db.select(
      'SELECT 1 FROM attendance_capture WHERE operation_id=?', [id],
    ).isNotEmpty;
  }

  static String _text(Object? value) {
    if (value is! String) throw const OfflineUnavailable();
    return value;
  }

  static int _integer(Object? value) {
    if (value is! int) throw const OfflineUnavailable();
    return value;
  }

  static AttendanceInstant _instant(Object? micros) => AttendanceInstant.utc(
    DateTime.fromMicrosecondsSinceEpoch(_integer(micros), isUtc: true),
  );

  static Map<String, dynamic> _object(Object? raw, Set<String> keys) {
    if (raw is! Map<String, dynamic> ||
        raw.length != keys.length || !keys.every(raw.containsKey)) {
      throw const OfflineUnavailable();
    }
    return raw;
  }

  static bool _validBoot(String boot) =>
      boot.isNotEmpty && boot.length <= 128 &&
      !boot.runes.any((r) => r < 32 || r == 127);

  static AttendanceCaptureBinding _load(
    DeviceProfile scope, Uri origin, Row marker, QueueItem item,
  ) {
    final original = item.operation;
    final id = _text(marker['operation_id']);
    final session = _text(marker['capture_session']);
    final request = _text(marker['capture_request']);
    final revision = _integer(marker['capture_revision']);
    final issued = _instant(marker['issued']);
    final expires = _instant(marker['expires']);
    final captured = _instant(marker['captured_at']);
    final boot = _text(marker['boot']);
    final witnessHash = _text(marker['witness_hash']);
    if (item.profile != scope.profile ||
        original.id != id || original.kind != OperationKind.time ||
        original.version != OwnAttendanceOperation.expectedVersion ||
        !validOfflineId(id) || !validOfflineId(session) ||
        !validOfflineId(request) ||
        marker['origin'] != origin.origin ||
        marker['membership'] != scope.membership ||
        !_validBoot(boot) || _integer(marker['uptime']) < 0 ||
        _integer(marker['lock_epoch']) < 0 ||
        witnessHash.length != 64 || !_lowerHash.hasMatch(witnessHash) ||
        expires.date.difference(issued.date) > const Duration(hours: 720) ||
        utf8.encode(original.payload).length > assignedOrderBodyLimit) {
      throw const OfflineUnavailable();
    }
    // A JSON row is parsed only AFTER the separate immutable marker exists.
    // Reconstruct the entire original binding and require byte-for-byte JSON
    // equality, not merely a matching caller-supplied digest.
    final raw = _object(decodeStrictMobileJson(original.payload), {
      'kind','origin','tenantId','companyId','userId','membershipId','deviceId',
      'captureRevision','captureSession','captureRequest','grantIssued',
      'grantExpires','capturedAt','expectedVersion','time','digest',
    });
    final time = _object(raw['time'], {'requestId','start','end','intervals'});
    final intervals = time['intervals'];
    if (intervals is! List || intervals.isEmpty || intervals.length > 128) {
      throw const OfflineUnavailable();
    }
    final parsed = <AttendanceInterval>[];
    for (final value in intervals) {
      final interval = _object(value, {'kind','start','end'});
      final kind = switch (interval['kind']) {
        'Work' => AttendanceKind.work,
        'Travel' => AttendanceKind.travel,
        'Break' => AttendanceKind.pause,
        _ => throw const OfflineUnavailable(),
      };
      parsed.add(AttendanceInterval(
        kind,
        AttendanceInstant.parseExact(_text(interval['start'])),
        AttendanceInstant.parseExact(_text(interval['end'])),
      ));
    }
    final binding = AttendanceCaptureBinding(
      operation: OwnAttendanceOperation(
        scope: scope,
        operationId: id,
        captureRevision: revision,
        capturedAt: captured,
        start: AttendanceInstant.parseExact(_text(time['start'])),
        end: AttendanceInstant.parseExact(_text(time['end'])),
        intervals: parsed,
      ),
      origin: origin.origin,
      captureSession: session,
      captureRequest: request,
      issued: issued,
      expires: expires,
    );
    if (binding.operation.digest != marker['digest'] ||
        !binding.queueOriginal._matches(original)) {
      throw const OfflineUnavailable();
    }
    // A terminal row is valid only when its exact local canonical typed
    // receipt independently reconstructs against the immutable capture.
    // This is a read of previously committed evidence, not a fresh server
    // response or a way to turn an arbitrary generic row into a receipt.
    if (item.status == QueueStatus.pending) {
      if (item.server != null) throw const OfflineUnavailable();
    } else {
      final server = item.server;
      if (server == null) throw const OfflineUnavailable();
      final receipt = AttendanceReceipt.verify(
        binding, OrderHttpReply(200, 'application/json', server.payload),
      );
      if (receipt.state != item.status || receipt.version != server.version ||
          receipt.canonicalReceipt != server.payload) {
        throw const OfflineUnavailable();
      }
    }
    return binding;
  }

  static _StoredAttendance read(
    Database db, DeviceProfile scope, Uri origin, String id,
  ) {
    if (!validOfflineId(id) || !_schema(db, create: false, verifyRelations: true)) {
      throw const OfflineUnavailable();
    }
    final rows = db.select(
      'SELECT * FROM offline_queue WHERE operation_id=?', [id],
    );
    final markers = db.select(
      'SELECT * FROM attendance_capture WHERE operation_id=?', [id],
    );
    if (rows.length != 1 || markers.length != 1) {
      throw const OfflineUnavailable();
    }
    final item = OfflineQueue._item(scope.profile, rows.single);
    final marker = markers.single;
    return (
      capture: _load(scope, origin, marker, item),
      item: item,
      marker: Map<String,Object?>.unmodifiable(Map<String,Object?>.of(marker)),
    );
  }

  static List<QueueItem> entries(Database db, DeviceProfile scope, Uri origin) {
    OfflineQueue._ensureQueue(db);
    final rows = db.select('SELECT * FROM offline_queue ORDER BY sequence');
    if (!_schema(db, create:false, verifyRelations:true)) {
      return rows.map((row)=>OfflineQueue._item(scope.profile,row)).toList(growable:false);
    }
    final markers = {
      for (final row in db.select('SELECT * FROM attendance_capture'))
        _text(row['operation_id']):row,
    };
    return rows.map((row) {
      final item = OfflineQueue._item(scope.profile,row);
      final marker = markers[item.operation.id];
      // Generic records stay generic. A protected terminal status is not
      // exposed as valid merely because a JSON/text row says acknowledged.
      if (marker != null) _load(scope,origin,marker,item);
      return item;
    }).toList(growable:false);
  }

  static bool _sameInput(
    OwnAttendanceOperation stored, AttendanceInstant start,
    AttendanceInstant end, List<AttendanceInterval> intervals,
  ) {
    if (stored.start.wire != start.wire ||
        stored.end.wire != end.wire ||
        stored.intervals.length != intervals.length) {
      return false;
    }
    for (var i = 0; i < intervals.length; i++) {
      final a = stored.intervals[i], b = intervals[i];
      if (a.kind != b.kind || a.start.wire != b.start.wire ||
          a.end.wire != b.end.wire) {
        return false;
      }
    }
    return true;
  }

  static QueueItem admit(
    Database db, DeviceProfile scope, Uri origin, Row grant,
    OfflineClock sampled, String id, AttendanceInstant start,
    AttendanceInstant end, List<AttendanceInterval> intervals,
  ) {
    OfflineQueue._ensureQueue(db);
    if (!_schema(db, create: true, verifyRelations: true)) {
      throw const OfflineUnavailable();
    }
    final rows = db.select(
      'SELECT * FROM offline_queue WHERE operation_id=?', [id],
    );
    final markers = db.select(
      'SELECT * FROM attendance_capture WHERE operation_id=?', [id],
    );
    if (rows.isNotEmpty || markers.isNotEmpty) {
      // No promotion of a generic/legacy row; no repair of a missing
      // counterpart. An exact retry is a read of the original evidence.
      if (rows.length != 1 || markers.length != 1) {
        throw const OfflineUnavailable();
      }
      final item = OfflineQueue._item(scope.profile, rows.single);
      final existing = _load(scope, origin, markers.single, item);
      if (!_sameInput(existing.operation, start, end, intervals)) {
        throw const OfflineUnavailable();
      }
      return item;
    }

    final session = _text(grant['grant_session']);
    final request = _text(grant['request']);
    final revision = _integer(grant['revision']);
    final issued = _instant(grant['issued']);
    final expires = _instant(grant['expires']);
    final witness = _text(grant['continuity']);
    final lock = _integer(grant['lock_epoch']);
    if (!validOfflineId(session) || !validOfflineId(request) ||
        grant['origin'] != origin.origin ||
        grant['membership'] != scope.membership ||
        _integer(grant['remaining']) <= 0 ||
        witness.length != 64 || !_lowerHash.hasMatch(witness) ||
        !_validBoot(sampled.boot) || sampled.uptime.isNegative || lock < 0 ||
        expires.date.difference(issued.date) > const Duration(hours: 720)) {
      throw const OfflineUnavailable();
    }
    // The sample comes from the same protected DeviceQueue writer gate
    // after its current witness and elapsed/wall budget were checked.
    // Neither the caller nor a fresh online login supplies capture time.
    final binding = AttendanceCaptureBinding(
      operation: OwnAttendanceOperation(
        scope: scope,
        operationId: id,
        captureRevision: revision,
        capturedAt: AttendanceInstant.utc(sampled.utc),
        start: start,
        end: end,
        intervals: intervals,
      ),
      origin: origin.origin,
      captureSession: session,
      captureRequest: request,
      issued: issued,
      expires: expires,
    );
    final original = binding.queueOriginal;
    db.execute('''
      INSERT INTO offline_queue(operation_id,version,kind,payload)
      VALUES (?,?,?,?)
    ''', [id, original.version, original.kind.name, original.payload]);
    db.execute('''
      INSERT INTO attendance_capture(
        operation_id,digest,origin,membership,capture_session,capture_request,
        capture_revision,issued,expires,captured_at,boot,uptime,lock_epoch,witness_hash
      ) VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?)
    ''', [
      id, binding.operation.digest, origin.origin, scope.membership, session,
      request, revision, issued.date.microsecondsSinceEpoch,
      expires.date.microsecondsSinceEpoch, sampled.utc.microsecondsSinceEpoch,
      sampled.boot, sampled.uptime.inMicroseconds, lock,
      sha256.convert(ascii.encode(witness)).toString(),
    ]);
    final item = OfflineQueue._original(db, scope.profile, original);
    // Verify the actual stored pair before the enclosing gate's second
    // native sample and atomic commit.
    _load(scope, origin, db.select(
      'SELECT * FROM attendance_capture WHERE operation_id=?', [id],
    ).single, item);
    return item;
  }
}
