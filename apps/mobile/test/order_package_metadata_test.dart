import 'dart:convert';
import 'dart:typed_data';

import 'package:craftos_mobile/checklists/checklist_preview.dart';
import 'package:craftos_mobile/offline/order_package.dart';
import 'package:craftos_mobile/offline/order_package_metadata.dart';
import 'package:flutter_test/flutter_test.dart';

import 'order_package_storage_test.dart' as storage;
import 'order_package_test.dart' show Fixture, content, id, ref, scope;

// Exact OfflineOrderPacketTests.ManifestMatchesIndependentSharedDartGoldenVector.
final _order = content('["CraftOS offline order metadata v1","AU-42","00000000-0000-4000-8000-000000000010",7,3,5,"00000000-0000-4000-8000-000000000013","00000000-0000-4000-8000-000000000014","00000000-0000-4000-8000-000000000015","00000000-0000-4000-8000-000000000016"]');
final _checklist = content('["CraftOS offline checklist metadata v1","00000000-0000-4000-8000-000000000021",3,"00000000-0000-4000-8000-000000000022",2,1,[["00000000-0000-4000-8000-000000000023","Inspect",1,true],["00000000-0000-4000-8000-000000000024","Note",4,false]],[["00000000-0000-4000-8000-000000000030","00000000-0000-4000-8000-000000000031",1,"4ec187582a9450526a285240a49e9d26613861fa3a2ab0301dade29904d7d08b"],["00000000-0000-4000-8000-000000000032","00000000-0000-4000-8000-000000000033",2,"b189093becb206a49828eaaf4ef0c5d8d6c98903aa616e8ffa6f7f720bead96a"]]]');

OfflineOrderManifest _manifest(Uint8List order, Uint8List checklist, {
  bool teamPresent = true,
}) {
  final f = Fixture();
  return OfflineOrderManifest(
    scope: scope(teamPresent: teamPresent),
    generation: id(20),
    downloadGrantRevision: 4,
    checklist: (list: id(21), revision: 3, template: id(22), templateRevision: 2),
    orderContent: ref(order),
    checklistContent: ref(checklist),
    documents: [f.doc(32, 33, f.b, revision: 2), f.doc(30, 31, f.a)],
  );
}

OfflineOrderMetadata _read({
  Uint8List? order,
  Uint8List? checklist,
  OfflineOrderManifest? pinned,
}) {
  final a = order ?? _order;
  final b = checklist ?? _checklist;
  // Unless explicitly pinned, even malformed vectors have matching digests.
  return decodeOfflineOrderMetadata(
    manifest: pinned ?? _manifest(a, b),
    orderBytes: a,
    checklistBytes: b,
  );
}

Uint8List _change(Uint8List bytes, void Function(List<dynamic>) edit) {
  final row = jsonDecode(utf8.decode(bytes)) as List<dynamic>;
  edit(row);
  return content(jsonEncode(row));
}

void _reject({Uint8List? order, Uint8List? checklist, OfflineOrderManifest? pinned}) {
  expect(
    () => _read(order: order, checklist: checklist, pinned: pinned),
    throwsA(isA<FormatException>()
        .having((e) => e.message, 'message', 'Unsupported offline metadata')
        .having((e) => e.source, 'source', isNull)),
  );
}

void _withReopenedPackage(
  Uint8List checklist,
  void Function(OfflineOrderManifest, Uint8List, Uint8List) verify,
) {
  final m = _manifest(_order, checklist);
  final docs = Fixture();
  final f = storage.Fixture();
  try {
    f.initialize();
    f.transaction((db) {
      f.stage(db, m, supplied: [
        f.item(m, 'order', _order),
        f.item(m, 'checklist', checklist),
        f.item(m, OfflineOrderManifest.documentKey(id(30)), docs.a),
        f.item(m, OfflineOrderManifest.documentKey(id(32)), docs.b),
      ]);
    });

    // The first transaction committed and closed its SQLCipher connection.
    f.transaction((db) {
      storage.ready(f.inspect(db, m), m); // Byte completeness only.
      Uint8List stored(String key) => db.select(
        'SELECT bytes FROM offline_package_object '
        'WHERE generation=? AND manifest_digest=? AND object_key=?',
        [m.generation, m.digest, key],
      ).single['bytes'] as Uint8List;

      final orderBytes = stored('order');
      final checklistBytes = stored('checklist');
      expect(orderBytes, orderedEquals(_order));
      expect(checklistBytes, orderedEquals(checklist));
      verify(m, orderBytes, checklistBytes);
      f.unchangedPending(db);
    });
  } finally {
    f.close();
  }
}

