import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/order_package.dart';
import 'package:crypto/crypto.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sqlite3/sqlite3.dart';

String id(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';
final now = DateTime.utc(2031, 2, 3, 10);
final expiration = now.add(const Duration(hours: 1));
final grantExpiration = now.add(const Duration(hours: 2));
final issued = now.subtract(const Duration(hours: 1));
final denied = throwsFormatException;
Uint8List bytes(String value) => Uint8List.fromList(utf8.encode(value));
OfflineContentReference reference(Uint8List data) =>
    (size: data.length, digest: sha256.convert(data).toString());

OfflineDownloadScope scope({
  String? branch, String? member, int appointment = 8, int assignment = 10,
}) => (
  origin: 'https://synthetic.invalid',
  tenant: id(1), company: id(2), user: id(3),
  membership: member ?? id(4), device: id(5),
  branch: branch ?? id(6), employee: id(7), employeeRevision: 2,
  appointment: id(appointment), allocationRevision: 3, team: id(9),
  assignment: id(assignment), assignmentRevision: 7, customer: id(11),
  project: id(12), projectRevision: 5, task: id(13),
  package: id(14), order: id(15), site: id(16),
);

final class Fixture {
  final directory = Directory.systemTemp.createTempSync('offline-package-test-');
  // Disposable fixture, not a production key or key provider.
  final key = Uint8List.fromList(List.generate(32, (i) => i + 1));
  final order = bytes('synthetic-package-order-heating');
  final checklist = bytes('synthetic-package-checklist');
  final document = bytes('synthetic-required-package-document');
  final witness = 'ab' * 32;
  late OfflinePackageStoreEvidence binding = evidence();

  File get file => File.fromUri(directory.uri.resolve('fixture.db'));

  OfflinePackageStoreEvidence evidence({
    int revision = 4,
    int lockEpoch = 0,
    String? session,
    String? request,
    String boot = 'synthetic-boot',
    String? witnessHash,
    int? issuedMicros,
    int? expiresMicros,
  }) => (
    session: session ?? id(51),
    request: request ?? id(52),
    revision: revision,
    lockEpoch: lockEpoch,
    boot: boot,
    witnessHash: witnessHash ?? sha256.convert(ascii.encode(witness)).toString(),
    issuedMicros: issuedMicros ?? issued.microsecondsSinceEpoch,
    expiresMicros: expiresMicros ?? grantExpiration.microsecondsSinceEpoch,
    remainingMicros: const Duration(hours: 2).inMicroseconds,
  );

  OfflineOrderManifest manifest({
    int generation = 20,
    int revision = 4,
    int checklistRevision = 3,
    List<OfflineRequiredDocument>? documents,
    OfflineDownloadScope? assignment,
  }) => OfflineOrderManifest(
    scope: assignment ?? scope(),
    generation: id(generation),
    downloadGrantRevision: revision,
    checklist: (
      list: id(21), revision: checklistRevision,
      template: id(22), templateRevision: 2,
    ),
    orderContent: reference(order),
    checklistContent: reference(checklist),
    documents: documents ?? [
      (
        document: id(30), versionId: id(31), version: 1,
        content: reference(document),
      ),
    ],
  );

  OfflinePackageObject item(
    OfflineOrderManifest m,
    String objectKey,
    Uint8List data, {
    String? generation,
  }) => OfflinePackageObject(
    generation: generation ?? m.generation,
    manifestDigest: m.digest,
    key: objectKey,
    bytes: data,
  );

  List<OfflinePackageObject> contents(OfflineOrderManifest m) => [
    item(m, 'order', order),
    item(m, 'checklist', checklist),
    item(m, OfflineOrderManifest.documentKey(id(30)), document),
  ];

  OfflinePackageAuthority authority(
    OfflineOrderManifest m, {
    int? revision,
    bool active = true,
    bool continuous = true,
    DateTime? expires,
    OfflineDownloadScope? assignment,
  }) => OfflinePackageAuthority(
    scope: assignment ?? m.scope,
    generation: m.generation,
    manifestDigest: m.digest,
    currentGrantRevision: revision ?? binding.revision,
    active: active,
    bootContinuous: continuous,
    expiresAt: expires ?? expiration,
  );

  Database open({Uint8List? supplied, bool create = false}) {
    final db = sqlite3.open(file.path, mode: create ? OpenMode.readWriteCreate : OpenMode.readWrite);
    try {
      final hex = (supplied ?? key).map((b) => b.toRadixString(16).padLeft(2,'0')).join();
      db.execute('PRAGMA key = "x\'$hex\'"');
      db.select('SELECT count(*) FROM sqlite_master');
      expect(db.select('PRAGMA cipher_status').single['cipher_status'], '1');
      expect(db.select('PRAGMA cipher_version').single['cipher_version'], '4.21.0 community');
      db.execute('PRAGMA foreign_keys=ON');
      db.execute('PRAGMA temp_store=MEMORY');
      return db;
    } catch (_) {
      db.close();
      rethrow;
    }
  }

  void initialize() {
    final db = open(create: true);
    try {
      initializeBinding(db);
    } finally {
      db.close();
    }
  }

  void initializeBinding(Database db) {
    db.execute('BEGIN IMMEDIATE');
    db.execute('''
      CREATE TABLE grant_state (
        id INTEGER PRIMARY KEY CHECK(id=1),
        tenant TEXT NOT NULL, company TEXT NOT NULL,
        account TEXT NOT NULL, device TEXT NOT NULL,
        boot TEXT NOT NULL, last_utc INTEGER NOT NULL,
        last_uptime INTEGER NOT NULL, remaining INTEGER NOT NULL
      ) STRICT
    ''');
    final p = scope();
    db.execute('INSERT INTO grant_state VALUES(1,?,?,?,?,?,?,?,?)', [
      p.tenant, p.company, p.user, p.device, binding.boot,
      now.microsecondsSinceEpoch, const Duration(hours: 1).inMicroseconds,
      binding.remainingMicros,
    ]);
    db.execute('''
      CREATE TABLE offline_binding (
        id INTEGER PRIMARY KEY CHECK(id=1),
        membership TEXT NOT NULL, origin TEXT NOT NULL,
        revision INTEGER NOT NULL, request TEXT NOT NULL,
        issued INTEGER NOT NULL, expires INTEGER NOT NULL,
        grant_session TEXT NOT NULL, lock_epoch INTEGER NOT NULL DEFAULT 0,
        intent_request TEXT, intent_session TEXT,
        intent_expected INTEGER, intent_epoch INTEGER,
        continuity TEXT NOT NULL, intent_witness TEXT
      ) STRICT
    ''');
    db.execute('''
      INSERT INTO offline_binding(id,membership,origin,revision,request,issued,
        expires,grant_session,lock_epoch,continuity)
      VALUES(1,?,?,?,?,?,?,?,?,?)
    ''', [
      p.membership, p.origin, binding.revision, binding.request,
      binding.issuedMicros, binding.expiresMicros, binding.session,
      binding.lockEpoch, witness,
    ]);
    // An unrelated synthetic pending record is never part of cache quota,
    // package completion or rollback.
    db.execute('''
      CREATE TABLE offline_queue (
        operation_id TEXT PRIMARY KEY NOT NULL, status TEXT NOT NULL,
        payload TEXT NOT NULL
      ) STRICT
    ''');
    db.execute('INSERT INTO offline_queue VALUES(?,?,?)', [
      id(99), 'pending', 'synthetic-unsent-operation',
    ]);
    db.execute('COMMIT');
  }

  /// Each transaction opens its own actual SQLCipher connection.
  T transaction<T>(T Function(Database db) action, {bool commit = true}) {
    final db = open();
    try {
      db.execute('BEGIN IMMEDIATE');
      final result = action(db);
      db.execute(commit ? 'COMMIT' : 'ROLLBACK');
      return result;
    } catch (_) {
      if (!db.autocommit) db.execute('ROLLBACK');
      rethrow;
    } finally {
      db.close();
    }
  }

  void stage(
    Database db, OfflineOrderManifest m, {
    List<OfflinePackageObject>? supplied,
    OfflinePackageAuthority? Function()? current,
    OfflinePackageStoreEvidence? Function()? observedBinding,
    DateTime Function()? clock,
  }) => stageOfflineOrderPackage(
    db: db, manifest: m, objects: supplied ?? contents(m),
    currentAuthority: current ?? () => authority(m),
    currentBinding: observedBinding ?? () => binding,
    trustedNow: clock ?? () => now,
  );

  OfflinePackageStatus inspect(
    Database db, OfflineOrderManifest m, {
    OfflinePackageAuthority? Function()? current,
    OfflinePackageStoreEvidence? Function()? observedBinding,
    DateTime Function()? clock,
  }) => inspectStoredOfflineOrderPackage(
    db: db, manifest: m,
    currentAuthority: current ?? () => authority(m),
    currentBinding: observedBinding ?? () => binding,
    trustedNow: clock ?? () => now,
  );

  int tables(Database db) => db.select('''
    SELECT count(*) AS n FROM sqlite_master
    WHERE type='table' AND name GLOB 'offline_package_*'
  ''').single['n'] as int;

  int count(Database db) =>
      db.select('SELECT count(*) AS n FROM offline_package_manifest').single['n'] as int;

  void unchangedPending(Database db) {
    final original = db.select('SELECT * FROM offline_queue').single;
    expect(original['operation_id'], id(99));
    expect(original['status'], 'pending');
    expect(original['payload'], 'synthetic-unsent-operation');
  }

  void replaceSyntheticGrant() {
    // Fixture-only change; the storage kernel itself cannot update any
    // grant or native witness state.
    final next = evidence(
      revision: 5, lockEpoch: 1, session: id(61), request: id(62),
    );
    transaction((db) {
      db.execute('''
        UPDATE offline_binding SET revision=?,lock_epoch=?,grant_session=?,request=?
      ''', [next.revision, next.lockEpoch, next.session, next.request]);
    });
    binding = next;
  }

  void close() {
    key.fillRange(0, key.length, 0);
    directory.deleteSync(recursive: true);
  }
}

void ready(OfflinePackageStatus result, OfflineOrderManifest manifest) {
  expect(result.state, OfflinePackageState.complete);
  expect(result.generation, manifest.generation);
  expect(result.manifestDigest, manifest.digest);
}

void notReady(OfflinePackageStatus result, OfflinePackageState state) {
  expect(result.state, state);
  expect(result.generation, isNull);
  expect(result.manifestDigest, isNull);
}

void main() {
  late Fixture f;
  setUp(() {
    f = Fixture();
    f.initialize();
  });
  tearDown(() => f.close());

  test('actual encrypted staging requires a different post-commit connection for readback', () {
    final m = f.manifest();
    final db = f.open();
    try {
      // No outer protected transaction: no write.
      expect(() => f.stage(db, m), denied);
      expect(f.tables(db), 0);
      db.execute('BEGIN IMMEDIATE');
      f.stage(db, m);
      notReady(f.inspect(db, m), OfflinePackageState.unavailable);
      db.execute('COMMIT');
      // Even reusing this connection in a new transaction is not evidence.
      db.execute('BEGIN IMMEDIATE');
      notReady(f.inspect(db, m), OfflinePackageState.unavailable);
      db.execute('COMMIT');
    } finally {
      db.close();
    }

    f.transaction((db) {
      ready(f.inspect(db, m), m);
      expect(f.count(db), 1);
      expect(db.select('SELECT count(*) AS n FROM offline_package_object').single['n'], 3);
      expect(db.select('SELECT count(*) AS n FROM offline_package_commit').single['n'], 1);
      f.unchangedPending(db);
    });

    final encoded = latin1.decode(f.file.readAsBytesSync());
    expect(encoded.startsWith('SQLite format 3'), isFalse);
    for (final data in [f.order, f.checklist, f.document]) {
      expect(encoded.contains(utf8.decode(data)), isFalse);
    }
    expect(encoded.contains(m.digest), isFalse);
    expect(() {
      final wrong = f.open(supplied: Uint8List(32));
      wrong.close();
    }, throwsA(isA<SqliteException>()));
    f.transaction((db) => ready(f.inspect(db, m), m));
  });

  test('independent stock SQLite cannot read the encrypted package schema', () async {
    final m = f.manifest();
    f.transaction((db) => f.stage(db, m));
    final result = await Process.run('python3', [
      '-I', '-c', '''
import sqlite3, sys
with sqlite3.connect(sys.argv[1] + "?mode=ro&immutable=1", uri=True) as db:
    assert not db.execute("PRAGMA cipher_version").fetchall()
    try:
        db.execute("SELECT count(*) FROM sqlite_master").fetchone()
    except sqlite3.DatabaseError as error:
        sys.exit(0 if error.sqlite_errorcode == sqlite3.SQLITE_NOTADB else 2)
    sys.exit(1)
''',
      f.file.uri.toString(),
    ]);
    expect(result.exitCode, 0);
    expect(result.stdout, isEmpty);
    f.transaction((db) => ready(f.inspect(db, m), m));
  }, skip: !Platform.isLinux);

  test('unencrypted or shadow-schema connections cannot stage or inspect packages', () {
    final m = f.manifest();
    final plain = sqlite3.openInMemory();
    try {
      plain.execute('PRAGMA foreign_keys=ON');
      plain.execute('PRAGMA temp_store=MEMORY');
      plain.execute('BEGIN IMMEDIATE');
      expect(() => f.stage(plain, m), denied);
      notReady(f.inspect(plain, m), OfflinePackageState.unavailable);
      expect(f.tables(plain), 0);
      plain.execute('ROLLBACK');
    } finally {
      plain.close();
    }
    final memory = sqlite3.openInMemory();
    try {
      final hex = f.key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      // An in-memory pager may not support SQLCipher key activation. Even
      // if the pragma succeeds, it is not persistent storage evidence.
      try {
        memory.execute('PRAGMA key = "x\'$hex\'"');
      } on SqliteException {
        // The negative fixture remains a nonpersistent connection.
      }
      memory.execute('PRAGMA foreign_keys=ON');
      memory.execute('PRAGMA temp_store=MEMORY');
      f.initializeBinding(memory);
      memory.execute('BEGIN IMMEDIATE');
      expect(memory.select('PRAGMA database_list').first['file'], isEmpty);
      expect(() => f.stage(memory, m), denied);
      notReady(f.inspect(memory, m), OfflinePackageState.unavailable);
      expect(f.tables(memory), 0);
      memory.execute('ROLLBACK');
    } finally {
      memory.close();
    }
    f.transaction((db) {
      db.execute('CREATE TEMP TABLE offline_package_manifest (generation TEXT)');
      expect(() => f.stage(db, m), denied);
      notReady(f.inspect(db, m), OfflinePackageState.unavailable);
      expect(f.tables(db), 0);
      db.execute('DROP TABLE temp.offline_package_manifest');
    });
    f.transaction((db) => f.stage(db, m));
    f.transaction((db) => ready(f.inspect(db, m), m));
  });

  test('outer rollback leaves no marker; incomplete/altered input never reserves a generation', () {
    final m = f.manifest();
    f.transaction((db) => f.stage(db, m), commit: false);
    f.transaction((db) {
      notReady(f.inspect(db, m), OfflinePackageState.incomplete);
      expect(f.tables(db), 0);
      final original = f.contents(m);
      for (final bad in [
        original.sublist(1),
        [...original, original.first],
        [original[0], original[0], original[2]],
        [
          original[0], original[1],
          f.item(m, 'document:foreign', f.document),
        ],
        [
          original[0], original[1],
          f.item(m, original[2].key, Uint8List(f.document.length)),
        ],
        [
          original[0], original[1],
          f.item(m, original[2].key, f.document, generation: id(90)),
        ],
      ]) {
        expect(() => f.stage(db, m, supplied: bad), denied);
        expect(f.tables(db), 0);
      }
      f.unchangedPending(db);
    });
    f.transaction((db) => f.stage(db, m));
    f.transaction((db) => ready(f.inspect(db, m), m));
  });

  test('exact replay consumes no quota; collision, quota and no fallback preserve old generation', () {
    final old = f.manifest();
    final next = f.manifest(generation: 25);
    final collision = f.manifest(checklistRevision: 9);
    f.transaction((db) => f.stage(db, old));
    f.transaction((db) => f.stage(db, old, supplied: f.contents(old).reversed.toList()));
    f.transaction((db) {
      expect(f.count(db), 1);
      expect(() => f.stage(db, collision), denied);
      expect(f.count(db), 1);
    });
    f.transaction((db) {
      ready(f.inspect(db, old), old);
      notReady(f.inspect(db, collision), OfflinePackageState.incomplete);
      notReady(f.inspect(db, next), OfflinePackageState.incomplete);
    });
    f.transaction((db) => f.stage(db, next));
    f.replaceSyntheticGrant();
    final third = f.manifest(generation: 26, revision: 5);
    final fourth = f.manifest(generation: 27, revision: 5);
    f.transaction((db) => f.stage(db, third), commit: false);
    f.transaction((db) {
      expect(f.count(db), 2);
      ready(f.inspect(db, old), old);
      ready(f.inspect(db, next), next);
      notReady(f.inspect(db, third), OfflinePackageState.incomplete);
      f.unchangedPending(db);
    });
    f.transaction((db) => f.stage(db, third));
    final damaged = f.contents(third);
    damaged.last = f.item(third, damaged.last.key, Uint8List(f.document.length));
    expect(() => f.transaction((db) => f.stage(db, third, supplied: damaged)), denied);
    f.transaction((db) {
      f.stage(db, third, supplied: f.contents(third).reversed.toList());
      expect(db.select('SELECT total_changes() AS n').single['n'], 0);
      expect(() => f.stage(db, fourth), denied);
      expect(f.count(db), 3);
    });
    f.transaction((db) {
      for (final m in [old, next, third]) {
        ready(f.inspect(db, m), m);
      }
      notReady(f.inspect(db, fourth), OfflinePackageState.incomplete);
      f.unchangedPending(db);
    });
  });

  test('three separate bookings retain exactly 48 MiB across reopen', () {
    const mib = 1024 * 1024;
    final block = Uint8List(4 * mib);
    final full = reference(block);
    final tail = Uint8List.sublistView(
      block, f.order.length + f.checklist.length,
    );
    final documents = [
      for (var i = 0; i < 4; i++)
        (document: id(30 + i), versionId: id(40 + i), version: 1,
         content: i == 3 ? reference(tail) : full),
    ];
    // One extra byte still fits the individual document, but not the package.
    expect(() => f.manifest(documents: [
      ...documents.take(3),
      (document: id(33), versionId: id(43), version: 1,
       content: reference(Uint8List.sublistView(block, 0, tail.length + 1))),
    ]), denied);
    final bookings = [
      for (var day = 0; day < 3; day++)
        f.manifest(
          generation: 60 + day, documents: documents,
          assignment: scope(appointment: 70 + day, assignment: 80 + day),
        ),
    ];
    for (final m in bookings) {
      f.transaction((db) => f.stage(db, m, supplied: [
        f.item(m, 'order', f.order),
        f.item(m, 'checklist', f.checklist),
        for (var i = 0; i < documents.length; i++)
          f.item(m, OfflineOrderManifest.documentKey(documents[i].document),
              i == 3 ? tail : block),
      ]));
    }
    final fourth = f.manifest(generation: 63);
    expect(() => f.transaction((db) => f.stage(db, fourth)), denied);
    f.transaction((db) {
      expect(f.count(db), 3);
      final sizes = db.select(
        'SELECT sum(length(bytes)) AS n FROM offline_package_object GROUP BY generation',
      );
      expect(sizes.map((row) => row['n']), List.filled(3, 16 * mib));
      for (final m in bookings) {
        ready(f.inspect(db, m), m);
      }
      notReady(f.inspect(db, fourth), OfflinePackageState.incomplete);
      f.unchangedPending(db);
    });
  }, timeout: const Timeout(Duration(minutes: 2)));

  test('incomplete stored objects count toward the byte limit before slot three', () {
    final old = f.manifest();
    final next = f.manifest(generation: 25);
    f.transaction((db) => f.stage(db, old));
    // An inconsistent, uncommitted generation in this disposable fixture
    // makes the byte check independent of the three-manifest count check.
    const block = 4 * 1024 * 1024;
    final size = f.contents(old).fold<int>(0, (sum, item) => sum + item.bytes.length);
    f.transaction((db) {
      db.execute('''
        INSERT INTO offline_package_manifest
        SELECT ?,manifest_digest,identity_json,object_count,expected_bytes
        FROM offline_package_manifest WHERE generation=?
      ''', [id(90), old.generation]);
      for (var i = 0; i < 12; i++) {
        db.execute('INSERT INTO offline_package_object VALUES(?,?,?,zeroblob(?))',
            [id(90), old.digest, 'partial-$i', i == 11 ? block - 2 * size + 1 : block]);
      }
    });
    expect(() => f.transaction((db) => f.stage(db, next)), denied);
    f.transaction((db) {
      expect(f.count(db), 2);
      expect(db.select('SELECT sum(length(bytes)) AS n FROM offline_package_object')
          .single['n'], 48 * 1024 * 1024 - size + 1);
      ready(f.inspect(db, old), old);
      notReady(f.inspect(db, next), OfflinePackageState.incomplete);
      f.unchangedPending(db);
    });
  });

  test('revocation, expiry, stale binding or wrong current scope deny before storage access', () {
    final m = f.manifest();
    f.transaction((db) {
      for (final permit in [
        null,
        f.authority(m, active: false),
        f.authority(m, continuous: false),
        f.authority(m, expires: now),
        f.authority(m, expires: grantExpiration.add(const Duration(microseconds: 1))),
        f.authority(m, revision: 3),
        f.authority(m, assignment: scope(branch: id(92))),
      ]) {
        expect(() => f.stage(db, m, current: () => permit), denied);
        notReady(f.inspect(db, m, current: () => permit), OfflinePackageState.unavailable);
        expect(f.tables(db), 0);
      }
      for (final stale in [
        f.evidence(revision: 3),
        f.evidence(lockEpoch: 99),
        f.evidence(session: id(90)),
        f.evidence(request: id(91)),
        f.evidence(boot: 'different-boot'),
        f.evidence(witnessHash: '0' * 64),
      ]) {
        expect(() => f.stage(db, m, observedBinding: () => stale), denied);
        notReady(f.inspect(db, m, observedBinding: () => stale), OfflinePackageState.unavailable);
      }
      final foreign = f.manifest(assignment: scope(member: id(93)));
      expect(() => f.stage(db, foreign), denied);
      expect(f.tables(db), 0);
      f.unchangedPending(db);
    });
    f.transaction((db) => f.stage(db, m));
    f.replaceSyntheticGrant();
    f.transaction((db) {
      notReady(
        f.inspect(db, m, current: () => f.authority(m, revision: 4)),
        OfflinePackageState.unavailable,
      );
      // A newer grant alone does not stage an earlier package. An explicit
      // exact current authority for that generation can still inspect it.
      ready(f.inspect(db, m), m);
      final olderNotStored = f.manifest(generation: 25);
      expect(() => f.stage(db, olderNotStored), denied);
      expect(f.count(db), 1);
      f.unchangedPending(db);
    });
    final current = f.manifest(generation: 25, revision: 5);
    f.transaction((db) => f.stage(db, current));
    f.transaction((db) {
      ready(f.inspect(db, m), m);
      ready(f.inspect(db, current), current);
    });
  });

  test('actual matching database binding with future issuance or excessive validity is not admitted', () {
    final m = f.manifest();
    final future = f.evidence(
      issuedMicros: now.add(const Duration(microseconds: 1)).microsecondsSinceEpoch,
    );
    final excessive = f.evidence(
      expiresMicros: issued.add(const Duration(hours: 720, microseconds: 1)).microsecondsSinceEpoch,
    );
    // The span also cannot wrap signed-64 arithmetic and become negative.
    final overflowSpan = f.evidence(
      issuedMicros: -9000000000000000000,
      expiresMicros: 9000000000000000000,
    );
    for (final invalid in [future, excessive, overflowSpan]) {
      // Only this disposable fixture changes the existing grant evidence.
      f.transaction((db) => db.execute(
        'UPDATE offline_binding SET issued=?,expires=?',
        [invalid.issuedMicros, invalid.expiresMicros],
      ));
      f.binding = invalid;
      f.transaction((db) {
        expect(() => f.stage(db, m), denied);
        notReady(f.inspect(db, m), OfflinePackageState.unavailable);
        expect(f.tables(db), 0);
        f.unchangedPending(db);
      });
    }
  });

  test('changed authority after staging rolls back new marker and objects; post-read expiry denies', () {
    final old = f.manifest();
    final next = f.manifest(generation: 25);
    f.transaction((db) => f.stage(db, old));
    f.transaction((db) {
      var reads = 0;
      // Deliberately commit the disposable outer transaction after the
      // rejected operation to verify the inner savepoint defense too.
      expect(() => f.stage(db, next, current: () =>
        f.authority(next, active: ++reads == 1)), denied);
      expect(reads, 2);
      expect(f.count(db), 1);
      expect(db.select('SELECT 1 FROM offline_package_object WHERE generation=?',
        [next.generation]), isEmpty);
      expect(db.select('SELECT 1 FROM offline_package_commit WHERE generation=?',
        [next.generation]), isEmpty);
      f.unchangedPending(db);
    });
    f.transaction((db) {
      ready(f.inspect(db, old), old);
      notReady(f.inspect(db, next), OfflinePackageState.incomplete);
      var times = 0;
      notReady(
        f.inspect(db, old, clock: () => ++times == 1 ? now : expiration),
        OfflinePackageState.unavailable,
      );
      expect(times, 2);
      var observations = 0;
      notReady(
        f.inspect(db, old, observedBinding: () =>
          ++observations == 1 ? f.binding : f.evidence(lockEpoch: 9)),
        OfflinePackageState.unavailable,
      );
      expect(observations, 2);
      ready(f.inspect(db, old), old);
    });
  });

  test('actual immutable markers and rows reject mutation; corrupt bytes/schema cannot become ready', () {
    final m = f.manifest();
    f.transaction((db) => f.stage(db, m));
    f.transaction((db) {
      expect(() => db.execute('DELETE FROM offline_package_commit'), throwsA(isA<SqliteException>()));
      expect(() => db.execute('UPDATE offline_package_manifest SET expected_bytes=3'), throwsA(isA<SqliteException>()));
      expect(() => db.execute('UPDATE offline_package_object SET bytes=?', [bytes('changed')]), throwsA(isA<SqliteException>()));
      expect(() => db.execute(
        'INSERT INTO offline_package_object VALUES(?,?,?,?)',
        [m.generation, m.digest, 'foreign', bytes('extra')],
      ), throwsA(isA<SqliteException>()));
      // SQLite REPLACE's implicit deletion is not guaranteed to run DELETE
      // triggers (recursive_triggers is explicitly disabled in this fixture).
      db.execute('PRAGMA recursive_triggers=OFF');
      expect(db.select('PRAGMA recursive_triggers').single['recursive_triggers'], 0);
      for (final statement in [
        'INSERT OR REPLACE INTO offline_package_manifest SELECT * FROM offline_package_manifest',
        'INSERT OR REPLACE INTO offline_package_object SELECT * FROM offline_package_object',
        'INSERT OR REPLACE INTO offline_package_commit SELECT * FROM offline_package_commit',
      ]) {
        expect(() => db.execute(statement), throwsA(isA<SqliteException>()));
      }
      ready(f.inspect(db, m), m);
      // Hostile disposable database mutation after explicitly bypassing its
      // own trigger. Reinstall the actual original definition. Readback must
      // still detect the changed bytes, not trust marker/schema alone.
      final definition = db.select(
        "SELECT sql FROM sqlite_master WHERE name='offline_package_object_no_update'",
      ).single['sql'] as String;
      db.execute('DROP TRIGGER offline_package_object_no_update');
      db.execute('UPDATE offline_package_object SET bytes=? WHERE object_key=?',
        [Uint8List(f.order.length), 'order']);
      db.execute(definition);
      notReady(f.inspect(db, m), OfflinePackageState.incomplete);
      expect(() => f.stage(db, m), denied);
      f.unchangedPending(db);
    });
    f.transaction((db) {
      // Restore real bytes only in this malicious fixture, then introduce an
      // unknown trigger to verify schema drift fails closed independently.
      final definition = db.select(
        "SELECT sql FROM sqlite_master WHERE name='offline_package_object_no_update'",
      ).single['sql'] as String;
      db.execute('DROP TRIGGER offline_package_object_no_update');
      db.execute('UPDATE offline_package_object SET bytes=? WHERE object_key=?',
        [f.order, 'order']);
      db.execute(definition);
      ready(f.inspect(db, m), m);
      db.execute('''
        CREATE TRIGGER synthetic_unexpected_package_trigger
        AFTER INSERT ON offline_package_manifest BEGIN SELECT 1; END
      ''');
      notReady(f.inspect(db, m), OfflinePackageState.incomplete);
      expect(() => f.stage(db, m), denied);
      f.unchangedPending(db);
    });
  });
}
