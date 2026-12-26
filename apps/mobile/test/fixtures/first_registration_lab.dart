// Test-only transaction peer. SQLCipher is real. The independent wrapping
// secret, local presence, native lifecycle and key protection are synthetic.
// No platform implementation or ability to reconstruct a key is installed.
import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data' show Uint8List;

import 'package:crypto/crypto.dart' show sha256;
import 'package:flutter/services.dart' show MethodCall, MethodChannel;
import 'package:flutter_test/flutter_test.dart';
import 'package:sqlite3/sqlite3.dart';

const firstUseChannel = MethodChannel('de.craftos/offline-device/v1');
const _identity = [
  'origin',
  'tenantId',
  'companyId',
  'userId',
  'membershipId',
  'sessionId',
  'deviceId',
  'requestId',
];
const _binding = [
  'keyDigest',
  'continuityDigest',
  'revision',
  'issuedUtc',
  'expiresUtc',
  'observedUtc',
  'boot',
  'utc',
  'uptime',
  'spent',
  'remaining',
];
const _spki = [
  0x30,
  0x59,
  0x30,
  0x13,
  0x06,
  0x07,
  0x2a,
  0x86,
  0x48,
  0xce,
  0x3d,
  0x02,
  0x01,
  0x06,
  0x08,
  0x2a,
  0x86,
  0x48,
  0xce,
  0x3d,
  0x03,
  0x01,
  0x07,
  0x03,
  0x42,
  0x00,
  0x04,
];

typedef _Bytes = ({Uint8List key, Uint8List signature});

final class FirstUseLab {
  FirstUseLab(this.directory, {this.live = false}) {
    _open(create: true);
  }

  final Directory directory;
  final bool live;
  final _random = Random.secure();
  // A pre-existing, independent test secret. Never derived from the
  // not-yet-provisioned profile, never written into the journal or logs.
  late final _labKey = Uint8List.fromList(
    List.generate(32, (_) => _random.nextInt(256)),
  );
  late Database _db;
  String get _path => '${directory.path}/lab.db';
  final calls = <String>[];
  bool supports = true;
  // Test stand-in for an affirmative, independent device provenance check.
  // Missing local files alone are never evidence that a profile is unused.
  bool provenUnused = true;
  bool occupied = false;
  bool get _available =>
      provenUnused &&
      !occupied &&
      !File.fromUri(directory.uri.resolve('offline.db')).existsSync();
  bool foreground = true;
  bool failAfterReserve = false;
  bool failAfterCommit = false;
  bool failAfterDispatch = false;
  final interrupted = <String>{};
  int creations = 0;
  String boot = 'test-boot';
  int wall = DateTime.utc(2031).microsecondsSinceEpoch, uptime = 1000;
  int samples = 0;
  String? hold;
  final entered = Completer<void>();
  final resume = Completer<void>();
  void Function(String, Map<String, Object?>)? alter;
  void Function(int)? beforeClock;

  void _open({required bool create}) {
    _db = sqlite3.open(
      _path,
      mode: create ? OpenMode.readWriteCreate : OpenMode.readWrite,
    );
    final hex = _labKey.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
    _db.execute('PRAGMA key = "x\'$hex\'"');
    _db.execute('PRAGMA temp_store = MEMORY');
    _db.execute('PRAGMA synchronous = FULL');
    if (create) {
      _db.execute(
        'CREATE TABLE attempt (scope TEXT PRIMARY KEY, identity TEXT NOT NULL, phase TEXT NOT NULL, evidence TEXT NOT NULL) STRICT',
      );
    }
    _db.select('SELECT count(*) FROM attempt');
    expect(_db.select('PRAGMA cipher_status').single['cipher_status'], '1');
  }

  void reopen() {
    _db.close();
    _open(create: false);
  }

  void install() {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(firstUseChannel, _handle);
  }

  void close() {
    if (!resume.isCompleted) resume.complete();
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(firstUseChannel, null);
    _db.close();
    _labKey.fillRange(0, _labKey.length, 0);
  }

  int get count =>
      _db.select('SELECT count(*) AS n FROM attempt').single['n'] as int;
  String? get phase => count == 0
      ? null
      : _db.select('SELECT phase FROM attempt').single['phase'] as String;
  String get _record =>
      _db.select('SELECT identity FROM attempt').single['identity'] as String;
  String get request => jsonDecode(_record)['requestId'] as String;
  Map<String, dynamic> get evidence => jsonDecode(
    _db.select('SELECT evidence FROM attempt').single['evidence'] as String,
  ) as Map<String, dynamic>;

  bool get privateEvidence {
    final raw = latin1.decode(File(_path).readAsBytesSync());
    final id = jsonDecode(_record) as Map;
    return !raw.contains('SQLite format 3') &&
        !raw.contains('CREATE TABLE') &&
        id.values.every((field) => !raw.contains(field as String)) &&
        id.keys.toSet().difference(_identity.toSet()).isEmpty &&
        evidence.keys.toSet().difference(_binding.toSet()).isEmpty;
  }

  void _transition(
    String scope,
    String identity,
    String from,
    String to,
    Map<String, Object?> fields,
  ) {
    _db.execute(
      'UPDATE attempt SET phase=?, evidence=? WHERE scope=? AND identity=? AND phase=?',
      [to, jsonEncode(fields), scope, identity, from],
    );
    if (_db.updatedRows != 1) throw StateError('request already consumed');
  }

