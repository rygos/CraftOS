// Only for a disposable native test app. No production login or server call.
// The driver supplies a phase number, never key material.
import 'dart:io';

import 'package:craftos_mobile/offline/device_access.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter/widgets.dart';
import 'package:crypto/crypto.dart';

String _id(int n) => '00000000-0000-0000-0000-00000000000$n';
DeviceProfile _scope({int member = 4}) => (
  profile: (tenant: _id(1), company: _id(2), user: _id(3), device: _id(5)),
  membership: _id(member),
);
const _value = 'private-293-synthetic';
const _item = OfflineOperation('one', 2, OperationKind.report, _value);

void _expect(bool condition) {
  if (!condition) throw const OfflineUnavailable();
}

// Only a one-way digest of a disposable witness is retained between phases.
Future<void> _continuity(int phase, Directory dir) async {
  final device=OfflineDevice();
  final scope=_scope();
  final foreign=_scope(member:8);
  final own=File.fromUri(dir.uri.resolve('continuity-own-digest'));
  final other=File.fromUri(dir.uri.resolve('continuity-foreign-digest'));
  Future<String> digest(DeviceProfile p,{bool rotate=false}) async =>
      sha256.convert(await device.continuity(p,rotate:rotate)).toString();
  Future<void> absent(DeviceProfile p) async {
    try { await device.continuity(p); }
    on OfflineUnavailable { return; }
    throw const OfflineUnavailable();
  }
  switch (phase) {
    case 9:
      await device.invalidateContinuity(scope);
      await device.invalidateContinuity(foreign);
      await absent(scope);
      own.writeAsStringSync(await digest(scope,rotate:true),flush:true);
      other.writeAsStringSync(await digest(foreign,rotate:true),flush:true);
      _expect(own.readAsStringSync()!=other.readAsStringSync());
    case 10:
      _expect(await digest(scope)==own.readAsStringSync());
      _expect(await digest(foreign)==other.readAsStringSync());
    case 11:
      // Driver cancels the real device-credential prompt first.
      var opened=false;
      try { await device.withKey(scope,(_,_,_) async { opened=true; }); }
      on OfflineUnavailable { /* Expected explicitly cancelled prompt. */ }
      _expect(!opened);
      await device.invalidateContinuity(scope);
      await absent(scope);
      _expect(await digest(foreign)==other.readAsStringSync());
    case 12:
      await absent(scope);
      _expect(await digest(foreign)==other.readAsStringSync());
      await device.withKey(scope,(storage,key,_) async {
        final store=ProfileStore(storage);
        final now=await device.clock();
        final row=store.entries(scope.profile,key,()=>now).single;
        _expect(row.operation.payload==_item.payload && row.status==QueueStatus.pending);
        await absent(scope);
      });
      _expect(await digest(scope,rotate:true)!=own.readAsStringSync());
      await device.invalidateContinuity(scope);
      await device.invalidateContinuity(foreign);
  }
}

Future<void> _run(int phase, Directory dir) async {
  if (phase >= 9) return _continuity(phase,dir);

  final device = OfflineDevice();
  final scope = _scope(member: phase == 4 ? 8 : 4);
  final enroll = phase == 1 || phase == 2 || phase == 5;
  final refuse =
      phase == 1 || phase == 4 || phase == 5 || phase == 7 || phase == 8;
  final DeviceChallenge? challenge = enroll || phase == 3
      ? (
          session: _id(6),
          request: _id(enroll ? 7 : 9),
          revision: enroll ? 0 : 1,
        )
      : null;
  var entered = false;
  try {
    await device.withKey(
      scope,
      (storage, key, proof) async {
        entered = true;
        _expect(!refuse);
        if (challenge != null) {
          _expect(proof != null);
          File.fromUri(dir.uri.resolve('public-$phase'))
              .writeAsBytesSync(proof!.publicKey);
          File.fromUri(dir.uri.resolve('proof-$phase'))
              .writeAsBytesSync(proof.signature);
        }
        final store = ProfileStore(storage);
        final now = await device.clock();
        final before = File.fromUri(dir.uri.resolve('first-sample'));
        if (phase == 3) {
          final elapsed =
              now.uptime.inMicroseconds - int.parse(before.readAsStringSync());
          _expect(elapsed >= const Duration(seconds: 3).inMicroseconds);
        }
        if (phase == 2) {
          before.writeAsStringSync(
            now.uptime.inMicroseconds.toString(),
            flush: true,
          );
          _expect(storage.path.contains('/no_backup/'));
          // This is a synthetic fixture. These samples are not online authorization.
          store.create(
            profile: scope.profile,
            key: key,
            issued: now,
            validity: const Duration(hours: 72),
            sample: _value,
          );
          store.enqueue(scope.profile, key, () => now, _item);
        }
        if (phase == 6) {
          // A complete emulator boot changed the local continuity marker.
          try {
            store.entries(scope.profile, key, () => now);
          } on OfflineUnavailable {
            return;
          }
          throw StateError('Expected reauthorization');
        }
        final row = store.entries(scope.profile, key, () => now).single;
        _expect(
          row.status == QueueStatus.pending &&
              row.operation.payload == _item.payload &&
              row.operation.version == _item.version &&
              row.operation.id == _item.id,
        );
      },
      challenge: challenge,
      create: enroll,
    );
  } on OfflineUnavailable {
    if (refuse && !entered) return;
    rethrow;
  }
  _expect(!refuse && entered);
}

Future<void> main() async {
  final binding = WidgetsFlutterBinding.ensureInitialized();
  runApp(const SizedBox.shrink());
  await binding.waitUntilFirstFrameRasterized;
  final dir = Directory.fromUri(
    Directory.systemTemp.uri.resolve('craftos-device-probe/'),
  );
  if (!dir.existsSync()) dir.createSync();
  final command = File.fromUri(dir.uri.resolve('phase'));
  for (var i = 0; i < 1200 && !command.existsSync(); i++) {
    await Future<void>.delayed(const Duration(milliseconds: 100));
  }
  if (!command.existsSync()) return;
  final phase = int.tryParse(command.readAsStringSync().trim());
  command.deleteSync();
  if (phase == null || phase < 1 || phase > 12) return;
  var result = 'failed';
  try {
    await _run(phase, dir);
    result = 'passed';
  } catch (_) {
    // Never disclose the contents of a platform error.
  }
  final pending = File.fromUri(dir.uri.resolve('result'));
  pending.writeAsStringSync(result, flush: true);
  pending.renameSync(dir.uri.resolve('result-$phase').toFilePath());
}
