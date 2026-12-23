part of 'profile_store.dart';

/// Snapshot supplied by the trusted assignment layer. It grants no access.
typedef MediaOrder = ({
  OfflineProfile profile,
  String membership,
  String branch,
  String employee,
  int employeeRevision,
  String appointment,
  int allocationRevision,
  String? team,
  String assignment,
  int assignmentRevision,
  String customer,
  String project,
  int projectRevision,
  String task,
  String package,
  String order,
  String site,
});

typedef MediaReference = ({MediaOrder scope, String id, int revision});
typedef MediaManifest = ({MediaReference reference, int size, String digest});
typedef MediaProgress = ({MediaManifest manifest, MediaState state});

/// Linked requires a verified final server receipt. No local transition to it.
enum MediaState { local, awaitingReview, linked }

/// Each immutable import is also its own pending work item. General queue
/// acknowledgements cannot advance it. All access shares the profile grant.
extension MediaSpool on ProfileStore {
  static const maxBytes = 4 * 1024 * 1024;
  static const profileBytes = 16 * 1024 * 1024;
  static const maxItems = 16;

  MediaProgress ingestPng(
    MediaReference reference,
    Uint8List key,
    OfflineClock Function() clock,
    Uint8List content,
  ) => _authorized(reference.scope.profile, key, clock, (db) {
    final binding = _prepare(db, reference.scope);
    _validate(reference);
    if (content.length < 45 || content.length > maxBytes) {
      throw const OfflineUnavailable();
    }
    final bytes = Uint8List.fromList(content);
    _checkPng(bytes);
    final digest = sha256.convert(bytes).toString();
    final existing = db.select('SELECT 1 FROM media_spool WHERE media_id = ?', [
      reference.id,
    ]);
    if (existing.isEmpty) {
      final usage = db
          .select(
            'SELECT count(*) AS items, coalesce(sum(length(png)), 0) AS used FROM media_spool',
          )
          .single;
      if ((usage['items'] as int) >= maxItems ||
          (usage['used'] as int) + bytes.length > profileBytes) {
        throw const OfflineUnavailable();
      }
      db.execute(
        'INSERT INTO media_spool(media_id, revision, binding, digest, png) VALUES (?, ?, ?, ?, ?)',
        [reference.id, reference.revision, binding, digest, bytes],
      );
    }
    // Compare actual bytes too. A retry never changes a row or consumes quota.
    final row = db
        .select(
          '''SELECT media_id, revision, digest, length(png) AS size, state
         FROM media_spool WHERE media_id = ? AND revision = ? AND binding = ?
         AND digest = ? AND png = ?''',
          [reference.id, reference.revision, binding, digest, bytes],
        )
        .single;
    return _progress(reference.scope, row);
  });

  List<MediaProgress> pendingMedia(
    MediaOrder scope,
    Uint8List key,
    OfflineClock Function() clock,
  ) => _authorized(scope.profile, key, clock, (db) {
    final binding = _prepare(db, scope);
    return db
        .select(
          '''SELECT media_id, revision, digest, length(png) AS size, state
         FROM media_spool WHERE binding = ? ORDER BY media_id''',
          [binding],
        )
        .map((row) => _progress(scope, row))
        .toList(growable: false);
  });

  Uint8List readPng(
    MediaManifest expected,
    Uint8List key,
    OfflineClock Function() clock,
  ) => _authorized(expected.reference.scope.profile, key, clock, (db) {
    return _read(db, expected).asUnmodifiableView();
  });

  /// Only the byte transfer has finished. The file may still be quarantined.
  MediaProgress markTransferred(
    MediaManifest transferred,
    Uint8List key,
    OfflineClock Function() clock,
  ) => _authorized(transferred.reference.scope.profile, key, clock, (db) {
    _read(db, transferred);
    db.execute(
      "UPDATE media_spool SET state = 'awaitingReview' WHERE media_id = ? AND state = 'local'",
      [transferred.reference.id],
    );
    return (manifest: transferred, state: MediaState.awaitingReview);
  });

