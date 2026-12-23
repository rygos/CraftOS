// Standalone debug target for a freshly installed, disposable QA app.
// No product entry point calls this file. Only the driver holds the temporary
// wrapping key across process stops. It sends it through a private FIFO.
import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/profile_store.dart';

const _tag = 'qa292-private-';
const _profile = (
  tenant: '${_tag}t',
  company: '${_tag}c',
  user: '${_tag}u',
  device: '${_tag}a',
);
const _foreign = (
  tenant: '${_tag}t',
  company: '${_tag}c',
  user: '${_tag}u',
  device: '${_tag}b',
);
const _fixture = (
  tenant: 'qa',
  company: 'qa',
  user: 'fixture',
  device: 'receiver',
);
const _limit = Duration(hours: 72);
const _items = [
  OfflineOperation('t', 3, OperationKind.time, '${_tag}120-min'),
  OfflineOperation('m', 7, OperationKind.material, '${_tag}3-pieces'),
  OfflineOperation('r', 4, OperationKind.report, '${_tag}report'),
  OfflineOperation('p', 2, OperationKind.money, '${_tag}4500-cents'),
];
const _material = ServerSnapshot(8, '${_tag}2-pieces');
const _money = ServerSnapshot(3, '${_tag}4100-cents');

void _check(bool ok) {
  if (!ok) throw const OfflineUnavailable();
}

void _refused(void Function() action) {
  try {
    action();
  } on OfflineUnavailable {
    return;
  }
  throw StateError('Expected rejection');
}

OfflineClock _at(Duration elapsed) => (
  utc: DateTime.utc(2027, 3, 26, 7).add(elapsed),
  boot: '${_tag}boot',
  uptime: const Duration(hours: 1) + elapsed,
);

QueueItem _response(OfflineOperation op) {
  final conflict = switch (op.kind) {
    OperationKind.material => _material,
    OperationKind.money => _money,
    _ => null,
  };
  return QueueItem(
    _profile,
    op,
    conflict == null ? QueueStatus.acknowledged : QueueStatus.conflict,
    conflict ?? ServerSnapshot(op.version + 1, op.payload),
  );
}

void _expect(QueueItem stored, OfflineOperation sent, {bool pending = false}) {
  final expected = _response(sent);
  final op = stored.operation;
  _check(
    stored.profile == _profile &&
        op.id == sent.id &&
        op.kind == sent.kind &&
        op.version == sent.version &&
        op.payload == sent.payload,
  );
  if (pending) {
    _check(stored.status == QueueStatus.pending && stored.server == null);
  } else {
    _check(
      stored.status == expected.status &&
          stored.server?.version == expected.server!.version &&
          stored.server?.payload == expected.server!.payload,
    );
  }
}

