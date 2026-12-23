// Disposable process for SQLCipher restart tests. Only synthetic inputs.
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
    store.ingestPng(reference(), key, sample, png());
    if (args[1] == 'after') abort();
  } on OfflineUnavailable {
    exitCode = 3;
  } finally {
    key.fillRange(0, key.length, 0);
  }
}
