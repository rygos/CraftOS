import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:flutter/services.dart';
import 'package:craftos_mobile/offline/own_attendance.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';

import 'first_binding_fixture.dart';

class _Direct extends HttpOverrides {}

String _uuid() {
  final random = Random.secure();
  final bytes = List.generate(16, (_) => random.nextInt(256));
  bytes[6] = (bytes[6] & 15) | 64;
  bytes[8] = (bytes[8] & 63) | 128;
  final hex = bytes.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-${hex.substring(12, 16)}-${hex.substring(16, 20)}-${hex.substring(20)}';
}

/// The test holds its own regular personal bearer exclusively in memory.
/// Unlike product, this synthetic test owns a local ephemeral software key
/// and can issue both fixed-domain proofs on one actual personal session.
/// No path in the production sender falls back to this fixture.
void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  final path = Platform.environment['CRAFTOS_LIVE_ATTENDANCE_FILE'];
  test('actual Kestrel TLS accepts Flutter canonical attendance proof and exact receipts only', () async {
    final input = File(path!);
    expect((await input.stat()).mode & 0x3f, 0);
    final data = jsonDecode(await input.readAsString()) as Map<String, dynamic>;
    final origin = Uri.parse(data['origin'] as String);
    expect(origin.scheme, 'https');
    expect(origin.host, '127.0.0.1');
    final scope = (
      profile: (
        tenant: data['tenant'] as String,
        company: data['company'] as String,
        user: data['user'] as String,
        device: _uuid(),
      ),
      membership: data['membership'] as String,
    );
    final client = _Direct().createHttpClient(
      SecurityContext(withTrustedRoots: false)
        ..setTrustedCertificates(data['ca'] as String),
    );
    client.connectionTimeout = const Duration(seconds: 8);
    final keyDir = Directory.systemTemp.createTempSync(
      'craftos-attendance-live-key-',
    );
    final keyFile = '${keyDir.path}/synthetic-key.pem';
    String? access;
    try {
      Future<OrderHttpReply> call(
        String route, {
        String method = 'GET',
        Map<String, Object?>? body,
      }) async {
        final uri = Uri(path: route);
        expect(uri.hasAuthority, isFalse);
        final req = await client.openUrl(method, origin.resolveUri(uri));
        req.followRedirects = false;
        if (access != null) {
          req.headers.set(HttpHeaders.authorizationHeader, 'Bearer $access');
        }
        if (body != null) {
          req.headers.contentType = ContentType.json;
          req.write(jsonEncode(body));
        }
        final res = await req.close().timeout(const Duration(seconds: 10));
        final bytes = <int>[];
        await res
            .forEach((chunk) {
              if (bytes.length + chunk.length > 65536) {
                fail('bounded fixture response');
              }
              bytes.addAll(chunk);
            })
            .timeout(const Duration(seconds: 10));
        return OrderHttpReply(
          res.statusCode,
          res.headers[HttpHeaders.contentTypeHeader]?.single ?? '',
          utf8.decode(bytes),
        );
      }

      Map<String, dynamic> object(OrderHttpReply response, int status) {
        expect(response.status, status);
        return jsonDecode(response.body) as Map<String, dynamic>;
      }

      final login = object(
        await call(
          '/api/v1/auth/login',
          method: 'POST',
          body: {
            'handle': data['handle'],
            'password': data['password'],
            'device': 'Synthetic Flutter QA',
          },
        ),
        200,
      );
      access = login['access'] as String;
      expect(access.startsWith('ss_'), isTrue);
      final session = login['sessionId'] as String;
      final dir =
          '/api/v1/tenants/${scope.profile.tenant}/identity/companies/${scope.profile.company}/offline-access';
      final directory = object(await call(dir), 200);
      expect(directory['scope'], {
        'tenantId': scope.profile.tenant,
        'companyId': scope.profile.company,
        'userId': scope.profile.user,
        'membershipId': scope.membership,
        'sessionId': session,
      });
      final generated = await Process.run('openssl', [
        'ecparam',
        '-name',
        'prime256v1',
        '-genkey',
        '-noout',
        '-out',
        keyFile,
      ]);
      expect(generated.exitCode, 0);
      final public = await Process.run('openssl', [
        'pkey',
        '-in',
        keyFile,
        '-pubout',
        '-outform',
        'DER',
      ], stdoutEncoding: null);
      expect(public.exitCode, 0);
      final publicKey = Uint8List.fromList(public.stdout as List<int>);
      Future<Uint8List> signBytes(List<int> bytes) async {
        final proc = await Process.start('openssl', [
          'dgst',
          '-sha256',
          '-sign',
          keyFile,
        ]);
        final out = proc.stdout.expand((x) => x).toList();
        final error = proc.stderr.drain<void>();
        proc.stdin.add(bytes);
        await proc.stdin.close();
        expect(await proc.exitCode, 0);
        await error;
        return Uint8List.fromList(await out);
      }

      final requestId = _uuid();
      final grantDomain =
          'CraftOS offline v1\n${scope.profile.tenant}/${scope.profile.company}/${scope.profile.user}/${scope.membership}/${scope.profile.device}\n$session/$requestId/0';
      final grantSignature = await signBytes(ascii.encode(grantDomain));
      final grantResponse = object(
        await call(
          '$dir/${scope.profile.device}/authorizations',
          method: 'POST',
          body: {
            'requestId': requestId,
            'revision': 0,
            'publicKey': base64Encode(publicKey),
            'signature': base64Encode(grantSignature),
          },
        ),
        200,
      );
      expect(grantResponse['requestId'], requestId);
      expect(grantResponse['scope'], directory['scope']);
      final granted = grantResponse['grant'] as Map<String, dynamic>;
      expect(granted['state'], 'active');
      expect(granted['deviceId'], scope.profile.device);
      expect(granted['revision'], 1);
      final issued = AttendanceInstant.parseExact(
        granted['recordedAt'] as String,
      );
      final expires = AttendanceInstant.parseExact(
        granted['expiresAt'] as String,
      );
      AttendanceInstant after(int microseconds) => AttendanceInstant.utc(
        issued.date.add(Duration(microseconds: microseconds)),
      );
      final start = after(1000),
          mid = after(11000),
          pause = after(22000),
          end = after(33000),
          captureAt = after(34000);
      final wait = Stopwatch()..start();
      while (!AttendanceInstant.parseExact(
        object(await call(dir), 200)['serverTime'] as String,
      ).date.isAfter(captureAt.date)) {
        if (wait.elapsed > const Duration(seconds: 5)) {
          fail('real server clock did not pass synthetic interval');
        }
        await Future<void>.delayed(const Duration(milliseconds: 20));
      }
      AttendanceCaptureBinding capture(String id, {bool changed = false}) =>
          AttendanceCaptureBinding(
            operation: OwnAttendanceOperation(
              scope: scope,
              operationId: id,
              captureRevision: 1,
              capturedAt: captureAt,
              start: start,
              end: end,
              intervals: [
                AttendanceInterval(
                  AttendanceKind.work,
                  changed ? after(1001) : start,
                  mid,
                ),
                AttendanceInterval(AttendanceKind.travel, mid, pause),
                AttendanceInterval(AttendanceKind.pause, pause, end),
              ],
            ),
            origin: origin.origin,
            captureSession: session,
            captureRequest: requestId,
            issued: issued,
            expires: expires,
          );
      final current = AttendanceGrantContext(
        scope: scope,
        origin: origin.origin,
        session: session,
        revision: 1,
        expiresAt: expires.date,
        active: true,
        bootContinuous: true,
      );
      Future<AttendanceDelivery> prepare(AttendanceCaptureBinding original) =>
          AttendanceDelivery.prepare(original, current, (request) async {
            expect(request.scope, scope);
            expect(request.session, session);
            expect(request.currentRevision, 1);
            return (
              publicKey: publicKey,
              signature: await signBytes(request.canonicalBytes),
            );
          });
      final first = capture(_uuid());
      final delivery = await prepare(first);
      final appliedReply = await call(
        delivery.path.path,
        method: 'POST',
        body: delivery.body,
      );
      expect(appliedReply.status, 201);
      final applied = AttendanceReceipt.verify(first, appliedReply);
      expect(applied.state, QueueStatus.acknowledged);
      expect(applied.timesheetId, isNotNull);
      // Actual retry uses the original immutable ID and proof domain. No
      // synthetic device claim and no local queue mutation is performed.
      final replay = await prepare(first);
      final replayReply = await call(
        replay.path.path,
        method: 'POST',
        body: replay.body,
      );
      expect(replayReply.status, 200);
      expect(
        AttendanceReceipt.verify(first, replayReply).canonicalReceipt,
        applied.canonicalReceipt,
      );
      final changed = capture(first.operation.operationId, changed: true);
      final changedDelivery = await prepare(changed);
      final generic = await call(
        changedDelivery.path.path,
        method: 'POST',
        body: changedDelivery.body,
      );
      expect(generic.status, 409);
      expect(
        () => AttendanceReceipt.verify(first, generic),
        throwsFormatException,
      );
      final collision = capture(_uuid());
      final collisionDelivery = await prepare(collision);
      final conflictReply = await call(
        collisionDelivery.path.path,
        method: 'POST',
        body: collisionDelivery.body,
      );
      expect(conflictReply.status, 201);
      final terminal = AttendanceReceipt.verify(collision, conflictReply);
      expect(terminal.state, QueueStatus.conflict);
      expect(terminal.timesheetId, isNull);
      final conflictReplay = await call(
        collisionDelivery.path.path,
        method: 'POST',
        body: collisionDelivery.body,
      );
      expect(conflictReplay.status, 200);
      expect(
        AttendanceReceipt.verify(collision, conflictReplay).canonicalReceipt,
        terminal.canonicalReceipt,
      );
      // The old grant-domain signature is not an attendance proof.
      final falseProof = await call(
        delivery.path.path,
        method: 'POST',
        body: {...delivery.body, 'signature': base64Encode(grantSignature)},
      );
      expect(falseProof.status, 403);
      expect(
        () => AttendanceReceipt.verify(first, falseProof),
        throwsFormatException,
      );
      object(
        await call(
          '$dir/${scope.profile.device}/revocations',
          method: 'POST',
          body: {'requestId': _uuid(), 'revision': 1},
        ),
        200,
      );
      final revoked = await call(
        delivery.path.path,
        method: 'POST',
        body: delivery.body,
      );
      expect(revoked.status, 403);
      expect(
        () => AttendanceReceipt.verify(first, revoked),
        throwsFormatException,
      );
      expect(
        (await call('/api/v1/sessions/$session', method: 'DELETE')).status,
        204,
      );
      final expired = await call(
        delivery.path.path,
        method: 'POST',
        body: delivery.body,
      );
      expect(expired.status, 401);
      expect(
        () => AttendanceReceipt.verify(first, expired),
        throwsFormatException,
      );
      access = null;
    } finally {
      access = null;
      client.close(force: true);
      keyDir.deleteSync(recursive: true);
    }
  }, skip: path == null);

  test('actual Kestrel TLS sole personal session authorizes, renews and seals on real 401', () async {
    final input = File(path!);
    expect((await input.stat()).mode & 0x3f, 0);
    final data = jsonDecode(await input.readAsString()) as Map<String,dynamic>;
    final origin = Uri.parse(data['origin'] as String);
    expect(origin.scheme,'https');
    expect(origin.host,'127.0.0.1');
    final scope = (
      profile:(tenant:data['tenant'] as String,company:data['company'] as String,
        user:data['user'] as String,device:_uuid()),
      membership:data['membership'] as String,
    );
    final directory=Directory.systemTemp.createTempSync('craftos-grant-live-');
    final keyPath='${directory.path}/synthetic-proof.pem';
    final generated=await Process.run('openssl',['ecparam','-name','prime256v1','-genkey','-noout','-out',keyPath]);
    expect(generated.exitCode,0);
    final public=await Process.run('openssl',['pkey','-in',keyPath,'-pubout','-outform','DER'],stdoutEncoding:null);
    expect(public.exitCode,0);
    final publicKey=Uint8List.fromList(public.stdout as List<int>);
    final key=Uint8List.fromList(List.generate(32,(_)=>Random.secure().nextInt(256)));
    Uint8List? witness;
    final elapsed=Stopwatch()..start();
    final trust=SecurityContext(withTrustedRoots:false)..setTrustedCertificates(data['ca'] as String);
    final messenger=TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    const channel=MethodChannel('de.craftos/offline-device/v1');
    messenger.setMockMethodCallHandler(channel,(call) async {
      if(call.method=='clock') {
        return {'utc':DateTime.now().toUtc().microsecondsSinceEpoch,
          'uptime':elapsed.elapsedMicroseconds,'boot':'synthetic-live-boot'};
      }
      final args=call.arguments as Map;
      expect(args['profile'],[scope.profile.tenant,scope.profile.company,scope.profile.user,scope.membership,scope.profile.device]);
      if(call.method=='continuity') return witness ?? (throw PlatformException(code:'missing'));
      if(call.method=='invalidateContinuity') {witness=null;return true;}
      if(call.method=='rotateContinuity') return witness=Uint8List.fromList(List.generate(32,(_)=>Random.secure().nextInt(256)));
      expect(call.method,'access');
      final challenge=args['challenge'];
      final result=<String,Object>{'directory':directory.path,'key':key};
      if (args.containsKey('firstOrigin')) result['firstBinding'] = firstBinding(args);
      if(challenge is List) {
        final proof=ascii.encode('CraftOS offline v1\n${scope.profile.tenant}/${scope.profile.company}/${scope.profile.user}/${scope.membership}/${scope.profile.device}\n${challenge[0]}/${challenge[1]}/${challenge[2]}');
        final proc=await Process.start('openssl',['dgst','-sha256','-sign',keyPath]);
        final out=proc.stdout.expand((x)=>x).toList();
        final err=proc.stderr.drain<void>();
        proc.stdin.add(proof);await proc.stdin.close();
        expect(await proc.exitCode,0);await err;
        result.addAll({'publicKey':publicKey,'signature':Uint8List.fromList(await out)});
      }
      return result;
    });
    final owners=<PersonalOnlineSession>[];
    try {
      await HttpOverrides.runZoned(() async {
        final first=await PersonalOnlineSession.signIn(origin,
          handle:data['handle'] as String,password:data['password'] as String,cancellation:OrderRequest());
        owners.add(first);
        await first.tenants();
        await first.companies(scope.profile.tenant);
        first.selectCompany(scope.profile.company);
        final queue=DeviceQueue(scope,origin);
        final request=_uuid();
        await queue.authorize(first,(session:first.sessionId,request:request,revision:0),create:true);
        final operation=OfflineOperation('synthetic-grant-live',1,OperationKind.report,'synthetic pending');
        await queue.enqueue(operation);
        await queue.recheck(first);
        await queue.authorize(first,(session:first.sessionId,request:request,revision:0));
        expect((await queue.entries()).single.operation.payload,operation.payload);
        // Actual server clock must advance before next immutable revision.
        await Future<void>.delayed(const Duration(milliseconds:20));
        final renewed=await queue.renew(handle:data['handle'] as String,password:data['password'] as String,request:_uuid());
        owners.add(renewed);
        expect(renewed.sessionId,isNot(first.sessionId));
        expect(first.isValid,isFalse);
        expect(await first.logout(),isFalse);
        await queue.recheck(renewed);
        expect((await queue.entries()).single.status,QueueStatus.pending);
        // A separate *test-only* controller simulates the account revoking a
        // live session on another device. No product bearer is exposed.
        final controller=_Direct().createHttpClient(trust);
        String? controlAccess;
        try {
          final req=await controller.postUrl(origin.resolve('/api/v1/auth/login'));
          req.followRedirects=false;
          req.headers.contentType=ContentType.json;
          req.write(jsonEncode({'handle':data['handle'],'password':data['password'],'device':'Synthetic revocation QA'}));
          final response=await req.close();
          expect(response.statusCode,200);
          final bytes=<int>[];
          await response.forEach((chunk) {bytes.addAll(chunk);expect(bytes.length,lessThan(4096));});
          final body=utf8.decode(bytes);
          final identity=jsonDecode(body) as Map<String,dynamic>;
          controlAccess=identity['access'] as String;
          Future<void> revoke(String session) async {
            final request=await controller.deleteUrl(origin.resolve('/api/v1/sessions/$session'));
            request.followRedirects=false;
            request.headers.set(HttpHeaders.authorizationHeader,'Bearer $controlAccess');
            final reply=await request.close();
            expect(reply.statusCode,204);
            await reply.drain<void>();
          }
          await revoke(renewed.sessionId);
          await revoke(identity['sessionId'] as String);
        } finally {
          controlAccess=null;
          controller.close(force:true);
        }
        await expectLater(queue.recheck(renewed),throwsA(isA<OfflineUnavailable>()));
        expect(renewed.isValid,isFalse);
        expect(witness,isNull);
        await expectLater(queue.entries(),throwsA(isA<OfflineUnavailable>()));
        expect(await renewed.logout(),isFalse);
      },createHttpClient:(_)=>_Direct().createHttpClient(trust));
    } finally {
      for(final owner in owners) {owner.invalidate();}
      messenger.setMockMethodCallHandler(channel,null);
      key.fillRange(0,key.length,0);
      directory.deleteSync(recursive:true);
    }
  },skip:path==null);

}
