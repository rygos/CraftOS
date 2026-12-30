part of 'order_package.dart';

/// Observed from the current protected profile, only by a trusted adapter.
/// The values are compared to the same SQLCipher transaction's binding;
/// supplying this record does not establish a native grant or authorization.
/// The continuity hash is SHA-256 of the canonical ASCII hex witness.
typedef OfflinePackageStoreEvidence = ({
  String session,
  String request,
  int revision,
  int lockEpoch,
  String boot,
  String witnessHash,
  int issuedMicros,
  int expiresMicros,
  int remainingMicros,
});

typedef _StorageSample = ({
  _AccessSample access,
  OfflinePackageStoreEvidence binding,
});

Never _storageInvalid() =>
    throw const FormatException('Offline package storage unavailable');

const _identityLimit = 65536;
// Conservative limits for this isolated storage kernel/test. Product retention
// and storage quotas need their own review; never evict a prior generation.
const _retainedGenerations = 2;
const _retainedBytes = _maxPackage * _retainedGenerations;
const _maxGrantMicros = 720 * 60 * 60 * 1000000;
// A connection that staged a generation is never readback evidence, even
// after its caller commits. A new connection/transaction is mandatory.
final _stagingConnections = Expando<bool>();

_StorageSample? _storageSample(
  Database db,
  OfflineOrderManifest manifest,
  OfflinePackageAuthority? Function() authority,
  DateTime Function() trustedNow,
  OfflinePackageStoreEvidence? Function() currentBinding,
) {
  try {
    final access = _sample(manifest, authority, trustedNow);
    if (access == null) return null;
    final binding = currentBinding();
    if (binding == null ||
        !_id(binding.session) ||
        !_id(binding.request) ||
        !_revision(binding.revision) ||
        binding.revision != access.authority.currentGrantRevision ||
        binding.lockEpoch < 0 ||
        binding.boot.isEmpty ||
        binding.boot.length > 128 ||
        !_digest(binding.witnessHash) ||
        binding.issuedMicros >= binding.expiresMicros ||
        binding.issuedMicros > access.now.microsecondsSinceEpoch ||
        BigInt.from(binding.expiresMicros) - BigInt.from(binding.issuedMicros) >
            BigInt.from(_maxGrantMicros) ||
        binding.remainingMicros <= 0 ||
        binding.remainingMicros > _maxGrantMicros ||
        access.authority.expiresAt.microsecondsSinceEpoch >
            binding.expiresMicros) {
      return null;
    }
    // Never open a connection, accept a key or begin/commit the protected
    // transaction. The future gate owns these and its native clock/witness.
    if (db.autocommit ||
        db.select('PRAGMA cipher_status').single['cipher_status'] != '1' ||
        db.select('PRAGMA foreign_keys').single['foreign_keys'] != 1 ||
        db.select('PRAGMA read_uncommitted').single['read_uncommitted'] != 0 ||
        db.select('PRAGMA ignore_check_constraints').single['ignore_check_constraints'] != 0 ||
        db.select('PRAGMA temp_store').single['temp_store'] != 2 ||
        db.select('PRAGMA journal_mode').single['journal_mode'] != 'delete') {
      return null;
    }
    // The existing ProfileStore opens one main database, with no attached
    // schemas or shadow TEMP tables. Reject such a connection here too.
    final schemas = db.select('PRAGMA database_list');
    final mainFile = schemas.where((row) => row['name'] == 'main').single['file'];
    if (mainFile is! String ||
        mainFile.isEmpty ||
        schemas.any((row) => row['name'] != 'main' && row['name'] != 'temp') ||
        db.select('SELECT 1 FROM temp.sqlite_master').isNotEmpty) {
      return null;
    }
    final scope = manifest.scope;
    final row = db.select(
      '''
      SELECT b.revision,b.grant_session,b.request,b.lock_epoch,b.issued,b.expires,
             b.continuity,g.boot,g.remaining,g.last_utc
      FROM main.offline_binding b JOIN main.grant_state g ON g.id=b.id
      WHERE b.id=1 AND b.origin=? AND b.membership=? AND g.tenant=?
        AND g.company=? AND g.account=? AND g.device=?
      ''',
      [
        scope.origin,
        scope.membership,
        scope.tenant,
        scope.company,
        scope.user,
        scope.device,
      ],
    ).single;
    final witness = row['continuity'];
    final lastUtc = row['last_utc'];
    if (witness is! String ||
        !_digest(witness) ||
        sha256.convert(ascii.encode(witness)).toString() != binding.witnessHash ||
        row['revision'] != binding.revision ||
        row['grant_session'] != binding.session ||
        row['request'] != binding.request ||
        row['lock_epoch'] != binding.lockEpoch ||
        row['issued'] != binding.issuedMicros ||
        row['expires'] != binding.expiresMicros ||
        row['boot'] != binding.boot ||
        row['remaining'] != binding.remainingMicros ||
        lastUtc is! int ||
        lastUtc > access.now.microsecondsSinceEpoch) {
      return null;
    }
    return (access: access, binding: binding);
  } catch (_) {
    return null;
  }
}

