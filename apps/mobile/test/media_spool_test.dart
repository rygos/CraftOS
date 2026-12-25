import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:flutter_test/flutter_test.dart';

import 'fixtures/media_worker.dart' as fixture;

void main() {
  final denied = throwsA(isA<OfflineUnavailable>());
  final profile = fixture.profile();
  final ref = fixture.reference();
  final now = fixture.clock();
  const validity = Duration(hours: 72);
  final expired = (
    utc: now.utc.add(validity),
    boot: now.boot,
    uptime: validity,
  );
  late Directory directory;
  late Uint8List key;
  ProfileStore open() => ProfileStore(directory);

  MediaProgress put({MediaReference? source, Uint8List? bytes}) => open()
      .ingestPng(source ?? ref, key, fixture.clock, bytes ?? fixture.png());

  List<MediaProgress> pending() =>
      open().pendingMedia(ref.scope, key, fixture.clock);
  Uint8List read(MediaManifest manifest) =>
      open().readPng(manifest, key, fixture.clock);
  MediaProgress sent(MediaManifest manifest) =>
      open().markTransferred(manifest, key, fixture.clock);

  setUp(() {
    directory = Directory.systemTemp.createTempSync('craftos-media-');
    final random = Random.secure();
    key = Uint8List.fromList(List.generate(32, (_) => random.nextInt(256)));
    open().create(
      profile: profile,
      key: key,
      issued: now,
      validity: validity,
      sample: 'existing',
    );
  });

  tearDown(() {
    key.fillRange(0, key.length, 0);
    directory.deleteSync(recursive: true);
  });

  void checkFiles() {
    for (final file in directory.listSync().whereType<File>()) {
      final raw = latin1.decode(file.readAsBytesSync());
      for (final marker in [
        'media_spool',
        ref.id,
        ref.scope.order,
        fixture.digest,
        'synthetic-spool-marker',
      ]) {
        expect(raw.contains(marker), isFalse);
      }
    }
  }

  test('ingest freezes imported bytes, keeps pending operations and survives replay', () {
    const operation = OfflineOperation(
      'report',
      1,
      OperationKind.report,
      'open',
    );
    open().enqueue(profile, key, fixture.clock, operation);
    final bytes = fixture.png();
    final saved = put(bytes: bytes);
    bytes.fillRange(0, bytes.length, 0);
    expect(saved.state, MediaState.local);
    expect(saved.manifest.size, 106);
    expect(saved.manifest.digest == fixture.digest, isTrue);
    expect(saved.manifest.reference == ref, isTrue);
    expect(put() == saved, isTrue);
    expect(pending().single == saved, isTrue);
    expect(read(saved.manifest), orderedEquals(fixture.png()));
    expect(() => read(saved.manifest)[0] = 0, throwsUnsupportedError);
    expect(
      open().entries(profile, key, fixture.clock).single.status,
      QueueStatus.pending,
    );
    expect(open().read(profile: profile, key: key, now: now), 'existing');
    expect(directory.listSync().length, 1);
    checkFiles();
  });

  test(
    'no reassignment, replacement or partial transport can advance an original',
    () {
      final original = put().manifest;
      final changed = base64Decode(
        'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAAG3RFWHROb3RlAHN5bnRoZXRpYy1zcG9vbC1tYXJrZXJEiFL8AAAACklEQVR4nGOoAAAAegB5s2G1ewAAAABJRU5ErkJggg==',
      );
      expect(() => put(bytes: changed), denied);
      for (final other in [
        fixture.reference(revision: 2),
        fixture.reference(scope: fixture.order(orderId: 80)),
        fixture.reference(scope: fixture.order(site: 81)),
        fixture.reference(scope: fixture.order(branch: 82)),
        fixture.reference(scope: fixture.order(membership: 83)),
        fixture.reference(scope: fixture.order(assignmentRevision: 4)),
        fixture.reference(scope: fixture.order(team: fixture.id(84))),
      ]) {
        expect(() => put(source: other), denied);
        final wrong = (
          reference: other,
          size: original.size,
          digest: original.digest,
        );
        expect(() => read(wrong), denied);
        expect(() => sent(wrong), denied);
        if (other.scope != ref.scope) {
          expect(open().pendingMedia(other.scope, key, fixture.clock), isEmpty);
        }
      }
      expect(
        () => sent((
          reference: ref,
          size: original.size - 1,
          digest: original.digest,
        )),
        denied,
      );
      expect(
        () => sent((reference: ref, size: original.size, digest: '0' * 64)),
        denied,
      );
      expect(pending().single.state, MediaState.local);
      expect(read(original), orderedEquals(fixture.png()));
    },
  );

  test('complete byte transfer still awaits review across replay and generic acknowledgement', () {
    final manifest = put().manifest;
    final progress = sent(manifest);
    expect(progress.state, MediaState.awaitingReview);
    expect(sent(manifest) == progress, isTrue);
    expect(put() == progress, isTrue);
    final report = OfflineOperation(ref.id, 1, OperationKind.report, 'report');
    open().enqueue(profile, key, fixture.clock, report);
    open().recordResponse(
      profile,
      key,
      fixture.clock,
      QueueItem(
        profile,
        report,
        QueueStatus.acknowledged,
        const ServerSnapshot(1, 'report'),
      ),
    );
    expect(pending().single.state, MediaState.awaitingReview);
    expect(read(pending().single.manifest), orderedEquals(fixture.png()));
    checkFiles();
  });

  test(
    'wrong key or foreign profile cannot read, write or advance the spool',
    () {
      final manifest = put().manifest;
      final wrong = Uint8List.fromList(key);
      wrong[0] ^= 1;
      expect(() => open().readPng(manifest, wrong, fixture.clock), denied);
      expect(
        () => open().ingestPng(ref, wrong, fixture.clock, fixture.png()),
        denied,
      );
      expect(
        () => open().markTransferred(manifest, wrong, fixture.clock),
        denied,
      );
      for (final owner in [
        fixture.profile(tenant: 61),
        fixture.profile(company: 62),
        fixture.profile(user: 63),
        fixture.profile(device: 64),
      ]) {
        final scope = fixture.order(owner: owner);
        final other = fixture.reference(scope: scope);
        final request = (
          reference: other,
          size: manifest.size,
          digest: manifest.digest,
        );
        expect(() => open().pendingMedia(scope, key, fixture.clock), denied);
        expect(() => put(source: other), denied);
        expect(() => read(request), denied);
        expect(() => sent(request), denied);
      }
      expect(pending().single.state, MediaState.local);
      expect(read(manifest), orderedEquals(fixture.png()));
    },
  );

  for (final bootChange in [false, true]) {
    test(
      'commit gate persists denial across reopen for ${bootChange ? "boot change" : "expiry"}',
      () {
        final original = put().manifest;
        var samples = 0;
        OfflineClock clock() {
          if (++samples == 1) return now;
          return bootChange
              ? (utc: now.utc, uptime: now.uptime, boot: 'changed')
              : expired;
        }

        expect(() => open().markTransferred(original, key, clock), denied);
        expect(samples, 2);
        expect(pending, denied);
        expect(() => read(original), denied);
        expect(() => sent(original), denied);
        expect(() => put(), denied);
        expect(() => open().entries(profile, key, fixture.clock), denied);
        checkFiles();
      },
    );
  }

  test(
    'empty, malformed and oversized PNG or invalid references never queue',
    () {
      for (final bytes in [
        Uint8List(0),
        Uint8List(45),
        Uint8List(MediaSpool.maxBytes + 1),
        fixture.png()..[33] = 1,
        fixture.png()..[76] = 0,
      ]) {
        expect(() => put(bytes: bytes), denied);
      }
      expect(() => put(source: fixture.reference(revision: 0)), denied);
      expect(
        () => put(
          source: fixture.reference(scope: fixture.order(team: '')),
        ),
        denied,
      );
      expect(
        () => put(
          source: fixture.reference(
            scope: fixture.order(assignmentRevision: 0),
          ),
        ),
        denied,
      );
      expect(pending(), isEmpty);
    },
  );

  test('item quota rejects a new import but permits exact retry', () {
    for (var i = 0; i < MediaSpool.maxItems; i++) {
      put(source: fixture.reference(number: 16 + i));
    }
    expect(() => put(source: fixture.reference(number: 99)), denied);
    expect(put().state, MediaState.local);
    expect(pending().length, MediaSpool.maxItems);
  });

  test(
    'four exact 4 MiB images fill the byte quota without evicting anything',
    () {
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
      for (var i = 0; i < 4; i++) {
        put(
          source: fixture.reference(number: 16 + i),
          bytes: full,
        );
      }
      expect(() => put(source: fixture.reference(number: 101)), denied);
      expect(pending().length, 4);
      expect(
        put(bytes: full).manifest.digest ==
            '234ddc3af9434be44a6819bc2a5921cf9832d289cae8dad3a8321d0ea70119ff',
        isTrue,
      );
    },
  );

  if (Platform.isLinux) {
    test(
      'stock SQLite cannot read a profile containing an imported original',
      () async {
        final manifest = put().manifest;
        final result = await Process.run('python3', [
          '-I',
          '-c',
          '''
import sqlite3, sys
with sqlite3.connect(sys.argv[1] + "?mode=ro&immutable=1", uri=True) as db:
    assert not db.execute("PRAGMA cipher_version").fetchall()
    try:
        db.execute("SELECT count(*) FROM sqlite_master").fetchone()
    except sqlite3.DatabaseError as error:
        sys.exit(0 if error.sqlite_errorcode == sqlite3.SQLITE_NOTADB else 2)
    sys.exit(1)
''',
          directory.uri.resolve('offline.db').toString(),
        ]);
        expect(result.exitCode, 0);
        expect(result.stdout, isEmpty);
        expect(result.stderr, isEmpty);
        expect(read(manifest), orderedEquals(fixture.png()));
        checkFiles();
      },
    );

    test('real process death before and after commit leaves zero or one complete import', () async {
      final build = Directory.systemTemp.createTempSync(
        'craftos-media-worker-',
      );
      try {
        final result = await Process.run('dart', [
          'build',
          'cli',
          '--target=test/fixtures/media_worker.dart',
          '--output=${build.path}',
          '--verbosity=error',
        ]);
        expect(
          result.exitCode,
          0,
          reason: 'Could not build the synthetic media worker',
        );
        Future<void> run(String action, int expected) async {
          final process = await Process.start(
            '${build.path}/bundle/bin/media_worker',
            [directory.path, action],
          );
          final quiet = Future.wait([
            process.stdout.isEmpty,
            process.stderr.isEmpty,
          ]);
          try {
            process.stdin.writeln(base64Encode(key));
            await process.stdin.close();
            expect(
              await process.exitCode.timeout(const Duration(seconds: 15)),
              expected,
            );
            expect(await quiet, everyElement(isTrue));
          } catch (_) {
            process.kill(ProcessSignal.sigkill);
            await process.exitCode;
            rethrow;
          }
        }

        await run('before', -ProcessSignal.sigkill.signalNumber);
        checkFiles();
        expect(pending(), isEmpty);
        await run('after', -ProcessSignal.sigkill.signalNumber);
        checkFiles();
        final recovered = pending().single;
        expect(recovered.state, MediaState.local);
        expect(recovered.manifest.digest == fixture.digest, isTrue);
        expect(read(recovered.manifest), orderedEquals(fixture.png()));
        await run('retry', 0);
        expect(pending().single == recovered, isTrue);
        checkFiles();
      } finally {
        build.deleteSync(recursive: true);
      }
    }, timeout: const Timeout(Duration(minutes: 2)));

    test('actual competing media workers deny while held and retry only after commit', () async {
      final build = Directory.systemTemp.createTempSync(
        'craftos-media-contention-',
      );
      const deadline = Duration(seconds: 20);
      final children = <Process, Future<List<bool>>>{};

      Future<Process> start(String action, Directory control) async {
        final process = await Process.start(
          '${build.path}/bundle/bin/media_worker',
          [directory.path, action, control.path],
        );
        children[process] = Future.wait([
          process.stdout.isEmpty,
          process.stderr.isEmpty,
        ]);
        process.stdin.writeln(base64Encode(key));
        await process.stdin.flush().timeout(deadline);
        return process;
      }

      Future<void> waitMarker(Directory control, String name) async {
        final marker = File('${control.path}/$name');
        final watch = Stopwatch()..start();
        while (!marker.existsSync() && watch.elapsed < deadline) {
          await Future<void>.delayed(const Duration(milliseconds: 10));
        }
        // Polling observes an atomic marker; elapsed time does not establish
        // overlap or success. No release without actual protocol evidence.
        expect(marker.existsSync(), isTrue, reason: 'Missing fixed marker');
        expect(marker.readAsStringSync() == name, isTrue);
      }

      Future<void> release(Process process, String command) async {
        process.stdin.writeln(command);
        await process.stdin.flush().timeout(deadline);
        await process.stdin.close().timeout(deadline);
      }

      Future<void> finish(
        Process process,
        int expected, {
        Duration limit = const Duration(seconds: 20),
      }) async {
        final status = await process.exitCode.timeout(limit);
        final quiet = children.remove(process)!;
        expect(await quiet.timeout(deadline), everyElement(isTrue));
        expect(status, expected);
      }

      Future<void> stop(Process process) async {
        process.kill(ProcessSignal.sigkill);
        await process.exitCode.timeout(deadline);
        await children[process]!.timeout(deadline);
      }

      void checkOriginal(MediaReference source) {
        final original = pending().where(
          (item) => item.manifest.reference == source,
        ).single;
        expect(original.state, MediaState.local);
        expect(original.manifest.digest == fixture.digest, isTrue);
        expect(original.manifest.size, fixture.png().length);
        expect(read(original.manifest), orderedEquals(fixture.png()));
      }

      Future<void> scenario({required bool conflict}) async {
        final suffix = conflict ? 'conflict' : 'same';
        final source = fixture.reference(number: conflict ? 17 : 16);
        final control = Directory('${build.path}/$suffix')..createSync();
        final holder = await start('holder-$suffix', control);
        await waitMarker(control, 'held');
        final contender = await start('contender-$suffix', control);
        // Holder cannot commit until release; contender has independently
        // attempted the original API and been denied before its first sample.
        await waitMarker(control, 'contended');
        await release(holder, 'release');
        await finish(holder, 0);
        checkOriginal(source);
        expect(pending().length, conflict ? 2 : 1);
        await release(contender, 'retry');
        await finish(contender, conflict ? 3 : 0);
        await waitMarker(control, conflict ? 'conflict' : 'repeat');
        checkOriginal(source);
        expect(pending().length, conflict ? 2 : 1);
        expect(directory.listSync().length, 1);
        checkFiles();
      }

      try {
        final compiler = await Process.start('dart', [
          'build',
          'cli',
          '--target=test/fixtures/media_worker.dart',
          '--output=${build.path}',
          '--verbosity=error',
        ]);
        // Drain compiler diagnostics privately; never print them.
        children[compiler] = Future.wait([
          compiler.stdout.drain<void>().then((_) => true),
          compiler.stderr.drain<void>().then((_) => true),
        ]);
        await compiler.stdin.close().timeout(deadline);
        await finish(compiler, 0, limit: const Duration(seconds: 90));
        await scenario(conflict: false);
        await scenario(conflict: true);

        // The rejected conflicting content is a usable distinct PNG, not a
        // malformed-image denial. Neither failed attempt consumed a slot.
        final distinct = fixture.reference(number: 18);
        final accepted = put(source: distinct, bytes: fixture.otherPng());
        expect(accepted.manifest.digest == fixture.digest, isFalse);
        expect(read(accepted.manifest), orderedEquals(fixture.otherPng()));
        for (var index = 3; index < MediaSpool.maxItems; index++) {
          put(source: fixture.reference(number: 16 + index));
        }
        expect(pending().length, MediaSpool.maxItems);
        expect(() => put(source: fixture.reference(number: 99)), denied);
        checkOriginal(fixture.reference());
        checkOriginal(fixture.reference(number: 17));
        expect(put().manifest.digest == fixture.digest, isTrue);
        expect(pending().length, MediaSpool.maxItems);
        expect(directory.listSync().length, 1);
        checkFiles();
      } finally {
        try {
          await Future.wait(children.keys.map(stop).toList());
        } finally {
          build.deleteSync(recursive: true);
        }
      }
    }, timeout: const Timeout(Duration(minutes: 3)));
  }
}
