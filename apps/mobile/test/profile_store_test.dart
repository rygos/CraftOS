import 'dart:convert';
import 'dart:io';
import 'dart:isolate';
import 'dart:math';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sqlite3/sqlite3.dart';

const profile = (tenant: 't1', company: 'c1', user: 'u1', device: 'd1');
const sample = 'synthetic-offline-marker-280';
const validity = Duration(hours: 6);
final issued = (
  utc: DateTime.utc(2031, 4, 17),
  boot: 'boot-A',
  uptime: const Duration(hours: 1),
);

OfflineClock after(Duration elapsed) => (
  utc: issued.utc.add(elapsed),
  boot: issued.boot,
  uptime: issued.uptime + elapsed,
);

Uint8List freshKey() {
  final random = Random.secure();
  return Uint8List.fromList(List.generate(32, (_) => random.nextInt(256)));
}

void main() {
  late Directory directory;
  late File file;
  late Uint8List key;
  final denied = throwsA(isA<OfflineUnavailable>());

  setUp(() {
    directory = Directory.systemTemp.createTempSync('craftos-profile-');
    file = File.fromUri(directory.uri.resolve('offline.db'));
    key = freshKey();
  });

  tearDown(() {
    key.fillRange(0, key.length, 0);
    directory.deleteSync(recursive: true);
  });

  void create({Duration ttl = validity}) => ProfileStore(directory).create(
    profile: profile,
    key: key,
    issued: issued,
    validity: ttl,
    sample: sample,
  );

  String read(
    OfflineClock clock, {
    OfflineProfile identity = profile,
    Uint8List? supplied,
  }) =>
      ProfileStore(directory)
          .read(profile: identity, key: supplied ?? key, now: clock);

  test('SQLCipher 4.21.0 writes a real encrypted file and reopens in a fresh isolate', () async {
    final probe = sqlite3.openInMemory();
    try {
      expect(
        probe.select('PRAGMA cipher_version').single['cipher_version'],
        '4.21.0 community',
      );
    } finally {
      probe.close();
    }
    create();
    final reopened = await Isolate.run(
      () => ProfileStore(
        directory,
      ).read(profile: profile, key: key, now: after(const Duration(hours: 1))),
    );
    expect(reopened, sample);
    expect(file.lengthSync(), greaterThan(0));
    final bytes = latin1.decode(file.readAsBytesSync());
    expect(bytes.startsWith('SQLite format 3'), isFalse);
    expect(bytes.contains(sample), isFalse);
    expect(bytes.contains(issued.boot), isFalse);
    expect(directory.listSync().map((e) => e.path), [file.path]);
  });

  test('live rollback journal contains no sample and disappears on close', () {
    create();
    final db = sqlite3.open(file.path, mode: OpenMode.readWrite);
    try {
      final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      try {
        db.execute('PRAGMA key = "x\'$hex\'"');
      } catch (_) {
        fail('Could not open the isolated journal fixture');
      }
      db.execute('BEGIN IMMEDIATE');
      db.execute('DELETE FROM sample');
      final journal = File('${file.path}-journal');
      expect(journal.lengthSync(), greaterThan(0));
      expect(
        latin1.decode(journal.readAsBytesSync()).contains(sample),
        isFalse,
      );
      db.execute('ROLLBACK');
    } finally {
      db.close();
    }
    expect(read(issued), sample);
    expect(directory.listSync().map((e) => e.path), [file.path]);
  });

  test('an existing plain SQLite file is never read as an offline profile or replaced', () {
    final plain = sqlite3.open(file.path);
    try {
      plain.execute('CREATE TABLE ordinary (id INTEGER)');
    } finally {
      plain.close();
    }
    final before = file.readAsBytesSync();
    expect(latin1.decode(before).startsWith('SQLite format 3'), isTrue);
    expect(() => read(issued), denied);
    expect(() => create(), denied);
    expect(file.readAsBytesSync(), before);
  });

  test('independent plain SQLite cannot read the schema', () async {
    create();
    final result = await Process.run('python3', [
      '-I',
      '-c',
      '''
import sqlite3, sys
with sqlite3.connect(sys.argv[1] + "?mode=ro&immutable=1", uri=True) as db:
    assert not db.execute("PRAGMA cipher_version").fetchall()
    try:
        db.execute("SELECT count(*) FROM sqlite_master").fetchone()
    except sqlite3.DatabaseError as error:
        sys.exit(0 if error.sqlite_errorcode == sqlite3.SQLITE_NOTADB else 2)
    sys.exit(1)
''',
      file.uri.toString(),
    ]);
    expect(result.exitCode, 0);
    expect(result.stdout, isEmpty);
    expect(result.stderr, isEmpty);
    expect(read(issued), sample);
  }, skip: !Platform.isLinux);

  test(
    'wrong key, missing key and all foreign profiles fail without overwriting',
    () {
      create();
      expect(() => read(issued, supplied: freshKey()), denied);
      expect(() => read(issued, supplied: Uint8List(0)), denied);
      for (final other in [
        (tenant: 't2', company: 'c1', user: 'u1', device: 'd1'),
        (tenant: 't1', company: 'c2', user: 'u1', device: 'd1'),
        (tenant: 't1', company: 'c1', user: 'u2', device: 'd1'),
        (tenant: 't1', company: 'c1', user: 'u1', device: 'd2'),
      ]) {
        expect(() => read(after(validity), identity: other), denied);
      }
      expect(() => create(), denied);
      expect(read(issued), sample);
    },
  );

  test('missing store, non-positive grant and untrusted profile strings never select a path', () {
    expect(() => read(issued), denied);
    expect(() => create(ttl: Duration.zero), denied);
    expect(() => create(ttl: const Duration(seconds: -1)), denied);
    expect(directory.listSync(), isEmpty);
    create();
    const other = (tenant: '../other', company: 'c1', user: 'u1', device: 'd1');
    expect(() => read(issued, identity: other), denied);
    expect(directory.listSync().map((e) => e.path), [file.path]);
  });

  test('exclusive expiry survives reopening and setting clocks back', () {
    create();
    expect(read(after(validity - const Duration(microseconds: 1))), sample);
    expect(() => read(after(validity)), denied);
    expect(() => read(issued), denied);
    expect(() => create(), denied);
  });

  test('configured shorter grant ends even with a frozen wall clock', () {
    const limit = Duration(minutes: 5);
    create(ttl: limit);
    final later = after(limit);
    expect(
      () => read((utc: issued.utc, boot: issued.boot, uptime: later.uptime)),
      denied,
    );
    expect(() => read(issued), denied);
  });

  test('neither clock can refund a previously consumed interval', () {
    create();
    final first = after(const Duration(hours: 4));
    expect(
      read((utc: first.utc, boot: issued.boot, uptime: issued.uptime)),
      sample,
    );
    expect(
      () => read((
        utc: first.utc,
        boot: issued.boot,
        uptime: issued.uptime + const Duration(hours: 2),
      )),
      denied,
    );
  });

  final hour = after(const Duration(hours: 1));
  for (final entry in <String, OfflineClock>{
    'wall rollback': (utc: issued.utc, boot: issued.boot, uptime: hour.uptime),
    'uptime rollback': (
      utc: hour.utc,
      boot: issued.boot,
      uptime: issued.uptime,
    ),
    'different boot': (utc: hour.utc, boot: 'boot-B', uptime: hour.uptime),
    'missing boot': (utc: hour.utc, boot: '', uptime: hour.uptime),
    'untrusted local clock': (
      utc: hour.utc.toLocal(),
      boot: issued.boot,
      uptime: hour.uptime,
    ),
  }.entries) {
    test('${entry.key} requires new authorization even after reopening', () {
      create();
      expect(read(hour), sample);
      expect(() => read(entry.value), denied);
      expect(() => read(hour), denied);
    });
  }
}