bool _sameStorageSample(_StorageSample before, _StorageSample? after) =>
    after != null &&
    !after.access.now.isBefore(before.access.now) &&
    after.access.authority.currentGrantRevision ==
        before.access.authority.currentGrantRevision &&
    after.access.authority.expiresAt == before.access.authority.expiresAt &&
    after.binding == before.binding;

const _manifestTable = '''
CREATE TABLE offline_package_manifest (
  generation TEXT NOT NULL PRIMARY KEY CHECK(length(generation)=36),
  manifest_digest TEXT NOT NULL CHECK(length(manifest_digest)=64 AND manifest_digest NOT GLOB '*[^0-9a-f]*'),
  identity_json TEXT NOT NULL CHECK(length(identity_json) BETWEEN 1 AND 65536),
  object_count INTEGER NOT NULL CHECK(object_count BETWEEN 3 AND 34),
  expected_bytes INTEGER NOT NULL CHECK(expected_bytes BETWEEN 3 AND 16777216),
  UNIQUE(generation,manifest_digest)
) STRICT''';
const _objectTable = '''
CREATE TABLE offline_package_object (
  generation TEXT NOT NULL,
  manifest_digest TEXT NOT NULL,
  object_key TEXT NOT NULL CHECK(length(object_key) BETWEEN 1 AND 45),
  bytes BLOB NOT NULL CHECK(length(bytes) BETWEEN 1 AND 4194304),
  PRIMARY KEY(generation,object_key),
  FOREIGN KEY(generation,manifest_digest)
    REFERENCES offline_package_manifest(generation,manifest_digest)
    ON UPDATE RESTRICT ON DELETE RESTRICT
) STRICT''';
const _commitTable = '''
CREATE TABLE offline_package_commit (
  generation TEXT NOT NULL PRIMARY KEY,
  manifest_digest TEXT NOT NULL,
  FOREIGN KEY(generation,manifest_digest)
    REFERENCES offline_package_manifest(generation,manifest_digest)
    ON UPDATE RESTRICT ON DELETE RESTRICT
) STRICT''';
const _noLateObject = '''
CREATE TRIGGER offline_package_object_no_late_insert
BEFORE INSERT ON offline_package_object
WHEN EXISTS(SELECT 1 FROM offline_package_commit WHERE generation=NEW.generation)
BEGIN SELECT RAISE(ABORT, 'committed package'); END''';

const _packageTables = {
  'offline_package_manifest': _manifestTable,
  'offline_package_object': _objectTable,
  'offline_package_commit': _commitTable,
};

String _immutableTrigger(String table, String action) =>
    // Only the three fixed internal table names and two literal actions.
    "CREATE TRIGGER ${table}_no_${action.toLowerCase()} "
    'BEFORE $action ON $table '
    "BEGIN SELECT RAISE(ABORT, 'immutable package'); END";

String _noReplaceTrigger(String table) {
  // REPLACE can bypass a DELETE trigger when recursive_triggers is off.
  // Reject the duplicate insertion before conflict handling instead.
  final key = table == 'offline_package_object'
      ? 'generation=NEW.generation AND object_key=NEW.object_key'
      : 'generation=NEW.generation';
  return "CREATE TRIGGER ${table}_no_replace "
      'BEFORE INSERT ON $table WHEN EXISTS('
      'SELECT 1 FROM $table WHERE $key) '
      "BEGIN SELECT RAISE(ABORT, 'immutable package'); END";
}

Map<String, (String, String, String)> get _packageDefinitions => {
  for (final table in _packageTables.entries)
    table.key: ('table', table.key, table.value),
  for (final table in _packageTables.keys)
    for (final action in ['UPDATE', 'DELETE'])
      '${table}_no_${action.toLowerCase()}': (
        'trigger',
        table,
        _immutableTrigger(table, action),
      ),
  for (final table in _packageTables.keys)
    '${table}_no_replace': ('trigger', table, _noReplaceTrigger(table)),
  'offline_package_object_no_late_insert': (
    'trigger',
    'offline_package_object',
    _noLateObject,
  ),
};

