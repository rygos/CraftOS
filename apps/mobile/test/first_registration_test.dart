import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:craftos_mobile/auth/own_device_profiles_page.dart';
import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:crypto/crypto.dart' show sha256;
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'first_binding_fixture.dart';
import 'personal_session_test.dart' show Fixture, deviceReply, id;

const _channel = MethodChannel('de.craftos/offline-device/v1');
const _start = 'Dieses Gerät registrieren';
const _prepare = 'Gerätecode bestätigen';
const _confirm = 'Erstregistrierung bestätigen';
const _success = 'Bei der Einrichtung wurde die Registrierung auf diesem Gerät bestätigt.';

// Actual loopback TLS, Dart session and SQLCipher. Only the platform and the
// server's acceptance are synthetic. The durable fixture files contain no key,
// access token or proof. An occupied slot is never overwritten.
final class _Lab {
  _Lab(this.fixture, this.dir) {
    fixture.firstAuthorization = _post;
    fixture.devicesReply = deviceReply([], session: fixture.sessionNumber);
    if (accepted.existsSync()) _publish(accepted.readAsStringSync());
    messenger.setMockMethodCallHandler(_channel, _native);
  }

  final Fixture fixture;
  final Directory dir;
  final messenger = TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
  final secret = Uint8List.fromList(List.generate(32, (_) => Random.secure().nextInt(256)));
  final now = DateTime.utc(2026, 12, 1, 10);
  File file(String name) => File('${dir.path}/$name');
  File get marker => file('synthetic-first');
  File get accepted => file('synthetic-accepted');
  File get db => file('offline.db');
  int calls = 0;
  int prompts = 0;
  int accesses = 0;
  Uint8List? prepared;
  int posts = 0;
  bool lose = false;
  bool bootChange = false;
  String? fault;
  Completer<void>? waiting, release;
  String? device, requestId;
  Uint8List? binding;

  Future<Object?> _native(MethodCall call) async {
    calls++;
    if (call.method == 'clock') {
      return {
        'utc': now.microsecondsSinceEpoch,
        'uptime': 1000000,
        'boot': bootChange && db.existsSync() ? 'different' : 'same',
      };
    }
    if (call.method == 'invalidateContinuity') return true;
    if (call.method == 'rotateContinuity' || call.method == 'continuity') {
      return Uint8List(32);
    }
    final args = call.arguments as Map;
    final digest = firstBinding(args);
    if (call.method == 'discardFirst') {
      if (prepared != null && base64Encode(prepared!) == base64Encode(digest)) {
        prepared = null;
      }
      return null;
    }
    final ids = args['profile'] as List;
    final challenge = args['challenge'] as List;
    expect(args['create'], isTrue);
    expect(ids.take(4), [id(4), id(6), id(10), id(11)]);
    expect(challenge.first, id(fixture.sessionNumber));
    expect(challenge.last, 0);
    expect(args['firstOrigin'], sha256.convert(utf8.encode(fixture.origin.origin)).toString());
    device = ids.last as String;
    requestId = challenge[1] as String;
    expect(device, isNot(requestId));
    if (call.method == 'confirmFirst') {
      prompts++;
      if (fault == 'cancel') return false;
      if (fault == 'prompt') {
        waiting!.complete();
        await release!.future;
      }
      prepared = digest;
      return true;
    }
    expect(call.method, 'access');
    accesses++;
    expect(prepared, digest);
    prepared = null;
    if (marker.existsSync() || fault == 'expired') {
      throw PlatformException(code: 'blocked');
    }
    if (fault == 'write') throw PlatformException(code: 'storage');
    marker.createSync(exclusive: true);
    marker.writeAsBytesSync(digest, flush: true);
    binding = marker.readAsBytesSync();
    if (fault == 'stale') {
      binding = firstBinding({
        ...args, 'challenge': [id(7), requestId, 0],
      });
    }
    if (fault == 'damaged') binding![0] ^= 1;
    if (fault == 'version') {
      binding = firstBinding({
        ...args, 'challenge': [challenge.first, requestId, 1],
      });
    }
    if (fault == 'hold') {
      waiting!.complete();
      await release!.future;
    }
    return {
      'directory': dir.path,
      'key': secret,
      'publicKey': Uint8List(91),
      'signature': Uint8List(8),
      if (fault != 'missing') 'firstBinding': binding,
    };
  }