  static Uint8List _read(Database db, MediaManifest expected) {
    final ref = expected.reference;
    final binding = _prepare(db, ref.scope);
    _validate(ref);
    if (expected.size < 45 ||
        expected.size > maxBytes ||
        expected.digest.length != 64) {
      throw const OfflineUnavailable();
    }
    final row = db
        .select(
          '''SELECT png FROM media_spool WHERE media_id = ? AND revision = ?
         AND binding = ? AND digest = ? AND length(png) = ?''',
          [ref.id, ref.revision, binding, expected.digest, expected.size],
        )
        .single;
    final bytes = row['png'] as Uint8List;
    if (sha256.convert(bytes).toString() != expected.digest) {
      throw const OfflineUnavailable();
    }
    return bytes;
  }

  static MediaProgress _progress(MediaOrder scope, Row row) => (
    manifest: (
      reference: (
        scope: scope,
        id: row['media_id'] as String,
        revision: row['revision'] as int,
      ),
      size: row['size'] as int,
      digest: row['digest'] as String,
    ),
    state: switch (row['state']) {
      'local' => MediaState.local,
      'awaitingReview' => MediaState.awaitingReview,
      _ => throw const OfflineUnavailable(),
    },
  );

  static final _uuid = RegExp(
    r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
  );

  static bool _validId(String id) =>
      id.length == 36 &&
      _uuid.hasMatch(id) &&
      id != '00000000-0000-0000-0000-000000000000';

  static void _validate(MediaReference reference) {
    if (!_validId(reference.id) || reference.revision <= 0) {
      throw const OfflineUnavailable();
    }
  }

  static String _prepare(Database db, MediaOrder scope) {
    final p = scope.profile;
    final ids = [
      p.tenant,
      p.company,
      p.user,
      p.device,
      scope.membership,
      scope.branch,
      scope.employee,
      scope.appointment,
      scope.assignment,
      scope.customer,
      scope.project,
      scope.task,
      scope.package,
      scope.order,
      scope.site,
    ];
    final revisions = [
      scope.employeeRevision,
      scope.allocationRevision,
      scope.assignmentRevision,
      scope.projectRevision,
    ];
    if (!ids.every(_validId) ||
        (scope.team != null && !_validId(scope.team!)) ||
        revisions.any((value) => value <= 0)) {
      throw const OfflineUnavailable();
    }
    db.execute('''
      CREATE TABLE IF NOT EXISTS media_spool (
        media_id TEXT PRIMARY KEY,
        revision INTEGER NOT NULL CHECK(revision > 0),
        binding TEXT NOT NULL,
        digest TEXT NOT NULL CHECK(length(digest) = 64),
        png BLOB NOT NULL CHECK(length(png) BETWEEN 45 AND $maxBytes),
        state TEXT NOT NULL DEFAULT 'local' CHECK(state IN ('local', 'awaitingReview'))
      ) STRICT
    ''');
    return jsonEncode([1, ...ids, scope.team, ...revisions]);
  }

  // Same bounded framing as the transfer core. No decoding or metadata reads.
  static void _checkPng(Uint8List bytes) {
    final data = ByteData.sublistView(bytes);
    final end = bytes.length - 12;
    if (data.getUint32(0) != 0x89504e47 ||
        data.getUint32(4) != 0x0d0a1a0a ||
        data.getUint32(8) != 13 ||
        data.getUint32(12) != 0x49484452 || // IHDR
        data.getUint32(16) == 0 ||
        data.getUint32(20) == 0 ||
        data.getUint32(end) != 0 ||
        data.getUint32(end + 4) != 0x49454e44) {
      throw const OfflineUnavailable();
    }
    var pos = 33;
    var image = false;
    while (pos + 12 <= end) {
      final length = data.getUint32(pos);
      final type = data.getUint32(pos + 4);
      if (length > end - pos - 12 || type == 0x49484452 || type == 0x49454e44) {
        throw const OfflineUnavailable();
      }
      if (type == 0x49444154 && length > 0) image = true; // IDAT
      pos += length + 12;
    }
    if (pos != end || !image) throw const OfflineUnavailable();
  }
}
