import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:craftos_mobile/offline/order_package.dart';
import 'package:crypto/crypto.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';
final now = DateTime.utc(2031, 2, 3, 10);
final expiry = now.add(const Duration(hours: 1));
Uint8List content(String text) => Uint8List.fromList(utf8.encode(text));
OfflineContentReference ref(Uint8List bytes) =>
    (size: bytes.length, digest: sha256.convert(bytes).toString());

OfflineDownloadScope scope({
  String? origin,
  String? company,
  String? branch,
  String? user,
  String? membership,
  String? device,
  int assignmentRevision = 7,
  int projectRevision = 5,
  bool teamPresent = true,
}) => (
  origin: origin ?? 'https://synthetic.invalid',
  tenant: id(1),
  company: company ?? id(2),
  user: user ?? id(3),
  membership: membership ?? id(4),
  device: device ?? id(5),
  branch: branch ?? id(6),
  employee: id(7),
  employeeRevision: 2,
  appointment: id(8),
  allocationRevision: 3,
  team: teamPresent ? id(9) : null,
  assignment: id(10),
  assignmentRevision: assignmentRevision,
  customer: id(11),
  project: id(12),
  projectRevision: projectRevision,
  task: id(13),
  package: id(14),
  order: id(15),
  site: id(16),
);

final class Fixture {
  final order = content('Synthetic heating order details');
  final checklist = content('Synthetic checklist definition');
  final a = content('Synthetic required document A');
  final b = content('Synthetic required document B');

  OfflineRequiredDocument doc(
    int n,
    int v,
    Uint8List data, {
    int revision = 1,
  }) => (
    document: id(n),
    versionId: id(v),
    version: revision,
    content: ref(data),
  );

  List<OfflineRequiredDocument> get docs => [doc(30, 31, a), doc(32, 33, b)];

  OfflineOrderManifest manifest({
    OfflineDownloadScope? binding,
    String? generation,
    int grant = 4,
    int checklistRevision = 3,
    List<OfflineRequiredDocument>? documents,
    OfflineContentReference? orderRef,
  }) => OfflineOrderManifest(
    scope: binding ?? scope(),
    generation: generation ?? id(20),
    downloadGrantRevision: grant,
    checklist: (
      list: id(21),
      revision: checklistRevision,
      template: id(22),
      templateRevision: 2,
    ),
    orderContent: orderRef ?? ref(order),
    checklistContent: ref(checklist),
    documents: documents ?? docs,
  );

  OfflinePackageAuthority authority(
    OfflineOrderManifest manifest, {
    OfflineDownloadScope? binding,
    String? generation,
    String? digest,
    int revision = 5,
    bool active = true,
    bool boot = true,
    DateTime? expires,
  }) => OfflinePackageAuthority(
    scope: binding ?? manifest.scope,
    generation: generation ?? manifest.generation,
    manifestDigest: digest ?? manifest.digest,
    currentGrantRevision: revision,
    active: active,
    bootContinuous: boot,
    expiresAt: expires ?? expiry,
  );

  OfflinePackageCommit commit(OfflineOrderManifest manifest) =>
      (generation: manifest.generation, manifestDigest: manifest.digest);

  OfflinePackageObject object(
    OfflineOrderManifest manifest,
    String key,
    Uint8List bytes, {
    String? generation,
    String? digest,
  }) => OfflinePackageObject(
    generation: generation ?? manifest.generation,
    manifestDigest: digest ?? manifest.digest,
    key: key,
    bytes: bytes,
  );

  Map<String, Uint8List> get contents => {
    'order': order,
    'checklist': checklist,
    OfflineOrderManifest.documentKey(id(30)): a,
    OfflineOrderManifest.documentKey(id(32)): b,
  };

  List<OfflinePackageObject> objects(OfflineOrderManifest manifest) => [
    for (final item in contents.entries) object(manifest, item.key, item.value),
  ];

  OfflinePackageReadback full(OfflineOrderManifest manifest) =>
      OfflinePackageReadback(
        commit: commit(manifest),
        objects: objects(manifest),
      );

  OfflinePackageStatus inspect(
    OfflineOrderManifest manifest,
    OfflinePackageReadback readback, {
    OfflinePackageAuthority? permit,
  }) => inspectOfflinePackage(
    manifest: manifest,
    currentAuthority: () => permit ?? authority(manifest),
    trustedNow: () => now,
    readback: () => readback,
  );
}

void notReady(OfflinePackageStatus status, OfflinePackageState state) {
  expect(status.state, state);
  expect(status.generation, isNull);
  expect(status.manifestDigest, isNull);
}