  Map<String, Object> _publish(String actualDevice) {
    final grant = {
      'deviceId': actualDevice, 'revision': 1,
      'recordedAt': now.toIso8601String(),
      'expiresAt': now.add(const Duration(hours: 72)).toIso8601String(),
      'state': 'active',
    };
    fixture.devicesReply = deviceReply([], session: fixture.sessionNumber)
      ..['devices'] = [grant];
    return grant;
  }

  Future<void> _post(HttpRequest request) async {
    posts++;
    file('synthetic-posts').writeAsStringSync('1', mode: FileMode.append, flush: true);
    expect(request.uri.path, endsWith('/$device/authorizations'));
    expect(marker.readAsBytesSync(), binding);
    expect(db.existsSync(), isFalse);
    final body = jsonDecode(await utf8.decoder.bind(request).join()) as Map;
    expect(body['requestId'], requestId);
    expect(body['revision'], 0);
    expect(body.keys.toSet(), {'requestId', 'revision', 'publicKey', 'signature'});
    accepted.createSync(exclusive: true);
    accepted.writeAsStringSync(device!, flush: true);
    final grant = _publish(device!);
    if (fault == 'late') {
      waiting!.complete();
      await release!.future;
    }
    if (lose) {
      final socket = await request.response.detachSocket(writeHeaders: false);
      socket.destroy();
      return;
    }
    try {
      request.response.write(jsonEncode({
        'scope': fixture.devicesReply!['scope'],
        'requestId': requestId,
        'serverTime': now.toIso8601String(),
        'grant': grant,
      }));
      await request.response.close();
    } on IOException {
      // The context-switch case deliberately closes the in-flight client.
      if (fault != 'late') rethrow;
    }
  }

  Future<void> close() async {
    if (release != null && !release!.isCompleted) release!.complete();
    messenger.setMockMethodCallHandler(_channel, null);
    secret.fillRange(0, secret.length, 0);
    await fixture.close();
  }
}

Future<OwnDeviceProfilePage> _page(PersonalOnlineSession owner) =>
    owner.ownDeviceProfiles(cancellation: OrderRequest());

Future<OwnDeviceProfilePage> _ready(PersonalOnlineSession owner) async {
  final original = await _page(owner);
  expect(await original.confirmFirstRegistration(), FirstRegistration.notSent);
  expect(await original.prepareFirstRegistration(), isTrue);
  expect(await original.confirmFirstRegistration(), FirstRegistration.notSent);
  await owner.tenants();
  await owner.companies(id(4));
  owner.selectCompany(id(6));
  final selected = await _page(owner);
  expect(selected.canFinishFirst, isTrue);
  return selected;
}

Future<PersonalOnlineSession> _login(_Lab lab) async {
  final owner = await lab.fixture.login();
  await owner.tenants();
  await owner.companies(id(4));
  owner.selectCompany(id(6));
  return owner;
}

