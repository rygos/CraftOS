import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:sqlite3/sqlite3.dart';

// QA target only. The host verifies this exact encrypted file with stock SQLite
// before discarding the disposable app container. No key leaves the process.
const _prefix = 'qa284-private-';
const _profile = (
  tenant: '${_prefix}tenant',
  company: '${_prefix}company',
  user: '${_prefix}user',
  device: '${_prefix}device',
);

OfflineClock _clock(int minute) => (
  utc: DateTime.utc(2031, 4, 17, 0, minute),
  boot: '${_prefix}boot',
  uptime: Duration(minutes: minute + 1),
);

void _check(bool condition) {
  if (!condition) throw const OfflineUnavailable();
}

void _denied(String Function() read) {
  try {
    read();
  } on OfflineUnavailable {
    return;
  }
  throw StateError('Unexpected access');
}

void _verifyCodec(File file, Uint8List key) {
  final db = sqlite3.open(file.path, mode: OpenMode.readOnly);
  try {
    _check(
      db.select('PRAGMA cipher_version').single['cipher_version'] ==
          '4.21.0 community',
    );
    final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
    db.execute('PRAGMA key = "x\'$hex\'"');
    _check(db.select('SELECT count(*) AS n FROM sample').single['n'] == 1);
    _check(db.select('PRAGMA cipher_status').single['cipher_status'] == '1');
  } finally {
    db.close();
  }
}

void main() {
  final dir = Directory.systemTemp.createTempSync('craftos-284-');
  final file = File.fromUri(dir.uri.resolve('offline.db'));
  final random = Random.secure();
  Uint8List fresh() =>
      Uint8List.fromList(List.generate(32, (_) => random.nextInt(256)));
  final key = fresh();
  final wrong = fresh();
  const sample = '${_prefix}sample';
  var stage = 'create';
  try {
    ProfileStore(dir).create(
      profile: _profile,
      key: key,
      issued: _clock(0),
      validity: const Duration(minutes: 30),
      sample: sample,
    );
    stage = 'codec';
    _verifyCodec(file, key);
    stage = 'file';
    final bytes = latin1.decode(file.readAsBytesSync());
    _check(bytes.isNotEmpty && !bytes.startsWith('SQLite format 3'));
    _check(!bytes.contains(_prefix) && !bytes.contains(latin1.decode(key)));

    String read(
      int minute, {
      OfflineProfile who = _profile,
      Uint8List? withKey,
    }) =>
        ProfileStore(dir)
            .read(profile: who, key: withKey ?? key, now: _clock(minute));
    stage = 'wrong-key';
    _denied(() => read(1, withKey: wrong));
    stage = 'foreign-profile';
    final (:tenant, :company, :user, :device) = _profile;
    for (final other in <OfflineProfile>[
      (tenant: 'other', company: company, user: user, device: device),
      (tenant: tenant, company: 'other', user: user, device: device),
      (tenant: tenant, company: company, user: 'other', device: device),
      (tenant: tenant, company: company, user: user, device: 'other'),
    ]) {
      _denied(() => read(1, who: other));
    }
    stage = 'reopen';
    _check(read(29) == sample);
    stage = 'expiry';
    _denied(() => read(30));
    _denied(() => read(1));
    stage = 'closed';
    _check(dir.listSync().single.path == file.path);
    stage = 'passed';
  } catch (_) {
    // Only a fixed stage label crosses the app boundary.
  } finally {
    key.fillRange(0, key.length, 0);
    wrong.fillRange(0, wrong.length, 0);
  }
  File.fromUri(dir.uri.resolve('stage.tmp'))
      .writeAsStringSync(stage, flush: true);
  File.fromUri(dir.uri.resolve('stage.tmp'))
      .renameSync(dir.uri.resolve('stage').toFilePath());
}
