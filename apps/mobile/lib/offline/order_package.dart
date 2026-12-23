import 'dart:convert';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';

/// The exact trusted assignment and device-profile snapshot, not an authority.
/// The future adapter must derive it under the existing personal scope locks.
typedef OfflineDownloadScope = ({
  String origin,
  String tenant,
  String company,
  String user,
  String membership,
  String device,
  String branch,
  String employee,
  int employeeRevision,
  String appointment,
  int allocationRevision,
  String? team,
  String assignment,
  int assignmentRevision,
  String customer,
  String project,
  int projectRevision,
  String task,
  String package,
  String order,
  String site,
});

typedef OfflineChecklistRevision = ({
  String list,
  int revision,
  String template,
  int templateRevision,
});

typedef OfflineContentReference = ({int size, String digest});
typedef OfflineRequiredDocument = ({
  String document,
  String versionId,
  int version,
  OfflineContentReference content,
});

const _maxExactRevision = 9007199254740991;
const _maxMetadata = 256 * 1024;
const _maxDocument = 4 * 1024 * 1024;
const _maxPackage = 16 * 1024 * 1024;
const _maxDocuments = 32;
final _idPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
final _digestPattern = RegExp(r'^[0-9a-f]{64}$');
bool _id(String value) =>
    value.length == 36 &&
    _idPattern.hasMatch(value) &&
    value != '00000000-0000-0000-0000-000000000000';
bool _revision(int value) => value > 0 && value <= _maxExactRevision;
bool _digest(String value) =>
    value.length == 64 && _digestPattern.hasMatch(value);
bool _content(OfflineContentReference value, int limit) =>
    value.size > 0 && value.size <= limit && _digest(value.digest);
bool _origin(String value) {
  if (value.length > 512) return false;
  final uri = Uri.tryParse(value);
  return uri != null &&
      uri.scheme == 'https' &&
      uri.host.isNotEmpty &&
      uri.userInfo.isEmpty &&
      !uri.hasQuery &&
      !uri.hasFragment &&
      uri.path.isEmpty &&
      uri.origin == value;
}

Never _invalid() =>
    throw const FormatException('Invalid offline package manifest');

/// One immutable, bounded generation. No mutable "latest" pointers, no
/// partial package is silently promoted. Object keys are internal and never
/// interpreted as filesystem paths or arbitrary URIs.
final class OfflineOrderManifest {
  factory OfflineOrderManifest({
    required OfflineDownloadScope scope,
    required String generation,
    required int downloadGrantRevision,
    required OfflineChecklistRevision checklist,
    required OfflineContentReference orderContent,
    required OfflineContentReference checklistContent,
    required List<OfflineRequiredDocument> documents,
  }) {
    if (!_origin(scope.origin) ||
        !_id(generation) ||
        !_revision(downloadGrantRevision) ||
        ![
          scope.tenant,
          scope.company,
          scope.user,
          scope.membership,
          scope.device,
          scope.branch,
          scope.employee,
          scope.appointment,
          scope.assignment,
          scope.customer,
          scope.project,
          scope.task,
          scope.package,
          scope.order,
          scope.site,
          checklist.list,
          checklist.template,
        ].every(_id) ||
        (scope.team != null && !_id(scope.team!)) ||
        ![
          scope.employeeRevision,
          scope.allocationRevision,
          scope.assignmentRevision,
          scope.projectRevision,
          checklist.revision,
          checklist.templateRevision,
        ].every(_revision) ||
        !_content(orderContent, _maxMetadata) ||
        !_content(checklistContent, _maxMetadata) ||
        documents.isEmpty ||
        documents.length > _maxDocuments) {
      _invalid();
    }
    final ids = <String>{};
    final versions = <String>{};
    var size = orderContent.size + checklistContent.size;
    for (final doc in documents) {
      if (!_id(doc.document) ||
          !_id(doc.versionId) ||
          !_revision(doc.version) ||
          !ids.add(doc.document) ||
          !versions.add(doc.versionId) ||
          !_content(doc.content, _maxDocument)) {
        _invalid();
      }
      size += doc.content.size;
      if (size > _maxPackage) _invalid();
    }
    final ordered = List<OfflineRequiredDocument>.of(documents)
      ..sort((a, b) => a.document.compareTo(b.document));
    return OfflineOrderManifest._(
      scope,
      generation,
      downloadGrantRevision,
      checklist,
      orderContent,
      checklistContent,
      List.unmodifiable(ordered),
    );
  }

  OfflineOrderManifest._(
    this.scope,
    this.generation,
    this.downloadGrantRevision,
    this.checklist,
    this.orderContent,
    this.checklistContent,
    this.documents,
  );

  final OfflineDownloadScope scope;
  final String generation;
  final int downloadGrantRevision;
  final OfflineChecklistRevision checklist;
  final OfflineContentReference orderContent, checklistContent;
  final List<OfflineRequiredDocument> documents;

  static String documentKey(String id) => 'document:$id';

  /// Fixed encoding of canonical typed fields. The manifest digest describes
  /// the generation, not an authenticity signature or a server permission.
  late final String digest = sha256
      .convert(
        utf8.encode(
          jsonEncode([
            'CraftOS offline order package v1',
            [
              scope.origin,
              scope.tenant,
              scope.company,
              scope.user,
              scope.membership,
              scope.device,
              scope.branch,
              scope.employee,
              scope.employeeRevision,
              scope.appointment,
              scope.allocationRevision,
              scope.team,
              scope.assignment,
              scope.assignmentRevision,
              scope.customer,
              scope.project,
              scope.projectRevision,
              scope.task,
              scope.package,
              scope.order,
              scope.site,
            ],
            [generation, downloadGrantRevision],
            [
              checklist.list,
              checklist.revision,
              checklist.template,
              checklist.templateRevision,
            ],
            [orderContent.size, orderContent.digest],
            [checklistContent.size, checklistContent.digest],
            for (final doc in documents)
              [
                doc.document,
                doc.versionId,
                doc.version,
                doc.content.size,
                doc.content.digest,
              ],
          ]),
        ),
      )
      .toString();