// This separate encrypted test fixture holds the transient data key and one
// synthetic recipient's receipt. Never accept a duplicate time application.
void _verify(int phase, Directory dir, Uint8List wrapping, Uint8List key) {
  final store = ProfileStore(dir);
  final control = Directory.fromUri(dir.uri.resolve('fixture/'));
  final receiver = ProfileStore(control);
  OfflineClock clock() => _at(Duration(days: phase - 1));
  if (phase == 1) {
    _check(!control.existsSync());
    control.createSync();
    final random = Random.secure();
    for (var i = 0; i < key.length; i++) {
      key[i] = random.nextInt(256);
    }
    receiver.create(
      profile: _fixture,
      key: wrapping,
      issued: clock(),
      validity: _limit,
      sample: base64Encode(key),
    );
    store.create(
      profile: _profile,
      key: key,
      issued: clock(),
      validity: _limit,
      sample: '${_tag}sample',
    );
    for (final op in _items) {
      _expect(store.enqueue(_profile, key, clock, op), op, pending: true);
    }
  } else {
    final recovered = base64Decode(
      receiver.read(profile: _fixture, key: wrapping, now: clock()),
    );
    _check(recovered.length == key.length);
    key.setAll(0, recovered);
    recovered.fillRange(0, recovered.length, 0);
  }

  void inventory(OfflineClock Function() sample, {required bool pending}) {
    final rows = store.entries(_profile, key, sample);
    _check(rows.length == _items.length);
    for (var i = 0; i < rows.length; i++) {
      _expect(rows[i], _items[i], pending: pending);
    }
  }

  void oneReceipt() {
    final receipt = receiver.entries(_fixture, wrapping, clock).single;
    final accepted = receipt.operation;
    final sent = _items.first;
    _check(
      receipt.profile == _fixture &&
          accepted.id == sent.id &&
          accepted.version == sent.version &&
          accepted.kind == sent.kind &&
          accepted.payload == sent.payload,
    );
  }

  // Inspect the previous process's results before doing any replay.
  inventory(clock, pending: phase < 3);
  _refused(() => store.entries(_foreign, key, clock));
  _refused(() => store.enqueue(_foreign, key, clock, _items.first));
  if (phase > 1) oneReceipt();
  receiver.enqueue(_fixture, wrapping, clock, _items.first);
  oneReceipt();
  if (phase == 1) {
    // The receiver has committed the time. Lose its reply before stopping.
    inventory(clock, pending: true);
  } else {
    for (final op in _items) {
      final response = _response(op);
      _expect(store.enqueue(_profile, key, clock, op), op, pending: phase == 2);
      _expect(store.recordResponse(_profile, key, clock, response), op);
      _expect(store.recordResponse(_profile, key, clock, response), op);
    }
    inventory(clock, pending: false);
  }

  if (phase == 3) {
    inventory(
      () => _at(_limit - const Duration(microseconds: 1)),
      pending: false,
    );
    OfflineClock end() => _at(_limit);
    const extra = OfflineOperation(
      'late',
      1,
      OperationKind.report,
      '${_tag}late',
    );
    _refused(() => store.enqueue(_profile, key, end, extra));
    _refused(() => store.entries(_profile, key, end));
    _refused(() => store.entries(_profile, key, clock));
  }

  for (final location in [dir, control]) {
    final db = File.fromUri(location.uri.resolve('offline.db'));
    final contents = latin1.decode(db.readAsBytesSync());
    _check(
      contents.length >= 4096 &&
          !contents.startsWith('SQLite format 3') &&
          !contents.contains(_tag) &&
          !contents.contains('offline_queue'),
    );
    for (final secret in [wrapping, key]) {
      _check(
        !contents.contains(latin1.decode(secret)) &&
            !contents.contains(base64Encode(secret)) &&
            !contents.contains(
              secret.map((b) => b.toRadixString(16).padLeft(2, '0')).join(),
            ),
      );
    }
  }
}

void _publish(Directory dir, String file, String message) {
  File.fromUri(dir.uri.resolve('temp')).writeAsStringSync(message, flush: true);
  File.fromUri(dir.uri.resolve('temp'))
      .renameSync(dir.uri.resolve(file).toFilePath());
}

Future<void> main() async {
  final roots = Directory.systemTemp
      .listSync(followLinks: false)
      .whereType<Directory>()
      .where(
        (d) => d.uri.pathSegments
            .where((s) => s.isNotEmpty)
            .last
            .startsWith('craftos-292-'),
      );
  final dir = roots.isEmpty
      ? Directory.systemTemp.createTempSync('craftos-292-')
      : roots.single;
  var phase = 1;
  while (File.fromUri(dir.uri.resolve('done-$phase')).existsSync()) {
    phase++;
  }
  _check(phase <= 3);
  final wrapping = Uint8List(32);
  final key = Uint8List(32);
  var result = 'channel';
  try {
    final pipe = File.fromUri(dir.uri.resolve('channel-$phase'));
    _check(
      FileSystemEntity.typeSync(pipe.path, followLinks: false) ==
          FileSystemEntityType.notFound,
    );
    _publish(dir, 'request-$phase', pid.toString());
    for (
      var attempt = 0;
      attempt < 300 &&
          FileSystemEntity.typeSync(pipe.path, followLinks: false) ==
              FileSystemEntityType.notFound;
      attempt++
    ) {
      await Future<void>.delayed(const Duration(milliseconds: 100));
    }
    _check(
      FileSystemEntity.typeSync(pipe.path, followLinks: false) ==
          FileSystemEntityType.pipe,
    );
    final input = pipe.openSync();
    try {
      _check(
        input.readIntoSync(wrapping) == wrapping.length &&
            input.readByteSync() == -1,
      );
    } finally {
      input.closeSync();
      pipe.deleteSync();
    }
    result = 'queue';
    _verify(phase, dir, wrapping, key);
    result = 'passed';
  } catch (_) {
    // Never export application errors, payloads, key material or paths.
  } finally {
    key.fillRange(0, key.length, 0);
    wrapping.fillRange(0, wrapping.length, 0);
  }
  _publish(dir, 'done-$phase', result);
}