Future<void> _run(Future<void> Function(_Lab) body) async {
  final fixture = await Fixture.create();
  final lab = _Lab(fixture, fixture.directory);
  try {
    await fixture.trusted(() => body(lab));
  } finally {
    await lab.close();
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('MainApp preview cancels, one explicit confirmation posts once', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(390, 844);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    final fixture = (await tester.runAsync(Fixture.create))!;
    final lab = _Lab(fixture, fixture.directory);
    final profileList = find.descendant(
      of: find.byType(OwnDeviceProfilesPage),
      matching: find.byType(ListView),
    );

    Future<void> wait(String text) async {
      final watch = Stopwatch()..start();
      while (find.text(text).evaluate().isEmpty) {
        if (watch.elapsed > const Duration(seconds: 10)) fail('Missing $text');
        // The empty page must have loaded before looking below the preview.
        if ((text == _prepare || text == _confirm) &&
            find.descendant(
              of: profileList,
              matching: find.text('Beim Laden keine Geräteprofile vorhanden.'),
            ).evaluate().isNotEmpty) {
          await tester.dragUntilVisible(
            find.descendant(of: profileList, matching: find.text(text)),
            profileList,
            const Offset(0, -160),
            maxIteration: 4,
          );
        }
        await tester.runAsync(() => Future<void>.delayed(const Duration(milliseconds: 20)));
        await tester.pump();
      }
      await tester.pumpAndSettle();
    }

    Future<void> press(String label) async {
      await wait(label);
      final target = find.text(label);
      await tester.ensureVisible(target);
      await tester.pumpAndSettle();
      await tester.runAsync(() async {
        await tester.tap(target);
        await tester.pump();
      });
    }

    VoidCallback confirmation(String label) => tester.widget<OutlinedButton>(
      find.widgetWithText(OutlinedButton, label),
    ).onPressed!;

    try {
      await fixture.trusted(() async {
        await tester.pumpWidget(MainApp(
          connection: () async => const SystemConnection.ready(),
          apiOrigin: fixture.origin,
        ));
        await tester.pump();
        await press('Persönlich anmelden');
        await tester.enterText(find.byType(TextField).at(0), 'synthetic');
        await tester.enterText(find.byType(TextField).at(1), 'synthetic-password');
        await press('Persönlich anmelden');
        await press('Nord');
        await press('Werkstatt');
        await press('Eigene Geräteprofile');
        await press('Geräteprofile laden');
        await press(_start);
        await wait(_prepare);
        final stale = confirmation(_prepare);
        await press('Abbrechen');
        stale();
        await tester.pumpAndSettle();
        expect(lab.posts, 0);
        expect(lab.calls, 0);
        expect(lab.marker.existsSync(), isFalse);
        await press(_start);
        lab.fault = 'prompt';
        lab.waiting = Completer<void>();
        lab.release = Completer<void>();
        await press(_prepare);
        expect(lab.waiting!.isCompleted, isTrue);
        tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
        await tester.pump();
        expect(find.text(_confirm), findsNothing);
        await tester.runAsync(() async {
          lab.release!.complete();
          await Future<void>.delayed(const Duration(milliseconds: 20));
          tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
          await tester.pump();
        });
        await press('Nord');
        await press('Werkstatt');
        await press('Geräteprofile laden');
        await wait(_confirm);
        expect(lab.prompts, 1);
        expect(lab.accesses, 0);
        expect(lab.posts, 0);
        expect(lab.marker.existsSync(), isFalse);
        final twice = confirmation(_confirm);
        await tester.ensureVisible(find.text(_confirm));
        await tester.pumpAndSettle();
        await tester.runAsync(() async {
          await tester.tap(find.text(_confirm));
          twice();
          await tester.pump();
        });
        await wait(_success);
        expect(lab.posts, 1);
        expect(lab.accesses, 1);
        expect(lab.db.existsSync(), isTrue);
        expect(find.text(_confirm), findsNothing);
        await press('Geräteprofile laden');
        await wait('Serverstand (UTC): 2026-12-01T10:00:00.000Z');
        expect(find.text(_start), findsNothing);
        expect(find.text(_success), findsNothing);
        expect(lab.posts, 1);
      });
    } finally {
      await tester.pumpWidget(const SizedBox.shrink());
      await tester.runAsync(lab.close);
    }
  });

  test('declined prompt and a later cancellation never reserve or send', () =>
    _run((lab) async {
      final owner = await _login(lab);
      try {
        lab.fault = 'cancel';
        final page = await _page(owner);
        expect(await page.prepareFirstRegistration(), isFalse);
        expect(await page.prepareFirstRegistration(), isFalse);
        expect(lab.prompts, 1);
        lab.fault = null;
        final next = await _ready(owner);
        owner.cancelFirstPreparation();
        expect(await next.confirmFirstRegistration(), FirstRegistration.notSent);
        expect(lab.accesses, 0);
        expect(lab.marker.existsSync(), isFalse);
        expect(lab.posts, 0);
      } finally {
        owner.invalidate();
      }
    }));

  for (final change in ['company', 'background', 'session', 'membership']) {
    test('no transferable confirmation after $change change', () =>
      _run((lab) async {
        final owner = await _login(lab);
        try {
          final original = await _page(owner);
          expect(await original.prepareFirstRegistration(), isTrue);
          if (change == 'background') owner.leaveForeground();
          if (change == 'session') {
            owner.invalidate();
            lab.fixture.sessionNumber = 9;
            lab.fixture.devicesReply = deviceReply([], session: 9);
            final fresh = await _login(lab);
            try {
              expect((await _page(fresh)).canFinishFirst, isFalse);
            } finally {
              fresh.invalidate();
            }
          } else {
            await owner.tenants();
            await owner.companies(id(4));
            if (change == 'company') owner.selectCompany(id(7));
            owner.selectCompany(id(6));
            if (change == 'membership') {
              lab.fixture.devicesReply = deviceReply([], membership: 12);
              await expectLater(_page(owner), throwsA(isA<PersonalSessionException>()));
            }
            final observed = await _page(owner);
            expect(observed.canFinishFirst, isFalse);
            expect(await observed.confirmFirstRegistration(), FirstRegistration.notSent);
          }
          expect(await original.confirmFirstRegistration(), FirstRegistration.notSent);
          expect(lab.marker.existsSync(), isFalse);
          expect(lab.accesses, 0);
          expect(lab.posts, 0);
        } finally {
          owner.invalidate();
        }
      }));
  }

  test('late prompt after a second interruption cannot restore consent', () =>
    _run((lab) async {
      final owner = await _login(lab);
      try {
        lab.fault = 'prompt';
        lab.waiting = Completer<void>();
        lab.release = Completer<void>();
        final page = await _page(owner);
        final pending = page.prepareFirstRegistration();
        await lab.waiting!.future.timeout(const Duration(seconds: 5));
        expect(await page.prepareFirstRegistration(), isFalse);
        owner.leaveForeground();
        await owner.tenants();
        owner.leaveForeground();
        lab.release!.complete();
        expect(await pending, isFalse);
        await owner.tenants();
        await owner.companies(id(4));
        owner.selectCompany(id(6));
        expect((await _page(owner)).canFinishFirst, isFalse);
        expect(lab.prompts, 1);
        expect(lab.accesses, 0);
        expect(lab.posts, 0);
      } finally {
        owner.invalidate();
      }
    }));

  for (final fault in ['missing', 'stale', 'damaged', 'version', 'write', 'expired']) {
    test('no issuance on $fault protected binding', () => _run((lab) async {
      lab.fault = fault;
      final owner = await _login(lab);
      try {
        final page = await _ready(owner);
        expect(await page.confirmFirstRegistration(), FirstRegistration.notSent);
        expect(page.canRegisterFirst, isFalse);
        expect(lab.posts, 0);
        expect(lab.db.existsSync(), isFalse);
      } finally {
        owner.invalidate();
      }
    }));
  }

  for (final fault in ['hold', 'late']) {
    test('new selection invalidates $fault callback', () => _run((lab) async {
      lab.fault = fault;
      lab.waiting = Completer<void>();
      lab.release = Completer<void>();
      final owner = await _login(lab);
      try {
        final page = await _ready(owner);
        final pending = page.confirmFirstRegistration();
        await lab.waiting!.future.timeout(const Duration(seconds: 5));
        expect(await page.confirmFirstRegistration(), FirstRegistration.notSent);
        owner.selectCompany(id(6));
        lab.release!.complete();
        expect(await pending, fault == 'hold'
            ? FirstRegistration.notSent : FirstRegistration.unconfirmed);
        expect(lab.posts, fault == 'hold' ? 0 : 1);
        expect(lab.db.existsSync(), isFalse);
      } finally {
        owner.invalidate();
      }
    }));
  }

  test('lost first response cannot install R1 or launch a second attempt', () =>
    _run((lab) async {
      lab.lose = true;
      final owner = await _login(lab);
      try {
        final page = await _ready(owner);
        expect(await page.confirmFirstRegistration(), FirstRegistration.unconfirmed);
        expect(lab.db.existsSync(), isFalse);
        expect((await _page(owner)).canRegisterFirst, isFalse);
        // Even if the server observation no longer contains the row, the
        // existing private reservation blocks the new request.
        lab.fixture.devicesReply = deviceReply([]);
        expect(await (await _ready(owner)).confirmFirstRegistration(), FirstRegistration.notSent);
        expect(lab.posts, 1);
        expect(lab.db.existsSync(), isFalse);
      } finally {
        owner.invalidate();
      }
    }));

  test('uncertain boot after commit cannot report local success', () =>
    _run((lab) async {
      lab.bootChange = true;
      final owner = await _login(lab);
      try {
        final page = await _ready(owner);
        expect(await page.confirmFirstRegistration(), FirstRegistration.unconfirmed);
        expect(lab.db.existsSync(), isTrue);
        expect(lab.posts, 1);
        expect((await _page(owner)).canRegisterFirst, isFalse);
      } finally {
        owner.invalidate();
      }
    }));

  test('pre-existing or newly observed row cannot enroll and leaves data intact',
      () => _run((lab) async {
    final owner = await _login(lab);
    try {
      final previous = await _ready(owner);
      lab.fixture.devicesReply = deviceReply([20]);
      final untouched = lab.file('synthetic-queue')..writeAsStringSync('queued');
      expect(await previous.confirmFirstRegistration(), FirstRegistration.notSent);
      final visible = await _page(owner);
      expect(visible.canRegisterFirst, isFalse);
      expect(await visible.confirmFirstRegistration(), FirstRegistration.notSent);
      expect(lab.posts, 0);
      expect(lab.accesses, 0);
      expect(untouched.readAsStringSync(), 'queued');
    } finally {
      owner.invalidate();
    }
  }));

  test('never open or mutate an existing file returned during setup',
      () => _run((lab) async {
    final owner = await _login(lab);
    try {
      lab.db.writeAsStringSync('untouched');
      final page = await _ready(owner);
      expect(await page.confirmFirstRegistration(), FirstRegistration.notSent);
      expect(lab.posts, 0);
      expect(lab.db.readAsStringSync(), 'untouched');
    } finally {
      owner.invalidate();
    }
  }));

  test('committed receipt is read back once, a different session cannot reuse it',
      () => _run((lab) async {
    final owner = await _login(lab);
    try {
      final page = await _ready(owner);
      expect(await page.confirmFirstRegistration(), FirstRegistration.confirmed);
      expect(lab.posts, 1);
    } finally {
      owner.invalidate();
    }
    final installed = lab.db.readAsBytesSync();
    final calls = lab.calls;
    lab.fixture.sessionNumber = 9;
    lab._publish(lab.accepted.readAsStringSync());
    final fresh = await _login(lab);
    try {
      final page = await _page(fresh);
      expect(page.count, 1);
      expect(await page.confirmFirstRegistration(), FirstRegistration.notSent);
      expect(lab.calls, calls);
      expect(lab.posts, 1);
      expect(lab.db.readAsBytesSync(), installed);
    } finally {
      fresh.invalidate();
    }
  }));

  // Run as two separate flutter test processes using one empty private temp
  // directory. No token, TLS material, platform key or grant is carried over.
  final phase = Platform.environment['CRAFTOS_FIRST_PHASE'];
  final path = Platform.environment['CRAFTOS_FIRST_DIRECTORY'];
  test('first registration cold start', () async {
    final root = Directory(path!);
    final port = File('$path/fixture-port');
    final process = File('$path/fixture-process');
    expect(['prompt', 'return', 'prepare', 'verify'], contains(phase));
    final beforeSend = phase == 'prompt' || phase == 'return';
    final start = phase == 'prepare' || phase == 'prompt';
    if (start) {
      expect(root.listSync(), isEmpty);
    } else {
      expect(int.parse(process.readAsStringSync()), isNot(pid));
    }
    final fixture = await Fixture.createAt(start ? 0 : int.parse(port.readAsStringSync()));
    fixture.sessionNumber = start || beforeSend ? 8 : 9;
    final lab = _Lab(fixture, root);
    try {
      await fixture.trusted(() async {
        final owner = await _login(lab);
        try {
          final page = start && !beforeSend ? await _ready(owner) : await _page(owner);
          if (start) {
            port.createSync(exclusive: true);
            port.writeAsStringSync(fixture.server.port.toString(), flush: true);
            process.createSync(exclusive: true);
            process.writeAsStringSync(pid.toString(), flush: true);
          }
          if (beforeSend) {
            if (start) {
              expect(await page.prepareFirstRegistration(), isTrue);
            } else {
              expect(page.canFinishFirst, isFalse);
              expect(await page.confirmFirstRegistration(), FirstRegistration.notSent);
              expect(lab.calls, 0);
            }
            expect(lab.file('synthetic-posts').existsSync(), isFalse);
            expect(lab.marker.existsSync(), isFalse);
            expect(lab.db.existsSync(), isFalse);
            expect(lab.accesses, 0);
            return;
          }
          if (start) {
            lab.lose = true;
            expect(await page.confirmFirstRegistration(), FirstRegistration.unconfirmed);
            expect(lab.posts, 1);
          } else {
            expect(page.count, 1);
            expect(page.canRegisterFirst, isFalse);
            expect(page.displayAt(0)?.device, lab.accepted.readAsStringSync());
            expect(lab.calls, 0);
            lab.fixture.devicesReply = deviceReply([], session: 9);
            final empty = await _ready(owner);
            expect(await empty.confirmFirstRegistration(), FirstRegistration.notSent);
            expect(lab.posts, 0);
          }
          expect(lab.file('synthetic-posts').readAsStringSync(), '1');
          expect(lab.marker.lengthSync(), 32);
          expect(lab.accepted.existsSync(), isTrue);
          expect(lab.db.existsSync(), isFalse);
        } finally {
          owner.invalidate();
        }
      });
    } finally {
      await lab.close();
    }
  }, skip: path == null || phase == null);
}