String _packageSql(String sql) =>
    sql.replaceAll(RegExp(r'\s+'), ' ').trim();

bool _packageSchema(Database db, {required bool create}) {
  final expected = _packageDefinitions;
  // Include unexpected triggers or explicit indexes on these exact tables;
  // SQLite's implicit primary/unique indexes have no SQL and are checked by
  // the exact table definitions instead.
  final rows = db.select('''
    SELECT name,type,tbl_name,sql FROM main.sqlite_master
    WHERE name COLLATE NOCASE IN (
      'offline_package_manifest','offline_package_object','offline_package_commit',
      'offline_package_manifest_no_update','offline_package_manifest_no_delete',
      'offline_package_object_no_update','offline_package_object_no_delete',
      'offline_package_commit_no_update','offline_package_commit_no_delete',
      'offline_package_manifest_no_replace','offline_package_object_no_replace',
      'offline_package_commit_no_replace','offline_package_object_no_late_insert')
    OR (tbl_name COLLATE NOCASE IN (
      'offline_package_manifest','offline_package_object','offline_package_commit')
      AND (type='trigger' OR (type='index' AND sql IS NOT NULL)))
  ''');
  if (rows.isEmpty) {
    if (!create) return false;
    for (final definition in expected.values) {
      db.execute(definition.$3);
    }
    return _packageSchema(db, create: false);
  }
  if (rows.length != expected.length) _storageInvalid();
  for (final row in rows) {
    final definition = expected[row['name']];
    final sql = row['sql'];
    if (definition == null ||
        row['type'] != definition.$1 ||
        row['tbl_name'] != definition.$2 ||
        sql is! String ||
        _packageSql(sql) != _packageSql(definition.$3)) {
      _storageInvalid();
    }
  }
  if (db.select('PRAGMA foreign_key_check(offline_package_object)').isNotEmpty ||
      db.select('PRAGMA foreign_key_check(offline_package_commit)').isNotEmpty) {
    _storageInvalid();
  }
  return true;
}

int _expectedBytes(OfflineOrderManifest manifest) =>
    manifest._expected.values.fold(0, (sum, reference) => sum + reference.size);

Map<String, Uint8List> _copyExactObjects(
  OfflineOrderManifest manifest,
  List<OfflinePackageObject> objects,
) {
  final expected = manifest._expected;
  if (objects.length != expected.length) _storageInvalid();
  final copies = <String, Uint8List>{};
  for (final object in objects) {
    final reference = expected.remove(object.key);
    if (reference == null ||
        object.generation != manifest.generation ||
        object.manifestDigest != manifest.digest ||
        object.bytes.length != reference.size) {
      _storageInvalid();
    }
    // Copy only after the manifest's strict per-object and aggregate bounds.
    final copy = Uint8List.fromList(object.bytes);
    if (sha256.convert(copy).toString() != reference.digest) _storageInvalid();
    copies[object.key] = copy;
  }
  if (expected.isNotEmpty) _storageInvalid();
  return copies;
}

OfflinePackageReadback _storedReadback(
  Database db,
  OfflineOrderManifest manifest,
) {
  final arguments = [manifest.generation, manifest.digest];
  final expected = manifest._expected;
  if (manifest._identity.length > _identityLimit) _storageInvalid();
  final header = db.select(
    '''
    SELECT object_count,expected_bytes FROM offline_package_manifest
    WHERE generation=? AND manifest_digest=? AND length(identity_json)<=?
    ''',
    [...arguments, _identityLimit],
  ).single;
  if (header['object_count'] != expected.length ||
      header['expected_bytes'] != _expectedBytes(manifest) ||
      db.select(
        '''
        SELECT identity_json FROM offline_package_manifest
        WHERE generation=? AND manifest_digest=? AND length(identity_json)<=?
        ''',
        [...arguments, _identityLimit],
      ).single['identity_json'] != manifest._identity ||
      db.select(
        'SELECT 1 FROM offline_package_commit WHERE generation=? AND manifest_digest=?',
        arguments,
      ).length != 1) {
    _storageInvalid();
  }
  // Inspect lengths and the whole row count before fetching any BLOB. A
  // damaged or extra object may not expand the bounded readback.
  if (db.select(
        'SELECT count(*) AS n FROM offline_package_object WHERE generation=?',
        [manifest.generation],
      ).single['n'] != expected.length) {
    _storageInvalid();
  }
  final metadata = db.select(
    '''
    SELECT object_key,length(bytes) AS size FROM offline_package_object
    WHERE generation=? AND manifest_digest=? AND length(object_key)<=45
    ''',
    arguments,
  );
  if (metadata.length != expected.length) _storageInvalid();
  for (final row in metadata) {
    final key = row['object_key'];
    final reference = expected[key];
    if (reference == null || row['size'] != reference.size) _storageInvalid();
  }
  return OfflinePackageReadback(
    commit: (generation: manifest.generation, manifestDigest: manifest.digest),
    objects: [
      for (final entry in expected.entries)
        OfflinePackageObject(
          generation: manifest.generation,
          manifestDigest: manifest.digest,
          key: entry.key,
          bytes: _storedBytes(db, manifest, entry.key, entry.value.size),
        ),
    ],
  );
}

