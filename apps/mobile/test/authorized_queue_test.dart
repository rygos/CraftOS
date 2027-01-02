import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:craftos_mobile/offline/device_access.dart';
import 'package:craftos_mobile/offline/offline_identity.dart';
import 'package:craftos_mobile/offline/own_attendance.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sqlite3/sqlite3.dart';

import 'first_binding_fixture.dart';

class _DirectHttp extends HttpOverrides {}

String id(int value) =>
    '00000000-0000-0000-0000-0000000000${value.toString().padLeft(2, '0')}';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  const channel = MethodChannel('de.craftos/offline-device/v1');
  final messenger =
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
  final scope = (
    profile: (tenant: id(1), company: id(2), user: id(3), device: id(50)),
    membership: id(4),
  );
  final denied = throwsA(isA<OfflineUnavailable>());
  late Directory directory;
  late Uint8List key;
  late HttpServer server;
  late List<PersonalOnlineSession> sessions;
  late bool directoryUnauthorized, directoryExtra, paged, badCursor;
  DateTime? onlineExpires;
  late Uri origin;
  late SecurityContext trust;
  late DateTime time;
  late Duration uptime;
  late String boot, state, access;
  late int account, redirects;
  late bool malformed, wrongScope, wrongGrantSession, reject, apiToken, clockMissing, loseReply, keyDenied, interruptedRotate;
  late Map<String,Uint8List> witnesses;
  late int accesses;
  DateTime? forcedIssued;
  Completer<void>? getArrived, getRelease, postArrived, postRelease;
  late int postCount, getCount, clockCount;
  int? holdClockAt;
  Completer<void>? clockArrived, clockRelease;
  late Map<String, Object?>? grant;
  late String? grantRequest;

  setUp(() async {
    sessions = [];
    directoryUnauthorized = directoryExtra = paged = badCursor = false;
    onlineExpires = null;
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
    malformed = wrongScope = wrongGrantSession = reject = apiToken = clockMissing = loseReply =
        false;
    getArrived = getRelease = postArrived = postRelease = null;
    postCount = getCount = clockCount = 0;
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
        if (arguments.containsKey('firstOrigin')) 'firstBinding': firstBinding(arguments),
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
              'expiresAt': (onlineExpires ?? time.add(const Duration(minutes: 30))).toIso8601String(),
              'absoluteEnd': (onlineExpires ?? time).add(const Duration(hours: 12)).toIso8601String(),
            }),
          );
        }
      } else {
        expect(
          request.headers.value(HttpHeaders.authorizationHeader),
          'Bearer $access',
        );
        if (request.uri.path == '/api/v1/sessions/${id(account)}' && request.method == 'DELETE') {
          response.statusCode = 204;
          await response.close();
          return;
        }
        if (request.uri.path == '/api/v1/tenants/choices') {
          response.write(jsonEncode({'items':[{'id':scope.profile.tenant,'name':'Synthetic tenant'}],'next':null}));
          await response.close();
          return;
        }
        if (request.uri.path == '/api/v1/tenants/${scope.profile.tenant}/organization') {
          response.write(jsonEncode({'revision':1,'groups':[],'companies':[{'id':scope.profile.company,'name':'Synthetic company','groupId':null}],'selected':null}));
          await response.close();
          return;
        }
        final prefix = '/api/v1/tenants/${scope.profile.tenant}/identity/companies/${scope.profile.company}/offline-access';
        if (request.method == 'GET') {
          expect(request.uri.path,prefix);
          getCount++;
          if(request.uri.hasQuery) expect(request.uri.queryParameters,{'after':id(34)});
          getArrived?.complete();
          await getRelease?.future;
          if (directoryUnauthorized) {
            response.statusCode = 401;
            await response.close();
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
              'hours': 72,
              'serverTime': time.toIso8601String(),
              'devices': [
                if (paged && !request.uri.hasQuery)
                  for(var n=10;n<35;n++) {'deviceId':id(n),'revision':1,'recordedAt':time.toIso8601String(),
                    'expiresAt':time.add(const Duration(hours:72)).toIso8601String(),'state':'active'}
                else if (grant != null) {...grant!, 'state': state},
              ],
              'next': paged && !request.uri.hasQuery ? id(badCursor?33:34) : null,
              if(directoryExtra) 'unapproved':true,
            }),
          );
          await response.close();
          return;
        }
        expect(request.uri.path,'$prefix/${scope.profile.device}/authorizations');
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
                'sessionId': wrongGrantSession ? id(98) : id(account),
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
    for (final session in sessions) { session.invalidate(); }
    messenger.setMockMethodCallHandler(channel, null);
    await server.close(force: true);
    key.fillRange(0, key.length, 0);
    directory.deleteSync(recursive: true);
  });

  Future<T> trusted<T>(Future<T> Function() action) => HttpOverrides.runZoned(
    action,
    createHttpClient: (_) => _DirectHttp().createHttpClient(trust),
  );
  Future<PersonalOnlineSession> login() async {
    final session = await PersonalOnlineSession.signIn(
      origin,handle:'synthetic',password:'synthetic-example',
      cancellation:OrderRequest(),
    );
    sessions.add(session);
    await session.tenants();
    await session.companies(scope.profile.tenant);
    session.selectCompany(scope.profile.company);
    return session;
  }
  Future<PersonalOnlineSession> renew(DeviceQueue queue, int request) async {
    final session = await queue.renew(
      handle:'synthetic',password:'synthetic-example',request:id(request),
    );
    sessions.add(session);
    return session;
  }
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

  // Independent encrypted-file inspection, strictly synthetic test only.
  // Never implemented as a product authority or data access fallback.
  Map<String, Object?> bindingState() {
    final db = sqlite3.open('${directory.path}/offline.db');
    try {
      final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      db.execute('PRAGMA key = "x\'$hex\'"');
      expect(db.select('PRAGMA cipher_status').single['cipher_status'], '1');
      final row = db.select(
        'SELECT b.*, g.remaining FROM offline_binding b '
        'JOIN grant_state g ON g.id=b.id WHERE b.id=1',
      ).single;
      return Map<String, Object?>.of(row);
    } finally {
      db.close();
    }
  }

  void dropGrantSession() {
    final db = sqlite3.open('${directory.path}/offline.db');
    try {
      final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      db.execute('PRAGMA key = "x\'$hex\'"');
      expect(db.select('PRAGMA cipher_status').single['cipher_status'], '1');
      db.execute('ALTER TABLE offline_binding DROP COLUMN grant_session');
    } finally {
      db.close();
    }
  }

  test(
    'ordinary HTTPS login and proof receipt; expiry and fresh revision preserve queue',
    () => trusted(() async {
      final queue = DeviceQueue(scope, origin);
      final first = await login();
      final initial = challenge(7, 0);
      await queue.authorize(first, initial, create: true);
      expect(bindingState()['grant_session'], first.sessionId);
      await queue.enqueue(operation);
      final bytes = File('${directory.path}/offline.db').readAsBytesSync();
      expect(latin1.decode(bytes), isNot(contains('synthetic-unsent-report')));
      expect(latin1.decode(bytes), isNot(contains(first.sessionId)));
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
      expect(bindingState()['grant_session'], id(8));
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
      expect(accesses,0);
      expect(witnesses,isEmpty);
      expect(postCount,0);
    }),
  );

  test(
    'plaintext, redirects and API token fail; no credentials on redirect',
    () => trusted(() async {
      await expectLater(
        PersonalOnlineSession.signIn(
          origin.replace(scheme: 'http'),
          handle: 'x',
          password: 'x',
          cancellation:OrderRequest(),
        ),
        throwsA(isA<PersonalSessionException>()),
      );
      reject = true;
      await expectLater(login(), throwsA(isA<PersonalSessionException>()));
      expect(redirects, 0);
      reject = false;
      apiToken = true;
      await expectLater(login(), throwsA(isA<PersonalSessionException>()));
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
      expect(bindingState()['grant_session'], id(6));
      expect(bindingState()['revision'], 1);
      expect(bindingState()['remaining'], 0);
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
      expect(bindingState()['grant_session'], id(10));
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
      expect(bindingState()['grant_session'], id(6));
      expect(bindingState()['revision'], 1);
      expect(bindingState()['remaining'], 0);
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
          'grant_session',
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

  test('exact issuing session survives replay; unrelated login cannot recheck or replay', () => trusted(() async {
    final queue = DeviceQueue(scope, origin);
    final first = await login();
    final initial = challenge(7, 0);
    await queue.authorize(first, initial, create: true);
    await queue.enqueue(operation);
    final installed = bindingState();
    expect(installed['grant_session'], id(6));
    await queue.authorize(first, initial);
    expect(bindingState()['grant_session'], id(6));
    expect(bindingState()['revision'], 1);
    expect(postCount, 2);
    account = 8;
    final unrelated = await login();
    final reads = getCount;
    await expectLater(queue.recheck(unrelated), denied);
    await expectLater(queue.authorize(unrelated, challenge(7, 0)), denied);
    expect(getCount, reads);
    expect(postCount, 2);
    expect(bindingState()['grant_session'], id(6));
    // Refusing an unrelated login is not an authoritative revocation of
    // the still-valid offline grant. The queued content stays available.
    expect((await queue.entries()).single.operation.payload, operation.payload);
  }));

  test('legacy binding with witness but no committed session is atomically sealed and needs a fresh grant', () => trusted(() async {
    final queue = DeviceQueue(scope, origin);
    final first = await login();
    await queue.authorize(first, challenge(7, 0), create: true);
    await queue.enqueue(operation);
    final original = bindingState();
    dropGrantSession();
    await expectLater(queue.entries(), denied);
    final migrated = bindingState();
    expect(migrated['grant_session'], isNull);
    expect(migrated['remaining'], 0);
    expect(migrated['revision'], original['revision']);
    expect(migrated['request'], original['request']);
    expect(migrated['continuity'], original['continuity']);
    expect((migrated['lock_epoch'] as int) > (original['lock_epoch'] as int), isTrue);
    await expectLater(queue.authorize(first, challenge(7, 0)), denied);
    expect(postCount, 1);
    // A GET scope from another login does not fill the missing session.
    account = 8;
    await expectLater(queue.recheck(await login()), denied);
    expect(bindingState()['grant_session'], isNull);
    expect(bindingState()['remaining'], 0);
    advance(const Duration(seconds: 1));
    await renew(queue, 9);
    final fresh = bindingState();
    expect(fresh['grant_session'], id(8));
    expect(fresh['revision'], 2);
    final row = (await queue.entries()).single;
    expect(row.operation.id, operation.id);
    expect(row.operation.payload, operation.payload);
    expect(row.status, QueueStatus.pending);
    expect(row.server, isNull);
  }));

  test('wrong session in actual first HTTPS grant response cannot create a database', () => trusted(() async {
    final queue = DeviceQueue(scope, origin);
    wrongGrantSession = true;
    await expectLater(
      queue.authorize(await login(), challenge(7, 0), create: true),
      denied,
    );
    expect(File('${directory.path}/offline.db').existsSync(), isFalse);
    expect(postCount, 1);
  }));

  test('wrong session in actual renewal response cannot commit; fresh renewal reconciles', () => trusted(() async {
    final queue = DeviceQueue(scope, origin);
    await queue.authorize(await login(), challenge(7, 0), create: true);
    await queue.enqueue(operation);
    final original = bindingState();
    account = 8;
    advance(const Duration(seconds: 1));
    wrongGrantSession = true;
    await expectLater(renew(queue, 9), denied);
    final failed = bindingState();
    expect(failed['grant_session'], original['grant_session']);
    expect(failed['revision'], original['revision']);
    expect(failed['remaining'], 0);
    expect(grant!['revision'], 2);
    wrongGrantSession = false;
    account = 10;
    advance(const Duration(seconds: 1));
    await renew(queue, 11);
    expect(bindingState()['grant_session'], id(10));
    expect(bindingState()['revision'], 3);
    expect((await queue.entries()).single.operation.payload, operation.payload);
  }));

  test('partial unknown binding schema rolls back migration and retains queue', () => trusted(() async {
    final queue = DeviceQueue(scope, origin);
    await queue.authorize(await login(), challenge(7, 0), create: true);
    await queue.enqueue(operation);
    dropGrantSession();
    final db = sqlite3.open('${directory.path}/offline.db');
    try {
      final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      db.execute('PRAGMA key = "x\'$hex\'"');
      db.execute('ALTER TABLE offline_binding DROP COLUMN intent_witness');
    } finally {
      db.close();
    }
    await expectLater(queue.entries(), denied);
    final check = sqlite3.open('${directory.path}/offline.db');
    try {
      final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      check.execute('PRAGMA key = "x\'$hex\'"');
      final columns = check.select('PRAGMA table_info(offline_binding)')
          .map((row) => row['name']).toSet();
      expect(columns.contains('grant_session'), isFalse);
      expect(columns.contains('intent_witness'), isFalse);
      final row = check.select('SELECT operation_id,payload,status FROM offline_queue').single;
      expect(row['operation_id'], operation.id);
      expect(row['payload'], operation.payload);
      expect(row['status'], 'pending');
    } finally {
      check.close();
    }
    expect(postCount, 1);
    // Unknown partial shape stays denied, not force repaired or guessed.
    await expectLater(queue.entries(), denied);
  }));

  test('deliberate renewal with original session remains sealed until fresh login', () => trusted(() async {
    final queue = DeviceQueue(scope, origin);
    await queue.authorize(await login(), challenge(7, 0), create: true);
    await queue.enqueue(operation);
    advance(const Duration(seconds: 1));
    await expectLater(renew(queue, 9), denied);
    final sealed = bindingState();
    expect(sealed['grant_session'], id(6));
    expect(sealed['remaining'], 0);
    expect(sealed['revision'], 1);
    expect(postCount, 1);
    await expectLater(queue.entries(), denied);
    account = 8;
    advance(const Duration(seconds: 1));
    await renew(queue, 9);
    expect(bindingState()['grant_session'], id(8));
    expect((await queue.entries()).single.operation.payload, operation.payload);
  }));

  test('grant UTC parser does not invent precision or roll invalid calendar values', () {
    expect(offlineUtc('2031-04-17T00:00:00.1234560Z'), DateTime.utc(2031,4,17,0,0,0,123,456));
    expect(offlineUtc('2031-04-17T00:00:00.1230000Z'), DateTime.utc(2031,4,17,0,0,0,123));
    expect(offlineUtc('2031-04-17T00:00:00Z'), DateTime.utc(2031,4,17));
    for (final invalid in [
      '2031-04-17T00:00:00.1234561Z',
      '2031-02-31T00:00:00Z',
      '2031-04-17T00:00:60Z',
      '2031-04-17T00:00:00+00:00',
      '2031-04-17T00:00:00Z\n',
      '0000-04-17T00:00:00Z',
    ]) {
      expect(() => offlineUtc(invalid), denied);
    }
  });


  test('ordinary personal timer expiry does not revoke a 72 hour local grant', () => trusted(() async {
    onlineExpires = DateTime.now().toUtc().add(const Duration(seconds: 8));
    final queue = DeviceQueue(scope,origin);
    final first = await login();
    await queue.authorize(first,challenge(7,0),create:true);
    await queue.enqueue(operation);
    final before = bindingState();
    final deadline = Stopwatch()..start();
    while (first.isValid && deadline.elapsed < const Duration(seconds:10)) {
      await Future<void>.delayed(const Duration(milliseconds:100));
    }
    expect(first.isValid,isFalse);
    final reads=getCount;
    await expectLater(queue.recheck(first),denied);
    expect(getCount,reads);
    expect(bindingState()['remaining'],before['remaining']);
    expect((await queue.entries()).single.operation.payload,operation.payload);
  }));

  test('actual directory 401 seals encrypted and native grant before recheck returns', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final first=await login();
    await queue.authorize(first,challenge(7,0),create:true);
    await queue.enqueue(operation);
    getArrived=Completer<void>();
    getRelease=Completer<void>();
    final waiting=expectLater(queue.recheck(first),denied);
    await getArrived!.future;
    directoryUnauthorized=true;
    getRelease!.complete();
    await waiting;
    expect(first.isValid,isFalse);
    expect(witnesses,isEmpty);
    expect(bindingState()['remaining'],0);
    await expectLater(queue.entries(),denied);
    directoryUnauthorized=false;
    getArrived=getRelease=null;
    account=8;
    advance(const Duration(seconds:1));
    final newOwner=await renew(queue,9);
    expect(newOwner.sessionId,id(8));
    expect((await queue.entries()).single.status,QueueStatus.pending);
    expect(bindingState()['grant_session'],newOwner.sessionId);
  }));

  test('navigation cancellation is not a known loss; actual logout seals only current owner', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final first=await login();
    await queue.authorize(first,challenge(7,0),create:true);
    await queue.enqueue(operation);
    first.clearSelection();
    final reads=getCount;
    await expectLater(queue.recheck(first),denied);
    expect(getCount,reads);
    expect(bindingState()['remaining'],greaterThan(0));
    expect((await queue.entries()).single.operation.payload,operation.payload);
    account=8;
    advance(const Duration(seconds:1));
    final next=await renew(queue,9);
    // Old owner was retired locally. Its later explicit logout cannot seal
    // this newer exact personal authorization.
    expect(await first.logout(),isFalse);
    expect(bindingState()['grant_session'],next.sessionId);
    expect(bindingState()['remaining'],greaterThan(0));
    await queue.recheck(next);
    expect(await next.logout(),isTrue);
    expect(witnesses,isEmpty);
    await expectLater(queue.entries(),denied);
    expect(bindingState()['remaining'],0);
  }));


  test('bound directory rejects unexpected data before native enrollment; actual 25+1 head is exact', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final first=await login();
    directoryExtra=true;
    await expectLater(queue.authorize(first,challenge(7,0),create:true),denied);
    expect(accesses,0);
    expect(witnesses,isEmpty);
    expect(postCount,0);
    directoryExtra=false;
    paged=true;
    await queue.authorize(first,challenge(7,0),create:true);
    await queue.enqueue(operation);
    final reads=getCount;
    await queue.recheck(first);
    expect(getCount,reads+2);
    expect((await queue.entries()).single.operation.payload,operation.payload);
    badCursor=true;
    await expectLater(queue.recheck(first),denied);
    await expectLater(queue.entries(),denied);
    expect(bindingState()['remaining'],0);
  }));

  test('held HTTPS observation canceled by navigation does not revoke offline grant', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final first=await login();
    await queue.authorize(first,challenge(7,0),create:true);
    await queue.enqueue(operation);
    getArrived=Completer<void>();
    getRelease=Completer<void>();
    final waiting=expectLater(queue.recheck(first),denied);
    await getArrived!.future;
    first.clearSelection();
    getRelease!.complete();
    await waiting;
    getArrived=getRelease=null;
    expect(first.isValid,isTrue);
    expect(witnesses,isNotEmpty);
    expect(bindingState()['remaining'],greaterThan(0));
    expect((await queue.entries()).single.operation.payload,operation.payload);
  }));


  // Independent inspection of *only this synthetic encrypted fixture*. No
  // production path exports a key, marker, witness or database connection.
  T inspectCaptureDb<T>(T Function(Database db) check) {
    final db = sqlite3.open('${directory.path}/offline.db');
    try {
      final hex = key.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
      db.execute('PRAGMA key = "x\'$hex\'"');
      expect(db.select('PRAGMA cipher_status').single['cipher_status'], '1');
      return check(db);
    } finally { db.close(); }
  }

  List<Map<String,Object?>> captures() => inspectCaptureDb((db) {
    if(db.select("SELECT name FROM sqlite_master WHERE name='attendance_capture'").isEmpty) {
      return <Map<String,Object?>>[];
    }
    return db.select('SELECT * FROM attendance_capture ORDER BY operation_id')
        .map((row)=>Map<String,Object?>.of(row)).toList();
  });

  List<Map<String,Object?>> captureQueue() => inspectCaptureDb((db) {
    if(db.select("SELECT name FROM sqlite_master WHERE name='offline_queue'").isEmpty) {
      return <Map<String,Object?>>[];
    }
    return db.select('SELECT * FROM offline_queue ORDER BY sequence')
        .map((row)=>Map<String,Object?>.of(row)).toList();
  });

  AttendanceInstant instant(DateTime value) => AttendanceInstant.utc(value);
  ({AttendanceInstant start, AttendanceInstant end, List<AttendanceInterval> intervals})
      attendanceInputs(DateTime issued) {
    AttendanceInstant at(int minutes) => instant(issued.add(Duration(minutes:minutes)));
    return (start:at(15),end:at(180),intervals:[
      AttendanceInterval(AttendanceKind.work,at(15),at(135)),
      AttendanceInterval(AttendanceKind.travel,at(135),at(150)),
      // An actual gap remains distinct, never recast as work or pause.
      AttendanceInterval(AttendanceKind.pause,at(165),at(180)),
    ]);
  }

  test('typed attendance atomically binds native capture, exact original and immutable marker; local retry and renewal preserve it', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final first=await login();
    final issued=time;
    await queue.authorize(first,challenge(7,0),create:true);
    await queue.enqueue(operation);
    // The local online owner may expire without revoking a valid 72h grant.
    first.invalidate();
    advance(const Duration(hours:4));
    final fields=attendanceInputs(issued);
    final captured=time;
    final entry=await queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals);
    final expected=AttendanceCaptureBinding(
      operation:OwnAttendanceOperation(scope:scope,operationId:id(60),
        captureRevision:1,capturedAt:instant(captured),start:fields.start,
        end:fields.end,intervals:fields.intervals),
      origin:origin.origin,captureSession:id(6),captureRequest:id(7),
      issued:instant(issued),expires:instant(issued.add(const Duration(hours:72))),
    );
    expect(entry.status,QueueStatus.pending);
    expect(entry.server,isNull);
    expect(entry.operation.payload,expected.queueOriginal.payload);
    final marker=captures().single;
    expect(marker['operation_id'],id(60));
    expect(marker['digest'],expected.operation.digest);
    expect(marker['capture_session'],id(6));
    expect(marker['capture_request'],id(7));
    expect(marker['capture_revision'],1);
    expect(marker['issued'],issued.microsecondsSinceEpoch);
    expect(marker['expires'],issued.add(const Duration(hours:72)).microsecondsSinceEpoch);
    expect(marker['captured_at'],captured.microsecondsSinceEpoch);
    expect(marker['boot'],boot);
    expect(marker['uptime'],uptime.inMicroseconds);
    expect(marker['lock_epoch'],bindingState()['lock_epoch']);
    expect(marker['witness_hash'],matches(RegExp(r'^[0-9a-f]{64}$')));
    expect(captureQueue(),hasLength(2));
    final encrypted=latin1.decode(File('${directory.path}/offline.db').readAsBytesSync());
    expect(encrypted,isNot(contains(expected.operation.digest)));
    expect(encrypted,isNot(contains(id(6))));
    expect(encrypted,isNot(contains('CraftOS mobile own-attendance capture v1')));
    inspectCaptureDb((db) {
      db.execute('PRAGMA foreign_keys = ON');
      expect(db.select('PRAGMA foreign_keys').single['foreign_keys'],1);
      expect(db.select('PRAGMA foreign_key_check(attendance_capture)'),isEmpty);
      expect(()=>db.execute('DELETE FROM offline_queue WHERE operation_id=?',[id(60)]),
        throwsA(isA<SqliteException>()));
      expect(()=>db.execute("UPDATE attendance_capture SET digest=? WHERE operation_id=?",
        ['AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',id(60)]),throwsA(isA<SqliteException>()));
      expect(()=>db.execute("DELETE FROM attendance_capture WHERE operation_id=?",[id(60)]),
        throwsA(isA<SqliteException>()));
    });
    expect(captures().single,marker);
    expect(captureQueue(),hasLength(2));

    advance(const Duration(hours:1));
    final replay=await queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals);
    expect(replay.operation.payload,entry.operation.payload);
    expect(captures().single,marker);
    expect(captureQueue(),hasLength(2));
    await expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:[
        AttendanceInterval(AttendanceKind.work,fields.start,fields.end),
      ]),denied);
    await expectLater(queue.enqueue(entry.operation),denied);
    expect(captures().single,marker);

    // Explicit renewal is a fresh issuer, not a rewrite of the old capture.
    account=8;
    await renew(queue,9);
    final after=await queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals);
    expect(after.operation.payload,entry.operation.payload);
    expect(captures().single,marker);
    expect(bindingState()['grant_session'],id(8));
    expect(captureQueue(),hasLength(2));
    // The prior interval cannot be admitted as a *new* current-grant capture.
    await expectLater(queue.captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    advance(const Duration(hours:4));
    final later=attendanceInputs(captured.add(const Duration(hours:1)));
    final fresh=await queue.captureOwnAttendance(operationId:id(62),
      start:later.start,end:later.end,intervals:later.intervals);
    expect(fresh.status,QueueStatus.pending);
    expect(captures(),hasLength(2));
    expect(captures().last['capture_session'],id(8));
    expect(captures().last['capture_revision'],2);
    expect(captures().first,marker);
    expect(captureQueue(),hasLength(3));
  }));

  test('generic lookalike or legacy time row is never promoted into typed capture', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    advance(const Duration(hours:4));
    final fields=attendanceInputs(issued);
    final lookalike=AttendanceCaptureBinding(operation:OwnAttendanceOperation(
      scope:scope,operationId:id(60),captureRevision:1,capturedAt:instant(time),
      start:fields.start,end:fields.end,intervals:fields.intervals),
      origin:origin.origin,captureSession:id(6),captureRequest:id(7),
      issued:instant(issued),expires:instant(issued.add(const Duration(hours:72))));
    await queue.enqueue(lookalike.queueOriginal);
    final before=captureQueue();
    await expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(captures(),isEmpty);
    expect(captureQueue(),before);
    // The earlier binding schema still seals with the same key and rows.
    dropGrantSession();
    await expectLater(queue.captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(bindingState()['grant_session'],isNull);
    expect(bindingState()['remaining'],0);
    expect(captures(),isEmpty);
    expect(captureQueue(),before);
    account=8;advance(const Duration(seconds:1));
    final newIssued=time;
    await renew(queue,9);
    advance(const Duration(hours:4));
    final later=attendanceInputs(newIssued);
    await queue.captureOwnAttendance(operationId:id(61),
      start:later.start,end:later.end,intervals:later.intervals);
    expect(captures().single['operation_id'],id(61));
    expect(captureQueue().first,before.single);
  }));

  test('typed admission denies at exact 72h boundary and wrong profile or origin without creating additional evidence', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    advance(const Duration(hours:72)-const Duration(microseconds:1));
    final fields=attendanceInputs(issued);
    final admitted=await queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals);
    expect(captures().single['captured_at'],time.microsecondsSinceEpoch);
    final original=captures().single;
    final foreign=(profile:scope.profile,membership:id(14));
    await expectLater(DeviceQueue(foreign,origin).captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    await expectLater(DeviceQueue(scope,origin.replace(port:origin.port==65535?65534:origin.port+1)).captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(captures().single,original);
    advance(const Duration(microseconds:1));
    await expectLater(queue.captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(bindingState()['remaining'],0);
    expect(captures().single,original);
    expect(captureQueue().single['payload'],admitted.operation.payload);
  }));

  test('typed insert and marker rollback together when known loss arrives during held second clock', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    await queue.enqueue(operation);
    advance(const Duration(hours:4));
    final fields=attendanceInputs(issued);
    final before=captureQueue();
    holdClockAt=clockCount+2;
    clockArrived=Completer<void>();clockRelease=Completer<void>();
    final waiting=expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    await clockArrived!.future;
    final lock=queue.lockForReauthorization();
    clockRelease!.complete();
    await waiting;
    await lock;
    holdClockAt=null;
    expect(bindingState()['remaining'],0);
    expect(captures(),isEmpty);
    expect(captureQueue(),before);
  }));

  test('typed insert and marker rollback together at elapsed expiry during held second clock', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    await queue.enqueue(operation);
    advance(const Duration(hours:72)-const Duration(microseconds:1));
    final fields=attendanceInputs(issued);
    final before=captureQueue();
    holdClockAt=clockCount+2;
    clockArrived=Completer<void>();clockRelease=Completer<void>();
    final waiting=expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    await clockArrived!.future;
    advance(const Duration(microseconds:1));
    clockRelease!.complete();
    await waiting;
    holdClockAt=null;
    expect(bindingState()['remaining'],0);
    expect(captures(),isEmpty);
    expect(captureQueue(),before);
  }));

  test('typed capture races through one gate, no duplicate; corrupted marker schema or original denied', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    advance(const Duration(hours:4));
    final fields=attendanceInputs(issued);
    holdClockAt=clockCount+2;
    clockArrived=Completer<void>();clockRelease=Completer<void>();
    final first=queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals);
    await clockArrived!.future;
    await expectLater(DeviceQueue(scope,origin).captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    clockRelease!.complete();
    final committed=await first;
    holdClockAt=null;
    expect(captures(),hasLength(1));
    expect(captureQueue(),hasLength(1));
    expect((await queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals)).operation.payload,committed.operation.payload);
    // Manipulate only this disposable synthetic encrypted database as a
    // negative corruption control. No product mutator is introduced.
    inspectCaptureDb((db) {
      db.execute('UPDATE offline_queue SET payload=? WHERE operation_id=?',
        ['synthetic damaged original',id(60)]);
    });
    final broken=captureQueue();
    await expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(captureQueue(),broken);
    expect(captures(),hasLength(1));
    inspectCaptureDb((db) {
      db.execute('DROP TRIGGER attendance_capture_no_update');
    });
    await expectLater(queue.captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(captureQueue(),broken);
    expect(captures(),hasLength(1));
    expect(inspectCaptureDb((db)=>db.select(
      "SELECT name FROM sqlite_master WHERE name='attendance_capture_no_update'",
    )),isEmpty);
  }));

  test('unknown partial marker schema is not silently repaired or populated', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    await queue.enqueue(operation);
    advance(const Duration(hours:4));
    final fields=attendanceInputs(issued);
    inspectCaptureDb((db) {
      db.execute('CREATE TABLE attendance_capture(operation_id TEXT PRIMARY KEY)');
    });
    final schema=inspectCaptureDb((db)=>db.select(
      "SELECT sql FROM sqlite_master WHERE name='attendance_capture'",
    ).single['sql']);
    final prior=captureQueue();
    await expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(inspectCaptureDb((db)=>db.select(
      "SELECT sql FROM sqlite_master WHERE name='attendance_capture'",
    ).single['sql']),schema);
    expect(captureQueue(),prior);
    expect(captures(),isEmpty);
  }));


  test('typed caller cannot alter intervals during native wait; invalid input and reboot deny new evidence', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    advance(const Duration(hours:4));
    final fields=attendanceInputs(issued);
    await expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:instant(issued.subtract(const Duration(microseconds:1))),
      end:fields.end,intervals:fields.intervals),denied);
    await expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:instant(time.add(const Duration(microseconds:1))),
      intervals:fields.intervals),denied);
    await expectLater(queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:[
        AttendanceInterval(AttendanceKind.work,fields.start,fields.end),
        ...fields.intervals,
      ]),denied);
    expect(captures(),isEmpty);
    expect(captureQueue(),isEmpty);
    holdClockAt=clockCount+1;
    clockArrived=Completer<void>();clockRelease=Completer<void>();
    final mutable=List<AttendanceInterval>.of(fields.intervals);
    final waiting=queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:mutable);
    await clockArrived!.future;
    mutable.clear();
    clockRelease!.complete();
    final result=await waiting;
    holdClockAt=null;
    final raw=jsonDecode(result.operation.payload) as Map;
    expect((raw['time'] as Map)['intervals'],hasLength(3));
    final original=captures().single;
    boot='new-boot';
    await expectLater(queue.captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(bindingState()['remaining'],0);
    expect(captures().single,original);
    expect(captureQueue(),hasLength(1));
  }));

  test('missing independent native witness denies a typed capture and preserves original row', () => trusted(() async {
    final queue=DeviceQueue(scope,origin);
    final issued=time;
    await queue.authorize(await login(),challenge(7,0),create:true);
    advance(const Duration(hours:4));
    final fields=attendanceInputs(issued);
    await queue.captureOwnAttendance(operationId:id(60),
      start:fields.start,end:fields.end,intervals:fields.intervals);
    final before=captureQueue();
    final marker=captures().single;
    witnesses.clear();
    await expectLater(queue.captureOwnAttendance(operationId:id(61),
      start:fields.start,end:fields.end,intervals:fields.intervals),denied);
    expect(bindingState()['remaining'],0);
    expect(captureQueue(),before);
    expect(captures().single,marker);
  }));

}
