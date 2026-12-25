// Disposable process for SQLCipher restart and contention tests. Only synthetic inputs.
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/profile_store.dart';

String id(int n) => '12345678-0000-4000-8000-${n.toString().padLeft(12, '0')}';

OfflineProfile profile({
  int tenant = 1,
  int company = 2,
  int user = 3,
  int device = 4,
}) => (
  tenant: id(tenant),
  company: id(company),
  user: id(user),
  device: id(device),
);

MediaOrder order({
  OfflineProfile? owner,
  int branch = 5,
  int membership = 6,
  int assignmentRevision = 3,
  int orderId = 14,
  int site = 15,
  String? team,
}) => (
  profile: owner ?? profile(),
  branch: id(branch),
  membership: id(membership),
  employee: id(7),
  employeeRevision: 4,
  appointment: id(8),
  allocationRevision: 2,
  team: team,
  assignment: id(9),
  assignmentRevision: assignmentRevision,
  customer: id(10),
  project: id(11),
  projectRevision: 5,
  task: id(12),
  package: id(13),
  order: id(orderId),
  site: id(site),
);

MediaReference reference({
  MediaOrder? scope,
  int number = 16,
  int revision = 1,
}) => (scope: scope ?? order(), id: id(number), revision: revision);

OfflineClock clock() =>
    (utc: DateTime.utc(2031, 4, 17), boot: 'boot', uptime: Duration.zero);

// 1x1 grayscale PNG with a synthetic tEXt marker.
Uint8List png() => base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAAG3RFWHROb3RlAHN5bnRoZXRpYy1zcG9vbC1tYXJrZXJEiFL8AAAACklEQVR4nGOoBwAAgQCA05RTSgAAAABJRU5ErkJggg==',
);
const digest =
    '2edf03c18bf7cea68013344285b1d7fc80559fa6f2fb63aac657d25907f7427a';

// Distinct synthetic 1x1 PNG, already used by the sequential conflict test.
Uint8List otherPng() => base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAAG3RFWHROb3RlAHN5bnRoZXRpYy1zcG9vbC1tYXJrZXJEiFL8AAAACklEQVR4nGOoAAAAegB5s2G1ewAAAABJRU5ErkJggg==',
);

// Exact bounded 4 MiB PNG used by the existing sequential quota test.
Uint8List fullPng() {
  final full = Uint8List(MediaSpool.maxBytes)
    ..fillRange(0, MediaSpool.maxBytes, 97);
  full.setAll(
    0,
    base64Decode(
      'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAD//sXRFWHROb3RlAHN5bnRoZXRpYy1zcG9vbC1tYXJrZXI=',
    ),
  );
  full.setAll(
    full.length - 38,
    base64Decode('roc8+wAAAApJREFUeJxjqAcAAIEAgNOUU0oAAAAASUVORK5CYII='),
  );
  return full;
}

const fullDigest =
    '234ddc3af9434be44a6819bc2a5921cf9832d289cae8dad3a8321d0ea70119ff';

void marker(Directory control, String name) {
  // Only fixed markers, atomically published outside the profile directory.
  File('${control.path}/$name.tmp')
    ..writeAsStringSync(name, flush: true)
    ..renameSync('${control.path}/$name');
}

void requireCommand(String command) {
  if (stdin.readLineSync() != command) throw const OfflineUnavailable();
}

void contend(
  ProfileStore store,
  Uint8List key,
  String action,
  Directory control,
) {
  final conflict = action.endsWith('conflict');
  final quota = action.endsWith('quota');
  final holder = action.startsWith('holder-');
  final ref = reference(
    number: quota ? (holder ? 19 : 20) : (conflict ? 17 : 16),
  );
  var samples = 0;
  if (holder) {
    store.ingestPng(ref, key, () {
      if (++samples == 2) {
        // ProfileStore has acquired BEGIN IMMEDIATE and inserted the original.
        // Do not release that transaction until the actual contender has failed.
        marker(control, 'held');
        requireCommand('release');
      }
      return clock();
    }, quota ? fullPng() : png());
    if (samples != 2) throw const OfflineUnavailable();
    return;
  }
  final bytes = quota ? fullPng() : (conflict ? otherPng() : png());
  OfflineClock sample() {
    samples++;
    return clock();
  }

  // The holder is still blocked inside its write transaction. The real bounded
  // SQLite busy timeout must deny before the first authorized clock sample.
  var blocked = false;
  try {
    store.ingestPng(ref, key, sample, bytes);
  } on OfflineUnavailable {
    blocked = true;
  }
  if (!blocked || samples != 0) throw const OfflineUnavailable();
  marker(control, 'contended');
  requireCommand('retry');

  // Only a deliberate retry after the parent has observed holder commit.
  var denied = false;
  try {
    store.ingestPng(ref, key, sample, bytes);
  } on OfflineUnavailable {
    denied = true;
  }
  if (conflict || quota) {
    // The writer lock was now obtained. The existing immutable original
    // or the full byte quota causes rejection before the second clock.
    if (!denied || samples != 1) throw const OfflineUnavailable();
    marker(control, quota ? 'quota' : 'conflict');
    exitCode = 3;
  } else {
    if (denied || samples != 2) throw const OfflineUnavailable();
    marker(control, 'repeat');
  }
}

Never abort() {
  Process.killPid(pid, ProcessSignal.sigkill);
  exit(90);
}

void main(List<String> args) {
  final store = ProfileStore(Directory(args[0]));
  final key = base64Decode(stdin.readLineSync()!);
  var samples = 0;
  OfflineClock sample() {
    if (++samples == 2 && args[1] == 'before') abort();
    return clock();
  }

  try {
    if (args.length == 3 &&
        const {
          'holder-same',
          'holder-conflict',
          'contender-same',
          'contender-conflict',
          'holder-quota',
          'contender-quota',
        }.contains(args[1])) {
      contend(store, key, args[1], Directory(args[2]));
      return;
    }
    store.ingestPng(reference(), key, sample, png());
    if (args[1] == 'after') abort();
  } on OfflineUnavailable {
    exitCode = 3;
  } finally {
    key.fillRange(0, key.length, 0);
  }
}
