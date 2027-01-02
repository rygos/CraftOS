// Optional three-process synthetic test. The temporary fixture directory
// belongs exclusively to this test; nothing here is a production credential.
import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sqlite3/sqlite3.dart';

import 'first_binding_fixture.dart';

class _DirectHttp extends HttpOverrides {}

String _id(int value) => '00000000-0000-0000-0000-00000000000$value';
Uint8List _random() =>
    Uint8List.fromList(List.generate(32, (_) => Random.secure().nextInt(256)));

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  final phase = Platform.environment['CRAFTOS_CONTINUITY_PHASE'];
  final path = Platform.environment['CRAFTOS_CONTINUITY_DIRECTORY'];
  test('three-process durable native witness denial; no online recovery', () async {
    final directory = Directory(path!);
    File file(String name) => File('${directory.path}/$name');
    final fixtureKey = file('synthetic-key.fixture');
    final marker = file('synthetic-witness.fixture');
    final originFile = file('synthetic-origin.fixture');
    if (phase == 'prepare') fixtureKey.writeAsBytesSync(_random(),flush:true);
    final key = fixtureKey.readAsBytesSync();
    final scope = (profile:(tenant:_id(1),company:_id(2),user:_id(3),device:_id(5)),membership:_id(4));
    final now = DateTime.utc(2031,4,17);
    final operation = OfflineOperation('operation-a',1,OperationKind.report,'synthetic-restart-unsent');
    const channel = MethodChannel('de.craftos/offline-device/v1');
    final messenger = TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    var denyKey = false;
    var accesses = 0;
    messenger.setMockMethodCallHandler(channel,(call) async {
      if (call.method == 'clock') { return {
        'utc':now.microsecondsSinceEpoch,'uptime':1000000,'boot':'same-boot',
      }; }
      if (call.method == 'rotateContinuity') {
        if (marker.existsSync()) marker.deleteSync();
        marker.writeAsBytesSync(_random(),flush:true);
        return marker.readAsBytesSync();
      }
      if (call.method == 'invalidateContinuity') {
        if (marker.existsSync()) marker.deleteSync();
        return true;
      }
      if (call.method == 'continuity') {
        if (!marker.existsSync()) throw PlatformException(code:'missing');
        return marker.readAsBytesSync();
      }
      if (call.method != 'access') throw PlatformException(code:'unexpected');
      accesses++;
      if (denyKey) throw PlatformException(code:'device-confirmation-denied');
      final args = call.arguments as Map;
      return {
        if (args.containsKey('firstOrigin')) 'firstBinding': firstBinding(args),
        'directory':directory.path,'key':key,'publicKey':Uint8List(91),'signature':Uint8List(8),
      };
    });

    try {
      if (phase == 'prepare') {
        final cert = file('synthetic-cert.pem'), private = file('synthetic-tls.pem');
        final generated = await Process.run('openssl',['req','-x509','-newkey','rsa:2048',
          '-nodes','-days','1','-subj','/CN=localhost','-addext','subjectAltName=IP:127.0.0.1',
          '-keyout',private.path,'-out',cert.path]);
        expect(generated.exitCode,0);
        final tls = SecurityContext()..useCertificateChain(cert.path)..usePrivateKey(private.path);
        final trust = SecurityContext(withTrustedRoots:false)..setTrustedCertificates(cert.path);
        final server=await HttpServer.bindSecure(InternetAddress.loopbackIPv4,0,tls);
        final origin=Uri.parse('https://127.0.0.1:${server.port}');
        originFile.writeAsStringSync(origin.toString(),flush:true);
        final access='ss_${List.generate(64,(_)=>Random.secure().nextInt(16).toRadixString(16)).join()}';
        server.listen((request) async {
          final response=request.response;
          response.headers.contentType=ContentType.json;
          await request.drain<void>();
          final path=request.uri.path;
          final identity={'tenantId':_id(1),'companyId':_id(2),'userId':_id(3),'membershipId':_id(4),'sessionId':_id(6)};
          final grant={'deviceId':_id(5),'revision':1,'recordedAt':now.toIso8601String(),
             'expiresAt':now.add(const Duration(hours:72)).toIso8601String(),'state':'active'};
          final Object value;
          if(path=='/api/v1/auth/login') {
            value={'access':access,'sessionId':_id(6),'expiresAt':now.add(const Duration(minutes:30)).toIso8601String(),
             'absoluteEnd':now.add(const Duration(hours:12)).toIso8601String()};
          } else if(path=='/api/v1/tenants/choices') {
            value={'items':[{'id':_id(1),'name':'Synthetic tenant'}],'next':null};
          } else if(path=='/api/v1/tenants/${_id(1)}/organization') {
            value={'revision':1,'groups':[],'companies':[{'id':_id(2),'name':'Synthetic company','groupId':null}],'selected':null};
          } else if(path=='/api/v1/tenants/${_id(1)}/identity/companies/${_id(2)}/offline-access' && request.method=='GET') {
            value={'scope':identity,'hours':72,'serverTime':now.toIso8601String(),'devices':[],'next':null};
          } else {
            expect(path,'/api/v1/tenants/${_id(1)}/identity/companies/${_id(2)}/offline-access/${_id(5)}/authorizations');
            value={'scope':identity,'requestId':_id(7),'serverTime':now.toIso8601String(),'grant':grant};
          }
          if(path!='/api/v1/auth/login') expect(request.headers.value(HttpHeaders.authorizationHeader),'Bearer $access');
          response.write(jsonEncode(value));
          await response.close();
        });
        try {
          await HttpOverrides.runZoned(() async {
            final login=await PersonalOnlineSession.signIn(origin,handle:'synthetic',password:'synthetic-example',cancellation:OrderRequest());
            try {
              await login.tenants();
              await login.companies(scope.profile.tenant);
              login.selectCompany(scope.profile.company);
              final queue=DeviceQueue(scope,origin);
              await queue.authorize(login,(session:_id(6),request:_id(7),revision:0),create:true);
              await queue.enqueue(operation);
            } finally {login.invalidate();}
          },createHttpClient:(_)=>_DirectHttp().createHttpClient(trust));
        } finally { await server.close(force:true); }
        return;
      }

      // No server is listening in these two separate processes.
      final queue=DeviceQueue(scope,Uri.parse(originFile.readAsStringSync()));
      if (phase=='seal') {
        // Positive control: normal process restart on the same boot works.
        expect((await queue.entries()).single.operation.payload,operation.payload);
        denyKey=true;
        final count=accesses;
        await queue.lockForReauthorization();
        expect(accesses,count);
        expect(marker.existsSync(),isFalse);
      } else {
        expect(phase,'verify');
        expect(marker.existsSync(),isFalse);
        final denied=throwsA(isA<OfflineUnavailable>());
        await expectLater(queue.entries(),denied);
        expect(accesses,1);
      }
      final db=sqlite3.open(file('offline.db').path);
      try {
        final hex=key.map((b)=>b.toRadixString(16).padLeft(2,'0')).join();
        db.execute('PRAGMA key = "x\'$hex\'"');
        final row=db.select('SELECT remaining FROM grant_state').single;
        if (phase=='seal') {
          expect(row['remaining'] as int,greaterThan(0));
        } else {
          expect(row['remaining'],0);
        }
        final queued=db.select('SELECT status,payload FROM offline_queue').single;
        expect(queued['status'],'pending');
        expect(queued['payload'],operation.payload);
      } finally { db.close(); }
    } finally {
      messenger.setMockMethodCallHandler(channel,null);
      key.fillRange(0,key.length,0);
    }
  },skip:path==null || phase==null,);
}