Uint8List _storedBytes(
  Database db,
  OfflineOrderManifest manifest,
  String key,
  int size,
) {
  final value = db.select(
    '''
    SELECT bytes FROM offline_package_object
    WHERE generation=? AND manifest_digest=? AND object_key=? AND length(bytes)=?
    ''',
    [manifest.generation, manifest.digest, key, size],
  ).single['bytes'];
  if (value is! Uint8List || value.length != size) _storageInvalid();
  return Uint8List.fromList(value);
}

bool _sameBytes(Uint8List a, Uint8List b) {
  if (a.length != b.length) return false;
  for (var i = 0; i < a.length; i++) {
    if (a[i] != b[i]) return false;
  }
  return true;
}

/// Internal storage seam, not a protected-profile entrypoint. The caller
/// must already own the secure profile/assignment gate and its SQLCipher
/// writer transaction. The synchronous observations come from that gate.
/// This function neither opens a connection nor returns a completion or an
/// authority. Only the caller's eventual outer COMMIT makes a marker durable.
void stageOfflineOrderPackage({
  required Database db,
  required OfflineOrderManifest manifest,
  required List<OfflinePackageObject> objects,
  required OfflinePackageAuthority? Function() currentAuthority,
  required DateTime Function() trustedNow,
  required OfflinePackageStoreEvidence? Function() currentBinding,
}) {
  try {
    final before = _storageSample(
      db, manifest, currentAuthority, trustedNow, currentBinding,
    );
    // A newer grant does not authorize staging an older generation. An
    // explicitly permitted old, already committed generation can be inspected.
    if (before == null ||
        before.access.authority.currentGrantRevision !=
            manifest.downloadGrantRevision ||
        manifest._identity.length > _identityLimit) {
      _storageInvalid();
    }
    final copies = _copyExactObjects(manifest, objects);
    _stagingConnections[db] = true;
    db.execute('SAVEPOINT offline_package_stage');
    try {
      _packageSchema(db, create: true);
      final exists = db.select(
        'SELECT 1 FROM offline_package_manifest WHERE generation=?',
        [manifest.generation],
      ).isNotEmpty;
      if (!exists) {
        final count = db.select(
          'SELECT count(*) AS n FROM offline_package_manifest',
        ).single['n'] as int;
        final used = db.select(
          'SELECT coalesce(sum(length(bytes)),0) AS n FROM offline_package_object',
        ).single['n'] as int;
        if (count >= _retainedGenerations ||
            used + _expectedBytes(manifest) > _retainedBytes) {
          _storageInvalid();
        }
        db.execute(
          'INSERT INTO offline_package_manifest VALUES(?,?,?,?,?)',
          [
            manifest.generation, manifest.digest, manifest._identity,
            copies.length, _expectedBytes(manifest),
          ],
        );
        for (final object in copies.entries) {
          db.execute(
            'INSERT INTO offline_package_object VALUES(?,?,?,?)',
            [manifest.generation, manifest.digest, object.key, object.value],
          );
        }
        db.execute(
          'INSERT INTO offline_package_commit VALUES(?,?)',
          [manifest.generation, manifest.digest],
        );
      }
      // Exact replay is read-only. Verify the actual stored rows and bytes
      // even for the new marker, before releasing the inner savepoint.
      final actual = _storedReadback(db, manifest);
      if (!_complete(manifest, actual) ||
          actual.objects.any((object) =>
              !_sameBytes(object.bytes, copies[object.key]!))) {
        _storageInvalid();
      }
      if (!_sameStorageSample(
        before,
        _storageSample(
          db, manifest, currentAuthority, trustedNow, currentBinding,
        ),
      )) {
        _storageInvalid();
      }
      db.execute('RELEASE offline_package_stage');
    } catch (_) {
      db.execute('ROLLBACK TO offline_package_stage');
      db.execute('RELEASE offline_package_stage');
      rethrow;
    }
  } catch (_) {
    // No database, byte, path, key or underlying exception escapes. The
    // caller must roll back its outer transaction on any failure.
    _storageInvalid();
  }
}