void main() {
  test('reopened SQLCipher package decodes the exact V1 golden metadata', () {
    _withReopenedPackage(_checklist, (m, order, checklist) {
      expect(m.digest,
          'afc8ea0ea5ee0eb75c0ed9e9a083db9612be3a7fc322d1a2806120b07c5ba13b');
      final result = decodeOfflineOrderMetadata(
        manifest: m,
        orderBytes: order,
        checklistBytes: checklist,
      );
      expect(result.scope, scope());
      expect(result.orderNumber, 'AU-42');
      final list = result.checklist;
      expect(list.version.listId, id(21));
      expect(list.version.revision, 3);
      expect(list.version.templateId, id(22));
      expect(list.version.templateRevision, 2);
      expect(list.version.kind, ChecklistKind.installation);
      expect(list.fields.map((field) => field.id), [id(23), id(24)]);
      expect(list.sheets.map((s) => (s.documentId, s.versionId, s.version)), [
        (id(30), id(31), 1),
        (id(32), id(33), 2),
      ]);
      expect(list.sheets.map((s) => s.digest),
          m.documents.map((d) => d.content.digest));
    });
  });

  test('reopened SQLCipher package is byte-complete but 101 fields fail decoding', () {
    final oversized = _change(_checklist, (c) {
      c[6] = List.generate(101, (i) => [id(100 + i), 'Inspect', 1, true]);
    });
    _withReopenedPackage(oversized, (m, order, checklist) {
      expect(m.checklistContent, ref(oversized));
      _reject(order: order, checklist: checklist, pinned: m);
    });
  });

  test('V1 decodes into descriptive data only, in manifest order', () {
    final manifest = _manifest(_order, _checklist);
    expect(manifest.digest, 'afc8ea0ea5ee0eb75c0ed9e9a083db9612be3a7fc322d1a2806120b07c5ba13b');
    final result = _read(pinned: manifest);
    final list = result.checklist;
    expect(result, (scope: scope(), orderNumber: 'AU-42', checklist: list));
    expect(list.version, (
      scope: (
        tenantId: id(1), companyId: id(2), branchId: id(6),
        userId: id(3), membershipId: id(4), customerId: id(11),
        projectId: id(12), planRevision: 5, taskId: id(13),
        packageId: id(14), orderId: id(15), siteId: id(16),
      ),
      listId: id(21), revision: 3, templateId: id(22), templateRevision: 2,
      kind: ChecklistKind.installation,
    ));
    expect(list.fields, [
      (id: id(23), title: 'Inspect', kind: ChecklistFieldKind.step, required: true),
      (id: id(24), title: 'Note', kind: ChecklistFieldKind.text, required: false),
    ]);
    expect(list.sheets, [
      for (final d in manifest.documents)
        (documentId: d.document, versionId: d.versionId, version: d.version, digest: d.content.digest),
    ]);
    expect(() => list.fields.clear(), throwsUnsupportedError);
    expect(() => list.sheets.clear(), throwsUnsupportedError);
  });

  test('V1 without a team uses the other exact shared manifest vector', () {
    final manifest = _manifest(_order, _checklist, teamPresent: false);
    expect(manifest.digest,
        '24cd9aaf5a8e4b01e18e123f07dad6459c25c3084f9999e2192b132112c2a948');
    final result = _read(pinned: manifest);
    expect(result.scope, scope(teamPresent: false));
    expect(result.scope.team, isNull);
    expect(result.orderNumber, 'AU-42');
    expect(result.checklist.version.kind, ChecklistKind.installation);
    expect(result.checklist.fields, hasLength(2));
    expect(result.checklist.sheets.map((s) => s.documentId), [id(30), id(32)]);
  });

  test('maps one-based server kinds explicitly', () {
    for (final (wire, kind) in [(2, ChecklistKind.inspection), (3, ChecklistKind.maintenance)]) {
      final bytes = _change(_checklist, (c) {
        c[5] = wire;
        c[6][0][2] = 2;
        c[6][1][2] = 3;
      });
      final list = _read(checklist: bytes).checklist;
      expect(list.version.kind, kind);
      expect(list.fields.first.kind, ChecklistFieldKind.yesNo);
      expect(list.fields.last.kind, ChecklistFieldKind.number);
    }
  });

  test('both references require original length and exact bytes', () {
    final m = _manifest(_order, _checklist);
    _reject(order: Uint8List.sublistView(_order, 1), pinned: m);
    _reject(checklist: Uint8List.sublistView(_checklist, 1), pinned: m);
    _reject(order: _change(_order, (o) => o[1] = 'AU-43'), pinned: m);
    _reject(checklist: _change(_checklist, (c) => c[6][0][1] = 'inspect'), pinned: m);
    _reject(order: Uint8List(256 * 1024 + 1), pinned: m);
    _reject(checklist: Uint8List(256 * 1024 + 1), pinned: m);
  });

  test('hashes original bytes even for an equivalent escaped string', () {
    final escaped = content(utf8.decode(_order).replaceFirst('AU', r'\u0041U'));
    expect(_read(order: escaped).orderNumber, 'AU-42');
    _reject(order: escaped, pinned: _manifest(_order, _checklist));
  });

  test('opaque fixture bytes are not usable V1 metadata', () {
    final f = Fixture();
    _reject(order: f.order, checklist: f.checklist);
    _reject(checklist: f.checklist);
  });

  test('strict UTF-8, single JSON array, no raw error payload', () {
    final text = utf8.decode(_order);
    for (final bytes in [
      Uint8List.fromList(_order)..[text.indexOf('AU-42')] = 0xff,
      content('\ufeff$text'),
      content('$text[]'),
      content('$text\n'),
      content('[,]'),
      content('{}'),
      content('[]'),
      content(text.replaceFirst('AU-42', r'\ud800')),
    ]) {
      _reject(order: bytes);
    }
    _reject(checklist: content(utf8.decode(_checklist).replaceFirst('Note', r'\udc00')));
  });

  test('rejects wrong tags, missing or additional slots and non-arrays', () {
    for (final edit in <void Function(List<dynamic>)>[
      (r) => r[0] = 'v2',
      (r) => r.add(null),
      (r) => r.removeLast(),
    ]) {
      _reject(order: _change(_order, edit));
      _reject(checklist: _change(_checklist, edit));
    }
    for (final i in [6, 7]) {
      _reject(checklist: _change(_checklist, (c) => c[i] = {}));
      _reject(checklist: _change(_checklist, (c) => c[i][0] = null));
      _reject(checklist: _change(_checklist, (c) => c[i][0].add(1)));
      _reject(checklist: _change(_checklist, (c) => c[i][0].removeLast()));
    }
  });

  test('order number follows server text limits without rewriting', () {
    final number = 'Ä' * 120;
    expect(_read(order: _change(_order, (o) => o[1] = number)).orderNumber, number);
    for (final bad in ['', ' ', 'A\n', 'A' * 121, 42]) {
      _reject(order: _change(_order, (o) => o[1] = bad));
    }
  });

  test('every order and checklist identity and revision is pinned', () {
    for (final i in [2, 6, 7, 8, 9]) {
      _reject(order: _change(_order, (o) => o[i] = id(99)));
    }
    for (final i in [1, 3]) {
      _reject(checklist: _change(_checklist, (c) => c[i] = id(99)));
    }
    for (final i in [3, 4, 5]) {
      _reject(order: _change(_order, (o) => o[i]++));
      _reject(order: _change(_order, (o) => o[i] = o[i].toDouble()));
    }
    for (final i in [2, 4]) {
      _reject(checklist: _change(_checklist, (c) => c[i]++));
      _reject(checklist: _change(_checklist, (c) => c[i] = c[i].toDouble()));
    }
    for (final bad in [0, -1, 9007199254740992, '7', true]) {
      _reject(order: _change(_order, (o) => o[3] = bad));
    }
  });

  test('rejects unknown kinds and non-boolean required flags', () {
    for (final bad in [0, 5, 1.0, '1', null]) {
      _reject(checklist: _change(_checklist, (c) => c[5] = bad));
      _reject(checklist: _change(_checklist, (c) => c[6][0][2] = bad));
    }
    _reject(checklist: _change(_checklist, (c) => c[5] = 4));
    for (final bad in [1, 'true', null]) {
      _reject(checklist: _change(_checklist, (c) => c[6][0][3] = bad));
    }
  });

  test('local field limit and UTF-16 title limit both apply', () {
    Uint8List fields(int count, String title) => _change(_checklist, (c) {
      c[6] = List.generate(count, (i) => [id(100 + i), title, 1, true]);
    });
    final title = '🔧' * 100;
    expect(_read(checklist: fields(100, title)).checklist.fields, hasLength(100));
    _reject(checklist: fields(101, 'X'));
    _reject(checklist: fields(0, 'X'));
    for (final bad in ['', '  ', 'X\t', 'X\u0080', '$title!']) {
      _reject(checklist: fields(1, bad));
    }
  });

  test('field IDs are canonical, nonzero and unique', () {
    for (final bad in [id(24), '0' * 36, id(23).replaceFirst('0', 'A'),
      '00000000-0000-0000-0000-000000000000', null]) {
      _reject(checklist: _change(_checklist, (c) => c[6][0][0] = bad));
    }
  });

  test('requires every exact version and digest in canonical sheet order', () {
    for (final (i, bad) in <(int, Object)>[
      (0, id(98)), (1, id(99)), (2, 2), (2, 1.0), (3, 'a' * 64),
    ]) {
      _reject(checklist: _change(_checklist, (c) => c[7][0][i] = bad));
    }
    _reject(checklist: _change(_checklist, (c) => c[7].removeLast()));
    _reject(checklist: _change(_checklist, (c) => c[7].add(c[7][0])));
    _reject(checklist: _change(_checklist, (c) => c[7][1] = c[7][0]));
    _reject(checklist: _change(_checklist, (c) => c[7] = c[7].reversed.toList()));
  });
}