void main() {
  test('shared server composer v1 golden vector matches exact manifest digest', () {
    // Same fixed actual order/checklist byte vectors as OfflineOrderPacketTests.
    // No HTTP authority, storage commit or parser is introduced by this test.
    final order = content('["CraftOS offline order metadata v1","AU-42","00000000-0000-4000-8000-000000000010",7,3,5,"00000000-0000-4000-8000-000000000013","00000000-0000-4000-8000-000000000014","00000000-0000-4000-8000-000000000015","00000000-0000-4000-8000-000000000016"]');
    final checklist = content('["CraftOS offline checklist metadata v1","00000000-0000-4000-8000-000000000021",3,"00000000-0000-4000-8000-000000000022",2,1,[["00000000-0000-4000-8000-000000000023","Inspect",1,true],["00000000-0000-4000-8000-000000000024","Note",4,false]],[["00000000-0000-4000-8000-000000000030","00000000-0000-4000-8000-000000000031",1,"4ec187582a9450526a285240a49e9d26613861fa3a2ab0301dade29904d7d08b"],["00000000-0000-4000-8000-000000000032","00000000-0000-4000-8000-000000000033",2,"b189093becb206a49828eaaf4ef0c5d8d6c98903aa616e8ffa6f7f720bead96a"]]]');
    expect(order.length, 246);
    expect(checklist.length, 541);
    final f = Fixture();
    for (final (hasTeam, expected) in [
      (false, '24cd9aaf5a8e4b01e18e123f07dad6459c25c3084f9999e2192b132112c2a948'),
      (true, 'afc8ea0ea5ee0eb75c0ed9e9a083db9612be3a7fc322d1a2806120b07c5ba13b'),
    ]) {
      final manifest = OfflineOrderManifest(
        scope: scope(teamPresent: hasTeam),
        generation: id(20),
        downloadGrantRevision: 4,
        checklist: (list: id(21), revision: 3, template: id(22), templateRevision: 2),
        orderContent: ref(order),
        checklistContent: ref(checklist),
        documents: [f.doc(32, 33, f.b, revision: 2), f.doc(30, 31, f.a)],
      );
      expect(manifest.digest, expected);
    }
  });

  test('complete exact manifest is immutable, deterministic and named only after complete readback', () {
    final f = Fixture();
    final source = f.docs.reversed.toList();
    final m = f.manifest(documents: source);
    expect(m.digest, f.manifest().digest);
    source.clear();
    expect(m.documents, hasLength(2));
    expect(() => m.documents.clear(), throwsUnsupportedError);
    final complete = f.inspect(
      m,
      OfflinePackageReadback(
        commit: f.commit(m),
        objects: f.objects(m).reversed.toList(),
      ),
    );
    expect(complete.state, OfflinePackageState.complete);
    expect(complete.generation, m.generation);
    expect(complete.manifestDigest, m.digest);
    expect(m.digest, hasLength(64));
    expect(m.digest, isNot(f.manifest(generation: id(99)).digest));
    expect(
      m.digest,
      isNot(f.manifest(binding: scope(assignmentRevision: 8)).digest),
    );
    expect(
      m.digest,
      isNot(f.manifest(binding: scope(projectRevision: 6)).digest),
    );
    expect(m.digest, isNot(f.manifest(checklistRevision: 4).digest));
    expect(m.digest, isNot(f.manifest(grant: 5).digest));
    expect(
      m.digest,
      isNot(
        f
            .manifest(documents: [f.doc(30, 31, f.a, revision: 2), f.docs[1]])
            .digest,
      ),
    );
  });

  test('actual synthetic first-download interruption and file readback never claims new readiness', () {
    final f = Fixture();
    final m = f.manifest();
    final directory = Directory.systemTemp.createTempSync(
      'craftos-package-readback-',
    );
    try {
      final names = f.contents.keys.toList();
      File file(int n) => File('${directory.path}/$n.synthetic');
      // Actual temporary files only, not the future encrypted production store.
      // Fixed internal file names avoid paths derived from a manifest.
      for (var i = 0; i < names.length - 1; i++) {
        final sink = file(i).openSync(mode: FileMode.write);
        sink.writeFromSync(f.contents[names[i]]!);
        sink.flushSync();
        sink.closeSync();
      }
      OfflinePackageReadback read({required bool committed}) =>
          OfflinePackageReadback(
            commit: committed ? f.commit(m) : null,
            objects: [
              for (var i = 0; i < names.length; i++)
                if (file(i).existsSync())
                  f.object(m, names[i], file(i).readAsBytesSync()),
            ],
          );
      notReady(
        f.inspect(m, read(committed: false)),
        OfflinePackageState.incomplete,
      );
      // Even inconsistent trusted marker evidence cannot create missing bytes.
      notReady(
        f.inspect(m, read(committed: true)),
        OfflinePackageState.incomplete,
      );
      final sink = file(names.length - 1).openSync(mode: FileMode.write);
      sink.writeFromSync(f.contents[names.last]!);
      sink.flushSync();
      sink.closeSync();
      notReady(
        f.inspect(m, read(committed: false)),
        OfflinePackageState.incomplete,
      );
      expect(
        f.inspect(m, read(committed: true)).state,
        OfflinePackageState.complete,
      );
      // Re-read after all handles have closed: corrupt or missing required file fails.
      file(names.length - 1)
          .writeAsBytesSync(content('wrong bytes'), flush: true);
      notReady(
        f.inspect(m, read(committed: true)),
        OfflinePackageState.incomplete,
      );
      file(names.length - 1).deleteSync();
      notReady(
        f.inspect(m, read(committed: true)),
        OfflinePackageState.incomplete,
      );
      expect(file(0).readAsBytesSync(), f.order);
    } finally {
      directory.deleteSync(recursive: true);
    }
  });

  test('old complete generation is only readable as itself with fresh explicit exact authority', () {
    final f = Fixture();
    final old = f.manifest();
    final next = f.manifest(generation: id(25), checklistRevision: 4);
    notReady(f.inspect(next, f.full(old)), OfflinePackageState.incomplete);
    notReady(
      f.inspect(old, f.full(old), permit: f.authority(next)),
      OfflinePackageState.unavailable,
    );
    notReady(
      f.inspect(next, f.full(next), permit: f.authority(old)),
      OfflinePackageState.unavailable,
    );
    final oldAllowed = f.inspect(
      old,
      f.full(old),
      permit: f.authority(old, revision: 6),
    );
    expect(oldAllowed.state, OfflinePackageState.complete);
    expect(oldAllowed.generation, old.generation);
    expect(oldAllowed.manifestDigest, old.digest);
    expect(oldAllowed.generation, isNot(next.generation));
    // No implicit fallback is provided when the intended generation is incomplete.
    notReady(
      f.inspect(
        next,
        OfflinePackageReadback(commit: null, objects: f.objects(old)),
      ),
      OfflinePackageState.incomplete,
    );
  });

  test('wrong profile/origin/assignment, stale revision, revocation, boot and exclusive expiry deny before read', () {
    final f = Fixture();
    final m = f.manifest();
    final denied = <OfflinePackageAuthority?>[
      null,
      f.authority(m, active: false),
      f.authority(m, boot: false),
      f.authority(m, expires: now),
      f.authority(m, expires: now.subtract(const Duration(microseconds: 1))),
      f.authority(m, revision: 3),
      f.authority(m, generation: id(24)),
      f.authority(m, digest: '0' * 64),
      f.authority(m, binding: scope(company: id(92))),
      f.authority(m, binding: scope(branch: id(93))),
      f.authority(m, binding: scope(user: id(94))),
      f.authority(m, binding: scope(membership: id(95))),
      f.authority(m, binding: scope(device: id(96))),
      f.authority(m, binding: scope(origin: 'https://other.invalid')),
      f.authority(m, binding: scope(assignmentRevision: 99)),
      f.authority(m, expires: expiry.toLocal()),
    ];
    for (final permit in denied) {
      var reads = 0;
      notReady(
        inspectOfflinePackage(
          manifest: m,
          currentAuthority: () => permit,
          trustedNow: () => now,
          readback: () {
            reads++;
            return f.full(m);
          },
        ),
        OfflinePackageState.unavailable,
      );
      expect(reads, 0);
    }
    notReady(
      inspectOfflinePackage(
        manifest: m,
        currentAuthority: () => f.authority(m),
        trustedNow: () => now.toLocal(),
        readback: () => throw StateError('must not read'),
      ),
      OfflinePackageState.unavailable,
    );
    expect(
      inspectOfflinePackage(
        manifest: m,
        currentAuthority: () => f.authority(m),
        trustedNow: () => expiry.subtract(const Duration(microseconds: 1)),
        readback: () => f.full(m),
      ).state,
      OfflinePackageState.complete,
    );
  });

  test('authority and clock rechecked after readback; expiry or regrant cannot expose old completion', () {
    final f = Fixture();
    final m = f.manifest();
    for (final permit in [
      null,
      f.authority(m, active: false),
      f.authority(m, boot: false),
      f.authority(m, revision: 6),
      f.authority(m, expires: expiry.add(const Duration(hours: 1))),
    ]) {
      var current = f.authority(m) as OfflinePackageAuthority?;
      var reads = 0;
      final result = inspectOfflinePackage(
        manifest: m,
        currentAuthority: () => current,
        trustedNow: () => now,
        readback: () {
          reads++;
          current = permit;
          return f.full(m);
        },
      );
      notReady(result, OfflinePackageState.unavailable);
      expect(reads, 1);
    }
    for (final nextTime in [
      expiry,
      now.subtract(const Duration(microseconds: 1)),
    ]) {
      var time = now;
      notReady(
        inspectOfflinePackage(
          manifest: m,
          currentAuthority: () => f.authority(m),
          trustedNow: () => time,
          readback: () {
            time = nextTime;
            return f.full(m);
          },
        ),
        OfflinePackageState.unavailable,
      );
    }
  });

  test('mixed generations, duplicate/foreign/corrupt objects and wrong commits never yield completion', () {
    final f = Fixture();
    final m = f.manifest();
    final next = f.manifest(generation: id(26));
    final objects = f.objects(m);
    final bad = <OfflinePackageReadback>[
      OfflinePackageReadback(commit: f.commit(next), objects: objects),
      OfflinePackageReadback(commit: f.commit(m), objects: objects.sublist(1)),
      OfflinePackageReadback(
        commit: f.commit(m),
        objects: [...objects, objects.first],
      ),
      OfflinePackageReadback(
        commit: f.commit(m),
        objects: [objects.first, objects.first, ...objects.skip(2)],
      ),
      OfflinePackageReadback(
        commit: f.commit(m),
        objects: [...objects.skip(1), f.object(m, 'foreign-key', f.order)],
      ),
      OfflinePackageReadback(
        commit: f.commit(m),
        objects: [...objects.skip(1), f.object(next, 'order', f.order)],
      ),
      OfflinePackageReadback(
        commit: f.commit(m),
        objects: [
          ...objects.skip(1),
          f.object(m, 'order', f.order, digest: '0' * 64),
        ],
      ),
      OfflinePackageReadback(
        commit: f.commit(m),
        objects: [
          ...objects.skip(1),
          f.object(m, 'order', Uint8List(f.order.length)),
        ],
      ),
    ];
    for (final readback in bad) {
      notReady(f.inspect(m, readback), OfflinePackageState.incomplete);
    }
    notReady(
      inspectOfflinePackage(
        manifest: m,
        currentAuthority: () => f.authority(m),
        trustedNow: () => now,
        readback: () => throw const FileSystemException('synthetic'),
      ),
      OfflinePackageState.incomplete,
    );
  });

  test('manifest rejects invalid IDs, unknown revisions, duplicate versions and over-limit packages', () {
    final f = Fixture();
    final invalid = throwsFormatException;
    expect(() => f.manifest(generation: '../foreign'), invalid);
    expect(
      () => f.manifest(binding: scope(origin: 'http://synthetic.invalid')),
      invalid,
    );
    expect(() => f.manifest(binding: scope(assignmentRevision: 0)), invalid);
    expect(
      () => f.manifest(binding: scope(projectRevision: 9007199254740992)),
      invalid,
    );
    expect(() => f.manifest(grant: 0), invalid);
    expect(() => f.manifest(checklistRevision: 0), invalid);
    expect(() => f.manifest(documents: []), invalid);
    expect(() => f.manifest(documents: [f.docs.first, f.docs.first]), invalid);
    expect(
      () => f.manifest(documents: [f.docs.first, f.doc(32, 31, f.b)]),
      invalid,
    );
    expect(
      () => f.manifest(orderRef: (size: 262145, digest: '0' * 64)),
      invalid,
    );
    expect(() => f.manifest(orderRef: (size: 5, digest: 'g' * 64)), invalid);
    expect(
      () => f.manifest(
        documents: List.generate(33, (i) => f.doc(100 + i, 200 + i, f.a)),
      ),
      invalid,
    );
    expect(
      () => f.manifest(
        documents: [
          (
            document: id(30),
            versionId: id(31),
            version: 1,
            content: (size: 4194305, digest: '0' * 64),
          ),
        ],
      ),
      invalid,
    );
    expect(
      () => f.manifest(
        documents: List.generate(
          4,
          (i) => (
            document: id(100 + i),
            versionId: id(200 + i),
            version: 1,
            content: (size: 4194304, digest: '0' * 64),
          ),
        ),
      ),
      invalid,
    );
  });
}