  Future<_Bytes> _typedProof(Map<String, String> identity) async {
    if (!live) {
      // Unit fixtures test envelope validation. Only the opt-in Kestrel
      // scenario uses an actual signature and verifies it on the server.
      return (
        key: Uint8List.fromList([..._spki, ...List.filled(64, 1)]),
        signature: Uint8List.fromList([48, 6, 2, 1, 1, 2, 1, 1]),
      );
    }
    final signer = await Process.start(
      'python3',
      ['-I', '-B', 'test/fixtures/first_use_proof.py'],
      includeParentEnvironment: false,
      environment: {'PATH': Platform.environment['PATH']!},
    );
    final result = signer.stdout.transform(utf8.decoder).join();
    final drain = signer.stderr.drain<void>();
    signer.stdin.write(jsonEncode(identity));
    await signer.stdin.close();
    final status = await signer.exitCode;
    await drain;
    final reply = await result;
    if (status != 0) throw StateError('typed synthetic proof failed');
    final proof = jsonDecode(reply) as Map;
    return (
      key: base64Decode(proof['publicKey'] as String),
      signature: base64Decode(proof['signature'] as String),
    );
  }

  Future<Object?> _handle(MethodCall call) async {
    if (call.method == 'clock') {
      beforeClock?.call(++samples);
      return {'utc': wall, 'boot': boot, 'uptime': uptime};
    }
    if (call.method != 'firstRegistration') {
      calls.add('forbidden');
      throw StateError('No legacy key or queue access');
    }
    final data = Map<String, Object>.from(call.arguments as Map);
    final step = data.remove('step') as String;
    calls.add(step);
    if (data.remove('protocol') != 'personal-first-use-v1') {
      throw StateError('version');
    }
    if (step == 'probe') {
      if (data.isNotEmpty) throw StateError('identity before probe');
      return supports ? 'exclusive-protected-intent-v1' : null;
    }
    final id = {
      for (final field in _identity) field: data.remove(field) as String,
    };
    final identity = jsonEncode(id);
    // Session, candidate and request are inside the record, never part of
    // the unique owner key. A fresh login cannot get a second reservation.
    final scope = jsonEncode(
      _identity.take(5).map((field) => id[field]).toList(),
    );
    if (step == 'interrupt') {
      interrupted.add(identity);
      // Cancellation can overtake the reply to reserve. If no record can
      // be confirmed yet, protect the scope with a durable blocked record.
      // Never replace a prior attempt (including one from another session).
      _db.execute(
        "INSERT INTO attempt VALUES (?, ?, 'blocked', '{}') ON CONFLICT(scope) DO NOTHING",
        [scope, identity],
      );
      return null;
    }
    if (step == hold) {
      entered.complete();
      await resume.future;
    }
    void check() {
      if (!foreground || interrupted.contains(identity)) {
        throw StateError('interrupted');
      }
    }

    check();
    final response = Map<String, Object?>.from(call.arguments as Map);
    switch (step) {
      case 'vacancy':
        // Read only. The following exclusive insert must check again.
        if (data.isNotEmpty || !_available) {
          throw StateError('existing material');
        }
        final prior = _db.select('SELECT 1 FROM attempt WHERE scope=?', [
          scope,
        ]);
        response['ack'] = prior.isEmpty ? 'unused' : 'blocked';
      case 'reserve':
        if (data.isNotEmpty || !_available) {
          throw StateError('existing material');
        }
        _db.execute(
          "INSERT INTO attempt VALUES (?, ?, 'reserved', '{}') ON CONFLICT(scope) DO NOTHING",
          [scope, identity],
        );
        if (_db.updatedRows != 1) throw StateError('existing attempt');
        if (failAfterReserve) {
          throw StateError('lost reservation acknowledgement');
        }
        response['ack'] = 'reserved-unused';
      case 'presence':
        if (data.isNotEmpty) throw StateError('unexpected presence fields');
        _transition(scope, identity, 'reserved', 'confirmed', {});
        response['ack'] = 'confirmed';
      case 'create':
        if (data.length != 1 || data['revision'] != 0 || !_available) {
          throw StateError('occupied or renewal');
        }
        _transition(scope, identity, 'confirmed', 'provisioning', {});
        creations++;
        final proof = await _typedProof(id);
        check();
        final witness = sha256
            .convert(List.generate(32, (_) => _random.nextInt(256)))
            .toString();
        _transition(scope, identity, 'provisioning', 'created', {
          'keyDigest': sha256.convert(proof.key).toString(),
          'continuityDigest': witness,
        });
        response.addAll({
          'ack': 'created-once',
          'publicKey': proof.key,
          'signature': proof.signature,
          'continuityDigest': witness,
        });
      case 'dispatch':
        if (data.length != 2 ||
            !evidence.entries.every((e) => data[e.key] == e.value)) {
          throw StateError('key or continuity changed');
        }
        _transition(scope, identity, 'created', 'dispatched', data);
        if (failAfterDispatch) {
          throw StateError('lost dispatch marker acknowledgement');
        }
        response['ack'] = 'marked-once';
      case 'seal':
        if (data.length != _binding.length ||
            !_binding.every(data.containsKey) ||
            !evidence.entries.every((e) => data[e.key] == e.value) ||
            data['revision'] != 1 ||
            data['remaining'] != 0) {
          throw StateError('invalid sealed evidence');
        }
        _transition(scope, identity, 'dispatched', 'sealed', data);
        if (failAfterCommit) throw StateError('lost commit acknowledgement');
        response['ack'] = 'sealed';
      case 'inspect':
        if (data.isNotEmpty) throw StateError('read must not propose values');
        reopen();
        final row = _db.select(
          'SELECT * FROM attempt WHERE scope=? AND identity=? AND phase=?',
          [scope, identity, 'sealed'],
        ).single;
        response.addAll(
          jsonDecode(row['evidence'] as String) as Map<String, dynamic>,
        );
        response['ack'] = 'read-sealed';
      default:
        throw StateError('not a registration step');
    }
    alter?.call(step, response);
    return response;
  }
}