  Map<String, OfflineContentReference> get _expected => {
    'order': orderContent,
    'checklist': checklistContent,
    for (final doc in documents) documentKey(doc.document): doc.content,
  };
}

/// Fresh, exact read authority supplied by the future protected-profile
/// adapter. It must come from the current secure gate, not network/client
/// flags or an old stored permit. Never a token, signature or write right.
final class OfflinePackageAuthority {
  const OfflinePackageAuthority({
    required this.scope,
    required this.generation,
    required this.manifestDigest,
    required this.currentGrantRevision,
    required this.active,
    required this.bootContinuous,
    required this.expiresAt,
  });
  final OfflineDownloadScope scope;
  final String generation, manifestDigest;
  final int currentGrantRevision;
  final bool active, bootContinuous;
  final DateTime expiresAt;
}

/// Trusted evidence of an actual, atomic, durable commit from the future
/// private encrypted store. There is deliberately no method to issue it
/// from downloaded bytes in this pure read-side core.
typedef OfflinePackageCommit = ({String generation, String manifestDigest});

final class OfflinePackageObject {
  const OfflinePackageObject({
    required this.generation,
    required this.manifestDigest,
    required this.key,
    required this.bytes,
  });
  final String generation, manifestDigest, key;
  final Uint8List bytes;
}

/// The eventual adapter must obtain these objects from the same committed
/// private encrypted generation under the secure profile transaction. The
/// pure core checks data, but cannot establish durability or encryption.
final class OfflinePackageReadback {
  const OfflinePackageReadback({required this.commit, required this.objects});
  final OfflinePackageCommit? commit;
  final List<OfflinePackageObject> objects;
}

enum OfflinePackageState { unavailable, incomplete, complete }

/// A read-only completeness result. No payload, authorization or completion,
/// signature or synchronization permission is returned. Only a complete
/// result identifies the exact generation; no implicit older fallback.
final class OfflinePackageStatus {
  const OfflinePackageStatus._(
    this.state, {
    this.generation,
    this.manifestDigest,
  });
  final OfflinePackageState state;
  final String? generation, manifestDigest;
}

typedef _AccessSample = ({OfflinePackageAuthority authority, DateTime now});

_AccessSample? _sample(
  OfflineOrderManifest manifest,
  OfflinePackageAuthority? Function() currentAuthority,
  DateTime Function() trustedNow,
) {
  try {
    final authority = currentAuthority();
    final now = trustedNow();
    if (authority == null ||
        !authority.active ||
        !authority.bootContinuous ||
        authority.scope != manifest.scope ||
        authority.generation != manifest.generation ||
        authority.manifestDigest != manifest.digest ||
        !_revision(authority.currentGrantRevision) ||
        authority.currentGrantRevision < manifest.downloadGrantRevision ||
        !now.isUtc ||
        !authority.expiresAt.isUtc ||
        !now.isBefore(authority.expiresAt)) {
      return null;
    }
    return (authority: authority, now: now);
  } catch (_) {
    return null;
  }
}

bool _complete(OfflineOrderManifest manifest, OfflinePackageReadback stored) {
  final commit = stored.commit;
  final expected = manifest._expected;
  if (commit == null ||
      commit.generation != manifest.generation ||
      commit.manifestDigest != manifest.digest ||
      stored.objects.length != expected.length) {
    return false;
  }
  for (final item in stored.objects) {
    if (item.generation != manifest.generation ||
        item.manifestDigest != manifest.digest) {
      return false;
    }
    final reference = expected.remove(item.key);
    if (reference == null ||
        item.bytes.length != reference.size ||
        sha256.convert(item.bytes).toString() != reference.digest) {
      return false;
    }
  }
  return expected.isEmpty;
}

/// Checks authority before even reading private data and again after the
/// bounded readback. The trusted adapter must hold its actual current scope,
/// secure clock and boot-continuity gate throughout this synchronous callback
/// and until exposing any real payload. There is deliberately no selection of
/// another manifest on failure, and no new validity window.
OfflinePackageStatus inspectOfflinePackage({
  required OfflineOrderManifest manifest,
  required OfflinePackageAuthority? Function() currentAuthority,
  required DateTime Function() trustedNow,
  required OfflinePackageReadback Function() readback,
}) {
  const unavailable = OfflinePackageStatus._(OfflinePackageState.unavailable);
  const incomplete = OfflinePackageStatus._(OfflinePackageState.incomplete);
  final before = _sample(manifest, currentAuthority, trustedNow);
  if (before == null) return unavailable;
  var complete = false;
  try {
    complete = _complete(manifest, readback());
  } catch (_) {
    // Missing/truncated/unavailable/corrupt private data must never become
    // ready. No underlying exception, content or other generation escapes.
  }
  final after = _sample(manifest, currentAuthority, trustedNow);
  if (after == null ||
      after.now.isBefore(before.now) ||
      after.authority.currentGrantRevision !=
          before.authority.currentGrantRevision ||
      after.authority.expiresAt != before.authority.expiresAt) {
    return unavailable;
  }
  if (!complete) return incomplete;
  return OfflinePackageStatus._(
    OfflinePackageState.complete,
    generation: manifest.generation,
    manifestDigest: manifest.digest,
  );
}
