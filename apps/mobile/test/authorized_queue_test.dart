import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:craftos_mobile/offline/device_access.dart';
import 'package:craftos_mobile/offline/offline_identity.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sqlite3/sqlite3.dart';

class _DirectHttp extends HttpOverrides {}

String id(int value) =>
    '00000000-0000-0000-0000-0000000000${value.toString().padLeft(2, '0')}';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  const channel = MethodChannel('de.craftos/offline-device/v1');
  final messenger =
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
  final scope = (
    profile: (tenant: id(1), company: id(2), user: id(3), device: id(5)),
    membership: id(4),
  );
  final denied = throwsA(isA<OfflineUnavailable>());
  late Directory directory;
  late Uint8List key;
  late HttpServer server;
  late Uri origin;
  late SecurityContext trust;
  late DateTime time;
  late Duration uptime;
  late String boot, state, access;
  late int account, redirects;
  late bool malformed, wrongScope, reject, apiToken, clockMissing, loseReply, keyDenied, interruptedRotate;
  late Map<String,Uint8List> witnesses;
  late int accesses;
  DateTime? forcedIssued;
  Completer<void>? getArrived, getRelease, postArrived, postRelease;
  late int postCount, clockCount;
  int? holdClockAt;
  Completer<void>? clockArrived, clockRelease;
  late Map<String, Object?>? grant;
  late String? grantRequest;

  setUp(() async {
    directory = Directory.systemTemp.createTempSync('craftos-client-');
    final cert = File('${directory.path}/cert.pem');
    final private = File('${directory.path}/tls.pem');
    final generated = await Process.run('openssl', [
      'req',
      '-x509',
      '-newkey',
      'rsa:2048',
      '-nodes',
      '-days',
      '1',
      '-subj',
      '/CN=localhost',
      '-addext',
      'subjectAltName=IP:127.0.0.1',
      '-keyout',
      private.path,
      '-out',
      cert.path,
    ]);
    expect(generated.exitCode, 0);
    final tls = SecurityContext()
      ..useCertificateChain(cert.path)
      ..usePrivateKey(private.path);
    trust = SecurityContext(withTrustedRoots: false)
      ..setTrustedCertificates(cert.path);
    server = await HttpServer.bindSecure(InternetAddress.loopbackIPv4, 0, tls);
    origin = Uri.parse('https://127.0.0.1:${server.port}');
    key = Uint8List.fromList(
      List.generate(32, (_) => Random.secure().nextInt(256)),
    );
    access =
        'ss_${List.generate(64, (_) => Random.secure().nextInt(16).toRadixString(16)).join()}';
    time = DateTime.utc(2031, 4, 17);
    uptime = const Duration(hours: 1);
    boot = 'boot-a';
    state = 'active';
    account = 6;
    redirects = 0;
    malformed = wrongScope = reject = apiToken = clockMissing = loseReply =
        false;
    getArrived = getRelease = postArrived = postRelease = null;
    postCount = clockCount = 0;
    witnesses={}; accesses=0; keyDenied=interruptedRotate=false; forcedIssued=null;
    holdClockAt = null;
    clockArrived = clockRelease = null;
    grant = null;
    grantRequest = null;
    messenger.setMockMethodCallHandler(channel, (call) async {
      if (call.method == 'clock') {
        clockCount++;
        if (clockCount == holdClockAt) {
          clockArrived!.complete();
          await clockRelease!.future;
        }
        if (clockMissing) throw PlatformException(code: 'clock-unavailable');
        return {
          'utc': time.microsecondsSinceEpoch,
          'uptime': uptime.inMicroseconds,
          'boot': boot,
        };
      }
      final arguments=call.arguments as Map;
      final profile=(arguments['profile'] as List).join('/');
      if (call.method == 'continuity') {
        return witnesses[profile] ?? (throw PlatformException(code:'missing'));
      }
      if (call.method == 'invalidateContinuity') {
        witnesses.remove(profile);
        return true;
      }
      if (call.method == 'rotateContinuity') {
        witnesses.remove(profile);
        if (interruptedRotate) throw PlatformException(code:'interrupted');
        return witnesses[profile]=Uint8List.fromList(List.generate(32,(_)=>Random.secure().nextInt(256)));
      }
      if (call.method != 'access') throw PlatformException(code: 'unexpected');
      accesses++;
      if (keyDenied) { throw PlatformException(code:'device-confirmation-denied'); }
      return {
        'directory': directory.path,
        'key': key,
        'publicKey': Uint8List(91),
        'signature': Uint8List(8),
      };
    });
    server.listen((request) async {
      final response = request.response;
      response.headers.contentType = ContentType.json;
      if (request.uri.path == '/redirected') {
        redirects++;
        response.statusCode = 404;
      } else if (request.uri.path == '/api/v1/auth/login') {
        if (reject) {
          response.statusCode = 302;
          response.headers.set(HttpHeaders.locationHeader, '/redirected');
        } else {
          await request.drain<void>();
          response.write(
            jsonEncode({
              'access': apiToken ? access.replaceFirst('ss_', 'at_') : access,
              'sessionId': id(account),
              'expiresAt': time
                  .add(const Duration(minutes: 30))
                  .toIso8601String(),
              'absoluteEnd': time
                  .add(const Duration(hours: 12))
                  .toIso8601String(),
            }),
          );
        }
      } else {
        expect(
          request.headers.value(HttpHeaders.authorizationHeader),
          'Bearer $access',
        );
        if (request.method == 'GET') {
          getArrived?.complete();
          await getRelease?.future;
          response.write(
            jsonEncode({
              'scope': {
                'tenantId': scope.profile.tenant,
                'companyId': scope.profile.company,
                'userId': wrongScope ? id(9) : scope.profile.user,
                'membershipId': scope.membership,
                'sessionId': id(account),
              },
              'hours': 72,
              'serverTime': time.toIso8601String(),
              'devices': [
                if (grant != null) {...grant!, 'state': state},
              ],
              'next': null,
            }),
          );
          await response.close();
          return;
        }
        postCount++;
        final data = jsonDecode(await utf8.decoder.bind(request).join()) as Map;
        if (malformed) {
          response.write('{bad');
        } else {
          if (data['requestId'] != grantRequest) {
            grantRequest = data['requestId'] as String;
            grant = {
              'deviceId': scope.profile.device,
              'revision': (data['revision'] as int) + 1,
              'recordedAt': (forcedIssued ?? time).toIso8601String(),
              'expiresAt': (forcedIssued ?? time)
                  .add(const Duration(hours: 72))
                  .toIso8601String(),
            };
          }
          postArrived?.complete();
          await postRelease?.future;
          if (loseReply) {
            loseReply = false;
            final socket = await response.detachSocket(writeHeaders: false);
            socket.destroy();
            return;
          }
          response.write(
            jsonEncode({
              'scope': {
                'tenantId': scope.profile.tenant,
                'companyId': scope.profile.company,
                'userId': wrongScope ? id(9) : scope.profile.user,
                'membershipId': scope.membership,
                'sessionId': id(account),
              },
              'requestId': grantRequest,
              'serverTime': time.toIso8601String(),
              'grant': {...grant!, 'state': state},
            }),
          );
        }
      }
      await response.close();
    });
  });
  tearDown(() async {
    messenger.setMockMethodCallHandler(channel, null);
    await server.close(force: true);
    key.fillRange(0, key.length, 0);
    directory.deleteSync(recursive: true);
  });

  Future<T> trusted<T>(Future<T> Function() action) => HttpOverrides.runZoned(
    action,
    createHttpClient: (_) => _DirectHttp().createHttpClient(trust),
  );
  Future<OfflineLogin> login() => OfflineLogin.signIn(
    origin,
    handle: 'synthetic',
    password: 'synthetic-example',
    device: 'test',
  );
  Future<void> renew(DeviceQueue queue, int request) => queue.renew(
    handle: 'synthetic',
    password: 'synthetic-example',
    device: 'test',
    request: id(request),
  );
  DeviceChallenge challenge(int request, int revision) =>
      (session: id(account), request: id(request), revision: revision);
  final operation = OfflineOperation(
    'operation-a',
    1,
    OperationKind.report,
    'synthetic-unsent-report',
  );
  void advance(Duration elapsed) {
    time = time.add(elapsed);
    uptime += elapsed;
  }

  test(
    'ordinary HTTPS login and proof receipt; expiry and fresh revision preserve queue',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      final initial = challenge(7, 0);
      await queue.authorize(first, initial, create: true);
      await queue.enqueue(operation);
      final bytes = File('${directory.path}/offline.db').readAsBytesSync();
      expect(latin1.decode(bytes), isNot(contains('synthetic-unsent-report')));
      expect(
        () => ProfileStore(directory).entries(
          scope.profile,
          key,
          () => (utc: time, uptime: uptime, boot: boot),
        ),
        denied,
      );
      advance(const Duration(hours: 72) - const Duration(microseconds: 1));
      expect(
        (await queue.entries()).single.operation.payload,
        operation.payload,
      );
      await queue.recheck(first);
      advance(const Duration(microseconds: 1));
      await expectLater(queue.entries(), denied);
      account = 8;
      await renew(queue, 9);
      expect((await queue.entries()).single.status, QueueStatus.pending);
      expect(
        (await queue.enqueue(operation)).operation.payload,
        operation.payload,
      );
    }),
  );

  test(
    'local lock cannot be reopened by original active receipt',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      final initial = challenge(7, 0);
      await queue.authorize(first, initial, create: true);
      await queue.enqueue(operation);
      await queue.lockForReauthorization();
      advance(const Duration(seconds: 1));
      await expectLater(queue.recheck(first), denied);
      await expectLater(queue.authorize(first, initial), denied);
      await expectLater(queue.entries(), denied);
      account = 8;
      await renew(queue, 9);
      expect(
        (await queue.entries()).single.operation.payload,
        operation.payload,
      );
    }),
  );

  test(
    'uncertain boot refuses access until fresh grant; no key replacement',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      final initial = challenge(7, 0);
      await queue.authorize(first, initial, create: true);
      await queue.enqueue(operation);
      boot = 'boot-b';
      advance(const Duration(seconds: 1));
      await expectLater(queue.entries(), denied);
      await expectLater(queue.authorize(first, initial), denied);
      account = 8;
      await renew(queue, 9);
      expect(
        (await queue.entries()).single.operation.payload,
        operation.payload,
      );
    }),
  );

  test(
    'non-active or malformed grant seals existing queue without acknowledging',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      final initial = challenge(7, 0);
      await queue.authorize(first, initial, create: true);
      await queue.enqueue(operation);
      state = 'reauthorization-required';
      await expectLater(queue.recheck(first), denied);
      await expectLater(queue.entries(), denied);
      state = 'active';
      account = 8;
      advance(const Duration(seconds: 1));
      await renew(queue, 9);
      expect((await queue.entries()).single.status, QueueStatus.pending);
      malformed = true;
      await expectLater(
        queue.authorize(await login(), challenge(9, 1)),
        denied,
      );
      await expectLater(queue.entries(), denied);
    }),
  );

  test(
    'wrong scope cannot create a database',
    () => trusted(() async {
      wrongScope = true;
      final queue = DeviceQueue(scope, origin);
      await expectLater(
        queue.authorize(await login(), challenge(7, 0), create: true),
        denied,
      );
      expect(File('${directory.path}/offline.db').existsSync(), isFalse);
    }),
  );

  test(
    'plaintext, redirects and API token fail; no credentials on redirect',
    () => trusted(() async {
      await expectLater(
        OfflineLogin.signIn(
          origin.replace(scheme: 'http'),
          handle: 'x',
          password: 'x',
          device: 'test',
        ),
        denied,
      );
      reject = true;
      await expectLater(login(), throwsA(isA<OfflineOnlineFailure>()));
      expect(redirects, 0);
      reject = false;
      apiToken = true;
      await expectLater(login(), denied);
    }),
  );
  test(
    'missing native clock permanently seals the current grant',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      final initial = challenge(7, 0);
      await queue.authorize(first, initial, create: true);
      await queue.enqueue(operation);
      clockMissing = true;
      await expectLater(queue.entries(), denied);
      clockMissing = false;
      await expectLater(queue.entries(), denied);
      await expectLater(queue.recheck(first), denied);
      account = 8;
      advance(const Duration(seconds: 1));
      await renew(queue, 9);
      expect(
        (await queue.entries()).single.operation.payload,
        operation.payload,
      );
    }),
  );
  test(
    'known authorization loss while recheck busy is durably sealed before returning',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      await queue.authorize(first, challenge(7, 0), create: true);
      await queue.enqueue(operation);
      getArrived = Completer<void>();
      getRelease = Completer<void>();
      final waiting = expectLater(queue.recheck(first), denied);
      await getArrived!.future;
      final lock = DeviceQueue(scope, origin).lockForReauthorization();
      // The active HTTPS reply is still held; the seal cannot be discarded.
      getRelease!.complete();
      await waiting;
      await lock;
      getArrived = getRelease = null;
      await expectLater(DeviceQueue(scope, origin).entries(), denied);
      account = 8;
      advance(const Duration(seconds: 1));
      await renew(queue, 9);
      expect(
        (await queue.entries()).single.operation.payload,
        operation.payload,
      );
    }),
  );

  test(
    'lost new remote receipt then lock: old replay denied, fresh login reconciles next revision',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      await queue.authorize(await login(), challenge(7, 0), create: true);
      await queue.enqueue(operation);
      account = 8;
      advance(const Duration(seconds: 1));
      loseReply = true;
      await expectLater(renew(queue, 9), denied);
      expect(grant!['revision'], 2);
      expect(postCount, 2);
      await queue.lockForReauthorization();
      // Same pre-lock request/session could replay remote R+1, but never opens local R.
      await expectLater(
        queue.authorize(await login(), challenge(9, 1)),
        denied,
      );
      expect(postCount, 2);
      await expectLater(queue.entries(), denied);
      account = 10;
      advance(const Duration(seconds: 1));
      await renew(queue, 11);
      expect(grant!['revision'], 3);
      expect(postCount, 3);
      final queued = (await queue.entries()).single;
      expect(queued.operation.payload, operation.payload);
      expect(queued.status, QueueStatus.pending);
    }),
  );
  test(
    'mandatory seal during new issuance invalidates durable intent and denies returned receipt',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      await queue.authorize(await login(), challenge(7, 0), create: true);
      await queue.enqueue(operation);
      account = 8;
      advance(const Duration(seconds: 1));
      postArrived = Completer<void>();
      postRelease = Completer<void>();
      final waiting = expectLater(renew(queue, 9), denied);
      await postArrived!.future;
      expect(grant!['revision'], 2);
      final lock = DeviceQueue(scope, origin).lockForReauthorization();
      postRelease!.complete();
      await waiting;
      await lock;
      postArrived = postRelease = null;
      await expectLater(DeviceQueue(scope, origin).entries(), denied);
      account = 10;
      advance(const Duration(seconds: 1));
      await renew(queue, 11);
      expect(grant!['revision'], 3);
      expect(
        (await queue.entries()).single.operation.payload,
        operation.payload,
      );
    }),
  );
  test(
    'previous draft binding upgrades under same key and old queue stays sealed',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      await queue.authorize(first, challenge(7, 0), create: true);
      await queue.enqueue(operation);
      // Construct the exact pre-hardening draft schema, retaining the encrypted data.
      final db = sqlite3.open('${directory.path}/offline.db');
      try {
        final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
        db.execute('PRAGMA key = "x\'$hex\'"');
        for (final column in [
          'intent_request',
          'intent_session',
          'intent_expected',
          'intent_epoch',
          'continuity',
          'intent_witness',
        ]) {
          db.execute('ALTER TABLE offline_binding DROP COLUMN $column');
        }
      } finally {
        db.close();
      }
      await expectLater(queue.entries(), denied);
      account = 8;
      advance(const Duration(seconds: 1));
      await renew(queue, 9);
      expect(
        (await queue.entries()).single.operation.payload,
        operation.payload,
      );
    }),
  );
  test(
    'seal during pending queue write rolls back only the uncommitted operation',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      await queue.authorize(await login(), challenge(7, 0), create: true);
      await queue.enqueue(operation);
      holdClockAt =
          clockCount + 2; // second sample, after the new row is inserted
      clockArrived = Completer<void>();
      clockRelease = Completer<void>();
      final waiting = expectLater(
        queue.enqueue(
          const OfflineOperation(
            'operation-b',
            1,
            OperationKind.report,
            'must-not-commit',
          ),
        ),
        denied,
      );
      await clockArrived!.future;
      final lock = DeviceQueue(scope, origin).lockForReauthorization();
      clockRelease!.complete();
      await waiting;
      await lock;
      holdClockAt = null;
      await expectLater(queue.entries(), denied);
      account = 8;
      advance(const Duration(seconds: 1));
      await renew(queue, 9);
      final queued = await queue.entries();
      expect(queued.length, 1);
      expect(queued.single.operation.payload, operation.payload);
      expect(queued.single.status, QueueStatus.pending);
    }),
  );
  test('native denial persists without data-key prompt; missing witness prevents restored key access', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    await queue.authorize(await login(),challenge(7,0),create:true);
    await queue.enqueue(operation);
    final calls=accesses;
    keyDenied=true;
    await queue.lockForReauthorization();
    expect(accesses,calls);
    expect(witnesses,isEmpty);
    keyDenied=false;
    await expectLater(DeviceQueue(scope,origin).entries(),denied);
    account=8; advance(const Duration(seconds:1));
    await renew(queue,9);
    expect((await queue.entries()).single.operation.payload,operation.payload);
  }));

  test('interrupted rotation, missing or foreign witness never restores old grant', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    await queue.authorize(await login(),challenge(7,0),create:true);
    await queue.enqueue(operation);
    final token=witnesses.values.single;
    final foreign=(profile:scope.profile,membership:id(14));
    await OfflineDevice().continuity(foreign,rotate:true);
    await expectLater(DeviceQueue(foreign,origin).entries(),denied);
    expect(witnesses.values.any((w)=>identical(w,token)),isTrue);
    account=8; advance(const Duration(seconds:1)); interruptedRotate=true;
    await expectLater(renew(queue,9),denied);
    interruptedRotate=false;
    await expectLater(queue.entries(),denied);
    expect(postCount,1);
    account=10; advance(const Duration(seconds:1));
    await renew(queue,11);
    expect((await queue.entries()).single.operation.payload,operation.payload);
  }));

  test('equal revision divergent dates and higher revision not later are denied before POST', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final first=await login();
    await queue.authorize(first,challenge(7,0),create:true);
    await queue.enqueue(operation);
    final original=Map<String,Object?>.of(grant!);
    account=8; advance(const Duration(seconds:1));
    grant!['expiresAt']=time.add(const Duration(hours:71)).toIso8601String();
    await expectLater(renew(queue,9),denied);
    expect(postCount,1);
    grant=Map.of(original);
    grant!['recordedAt']=time.toIso8601String();
    await expectLater(renew(queue,9),denied);
    expect(postCount,1);
    grant=Map.of(original);
    grant!['revision']=2;
    await expectLater(renew(queue,9),denied);
    expect(postCount,1);
    await expectLater(queue.entries(),denied);
    grant=Map.of(original);
    account=10; advance(const Duration(seconds:1));
    await renew(queue,11);
    expect((await queue.entries()).single.operation.payload,operation.payload);
  }));

  test('new receipt issued no later than local/head dates cannot commit', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    await queue.authorize(await login(),challenge(7,0),create:true);
    await queue.enqueue(operation);
    forcedIssued=time;
    account=8; advance(const Duration(seconds:1));
    await expectLater(renew(queue,9),denied);
    expect(postCount,2);
    await expectLater(queue.entries(),denied);
  }));

  test('known deny during first POST leaves absent local DB; old initial replay never enrolls', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final first=await login();
    postArrived=Completer<void>(); postRelease=Completer<void>();
    final waiting=expectLater(queue.authorize(first,challenge(7,0),create:true),denied);
    await postArrived!.future;
    final lock=queue.lockForReauthorization();
    postRelease!.complete();
    await waiting;
    await lock;
    postArrived=postRelease=null;
    expect(File('${directory.path}/offline.db').existsSync(),isFalse);
    await expectLater(queue.authorize(first,challenge(7,0)),denied);
    expect(postCount,1);
  }));

}