/// Call only in a NEW protected transaction after an earlier outer staging
/// COMMIT, never from that staging transaction. This observes the committed
/// package identity/contents, not a reusable grant; the caller must complete
/// its existing protected transaction and final native checks before use.
/// No payload or alternate generation is returned.
OfflinePackageStatus inspectStoredOfflineOrderPackage({
  required Database db,
  required OfflineOrderManifest manifest,
  required OfflinePackageAuthority? Function() currentAuthority,
  required DateTime Function() trustedNow,
  required OfflinePackageStoreEvidence? Function() currentBinding,
}) => _observeStored(
  db, manifest, currentAuthority, trustedNow, currentBinding,
  checkMetadata: false,
).bytes;

enum OfflinePackageMetadataState {
  unavailable,
  incomplete,
  uninterpretable,
  interpretable,
}

/// Technical observation only. No payload or permission to use the package.
/// Only a successful V1 assessment identifies a generation.
typedef OfflinePackageAssessment = ({
  OfflinePackageMetadataState state,
  String? generation,
  String? manifestDigest,
});

/// Same caller-owned protected transaction and final native checks as
/// [inspectStoredOfflineOrderPackage]. Never combine two independent reads.
OfflinePackageAssessment assessStoredOfflineOrderMetadata({
  required Database db,
  required OfflineOrderManifest manifest,
  required OfflinePackageAuthority? Function() currentAuthority,
  required DateTime Function() trustedNow,
  required OfflinePackageStoreEvidence? Function() currentBinding,
}) {
  final result = _observeStored(
    db, manifest, currentAuthority, trustedNow, currentBinding,
    checkMetadata: true,
  );
  final state = switch (result.bytes.state) {
    OfflinePackageState.unavailable => OfflinePackageMetadataState.unavailable,
    OfflinePackageState.incomplete => OfflinePackageMetadataState.incomplete,
    OfflinePackageState.complete => result.decoded
        ? OfflinePackageMetadataState.interpretable
        : OfflinePackageMetadataState.uninterpretable,
  };
  return (
    state: state,
    generation: result.decoded ? result.bytes.generation : null,
    manifestDigest: result.decoded ? result.bytes.manifestDigest : null,
  );
}

({OfflinePackageStatus bytes, bool decoded}) _observeStored(
  Database db,
  OfflineOrderManifest manifest,
  OfflinePackageAuthority? Function() currentAuthority,
  DateTime Function() trustedNow,
  OfflinePackageStoreEvidence? Function() currentBinding, {
  required bool checkMetadata,
}) {
  const unavailable = (
    bytes: OfflinePackageStatus._(OfflinePackageState.unavailable),
    decoded: false,
  );
  const incomplete = (
    bytes: OfflinePackageStatus._(OfflinePackageState.incomplete),
    decoded: false,
  );
  if (_stagingConnections[db] == true) return unavailable;
  final before = _storageSample(
    db, manifest, currentAuthority, trustedNow, currentBinding,
  );
  if (before == null) return unavailable;
  var complete = false;
  var decoded = false;
  try {
    if (_packageSchema(db, create: false)) {
      final stored = _storedReadback(db, manifest);
      complete = _complete(manifest, stored);
      if (complete && checkMetadata) {
        // Private copies from this readback only. No callback between the
        // complete object/commit check and the synchronous V1 decoder.
        decodeOfflineOrderMetadata(
          manifest: manifest,
          orderBytes: stored.objects.singleWhere((o) => o.key == 'order').bytes,
          checklistBytes: stored.objects.singleWhere((o) => o.key == 'checklist').bytes,
        );
        decoded = true;
      }
    }
  } catch (_) {
    // A decoder failure leaves byte completeness intact. All outcomes still
    // require the final authority, clock and binding sample below.
  }
  if (!_sameStorageSample(
    before,
    _storageSample(
      db, manifest, currentAuthority, trustedNow, currentBinding,
    ),
  )) {
    return unavailable;
  }
  if (!complete) return incomplete;
  return (
    bytes: OfflinePackageStatus._(
      OfflinePackageState.complete,
      generation: manifest.generation,
      manifestDigest: manifest.digest,
    ),
    decoded: decoded,
  );
}
