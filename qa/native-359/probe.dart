// QA-only entrypoint, copied into a disposable exact product checkout.
// This exercises the native boundary, not server-issued or SQLCipher-grant
// authority. No login, network, real data, production UI/signing bypass.
import 'dart:async';
import 'dart:io';
import 'dart:typed_data' show Int64List;
import 'package:craftos_mobile/offline/device_access.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';

String id(int n) => '00000000-0000-0000-0000-00000000000$n';
DeviceProfile scope({int member = 4}) => (
  profile:(tenant:id(1),company:id(2),user:id(3),device:id(5)),
  membership:id(member),
);
List<String> profile(DeviceProfile s) =>
  [s.profile.tenant,s.profile.company,s.profile.user,s.membership,s.profile.device];
const digest = 'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA';
const _channel = MethodChannel('de.craftos/offline-device/v1');
const _row = OfflineOperation('synthetic-native-qa',2,OperationKind.report,'native-359-synthetic');
void require(bool ok) {
  if(!ok) throw const OfflineUnavailable();
}
File file(Directory dir,String name)=>File.fromUri(dir.uri.resolve(name));
void marker(Directory dir,String name,String value) {
  final temp=file(dir,'temp-$name');
  temp.writeAsStringSync(value,flush:true);
  temp.renameSync(file(dir,name).path);
}

Future<Map<String,Object>> input(OfflineDevice device,Uint8List witness,{
  Duration budget=const Duration(minutes:3),DeviceProfile? selected,
}) async {
  final clock=await device.clock();
  return {
    'profile':profile(selected??scope()),'session':id(6),
    'revision':Int64List.fromList([7]),'digest':digest,'witness':witness,
    'boot':clock.boot,'observedUtc':Int64List.fromList([clock.utc.microsecondsSinceEpoch]),
    'observedUptime':Int64List.fromList([clock.uptime.inMicroseconds]),
    'remaining':Int64List.fromList([budget.inMicroseconds]),
  };
}

Future<void> denied(Map<String,Object> args) async {
  try {
    await _channel.invokeMapMethod<Object?,Object?>('signAttendanceDelivery',args);
  } on PlatformException catch (failure) {
    require(failure.code=='unavailable');
    return;
  }
  throw const OfflineUnavailable();
}

Future<void> sign(Map<String,Object> args,Directory dir,int phase) async {
  final result=await _channel.invokeMapMethod<Object?,Object?>('signAttendanceDelivery',args);
  final response=result??(throw const OfflineUnavailable());
  require(response.length==2);
  final pub=response['publicKey'],sig=response['signature'];
  require(pub is Uint8List&&pub.length==91&&sig is Uint8List&&sig.length>=8&&sig.length<=72);
  file(dir,'public-$phase').writeAsBytesSync(pub as Uint8List,flush:true);
  file(dir,'proof-$phase').writeAsBytesSync(sig as Uint8List,flush:true);
}

Future<void> run(int phase,Directory dir) async {
  final device=OfflineDevice();
  final own=scope();
  if(phase==2) {
    // Existing enrollment path only; ephemeral key created by ordinary
    // device credential confirmation in a freshly installed QA app.
    await device.withKey(own,(storage,key,proof) async {
      require(proof!=null);
      file(dir,'public-2').writeAsBytesSync(proof!.publicKey,flush:true);
      file(dir,'proof-2').writeAsBytesSync(proof.signature,flush:true);
      final now=await device.clock();
      final store=ProfileStore(storage);
      store.create(profile:own.profile,key:key,issued:now,
          validity:const Duration(hours:72),sample:'native-359-synthetic');
      store.enqueue(own.profile,key,()=>now,_row);
    },challenge:(session:id(6),request:id(7),revision:0),create:true);
    require((await device.continuity(own,rotate:true)).length==32);
    return;
  }
  if(phase==8) {
    // QA-only continuity recreation after deliberate invalidation, not
    // online authorization. Product has no such automatic renewal.
    require((await device.continuity(own,rotate:true)).length==32);
  }
  final witness=await device.continuity(own);
  final args=await input(device,witness);
  if(phase==3||phase==8) {
    await sign(args,dir,phase);
    return;
  }
  if(phase==4) {
    final wrong=Uint8List.fromList(witness);
    wrong[0]^=255;
    final boot=args['boot'] as String;
    final count=int.parse(boot.split('/').last);
    final failures=<Map<String,Object>>[
      {...args,'revision':7},
      {...args,'revision':true},
      {...args,'revision':7.0},
      {...args,'revision':Int64List.fromList([7,8])},
      {...args,'remaining':Int64List(0)},
      {...args,'remaining':Int64List.fromList([0])},
      {...args,'digest':List.filled(64,'a').join()},
      {...args,'alias':'never'},
      {...args,'witness':wrong},
      {...args,'profile':profile(scope(member:8))},
      {...args,'boot':'android/${count==1?2:count-1}'},
      {...args,'observedUtc':Int64List.fromList([0]),'remaining':Int64List.fromList([1])},
    ];
    for(final invalid in failures) {
      await denied(invalid);
    }
    return;
  }
  if(phase==5) {
    await denied(args); // actual device credential dialog canceled by driver
    return;
  }
  if(phase==6) {
    final expiring=await input(device,witness,budget:const Duration(seconds:30));
    final timer=Timer(const Duration(seconds:31),
        ()=>marker(dir,'expired-6','ready'));
    try { await denied(expiring); } finally { timer.cancel(); }
    return;
  }
  if(phase==7) {
    final trigger=file(dir,'revoke-7');
    final task=denied(args).then((_)=>true,onError:(Object _)=>false);
    // Driver verifies actual system credential dialog BEFORE creating trigger.
    // Witness invalidation must progress even with that prompt held.
    for(var i=0;i<600&&!trigger.existsSync();i++) {
      await Future<void>.delayed(const Duration(milliseconds:100));
    }
    require(trigger.existsSync());
    trigger.deleteSync();
    await device.invalidateContinuity(own);
    var removed=false;
    try { await device.continuity(own); }
    on OfflineUnavailable { removed=true; }
    require(removed);
    marker(dir,'revoked-7','ready');
    require(await task);
    return;
  }
  throw const OfflineUnavailable();
}

Future<void> main() async {
  final binding=WidgetsFlutterBinding.ensureInitialized();
  runApp(const SizedBox.shrink());
  await binding.waitUntilFirstFrameRasterized;
  final dir=Directory.fromUri(Directory.systemTemp.uri.resolve('craftos-attendance-probe/'));
  if(!dir.existsSync()) dir.createSync();
  final command=file(dir,'phase');
  for(var i=0;i<1200&&!command.existsSync();i++) {
    await Future<void>.delayed(const Duration(milliseconds:100));
  }
  if(!command.existsSync()) return;
  final phase=int.tryParse(command.readAsStringSync().trim());
  command.deleteSync();
  if(phase==null||phase<2||phase>8) return;
  var result='failed';
  try {
    await run(phase,dir);
    result='passed';
  } catch (_) {
    // Neutral result only. Never expose native error, profile, witness,
    // passcode, key bytes, SQLCipher contents or account data.
  }
  marker(dir,'result-$phase',result);
}
