import 'dart:math';

import 'package:craftos_mobile/offline/device_access.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter/foundation.dart' show listEquals;
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int value) => '00000000-0000-0000-0000-00000000000$value';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  const channel = MethodChannel('de.craftos/offline-device/v1');
  final messenger =
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
  final device = OfflineDevice();
  final DeviceProfile scope = (
    profile: (tenant: id(1), company: id(2), user: id(3), device: id(5)),
    membership: id(4),
  );
  final DeviceChallenge issue = (session: id(6), request: id(7), revision: 0);
  final unavailable = throwsA(isA<OfflineUnavailable>());
  tearDown(() => messenger.setMockMethodCallHandler(channel, null));

  test('No platform or boot evidence means no offline clock', () async {
    await expectLater(device.clock(), unavailable);
    for (final row in [
      {'utc': 1, 'uptime': 10},
      {'utc': 1, 'uptime': 10, 'boot': ''},
      {'utc': 1, 'uptime': -1, 'boot': 'a'},
      {'utc': 'local', 'uptime': 10, 'boot': 'a'},
    ]) {
      messenger.setMockMethodCallHandler(channel, (_) async => row);
      await expectLater(device.clock(), unavailable);
    }
  });

  test('Native clock preserves microseconds and local boot marker', () async {
    messenger.setMockMethodCallHandler(channel, (call) async {
      expect(call.method, 'clock');
      return {'utc': 1234567, 'uptime': 1000001, 'boot': 'test'};
    });
    final value = await device.clock();
    expect(value.utc.isUtc, isTrue);
    expect(value.utc.microsecondsSinceEpoch, 1234567);
    expect(value.uptime.inMicroseconds, 1000001);
    expect(value.boot, 'test');
  });

  test('Incomplete scope and implicit enrollment never prompt', () async {
    var calls = 0;
    messenger.setMockMethodCallHandler(channel, (_) async => calls++);
    await expectLater(
      device.withKey(scope, (_, _, _) async {}, create: true),
      unavailable,
    );
    await expectLater(
      device.withKey((
        profile: scope.profile,
        membership: id(0),
      ), (_, _, _) async {}),
      unavailable,
    );
    await expectLater(
      device.withKey(
        scope,
        (_, _, _) async {},
        create: true,
        challenge: (session: id(6), request: id(7), revision: 1),
      ),
      unavailable,
    );
    expect(calls, 0);
  });

  test(
    'No second attempt or fallback on key loss or invalid native response',
    () async {
      for (final result in [
        null,
        {'directory': '/test'},
        {'directory': '/test', 'key': Uint8List(31)},
      ]) {
        var calls = 0;
        messenger.setMockMethodCallHandler(channel, (call) async {
          calls++;
          expect(call.arguments['create'], isFalse);
          if (result == null) throw PlatformException(code: 'unavailable');
          return result;
        });
        var used = false;
        await expectLater(
          device.withKey(scope, (_, _, _) async {
            used = true;
          }),
          unavailable,
        );
        expect(calls, 1);
        expect(used, isFalse);
      }
    },
  );

  test(
    'Read-only Flutter responses still allow wiping the callback buffer',
    () async {
      final random = Random.secure();
      final bytes = Uint8List.fromList(
        List.generate(32, (_) => random.nextInt(256)),
      );
      messenger.setMockMessageHandler(channel.name, (_) async {
        return channel.codec.encodeSuccessEnvelope({
          'directory': '/test',
          'key': bytes,
        }).asUnmodifiableView();
      });
      late Uint8List captured;
      final completed = await device.withKey(scope, (dir, key, proof) async {
        captured = key;
        expect(listEquals(key, bytes), isTrue);
        return true;
      });
      expect(completed, isTrue);
      expect(captured.every((value) => value == 0), isTrue);
      await expectLater(
        device.withKey<void>(scope, (dir, key, proof) async {
          captured = key;
          throw StateError('cancelled');
        }),
        unavailable,
      );
      expect(captured.every((value) => value == 0), isTrue);
    },
  );

  test('Profile and proof are bound, callback key buffer is cleared', () async {
    final random = Random.secure();
    final material = Uint8List.fromList(
      List.generate(32, (_) => random.nextInt(256)),
    );
    messenger.setMockMethodCallHandler(channel, (call) async {
      expect(call.method, 'access');
      expect(call.arguments['profile'], [id(1), id(2), id(3), id(4), id(5)]);
      expect(call.arguments['challenge'], [id(6), id(7), 0]);
      expect(call.arguments['create'], isTrue);
      return {
        'directory': '/test',
        'key': material,
        'publicKey': Uint8List(91),
        'signature': Uint8List(71),
      };
    });
    late Uint8List captured;
    await device.withKey(
      scope,
      (directory, key, proof) async {
        captured = key;
        expect(directory.path, '/test');
        expect(listEquals(key, material), isTrue);
        expect(proof, isNotNull);
      },
      challenge: issue,
      create: true,
    );
    expect(captured.every((value) => value == 0), isTrue);
  });
}
