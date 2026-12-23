import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fixtures/queue_worker.dart' as worker;

// Local test transport only. The receiver survives a client retry and never
// applies the same scoped change twice, even if its first reply is lost.
final class SyntheticReceiver {
  final receipts = <(OfflineProfile, String), QueueItem>{};
  int applications = 0;

  QueueItem deliver(QueueItem pending) {
    final op = pending.operation;
    final id = (pending.profile, op.id);
    final known = receipts[id];
    if (known != null) {
      if (known.operation.version != op.version ||
          known.operation.kind != op.kind ||
          known.operation.payload != op.payload) {
        throw const OfflineUnavailable();
      }
      return known;
    }

    applications++;
    return receipts[id] = QueueItem(
      pending.profile,
      op,
      QueueStatus.acknowledged,
      ServerSnapshot(op.version + 1, op.payload),
    );
  }
}

void main() {
  const profile = worker.testProfile;
  const other = (tenant: 'synthetic', company: 'B', user: 'U', device: 'D');
  const grant = Duration(days: 4);
  const money = OfflineOperation(
    'f',
    7,
    OperationKind.money,
    'local-financial-marker',
  );
  final expired = (
    utc: worker.start.utc.add(grant),
    boot: worker.start.boot,
    uptime: grant,
  );
  final denied = throwsA(isA<OfflineUnavailable>());
  late Directory directory;
  late Uint8List key;
  OfflineClock clock() => worker.start;
  ProfileStore open() => ProfileStore(directory);
  List<QueueItem> entries() => open().entries(profile, key, clock);
  QueueItem put(OfflineOperation op) => open().enqueue(profile, key, clock, op);
  QueueItem accept(QueueItem receipt) =>
      open().recordResponse(profile, key, clock, receipt);

  setUp(() {
    directory = Directory.systemTemp.createTempSync('craftos-queue-');
    final random = Random.secure();
    key = Uint8List.fromList(List.generate(32, (_) => random.nextInt(256)));
    open().create(
      profile: profile,
      key: key,
      issued: clock(),
      validity: grant,
      sample: 'existing',
    );
  });

  tearDown(() {
    key.fillRange(0, key.length, 0);
    directory.deleteSync(recursive: true);
  });

  void checkFile() {
    final file = File.fromUri(directory.uri.resolve('offline.db'));
    expect(directory.listSync().map((e) => e.path), [file.path]);
    final raw = latin1.decode(file.readAsBytesSync());
    for (final marker in [
      'offline_queue',
      'offline-time-marker',
      'offline-report-marker',
      'offline-material-marker',
      'local-financial-marker',
      'remote-conflict-marker',
    ]) {
      expect(raw.contains(marker), isFalse);
    }
  }

  test('existing profile gains an ordered queue without losing its sample or replaying changes', () {
    for (final op in [worker.time, worker.material, worker.report]) {
      expect(put(op).status, QueueStatus.pending);
    }
    put(worker.time);
    final saved = entries();
    expect(saved.map((item) => item.operation.id), ['t', 'm', 'r']);
    expect(saved.map((item) => item.operation.version), [1, 3, 2]);
    expect(saved.map((item) => item.operation.kind), [
      OperationKind.time,
      OperationKind.material,
      OperationKind.report,
    ]);
    expect(saved.map((item) => item.operation.payload), [
      worker.time.payload,
      worker.material.payload,
      worker.report.payload,
    ]);
    expect(open().read(profile: profile, key: key, now: clock()), 'existing');
    checkFile();
  });

  test(
    'three simulated offline days retain all local operations until confirmed',
    () {
      var day = 0;
      OfflineClock sample() {
        final delta = Duration(days: day);
        return (
          utc: worker.start.utc.add(delta),
          boot: worker.start.boot,
          uptime: delta,
        );
      }

      for (final op in [worker.time, worker.material, worker.report]) {
        open().enqueue(profile, key, sample, op);
        day++;
      }
      final pending = open().entries(profile, key, sample);
      expect(pending.map((entry) => entry.operation.id), ['t', 'm', 'r']);
      final receiver = SyntheticReceiver();
      for (final item in pending) {
        expect(item.status, QueueStatus.pending);
        open().recordResponse(profile, key, sample, receiver.deliver(item));
      }
      expect(receiver.applications, 3);
      final saved = open().entries(profile, key, sample);
      expect(
        saved.map((entry) => entry.status),
        everyElement(QueueStatus.acknowledged),
      );
      expect(saved.map((entry) => entry.operation.id), ['t', 'm', 'r']);
      checkFile();
    },
  );

  test('reused IDs require identical version, type and payload', () {
    put(worker.time);
    for (final change in [
      OfflineOperation('t', 2, OperationKind.time, worker.time.payload),
      OfflineOperation('t', 1, OperationKind.report, worker.time.payload),
      const OfflineOperation('t', 1, OperationKind.time, 'other'),
      const OfflineOperation('', 1, OperationKind.time, 'other'),
      const OfflineOperation('bad', -1, OperationKind.time, 'other'),
      const OfflineOperation('bad', 1, OperationKind.time, ''),
    ]) {
      expect(() => put(change), denied);
    }
    expect(entries().single.operation.payload, worker.time.payload);
  });

  test(
    'response loss retries once per profile and preserves the applied receipt',
    () {
      final receiver = SyntheticReceiver();
      final lost = receiver.deliver(put(worker.time));
      final pending = entries().single;
      expect(pending.status, QueueStatus.pending);
      final retried = receiver.deliver(pending);
      expect(receiver.applications, 1);
      expect(accept(retried).status, QueueStatus.acknowledged);
      expect(accept(lost).server?.version, 2);
      expect(put(worker.time).status, QueueStatus.acknowledged);
      expect(entries().single.status, QueueStatus.acknowledged);
      receiver.deliver(
        const QueueItem(other, worker.time, QueueStatus.pending, null),
      );
      expect(receiver.applications, 2);
      expect(
        () => receiver.deliver(
          const QueueItem(
            profile,
            OfflineOperation('t', 2, OperationKind.time, 'other'),
            QueueStatus.pending,
            null,
          ),
        ),
        denied,
      );
      expect(receiver.applications, 2);
    },
  );

  test('material and money conflicts retain both snapshots and cannot be auto-acknowledged', () {
    const remote = ServerSnapshot(9, 'remote-conflict-marker');
    for (final op in [worker.material, money]) {
      put(op);
      expect(
        () => accept(QueueItem(profile, op, QueueStatus.acknowledged, remote)),
        denied,
      );
      final reply = QueueItem(profile, op, QueueStatus.conflict, remote);
      accept(reply);
      expect(accept(reply).status, QueueStatus.conflict);
      expect(
        () => accept(
          QueueItem(
            profile,
            op,
            QueueStatus.acknowledged,
            ServerSnapshot(10, op.payload),
          ),
        ),
        denied,
      );
      expect(
        () => accept(
          QueueItem(
            profile,
            op,
            QueueStatus.conflict,
            const ServerSnapshot(11, 'later'),
          ),
        ),
        denied,
      );
      expect(put(op).status, QueueStatus.conflict);
    }
    final openConflicts = entries();
    expect(openConflicts.map((i) => i.operation.version), [3, 7]);
    expect(openConflicts.map((i) => i.operation.payload), [
      worker.material.payload,
      money.payload,
    ]);
    for (final item in openConflicts) {
      expect(item.status, QueueStatus.conflict);
      expect(item.server?.version, 9);
      expect(item.server?.payload, remote.payload);
    }
    checkFile();
  });

  test('profile, operation and reply must match even with the correct key', () {
    final receipt = SyntheticReceiver().deliver(put(worker.time));
    expect(() => open().entries(other, key, clock), denied);
    expect(() => open().enqueue(other, key, clock, worker.report), denied);
    expect(() => open().recordResponse(other, key, clock, receipt), denied);
    expect(
      () =>
          accept(QueueItem(other, worker.time, receipt.status, receipt.server)),
      denied,
    );
    expect(
      () => accept(
        QueueItem(profile, worker.report, receipt.status, receipt.server),
      ),
      denied,
    );
    expect(
      () => accept(
        const QueueItem(
          profile,
          OfflineOperation('t', 1, OperationKind.time, 'changed'),
          QueueStatus.conflict,
          ServerSnapshot(2, 'other'),
        ),
      ),
      denied,
    );
    expect(entries().single.status, QueueStatus.pending);
  });

  test('rollback before commit leaves the previous item pending', () {
    final receipt = SyntheticReceiver().deliver(put(worker.time));
    var samples = 0;
    expect(
      () => open().recordResponse(profile, key, () {
        if (++samples == 2) throw const OfflineUnavailable();
        return clock();
      }, receipt),
      denied,
    );
    expect(samples, 2);
    expect(entries().single.status, QueueStatus.pending);
  });

  test('expiry while writing blocks subsequent reads, retries and responses across reopen', () {
    final receipt = SyntheticReceiver().deliver(put(worker.time));
    var samples = 0;
    expect(
      () => open().enqueue(
        profile,
        key,
        () => ++samples == 1 ? clock() : expired,
        worker.report,
      ),
      denied,
    );
    expect(samples, 2);
    expect(entries, denied);
    expect(() => accept(receipt), denied);
    expect(() => put(worker.time), denied);
    expect(() => open().read(profile: profile, key: key, now: clock()), denied);
    checkFile();
  });

  if (Platform.isLinux) {
    group('native Linux SQLCipher processes', () {
      late Directory build;
      late String executable;

      setUpAll(() async {
        build = Directory.systemTemp.createTempSync('craftos-worker-');
        final result = await Process.run('dart', [
          'build',
          'cli',
          '--target=test/fixtures/queue_worker.dart',
          '--output=${build.path}',
          '--verbosity=error',
        ]);
        expect(
          result.exitCode,
          0,
          reason: 'Could not compile the synthetic queue worker',
        );
        executable = '${build.path}/bundle/bin/queue_worker';
      });
      tearDownAll(() => build.deleteSync(recursive: true));

      Future<List<int>> race(List<String> actions) async {
        final children = <Process>[];
        try {
          for (final action in actions) {
            children.add(
              await Process.start(executable, [directory.path, action]),
            );
          }
          final logs = children.map((p) => p.stderr.isEmpty).toList();
          await Future.wait(
            children.map((p) async {
              final line = await p.stdout
                  .transform(utf8.decoder)
                  .transform(const LineSplitter())
                  .first
                  .timeout(const Duration(seconds: 15));
              expect(line, 'ready');
            }),
          );
          // All processes exist before any may open the same database.
          for (final child in children) {
            child.stdin.writeln(base64Encode(key));
            await child.stdin.close();
          }
          final results = await Future.wait(children.map((p) => p.exitCode))
              .timeout(const Duration(seconds: 15));
          expect(await Future.wait(logs), everyElement(isTrue));
          return results;
        } catch (_) {
          for (final child in children) {
            child.kill(ProcessSignal.sigkill);
          }
          await Future.wait(children.map((child) => child.exitCode));
          rethrow;
        }
      }

      test('real process death before and after commit preserves exactly committed inputs', () async {
        put(worker.report);
        expect(await race(['before']), [-ProcessSignal.sigkill.signalNumber]);
        for (final file in directory.listSync().whereType<File>()) {
          final raw = latin1.decode(file.readAsBytesSync());
          expect(raw.contains(worker.report.payload), isFalse);
          expect(raw.contains(worker.time.payload), isFalse);
        }
        expect(entries().single.operation.id, 'r');
        expect(await race(['after']), [-ProcessSignal.sigkill.signalNumber]);
        expect(await race(['time']), [0]);
        expect(entries().map((item) => item.operation.id), ['r', 't']);
        checkFile();
      });

      test(
        'concurrent terminal responses cannot replace one another',
        () async {
          put(worker.material);
          final result = await race(['ack', 'conflict']);
          expect(result, unorderedEquals([0, 3]));
          final saved = entries().single;
          expect(saved.operation.payload, worker.material.payload);
          expect(
            saved.status,
            result.first == 0 ? QueueStatus.acknowledged : QueueStatus.conflict,
          );
          expect(saved.server?.version, result.first == 0 ? 4 : 5);
          expect(
            saved.server?.payload,
            result.first == 0
                ? worker.material.payload
                : 'remote-conflict-marker',
          );
          checkFile();
        },
      );

      test('parallel inserts preserve all distinct operations and one matching retry', () async {
        expect(await race(['time', 'report', 'material', 'time']), [
          0,
          0,
          0,
          0,
        ]);
        expect(
          entries().map((item) => item.operation.id),
          unorderedEquals(['t', 'r', 'm']),
        );
        checkFile();
      });

      test(
        'parallel different payloads for one ID have one persistent winner',
        () async {
          final result = await race(['time', 'changed']);
          expect(result, unorderedEquals([0, 3]));
          expect(
            entries().single.operation.payload,
            result.first == 0 ? worker.time.payload : 'changed',
          );
        },
      );
    });
  }
}
