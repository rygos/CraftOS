// Test-only Dart executable. Input via anonymous pipe, no credentials in argv.
import 'dart:convert';
import 'dart:io';

import 'package:craftos_mobile/offline/profile_store.dart';

const testProfile = (tenant: 'synthetic', company: 'A', user: 'U', device: 'D');
final start = (
  utc: DateTime.utc(2031, 4, 17),
  boot: 'boot',
  uptime: Duration.zero,
);
const time = OfflineOperation(
  't',
  1,
  OperationKind.time,
  'offline-time-marker',
);
const report = OfflineOperation(
  'r',
  2,
  OperationKind.report,
  'offline-report-marker',
);
const material = OfflineOperation(
  'm',
  3,
  OperationKind.material,
  'offline-material-marker',
);

Future<void> main(List<String> args) async {
  final store = ProfileStore(Directory(args[0]));
  final action = args[1];
  stdout.writeln('ready');
  await stdout.flush();
  final key = base64Decode(stdin.readLineSync()!);
  var samples = 0;
  OfflineClock clock() {
    if (++samples == 2 && action == 'before') {
      // The insert has run. Terminate this disposable child without cleanup.
      Process.killPid(pid, ProcessSignal.sigkill);
      exit(90);
    }
    return start;
  }

  try {
    final op = switch (action) {
      'material' => material,
      'report' => report,
      'changed' => const OfflineOperation(
        't',
        1,
        OperationKind.time,
        'changed',
      ),
      _ => time,
    };
    if (action == 'ack' || action == 'conflict') {
      final response = action == 'ack'
          ? QueueItem(
              testProfile,
              material,
              QueueStatus.acknowledged,
              ServerSnapshot(4, material.payload),
            )
          : const QueueItem(
              testProfile,
              material,
              QueueStatus.conflict,
              ServerSnapshot(5, 'remote-conflict-marker'),
            );
      store.recordResponse(testProfile, key, clock, response);
    } else {
      store.enqueue(testProfile, key, clock, op);
    }
    if (action == 'after') {
      Process.killPid(pid, ProcessSignal.sigkill);
      exit(91);
    }
  } on OfflineUnavailable {
    exitCode = 3;
  } finally {
    key.fillRange(0, key.length, 0);
  }
}
