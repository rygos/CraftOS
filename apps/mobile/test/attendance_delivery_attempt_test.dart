import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data' show Int64List;
import 'dart:math';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/offline/own_attendance.dart';
import 'package:craftos_mobile/offline/own_attendance_page.dart';
import 'package:material_ui/material_ui.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sqlite3/sqlite3.dart';

String id(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';
final scope = (profile:(tenant:id(1),company:id(2),user:id(3),device:id(5)),membership:id(4));
final denied = throwsA(isA<OfflineUnavailable>());
class _Direct extends HttpOverrides {}

/// Actual private TLS connection and SQLCipher file. Only the test emulates
/// the native device clock/witness/prompt and owns an ephemeral P-256 file key.
/// Actual native dispatchers are never substituted for physical-device proof.
final class _DeliveryFixture {
  _DeliveryFixture(this.directory,this.server,this.trust,this.publicKey,this.keyFile,this.publicFile);
  final Directory directory;
  final HttpServer server;
  final SecurityContext trust;
  final Uint8List publicKey;
  final String keyFile,publicFile;
  final key=Uint8List.fromList(List.generate(32,(_)=>Random.secure().nextInt(256)));
  final token='ss_${List.generate(64,(_)=>Random.secure().nextInt(16).toRadixString(16)).join()}';
  final owners=<PersonalOnlineSession>[];
  final captured=<String,AttendanceCaptureBinding>{};
  final remote=<String,Map<String,Object?>>{};
  Uint8List? witness;
  DateTime time=DateTime.now().toUtc().subtract(const Duration(hours:1));
  Duration uptime=const Duration(hours:1);
  String boot='synthetic-boot';
  int account=6,revision=0,signs=0,posts=0,clockCount=0,directoryReads=0,authorizationPosts=0;
  int orderReads=0;
  bool dropDirectoryReply=false;
  String? grantRequest;
  DateTime? grantIssued,grantExpires;
  Duration? nextLoginLifetime;
  String state='active';
  int status=201;
  bool conflict=false,wrongDigest=false,dropReply=false,missingSigner=false,holdAck=false,malformedProof=false,extraProofField=false;
  int? holdClockAt;
  Completer<void>? signArrived,signRelease,signFinished,responseArrived,responseRelease,clockArrived,clockRelease;
  Completer<void>? invalidateArrived,invalidateRelease;
  Completer<void>? accessArrived,accessRelease,directoryArrived,directoryRelease;
  DateTime? directoryServerTime;
  bool missingInspectionKey=false;
  final inspectionCalls=<String>[];
  final inspectionAccess=<Map<Object?,Object?>>[];
  late DeviceQueue queue;
  late PersonalOnlineSession owner;
  Uri get origin=>Uri.parse('https://127.0.0.1:${server.port}');
  static const channel=MethodChannel('de.craftos/offline-device/v1');
  static TestDefaultBinaryMessenger get messenger =>
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;

  static Future<_DeliveryFixture> create() async {
    final directory=Directory.systemTemp.createTempSync('craftos-protected-attendance-');
    try {
      final cert='${directory.path}/cert.pem', tls='${directory.path}/tls.pem',
          sign='${directory.path}/synthetic-sign.pem', pub='${directory.path}/public.pem';
      Future<void> run(List<String> args) async {
        final result=await Process.run('openssl',args);
        expect(result.exitCode,0);
      }
      await run(['req','-x509','-newkey','rsa:2048','-nodes','-days','1',
        '-subj','/CN=localhost','-addext','subjectAltName=IP:127.0.0.1','-out',cert,'-keyout',tls]);
      await run(['ecparam','-name','prime256v1','-genkey','-noout','-out',sign]);
      await run(['pkey','-in',sign,'-pubout','-out',pub]);
      final der=await Process.run('openssl',['pkey','-in',sign,'-pubout','-outform','DER'],stdoutEncoding:null);
      expect(der.exitCode,0);
      final context=SecurityContext()..useCertificateChain(cert)..usePrivateKey(tls);
      final trust=SecurityContext(withTrustedRoots:false)..setTrustedCertificates(cert);
      final server=await HttpServer.bindSecure(InternetAddress.loopbackIPv4,0,context);
      final fixture=_DeliveryFixture(directory,server,trust,Uint8List.fromList(der.stdout as List<int>),sign,pub);
      server.listen(fixture._handle);
      messenger.setMockMethodCallHandler(channel,fixture._native);
      return fixture;
    } catch (_) {
      directory.deleteSync(recursive:true);
      rethrow;
    }
  }

  Future<T> trusted<T>(Future<T> Function() task)=>HttpOverrides.runZoned(
    task,createHttpClient:(_)=>_Direct().createHttpClient(trust),
  );

  void advance(Duration amount) {time=time.add(amount);uptime+=amount;}
  List<String> get profile=>[id(1),id(2),id(3),id(4),id(5)];
  Future<Uint8List> _signature(List<int> message) async {
    final proc=await Process.start('openssl',['dgst','-sha256','-sign',keyFile]);
    final output=proc.stdout.expand((x)=>x).toList();
    final error=proc.stderr.drain<void>();
    proc.stdin.add(message);await proc.stdin.close();
    expect(await proc.exitCode,0);await error;
    return Uint8List.fromList(await output);
  }

  Future<Object?> _native(MethodCall call) async {
    inspectionCalls.add(call.method);
    if(call.method=='clock') {
      clockCount++;
      if(clockCount==holdClockAt) {
        clockArrived!.complete();
        await clockRelease!.future;
      }
      return {'utc':time.microsecondsSinceEpoch,'uptime':uptime.inMicroseconds,'boot':boot};
    }
    var args=call.arguments as Map;
    expect(args['profile'],profile);
    if(call.method=='continuity') return witness ?? (throw PlatformException(code:'missing'));
    if(call.method=='rotateContinuity') return witness=Uint8List.fromList(List.generate(32,(_)=>Random.secure().nextInt(256)));
    if(call.method=='invalidateContinuity') {
      witness=null;
      if(invalidateArrived case final arrived? when !arrived.isCompleted) {
        arrived.complete();
        await invalidateRelease!.future;
      }
      return true;
    }
    if(call.method=='access') {
      inspectionAccess.add(Map<Object?,Object?>.of(args));
      if(accessArrived case final arrived? when !arrived.isCompleted) {
        arrived.complete();
        await accessRelease!.future;
      }
      if(missingInspectionKey) throw PlatformException(code:'missing');
      final result=<String,Object>{'directory':directory.path,'key':key};
      final challenge=args['challenge'];
      if(challenge is List) {
        final domain='CraftOS offline v1\n${profile.join('/')}\n${challenge[0]}/${challenge[1]}/${challenge[2]}';
        result.addAll({'publicKey':publicKey,'signature':await _signature(ascii.encode(domain))});
      }
      return result;
    }
    expect(call.method,'signAttendanceDelivery');
    expect(args.keys.toSet(),{'profile','session','revision','digest','witness','boot','observedUtc','observedUptime','remaining'});
    final wire=args;
    args={...wire};
    for(final field in ['revision','observedUtc','observedUptime','remaining']) {
      final number=wire[field];
      expect(number,isA<Int64List>());
      final typed=number as Int64List;
      expect(typed.length,1);
      args[field]=typed.single;
    }
    expect(args['session'],id(account));
    expect(args['revision'],revision);
    expect(args['boot'],boot);
    expect(args['witness'],witness);
    expect(args['observedUtc'],lessThanOrEqualTo(time.microsecondsSinceEpoch));
    expect(args['observedUptime'],lessThanOrEqualTo(uptime.inMicroseconds));
    expect(args['remaining'],greaterThan(0));
    expect(captured.values.any((b)=>b.operation.digest==args['digest']),isTrue);
    signs++;
    final domain='CraftOS mobile own-attendance delivery v1\n${args['session']}/${args['revision']}\n${args['digest']}';
    try {
      signArrived?.complete();
      await signRelease?.future;
      if(missingSigner) throw MissingPluginException('synthetic unavailable');
      // Deliberately allow an already-started synthetic proof to finish late:
      // the protected Dart attempt, not this mock, must reject stale results.
      return {'publicKey':malformedProof?Uint8List(91):publicKey,
        'signature':await _signature(ascii.encode(domain)),if(extraProofField)'unexpected':true};
    } finally { signFinished?.complete(); }
  }

  Map<String,Object?> get identity=>{'tenantId':id(1),'companyId':id(2),'userId':id(3),'membershipId':id(4),'sessionId':id(account)};
  Map<String,Object?> get head=>{'deviceId':id(5),'revision':revision,
    'recordedAt':grantIssued!.toIso8601String(),
    'expiresAt':state=='revoked'?null:grantExpires!.toIso8601String(),'state':state};
  String get prefix=>'/api/v1/tenants/${id(1)}/identity/companies/${id(2)}/offline-access';
  String get deliverPath=>'/api/v1/tenants/${id(1)}/time-tracking/companies/${id(2)}/me/mobile-attendance';

  Future<void> _handle(HttpRequest request) async {
    final response=request.response;
    final path=request.uri.path;
    response.headers.contentType=ContentType.json;
    try {
      if(path=='/api/v1/auth/login') {
        expect(request.headers.value(HttpHeaders.authorizationHeader),isNull);
        await request.drain<void>();
        account++;
        final real=DateTime.now().toUtc();
        response.write(jsonEncode({'access':token,'sessionId':id(account),
          'expiresAt':real.add(nextLoginLifetime ?? const Duration(minutes:30)).toIso8601String(),
          'absoluteEnd':real.add(const Duration(hours:12)).toIso8601String()}));
      } else {
        expect(request.headers.value(HttpHeaders.authorizationHeader),'Bearer $token');
        if(path=='/api/v1/tenants/choices') {
          response.write(jsonEncode({'items':[{'id':id(1),'name':'Synthetic'}],'next':null}));
        } else if(path=='/api/v1/tenants/${id(1)}/organization') {
          response.write(jsonEncode({'revision':1,'groups':[],'companies':[{'id':id(2),'name':'Synthetic','groupId':null}],'selected':null}));
        } else if(path=='/api/v1/tenants/${id(1)}/scheduling/companies/${id(2)}/mobile-orders') {
          orderReads++;
          response.write(jsonEncode({'items':[],'next':null}));
        } else if(path==prefix && request.method=='GET') {
          directoryReads++;
          if(directoryArrived case final arrived? when !arrived.isCompleted) {
            arrived.complete();
            await directoryRelease!.future;
          }
          if(dropDirectoryReply) {
            dropDirectoryReply=false;
            final socket=await response.detachSocket(writeHeaders:false);
            socket.destroy();return;
          }
          response.write(jsonEncode({'scope':identity,'hours':72,'serverTime':(directoryServerTime??time).toIso8601String(),
            'devices':[if(revision>0) head],'next':null}));
        } else if(path=='$prefix/${id(5)}/authorizations' && request.method=='POST') {
          authorizationPosts++;
          final body=jsonDecode(await utf8.decoder.bind(request).join()) as Map;
          expect(base64Decode(body['publicKey'] as String),publicKey);
          if(grantRequest!=body['requestId']) {
            expect(body['revision'],revision);
            revision++;
            grantRequest=body['requestId'] as String;
            grantIssued=time;grantExpires=time.add(const Duration(hours:72));
          }
          response.write(jsonEncode({'scope':identity,'requestId':grantRequest,
            'serverTime':time.toIso8601String(),'grant':head}));
        } else if(path==deliverPath) {
          expect(request.method,'POST');
          posts++;
          final body=jsonDecode(await utf8.decoder.bind(request).join()) as Map;
          final timeBody=body['time'] as Map;
          final capture=captured[timeBody['requestId']]!;
          expect(timeBody,capture.operation.time);
          expect(body['captureRevision'],capture.operation.captureRevision);
          expect(body['currentRevision'],revision);
          expect(body['capturedAt'],capture.operation.capturedAt.wire);
          expect(base64Decode(body['publicKey'] as String),publicKey);
          final signature=File('${directory.path}/delivery-$posts.der');
          signature.writeAsBytesSync(base64Decode(body['signature'] as String));
          try {
            final verify=await Process.start('openssl',['dgst','-sha256','-verify',publicFile,'-signature',signature.path]);
            final stdout=verify.stdout.drain<void>(),stderr=verify.stderr.drain<void>();
            verify.stdin.add(ascii.encode('CraftOS mobile own-attendance delivery v1\n${id(account)}/$revision\n${capture.operation.digest}'));
            await verify.stdin.close();
            expect(await verify.exitCode,0);await stdout;await stderr;
          } finally {signature.deleteSync();}
          Map<String,Object?>? receipt;
          final actualStatus=status;
          if(actualStatus==200||actualStatus==201) {
            receipt=remote.putIfAbsent(capture.operation.operationId,()=> {
              'tenantId':id(1),'companyId':id(2),'userId':id(3),'membershipId':id(4),'deviceId':id(5),
              'operationId':capture.operation.operationId,'captureRevision':capture.operation.captureRevision,
              'digest':capture.operation.digest,'state':conflict?'conflict':'applied',
              'version':conflict?0:1,'timesheetId':conflict?null:id(100+remote.length),
            });
          }
          responseArrived?.complete();
          await responseRelease?.future;
          if(dropReply) {
            dropReply=false;
            final socket=await response.detachSocket(writeHeaders:false);
            socket.destroy();return;
          }
          if(holdAck) {
            // After HTTP response: two revalidation transactions, then
            // the guarded ACK transaction; each uses two native samples.
            holdClockAt=clockCount+6;
          }
          response.statusCode=actualStatus;
          if(receipt!=null) {
            response.write(jsonEncode({...receipt,if(wrongDigest)'digest':'0'*64}));
          }
        } else if(path.startsWith('/api/v1/sessions/')) {
          response.statusCode=204;
        } else {
          response.statusCode=404;
        }
      }
      await response.close();
    } on SocketException {
      // Canceled synthetic connection.
    } on HttpException {
      // Canceled synthetic connection.
    }
  }

  Future<PersonalOnlineSession> login() async {
    final session=await PersonalOnlineSession.signIn(origin,handle:'synthetic',
      password:'synthetic-pass',cancellation:OrderRequest());
    owners.add(session);
    await session.tenants();await session.companies(scope.profile.tenant);
    session.selectCompany(scope.profile.company);
    return session;
  }
  Future<void> prepare({bool historical=true, Duration? renewedOnlineLifetime}) async {
    owner=await login();
    queue=DeviceQueue(scope,origin);
    await queue.authorize(owner,(session:owner.sessionId,request:id(20),revision:0),create:true);
    await record(id(60));
    if(historical) {
      advance(const Duration(seconds:1));
      nextLoginLifetime=renewedOnlineLifetime;
      await renew(21);
      nextLoginLifetime=null;
    }
  }
  Future<void> renew(int request) async {
    owner=await queue.renew(handle:'synthetic',password:'synthetic-pass',request:id(request));
    owners.add(owner);
  }
  Future<QueueItem> record(String operationId) async {
    final start=AttendanceInstant.utc(time.add(const Duration(minutes:1)));
    final mid=AttendanceInstant.utc(time.add(const Duration(minutes:5)));
    final end=AttendanceInstant.utc(time.add(const Duration(minutes:10)));
    final intervals=[AttendanceInterval(AttendanceKind.work,start,mid),
      AttendanceInterval(AttendanceKind.pause,mid,end)];
    advance(const Duration(minutes:11));
    final binding=AttendanceCaptureBinding(operation:OwnAttendanceOperation(
      scope:scope,operationId:operationId,captureRevision:revision,
      capturedAt:AttendanceInstant.utc(time),start:start,end:end,intervals:intervals),
      origin:origin.origin,captureSession:owner.sessionId,captureRequest:grantRequest!,
      issued:AttendanceInstant.utc(grantIssued!),expires:AttendanceInstant.utc(grantExpires!));
    final row=await queue.captureOwnAttendance(operationId:operationId,start:start,end:end,intervals:intervals);
    expect(row.operation.payload,binding.queueOriginal.payload);
    captured[operationId]=binding;
    return row;
  }

  Future<QueueItem> deliver({String? operationId, PersonalOnlineSession? session, OrderRequest? cancel}) =>
      queue.deliverOwnAttendance(operationId:operationId??id(60),login:session??owner,cancellation:cancel??OrderRequest());

  T inspect<T>(T Function(Database db) check) {
    final db=sqlite3.open('${directory.path}/offline.db');
    try {
      final hex=key.map((b)=>b.toRadixString(16).padLeft(2,'0')).join();
      db.execute('PRAGMA key = "x\'$hex\'"');
      expect(db.select('PRAGMA cipher_status').single['cipher_status'],'1');
      return check(db);
    } finally {db.close();}
  }
  Map<String,Object?> row([String? request])=>inspect((db)=>Map<String,Object?>.of(db.select(
    'SELECT * FROM offline_queue WHERE operation_id=?',[request??id(60)]).single));
  Map<String,Object?> marker([String? request])=>inspect((db)=>Map<String,Object?>.of(db.select(
    'SELECT * FROM attendance_capture WHERE operation_id=?',[request??id(60)]).single));
  int remaining()=>inspect((db)=>db.select('SELECT remaining FROM grant_state').single['remaining'] as int);
  void simulateReplacementGrant() {
    // A separate synthetic database connection succeeds only when no writer
    // transaction is held across prompt or HTTP. Model a different process's
    // newly committed current grant/witness in this disposable fixture, never
    // a production mutator or restoration of an older authority.
    advance(const Duration(seconds:1));
    account++;revision++;grantRequest=id(99);grantIssued=time;
    grantExpires=time.add(const Duration(hours:72));
    witness=Uint8List.fromList(List.generate(32,(_)=>Random.secure().nextInt(256)));
    final hex=witness!.map((byte)=>byte.toRadixString(16).padLeft(2,'0')).join();
    inspect((db) {
      db.execute('BEGIN IMMEDIATE');
      db.execute('''UPDATE offline_binding SET grant_session=?,request=?,revision=?,issued=?,expires=?,
        continuity=?,lock_epoch=lock_epoch+1 WHERE id=1''',
        [id(account),grantRequest,revision,time.microsecondsSinceEpoch,grantExpires!.microsecondsSinceEpoch,hex]);
      db.execute('UPDATE grant_state SET boot=?,last_utc=?,last_uptime=?,remaining=? WHERE id=1',
        [boot,time.microsecondsSinceEpoch,uptime.inMicroseconds,const Duration(hours:72).inMicroseconds]);
      db.execute('COMMIT');
    });
  }
  Future<void> close() async {
    for(final release in [signRelease,responseRelease,clockRelease,invalidateRelease,accessRelease,directoryRelease]) {
      if(release!=null&&!release.isCompleted) release.complete();
    }
    if(signFinished case final done? when !done.isCompleted) {
      await done.future.timeout(const Duration(seconds:5));
    }
    for(final owner in owners) {owner.invalidate();}
    messenger.setMockMethodCallHandler(channel,null);
    await server.close(force:true);
    key.fillRange(0,key.length,0);
    directory.deleteSync(recursive:true);
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  Future<void> scenario(Future<void> Function(_DeliveryFixture) action) async {
    final f=await _DeliveryFixture.create();
    try {await f.trusted(()=>action(f));} finally {await f.close();}
  }
  void pending(_DeliveryFixture f, Map<String,Object?> original, Map<String,Object?> marker) {
    expect(f.row(),original);expect(f.marker(),marker);
    expect(f.row()['status'],'pending');
    expect(f.row()['server_payload'],isNull);
  }

  test('exact same-session device inspection is read-only and never grants or signs', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    final pendingRow=f.row(), pendingMarker=f.marker();
    final auth=f.authorizationPosts, reads=f.directoryReads;
    f.inspectionCalls.clear();
    f.inspectionAccess.clear();
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isTrue);
    expect(f.inspectionAccess.single,{'profile':f.profile,'create':false});
    expect(f.inspectionCalls, ['access','continuity','clock','continuity',
      'continuity','clock','continuity']);
    expect(f.authorizationPosts,auth);
    expect(f.directoryReads,reads+1);
    expect(f.posts,0);
    expect(f.signs,0);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
    pending(f,pendingRow,pendingMarker);
    expect(await f.owner.inspectOwnDeviceProfile(page,1,cancellation:OrderRequest()),isFalse);
    f.missingInspectionKey=true;
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    f.missingInspectionKey=false;
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
  }));

  test('held key result after same-company reselection cannot inspect or bind', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    final reads=f.directoryReads;
    f.inspectionCalls.clear();
    f.accessArrived=Completer<void>();
    f.accessRelease=Completer<void>();
    final checking=f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest());
    await f.accessArrived!.future.timeout(const Duration(seconds:5));
    f.owner.selectCompany(scope.profile.company);
    f.accessRelease!.complete();
    expect(await checking,isFalse);
    expect(f.inspectionCalls,['access']);
    expect(f.directoryReads,reads);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
  }));

  test('local inspection refuses wrong issuer and changed remote head without writing', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    f.state='revoked';
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
    f.state='active';
    f.inspect((db)=>db.execute('UPDATE offline_binding SET grant_session=? WHERE id=1',[id(999)]));
    final wrongIssuer=File('${f.directory.path}/offline.db').readAsBytesSync();
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),wrongIssuer);
    f.inspect((db)=>db.execute('UPDATE offline_binding SET grant_session=? WHERE id=1',[f.owner.sessionId]));
    final restored=File('${f.directory.path}/offline.db').readAsBytesSync();
    final other=await f.login();
    final otherPage=await other.ownDeviceProfiles(cancellation:OrderRequest());
    expect(await other.inspectOwnDeviceProfile(otherPage,0,cancellation:OrderRequest()),isFalse);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),restored);
    expect(f.posts,0);
    expect(f.signs,0);
  }));

  test('central GET refuses a competing order read using the active directory request', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final orders=f.owner.selectCompany(scope.profile.company);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    final request=OrderRequest();
    f.directoryArrived=Completer<void>();
    f.directoryRelease=Completer<void>();
    final inspecting=f.owner.inspectOwnDeviceProfile(page,0,cancellation:request);
    await f.directoryArrived!.future.timeout(const Duration(seconds:5));
    await expectLater(orders.transport.get(orders.list(),request),
        throwsA(isA<PersonalSessionException>()));
    expect(f.orderReads,0);
    f.directoryRelease!.complete();
    expect(await inspecting,isTrue);
    expect(f.orderReads,0);
    // A completed request can be reused normally; no add/remove collision.
    await orders.transport.get(orders.list(),request);
    expect(f.orderReads,1);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
  }));

  test('inspection rejects STRICT metadata table with extra generated column', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    f.inspect((db) => db.execute(
      'ALTER TABLE offline_binding ADD COLUMN generated TEXT GENERATED ALWAYS AS (request) VIRTUAL',
    ));
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    final reads=f.directoryReads;
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.directoryReads,reads);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
    f.inspect((db)=>db.execute('ALTER TABLE offline_binding DROP COLUMN generated'));
  }));

  test('inspection refuses duplicate in-flight request both before and after native access', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    f.inspectionCalls.clear();
    final request=OrderRequest();
    f.directoryArrived=Completer<void>();
    f.directoryRelease=Completer<void>();
    final loading=f.owner.ownDeviceProfiles(cancellation:request);
    await f.directoryArrived!.future.timeout(const Duration(seconds:5));
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:request),isFalse);
    expect(f.inspectionCalls,isEmpty);
    f.directoryRelease!.complete();
    await loading;

    f.accessArrived=Completer<void>();
    f.accessRelease=Completer<void>();
    f.directoryArrived=Completer<void>();
    f.directoryRelease=Completer<void>();
    final inspecting=f.owner.inspectOwnDeviceProfile(page,0,cancellation:request);
    await f.accessArrived!.future.timeout(const Duration(seconds:5));
    final competing=f.owner.ownDeviceProfiles(cancellation:request);
    await f.directoryArrived!.future.timeout(const Duration(seconds:5));
    final reads=f.directoryReads;
    f.accessRelease!.complete();
    expect(await inspecting,isFalse);
    expect(f.directoryReads,reads);
    f.directoryRelease!.complete();
    await competing;
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
  }));

  test('inspection rejects a matching-name view and virtual metadata table', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    f.inspect((db) {
      db.execute('ALTER TABLE offline_binding RENAME TO original_binding');
      db.execute('CREATE VIEW offline_binding AS SELECT * FROM original_binding');
    });
    final viewBytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    final reads=f.directoryReads;
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.directoryReads,reads);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),viewBytes);
    f.inspect((db) {
      db.execute('DROP VIEW offline_binding');
      db.execute('''CREATE VIRTUAL TABLE offline_binding USING fts5(
        id,membership,origin,revision,request,issued,expires,grant_session,
        lock_epoch,intent_request,intent_session,intent_expected,intent_epoch,
        continuity,intent_witness)''');
    });
    final virtualBytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.directoryReads,reads);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),virtualBytes);
    f.inspect((db) {
      db.execute('DROP TABLE offline_binding');
      db.execute('ALTER TABLE original_binding RENAME TO offline_binding');
    });
  }));

  test('inspection refuses a fresh server timestamp older than initial observation', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    final reads=f.directoryReads;
    f.directoryServerTime=f.time.subtract(const Duration(seconds:1));
    expect(await f.owner.inspectOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.directoryReads,reads+1);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
  }));

  test('already-bound exact activation only shortens clock budget and preserves typed queue', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final original=f.row(),marker=f.marker();
    final binding=f.inspect((db)=>Map<String,Object?>.of(db.select('SELECT * FROM offline_binding').single));
    final prior=f.remaining(), auth=f.authorizationPosts, signs=f.signs;
    f.advance(const Duration(seconds:2));
    f.inspectionAccess.clear();
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isTrue);
    expect(f.remaining(),lessThan(prior));
    expect(f.inspect((db)=>Map<String,Object?>.of(db.select('SELECT * FROM offline_binding').single)),binding);
    expect(f.inspectionAccess.single,{'profile':f.profile,'create':false});
    expect(f.authorizationPosts,auth);
    expect(f.signs,signs);
    expect(f.posts,0);
    pending(f,original,marker);
    final read=await f.queue.readOwnAttendance(login:f.owner,
        generation:f.owner.offlineSelectionGeneration(f.queue)!,
        cancellation:OrderRequest(),operationId:id(60));
    expect(read.status,QueueStatus.pending);
  }));

  test('activation final held clock cancels and duplicate is rejected without a write', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    f.holdClockAt=f.clockCount+3;
    f.clockArrived=Completer<void>();
    f.clockRelease=Completer<void>();
    final running=f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest());
    await f.clockArrived!.future.timeout(const Duration(seconds:5));
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    f.owner.selectCompany(scope.profile.company);
    f.clockRelease!.complete();
    expect(await running,isFalse);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
    expect(f.posts,0);
    expect(f.signs,0);
  }));

  test('activation denies trigger/index lookalikes and competing writer without changes', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    f.inspect((db)=>db.execute('''CREATE TRIGGER wrong_clock_trigger AFTER UPDATE ON grant_state
      BEGIN UPDATE offline_binding SET lock_epoch=lock_epoch+1; END'''));
    final triggerBytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),triggerBytes);
    f.inspect((db) {
      db.execute('DROP TRIGGER wrong_clock_trigger');
      db.execute('CREATE INDEX unexpected_clock_index ON grant_state(remaining)');
    });
    final indexBytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),indexBytes);
    f.inspect((db)=>db.execute('DROP INDEX unexpected_clock_index'));
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    // A real independent writer holds RESERVED lock, without modifying
    // anything or creating a journal. The activation must not wait/retry.
    final writer=sqlite3.open('${f.directory.path}/offline.db');
    try {
      final hex=f.key.map((b)=>b.toRadixString(16).padLeft(2,'0')).join();
      writer.execute('PRAGMA key = "x\'$hex\'"');
      writer.execute('BEGIN IMMEDIATE');
      expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
      writer.execute('ROLLBACK');
    } finally {writer.close();}
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
    // Deliberate retry after the contention cleared; no new grant/POST.
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isTrue);
    expect(f.posts,0);
    expect(f.signs,0);
  }));

  test('activation rejects clock rollback and ordinary fresh login without opening vault', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    f.advance(const Duration(seconds:-1));
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    f.advance(const Duration(seconds:1));
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
    final other=await f.login();
    final otherPage=await other.ownDeviceProfiles(cancellation:OrderRequest());
    f.inspectionCalls.clear();
    expect(await other.activateBoundOwnDeviceProfile(otherPage,0,cancellation:OrderRequest()),isFalse);
    expect(f.inspectionCalls,isEmpty);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
  }));

  test('activation inconsistent denied head is not durable loss evidence', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    final issued=f.grantIssued!, expires=f.grantExpires!, rev=f.revision;
    final witness=Uint8List.fromList(f.witness!);
    // Revocation must create a higher revision.
    f.state='revoked';
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    // A same-revision denied head cannot rewrite the original grant times.
    f.state='reauthorization-required';
    f.grantIssued=issued.add(const Duration(seconds:1));
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    f.grantIssued=issued;
    f.grantExpires=expires;
    // A reported expiry before its exact expiry time is inconsistent.
    f.state='expired';
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    // Even a higher revocation revision must have nonbackward recordedAt.
    f.state='revoked';
    f.revision=rev+1;
    f.grantIssued=issued.subtract(const Duration(seconds:1));
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.witness,witness);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
  }));

  test('activation active writer rolls back before ordinary logout seal', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final original=f.row(),marker=f.marker();
    f.holdClockAt=f.clockCount+3;
    f.clockArrived=Completer<void>();
    f.clockRelease=Completer<void>();
    f.invalidateArrived=Completer<void>();
    f.invalidateRelease=Completer<void>();
    final running=f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest());
    await f.clockArrived!.future.timeout(const Duration(seconds:5));
    final logout=f.owner.logout();
    await f.invalidateArrived!.future.timeout(const Duration(seconds:5));
    f.invalidateRelease!.complete();
    f.clockRelease!.complete();
    expect(await running,isFalse);
    expect(await logout,isTrue);
    expect(f.remaining(),0);
    expect(f.witness,isNull);
    pending(f,original,marker);
  }));

  test('activation at exact server expiry seals the binding without losing pending work', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final original=f.row(),marker=f.marker();
    final auth=f.authorizationPosts,reads=f.directoryReads;
    expect(f.remaining(),greaterThan(0));
    expect(f.witness,isNotNull);
    // Only the freshly fetched directory crosses the expiry boundary.
    f.inspectionAccess.clear();
    f.directoryServerTime=f.grantExpires;
    f.state='expired';
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.directoryReads,reads+1);
    expect(f.inspectionAccess,isNotEmpty);
    expect(f.inspectionAccess,everyElement({'profile':f.profile,'create':false}));
    expect(f.owner.isValid,isTrue);
    expect(f.remaining(),0);
    expect(f.witness,isNull);
    pending(f,original,marker);
    expect(f.authorizationPosts,auth);
    expect(f.posts,0);
    expect(f.signs,0);
  }));

  test('activation on server rollback before issuance denies without sealing the binding', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final original=f.row(),marker=f.marker();
    final auth=f.authorizationPosts,reads=f.directoryReads,prior=f.remaining();
    final witness=Uint8List.fromList(f.witness!);
    final bytes=File('${f.directory.path}/offline.db').readAsBytesSync();
    f.inspectionAccess.clear();
    f.directoryServerTime=f.grantIssued!.subtract(const Duration(microseconds:1));
    f.state='reauthorization-required';
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.directoryReads,reads+1);
    expect(f.inspectionAccess,isNotEmpty);
    expect(f.inspectionAccess,everyElement({'profile':f.profile,'create':false}));
    expect(f.owner.isValid,isTrue);
    expect(f.remaining(),prior);
    expect(f.witness,witness);
    expect(File('${f.directory.path}/offline.db').readAsBytesSync(),bytes);
    pending(f,original,marker);
    expect(f.authorizationPosts,auth);
    expect(f.posts,0);
    expect(f.signs,0);
  }));

  test('activation exact server revocation keeps registered durable loss semantics', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final page=await f.owner.ownDeviceProfiles(cancellation:OrderRequest());
    final original=f.row(),marker=f.marker();
    f.state='revoked';
    f.revision++;
    f.grantIssued=f.time;
    expect(await f.owner.activateBoundOwnDeviceProfile(page,0,cancellation:OrderRequest()),isFalse);
    expect(f.remaining(),0);
    expect(f.witness,isNull);
    pending(f,original,marker);
    expect(f.posts,0);
    expect(f.signs,0);
  }));

  test('one-operation screen readback rejects unmarked generic row and stale selection', ()=>scenario((f) async {
    await f.prepare(historical:false);
    final generation=f.owner.offlineSelectionGeneration(f.queue)!;
    Future<OwnAttendanceReadback> read(String operationId, [int? selected]) =>
      f.queue.readOwnAttendance(login:f.owner,generation:selected??generation,
        cancellation:OrderRequest(),operationId:operationId);
    final exact=await read(id(60));
    expect(exact.status,QueueStatus.pending);
    expect(exact.operationId,id(60));
    expect(exact.remainingViewTime,greaterThan(Duration.zero));
    expect(exact.remainingViewTime,lessThanOrEqualTo(const Duration(seconds:5)));
    final generic=OfflineOperation(id(61),0,OperationKind.time,
      jsonEncode({'kind':'time','status':'acknowledged'}));
    await f.queue.enqueue(generic);
    expect(exact.remainingViewTime,Duration.zero);
    await expectLater(read(id(61)),denied);
    final beforeSelectionChange=await read(id(60));
    expect(beforeSelectionChange.status,QueueStatus.pending);
    f.owner.clearSelection();
    // Direct readback is also revoked before any subsequent queue operation.
    expect(beforeSelectionChange.remainingViewTime,Duration.zero);
    expect(beforeSelectionChange.status,isNull);
    await expectLater(read(id(60)),denied);
    expect(f.posts,0);
  }));

  Future<void> waitText(WidgetTester tester, String label) async {
    final deadline=DateTime.now().add(const Duration(seconds:8));
    while (find.text(label).evaluate().isEmpty) {
      if(DateTime.now().isAfter(deadline)) throw StateError('Expected visible status: $label');
      await tester.runAsync(() async {
        await Future<void>.delayed(const Duration(milliseconds:20));
      });
      await tester.pump();
    }
  }

  testWidgets('own attendance screen reads exact pending, lost response and committed receipt', (tester) async {
    final f=(await tester.runAsync(_DeliveryFixture.create))!;
    try {
      await f.trusted(() async {
        await tester.runAsync(() => f.prepare());
        final generation=f.owner.offlineSelectionGeneration(f.queue)!;
        Widget view({bool visible=true}) => MaterialApp(home:OwnAttendancePage(
          owner:f.owner,queue:f.queue,selectionGeneration:generation,
          operationId:id(60),visible:visible));
        await tester.pumpWidget(view());
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang prüfen'));});
        const waiting='Auf diesem Gerät gespeichert. Übertragung/Prüfung ausstehend.';
        const confirmed='Im Büro angekommen (bestätigte Quittung).';
        const uncertain='Aktueller Status nicht bestätigt. Vorgang erneut prüfen.';
        await waitText(tester,waiting);
        final original=f.row(),marker=f.marker();
        f.dropReply=true;
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang übertragen'));});
        await waitText(tester,uncertain);
        expect(find.text(confirmed),findsNothing);
        pending(f,original,marker);
        expect(f.posts,1);expect(f.remote,hasLength(1));
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang prüfen'));});
        await waitText(tester,waiting);
        f.status=200;
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang übertragen'));});
        await waitText(tester,confirmed);
        expect(f.posts,2);expect(f.remote,hasLength(1));
        expect(f.row()['status'],'acknowledged');
        expect(f.marker(),marker);
        // Change the real personal selection without rebuilding the parent.
        f.owner.clearSelection();
        await tester.pump();
        expect(find.text(confirmed),findsNothing);
        expect(find.text('Ansicht gesperrt. Persönliche Auswahl erforderlich.'),findsOneWidget);
        await tester.pumpWidget(const SizedBox.shrink());
      });
    } finally {await tester.runAsync(f.close);}
  });

  testWidgets('short trusted view expires and a new local lock hides status immediately', (tester) async {
    final f=(await tester.runAsync(_DeliveryFixture.create))!;
    try {
      await f.trusted(() async {
        await tester.runAsync(() => f.prepare());
        final generation=f.owner.offlineSelectionGeneration(f.queue)!;
        // Exact last two seconds of the already granted synthetic device time.
        f.advance(f.grantExpires!.difference(f.time)-const Duration(seconds:2));
        await tester.pumpWidget(MaterialApp(home:OwnAttendancePage(
          owner:f.owner,queue:f.queue,selectionGeneration:generation,
          operationId:id(60))));
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang prüfen'));});
        const waiting='Auf diesem Gerät gespeichert. Übertragung/Prüfung ausstehend.';
        await waitText(tester,waiting);
        // No parent rebuild/click, no network or new key prompt.
        await tester.runAsync(() async {
          await Future<void>.delayed(const Duration(milliseconds:2100));
        });
        await tester.pump(const Duration(milliseconds:2100));
        expect(find.text(waiting),findsNothing);
        expect(find.text('Im Büro angekommen (bestätigte Quittung).'),findsNothing);
        // Synthetic native clock intentionally stayed unchanged; an explicit
        // new protected read may show the result, never extend the view lease.
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang prüfen'));});
        await waitText(tester,waiting);
        Future<void>? locking;
        await tester.runAsync(() async {
          f.invalidateArrived=Completer<void>();
          f.invalidateRelease=Completer<void>();
          locking=f.queue.lockForReauthorization();
          await f.invalidateArrived!.future.timeout(const Duration(seconds:5));
        });
        await tester.pump();
        expect(f.invalidateRelease!.isCompleted,isFalse);
        expect(find.text(waiting),findsNothing);
        await tester.runAsync(() async {
          f.invalidateRelease!.complete();
          await locking!;
        });
        expect(f.posts,0);
        await tester.pumpWidget(const SizedBox.shrink());
      });
    } finally {await tester.runAsync(f.close);}
  });

  testWidgets('held delivery response cannot publish status after hiding the screen', (tester) async {
    final f=(await tester.runAsync(_DeliveryFixture.create))!;
    try {
      await f.trusted(() async {
        await tester.runAsync(() => f.prepare());
        final generation=f.owner.offlineSelectionGeneration(f.queue)!;
        Widget view(bool visible) => MaterialApp(home:OwnAttendancePage(
          owner:f.owner,queue:f.queue,selectionGeneration:generation,
          operationId:id(60),visible:visible));
        await tester.pumpWidget(view(true));
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang prüfen'));});
        await waitText(tester,'Auf diesem Gerät gespeichert. Übertragung/Prüfung ausstehend.');
        final original=f.row(),marker=f.marker();
        await tester.runAsync(() async {
          f.responseArrived=Completer<void>();
          f.responseRelease=Completer<void>();
          await tester.tap(find.text('Vorgang übertragen'));
          await f.responseArrived!.future.timeout(const Duration(seconds:5));
        });
        expect(f.responseArrived!.isCompleted,isTrue);
        expect(f.responseRelease!.isCompleted,isFalse);
        expect(f.posts,1);expect(f.remote,hasLength(1));
        await tester.pumpWidget(view(false));
        await tester.pump();
        expect(find.text('Ansicht gesperrt. Persönliche Auswahl erforderlich.'),findsOneWidget);
        await tester.runAsync(() async {
          f.responseRelease!.complete();
          await Future<void>.delayed(const Duration(milliseconds:20));
        });
        await tester.pump();
        expect(find.text('Im Büro angekommen (bestätigte Quittung).'),findsNothing);
        pending(f,original,marker);
        await tester.pumpWidget(const SizedBox.shrink());
      });
    } finally {await tester.runAsync(f.close);}
  });

  testWidgets('own attendance screen captures one stable draft and shows conflict only after receipt', (tester) async {
    final f=(await tester.runAsync(_DeliveryFixture.create))!;
    try {
      await f.trusted(() async {
        await tester.runAsync(() => f.prepare(historical:false));
        final generation=f.owner.offlineSelectionGeneration(f.queue)!;
        await tester.pumpWidget(MaterialApp(home:OwnAttendancePage(
          owner:f.owner,queue:f.queue,selectionGeneration:generation)));
        await tester.enterText(find.byType(TextField).at(0),'invalid');
        await tester.enterText(find.byType(TextField).at(1),'invalid');
        await tester.ensureVisible(find.text('Auf diesem Gerät speichern'));
        await tester.tap(find.text('Auf diesem Gerät speichern'));
        await tester.pump();
        expect(find.text('Bitte gültigen Beginn und Ende in UTC eingeben.'),findsOneWidget);
        final start=AttendanceInstant.utc(f.time.subtract(const Duration(minutes:4)));
        final end=AttendanceInstant.utc(f.time.subtract(const Duration(minutes:2)));
        await tester.enterText(find.byType(TextField).at(0),start.wire);
        await tester.enterText(find.byType(TextField).at(1),end.wire);
        await tester.ensureVisible(find.text('Auf diesem Gerät speichern'));
        await tester.runAsync(() async {await tester.tap(find.text('Auf diesem Gerät speichern'));});
        await waitText(tester,'Auf diesem Gerät gespeichert. Übertragung/Prüfung ausstehend.');
        // Inspect only this synthetic database to check the immutable ID
        // and to arm the fixture's real signature verifier for this capture.
        final capturedId=f.inspect((db)=>db.select(
          "SELECT operation_id FROM attendance_capture WHERE operation_id<>?",[id(60)]).single['operation_id'] as String);
        final operation=OwnAttendanceOperation(
          scope:scope,operationId:capturedId,captureRevision:f.revision,
          capturedAt:AttendanceInstant.utc(f.time),start:start,end:end,
          intervals:[AttendanceInterval(AttendanceKind.work,start,end)]);
        f.captured[capturedId]=AttendanceCaptureBinding(operation:operation,
          origin:f.origin.origin,captureSession:f.owner.sessionId,captureRequest:f.grantRequest!,
          issued:AttendanceInstant.utc(f.grantIssued!),expires:AttendanceInstant.utc(f.grantExpires!));
        expect(f.row(capturedId)['payload'],f.captured[capturedId]!.queueOriginal.payload);
        expect(f.posts,0);
        f.conflict=true;
        await tester.runAsync(() async {await tester.tap(find.text('Vorgang übertragen'));});
        await waitText(tester,'Klärung nötig. Ursprünglicher Vorgang bleibt erhalten.');
        expect(f.posts,1);expect(f.row(capturedId)['status'],'conflict');
        expect(find.text('Im Büro angekommen (bestätigte Quittung).'),findsNothing);
        expect(find.text('Vorgang übertragen'),findsNothing);
        await tester.pumpWidget(const SizedBox.shrink());
      });
    } finally {await tester.runAsync(f.close);}
  });

  test('actual TLS loss, exact replay and local terminal idempotence; real typed signature and atomic SQLCipher receipt', ()=>scenario((f) async {
    await f.prepare();
    final original=f.row(),marker=f.marker();
    f.dropReply=true;
    await expectLater(f.deliver(),denied);
    pending(f,original,marker);
    expect(f.posts,1);expect(f.remote,hasLength(1));
    f.status=200;
    f.wrongDigest=true;
    await expectLater(f.deliver(),denied);
    pending(f,original,marker);
    f.wrongDigest=false;
    final applied=await f.deliver();
    expect(f.posts,3);expect(f.remote,hasLength(1));
    expect(applied.status,QueueStatus.acknowledged);
    expect(applied.server?.version,1);
    expect(jsonDecode(applied.server!.payload),f.remote[id(60)]);
    expect(applied.operation.payload,original['payload']);
    expect(f.marker(),marker);
    expect(f.row()['server_payload'],applied.server!.payload);
    final signs=f.signs;
    final retained=await f.deliver();
    expect(retained.server?.payload,applied.server?.payload);
    expect(f.posts,3);expect(f.signs,signs);
    final another=await f.record(id(61));
    f.status=409;
    await expectLater(f.deliver(operationId:id(61)),denied);
    expect(f.row(id(61))['status'],'pending');
    expect(f.row(id(61))['payload'],another.operation.payload);
    f.status=201;f.conflict=true;
    final conflict=await f.deliver(operationId:id(61));
    expect(conflict.status,QueueStatus.conflict);
    expect(conflict.server?.version,0);
    expect(jsonDecode(conflict.server!.payload),f.remote[id(61)]);
    expect(f.remote,hasLength(2));
    final third=await f.record(id(62));
    f.conflict=false; f.status=201;
    final created=await f.deliver(operationId:id(62));
    expect(created.status,QueueStatus.acknowledged);
    expect(created.operation.payload,third.operation.payload);
    expect(created.server!.version,1);
    final sent=f.posts;
    expect((await f.deliver(operationId:id(62))).server?.payload,created.server?.payload);
    expect(f.posts,sent);
    expect(await f.owner.logout(),isTrue);
  }));

  test('corrupted retained typed terminal cannot be displayed or replayed as a verified receipt',()=>scenario((f) async {
    await f.prepare();
    final applied=await f.deliver();
    expect(applied.status,QueueStatus.acknowledged);
    expect((await f.queue.entries()).single.server?.payload,applied.server?.payload);
    final marker=f.marker();
    f.inspect((db)=>db.execute('UPDATE offline_queue SET server_payload=? WHERE operation_id=?',
      ['synthetic damaged receipt',id(60)]));
    await expectLater(f.queue.entries(),denied);
    await expectLater(f.deliver(),denied);
    expect(f.posts,1);expect(f.signs,1);
    expect(f.marker(),marker);
    expect(f.row()['server_payload'],'synthetic damaged receipt');
  }));

  test('wrong current owner or generic lookalike cannot sign; unregistered native method fails closed', ()=>scenario((f) async {
    await f.prepare();
    final original=f.row(),marker=f.marker();
    // Generic exact-looking payload with a different UUID is not a marker.
    await f.queue.enqueue(OfflineOperation(id(61),0,OperationKind.time,original['payload'] as String));
    await expectLater(f.deliver(operationId:id(61)),denied);
    expect(f.posts,0);expect(f.signs,0);
    f.missingSigner=true;
    await expectLater(f.deliver(),denied);
    pending(f,original,marker);
    expect(f.posts,0);expect(f.signs,1);
    f.missingSigner=false;f.malformedProof=true;
    await expectLater(f.deliver(),denied);
    pending(f,original,marker);
    expect(f.posts,0);expect(f.signs,2);
    f.malformedProof=false;f.extraProofField=true;
    await expectLater(f.deliver(),denied);
    pending(f,original,marker);
    expect(f.posts,0);expect(f.signs,3);
    f.extraProofField=false;
    final other=await f.login();
    await expectLater(f.deliver(session:other),denied);
    pending(f,original,marker);
    expect(f.posts,0);expect(f.signs,3);
    expect(f.remaining(),greaterThan(0));
  }));

  test('actual historical 403 retains current grant; actual current directory revocation seals', ()=>scenario((f) async {
    await f.prepare();
    final original=f.row(),marker=f.marker();
    f.status=403;
    final directoryBefore=f.directoryReads;
    await expectLater(f.deliver(),denied);
    expect(f.directoryReads,directoryBefore+2);
    pending(f,original,marker);
    expect(f.owner.isValid,isTrue);
    expect(f.remaining(),greaterThan(0));
    expect(f.witness,isNotNull);
    expect(f.posts,1);
    f.state='revoked';
    await expectLater(f.deliver(),denied);
    pending(f,original,marker);
    expect(f.posts,1);
    expect(f.remaining(),0);
    expect(f.witness,isNull);
    await expectLater(f.queue.entries(),denied);
  }));

  for(final revoke in [true,false]) {
    test('held actual HTTP403: ${revoke?'fresh current revoke seals':'indeterminate directory preserves current grant'}',()=>scenario((f) async {
      await f.prepare();
      final original=f.row(),marker=f.marker();
      final directoryBefore=f.directoryReads;
      f.status=403;
      f.responseArrived=Completer<void>();f.responseRelease=Completer<void>();
      final waiting=expectLater(f.deliver(),denied);
      await f.responseArrived!.future.timeout(const Duration(seconds:5));
      expect(f.posts,1);
      expect(f.directoryReads,directoryBefore+1);
      if(revoke) {
        f.state='revoked';
      } else {
        f.dropDirectoryReply=true;
      }
      f.responseRelease!.complete();
      await waiting;
      expect(f.directoryReads,directoryBefore+2);
      expect(f.posts,1);
      pending(f,original,marker);
      expect(f.owner.isValid,isTrue);
      if(revoke) {
        expect(f.remaining(),0);expect(f.witness,isNull);
      } else {
        expect(f.remaining(),greaterThan(0));expect(f.witness,isNotNull);
      }
    }));
  }

  for(final failure in ['revision','boot']) {
    test('actual current $failure mismatch refuses before native signature',()=>scenario((f) async {
      await f.prepare();
      final original=f.row(),marker=f.marker();
      if(failure=='revision') {
        // Authenticated current directory is no longer the installed version.
        f.revision++;
      } else {
        f.boot='different-boot';
      }
      await expectLater(f.deliver(),denied);
      expect(f.signs,0);expect(f.posts,0);
      pending(f,original,marker);
      expect(f.remaining(),0);
    }));
  }

  test('actual attendance 401 seals current owner and retains exact pending capture', ()=>scenario((f) async {
    await f.prepare();
    final original=f.row(),marker=f.marker();
    f.status=401;
    await expectLater(f.deliver(),denied);
    expect(f.posts,1);
    expect(f.owner.isValid,isFalse);
    expect(f.witness,isNull);
    expect(f.remaining(),0);
    pending(f,original,marker);
    await expectLater(f.queue.entries(),denied);
  }));

  test('actual attendance 401 seals encrypted grant while native invalidation is held', ()=>scenario((f) async {
    await f.prepare();
    final original=f.row(),marker=f.marker();
    int epoch()=>f.inspect((db)=>db.select('SELECT lock_epoch FROM offline_binding').single['lock_epoch'] as int);
    final oldEpoch=epoch();
    f.status=401;
    f.invalidateArrived=Completer<void>();
    f.invalidateRelease=Completer<void>();
    final waiting=expectLater(f.deliver(),denied);
    try {
      await f.invalidateArrived!.future.timeout(const Duration(seconds:5));
      expect(f.posts,1);
      expect(f.owner.isValid,isFalse);
      expect(f.witness,isNull);
      // The response cancels the real HTTPS request while native invalidation
      // is still awaiting its reply. The active key callback must persist the
      // seal BEFORE releasing its key, not rely on the native reply.
      final bound=Stopwatch()..start();
      while(f.remaining()!=0 && bound.elapsed<const Duration(seconds:5)) {
        await Future<void>.delayed(const Duration(milliseconds:10));
      }
      expect(f.remaining(),0);
      expect(epoch(),oldEpoch+1);
      pending(f,original,marker);
    } finally {
      f.invalidateRelease!.complete();
      await waiting;
    }
    expect(f.remaining(),0);
    expect(epoch(),oldEpoch+1);
    pending(f,original,marker);
    await expectLater(f.queue.entries(),denied);
  }));

  for(final authorizationReplay in [false,true]) {
    test('actual authoritative ${authorizationReplay?'authorization replay':'recheck'} loss seals exactly one epoch', ()=>scenario((f) async {
      await f.prepare(historical:false);
      final original=f.row(),marker=f.marker();
      int epoch()=>f.inspect((db)=>db.select('SELECT lock_epoch FROM offline_binding').single['lock_epoch'] as int);
      final oldEpoch=epoch(),oldPosts=f.authorizationPosts,oldReads=f.directoryReads;
      f.state='revoked';
      f.invalidateArrived=Completer<void>();
      f.invalidateRelease=Completer<void>();
      final waiting=expectLater(authorizationReplay
        ? f.queue.authorize(f.owner,(session:f.owner.sessionId,request:id(20),revision:0))
        : f.queue.recheck(f.owner),denied);
      try {
        await f.invalidateArrived!.future.timeout(const Duration(seconds:5));
        final bound=Stopwatch()..start();
        while(f.remaining()!=0 && bound.elapsed<const Duration(seconds:5)) {
          await Future<void>.delayed(const Duration(milliseconds:10));
        }
        expect(f.remaining(),0);
        expect(epoch(),oldEpoch+1);
        pending(f,original,marker);
      } finally {
        f.invalidateRelease!.complete();
        await waiting;
      }
      expect(f.remaining(),0);
      expect(epoch(),oldEpoch+1);
      expect(f.authorizationPosts,oldPosts+(authorizationReplay?1:0));
      expect(f.directoryReads,oldReads+1);
      expect(f.posts,0);
      expect(f.witness,isNull);
      pending(f,original,marker);
      await expectLater(f.queue.entries(),denied);
    }));
  }

  test('held synthetic native signature canceled by navigation has no POST or local revocation', ()=>scenario((f) async {
    await f.prepare();
    final original=f.row(),marker=f.marker();
    f.signArrived=Completer<void>();f.signRelease=Completer<void>();f.signFinished=Completer<void>();
    final waiting=expectLater(f.deliver(),denied);
    await f.signArrived!.future.timeout(const Duration(seconds:5));
    f.owner.clearSelection();
    await waiting;
    f.signRelease!.complete();
    await f.signFinished!.future;
    expect(f.posts,0);
    expect(f.remaining(),greaterThan(0));expect(f.witness,isNotNull);
    pending(f,original,marker);
    expect((await f.queue.entries()).single.status,QueueStatus.pending);
  }));

  for(final signing in [true,false]) {
    test('actual personal wall-time expiry during held ${signing?'signature':'HTTPS response'} cancels delivery, not offline grant',()=>scenario((f) async {
      await f.prepare(renewedOnlineLifetime:const Duration(seconds:6));
      final original=f.row(),marker=f.marker();
      if(signing) {
        f.signArrived=Completer<void>();f.signRelease=Completer<void>();f.signFinished=Completer<void>();
      } else {
        f.responseArrived=Completer<void>();f.responseRelease=Completer<void>();
      }
      final waiting=expectLater(f.deliver(),denied);
      await (signing?f.signArrived!:f.responseArrived!).future.timeout(const Duration(seconds:5));
      // Actual wall-clock/Stopwatch expiry of the owner; do not mutate a
      // callback context or the synthetic native grant clock.
      final deadline=Stopwatch()..start();
      while(f.owner.isValid && deadline.elapsed<const Duration(seconds:8)) {
        await Future<void>.delayed(const Duration(milliseconds:20));
      }
      expect(f.owner.isValid,isFalse);
      await waiting;
      if(signing) {
        f.signRelease!.complete();await f.signFinished!.future;
        f.signArrived=null;f.signRelease=null;f.signFinished=null;
      } else {
        f.responseRelease!.complete();f.responseArrived=null;f.responseRelease=null;
      }
      expect(f.posts,signing?0:1);
      expect(f.remaining(),greaterThan(0));expect(f.witness,isNotNull);
      pending(f,original,marker);
      expect((await f.queue.entries()).single.status,QueueStatus.pending);
      f.advance(const Duration(seconds:1));
      await f.renew(22);
      f.status=signing?201:200;
      final applied=await f.deliver();
      expect(applied.status,QueueStatus.acknowledged);
      expect(applied.operation.payload,original['payload']);
      expect(f.marker(),marker);
      expect(f.remote,hasLength(1));
      expect(f.posts,signing?1:2);
    }));
  }

  for(final expire in [false,true]) {
    test('held native proof rejects ${expire?'elapsed expiry':'current binding drift'} before POST',()=>scenario((f) async {
      await f.prepare();
      final original=f.row(),marker=f.marker();
      f.signArrived=Completer<void>();f.signRelease=Completer<void>();f.signFinished=Completer<void>();
      final waiting=expectLater(f.deliver(),denied);
      await f.signArrived!.future.timeout(const Duration(seconds:5));
      if(expire) {
        f.advance(f.grantExpires!.difference(f.time));
      } else {
        f.simulateReplacementGrant();
      }
      f.signRelease!.complete();await waiting;
      expect(f.posts,0);
      pending(f,original,marker);
      expect(f.remaining(),expire?0:greaterThan(0));
      f.signArrived=null;f.signRelease=null;f.signFinished=null;
      if(!expire) {
        expect(f.witness,isNotNull);
        expect(f.inspect((db)=>db.select('SELECT grant_session FROM offline_binding').single['grant_session']),id(f.account));
      }
      f.advance(const Duration(seconds:1));
      await f.renew(22);
      final applied=await f.deliver();
      expect(applied.status,QueueStatus.acknowledged);
      expect(applied.operation.payload,original['payload']);
      expect(f.marker(),marker);
      expect(f.posts,1);
    }));
    test('held actual HTTPS response rejects ${expire?'elapsed expiry':'current binding drift'} and keeps pending',()=>scenario((f) async {
      await f.prepare();
      final original=f.row(),marker=f.marker();
      f.responseArrived=Completer<void>();f.responseRelease=Completer<void>();
      final waiting=expectLater(f.deliver(),denied);
      await f.responseArrived!.future.timeout(const Duration(seconds:5));
      expect(f.posts,1);expect(f.remote,hasLength(1));
      if(expire) {
        f.advance(f.grantExpires!.difference(f.time));
      } else {
        f.simulateReplacementGrant();
      }
      f.responseRelease!.complete();await waiting;
      f.responseArrived=null;f.responseRelease=null;
      pending(f,original,marker);
      expect(f.remaining(),expire?0:greaterThan(0));
      if(!expire) {
        expect(f.witness,isNotNull);
        expect(f.inspect((db)=>db.select('SELECT grant_session FROM offline_binding').single['grant_session']),id(f.account));
      }
      f.advance(const Duration(seconds:1));
      await f.renew(22);
      f.status=200;
      final applied=await f.deliver();
      expect(applied.status,QueueStatus.acknowledged);
      expect(applied.operation.payload,original['payload']);
      expect(f.marker(),marker);
      expect(f.remote,hasLength(1));expect(f.posts,2);
    }));
  }

  test('held actual HTTP response canceled leaves pending and grant valid, exact retry',()=>scenario((f) async {
    await f.prepare();
    final original=f.row(),marker=f.marker();
    f.responseArrived=Completer<void>();f.responseRelease=Completer<void>();
    final cancel=OrderRequest();
    final waiting=expectLater(f.deliver(cancel:cancel),denied);
    await f.responseArrived!.future.timeout(const Duration(seconds:5));
    cancel.cancel();await waiting;
    f.responseRelease!.complete();
    f.responseArrived=null;f.responseRelease=null;
    pending(f,original,marker);
    expect(f.remaining(),greaterThan(0));expect(f.witness,isNotNull);
    f.status=200;
    expect((await f.deliver()).status,QueueStatus.acknowledged);
    expect(f.remote,hasLength(1));expect(f.posts,2);
  }));

  for(final transition in ['logout','cancel','reselect']) {
    test('held final local ACK sample: $transition rolls status and receipt back together',()=>scenario((f) async {
      await f.prepare();
      final original=f.row(),marker=f.marker();
      f.holdAck=true;
      f.clockArrived=Completer<void>();f.clockRelease=Completer<void>();
      final cancel=OrderRequest();
      final waiting=expectLater(f.deliver(cancel:cancel),denied);
      await f.clockArrived!.future.timeout(const Duration(seconds:5));
      expect(f.posts,1);expect(f.remote,hasLength(1));
      Future<bool>? loggedOut;
      if(transition=='logout') {
        loggedOut=f.owner.logout();
      } else if(transition=='cancel') {
        cancel.cancel();
      } else {
        final before=f.owner.offlineSelectionGeneration(f.queue);
        f.owner.clearSelection();
        await f.owner.tenants();
        await f.owner.companies(scope.profile.tenant);
        f.owner.selectCompany(scope.profile.company);
        expect(f.owner.offlineSelectionGeneration(f.queue),isNot(before));
        expect(cancel.isCancelled,isTrue);
      }
      f.clockRelease!.complete();
      await waiting;
      if(loggedOut!=null) expect(await loggedOut,isTrue);
      f.holdAck=false;f.holdClockAt=null;
      pending(f,original,marker);
      if(transition=='logout') {
        expect(f.remaining(),0);expect(f.witness,isNull);
      } else {
        expect(f.remaining(),greaterThan(0));expect(f.witness,isNotNull);
        f.status=200;
        expect((await f.deliver()).status,QueueStatus.acknowledged);
        expect(f.remote,hasLength(1));expect(f.posts,2);
      }
    }));
  }
}
