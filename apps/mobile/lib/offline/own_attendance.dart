import 'dart:convert';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';

import '../orders/assigned_orders.dart';
import 'profile_store.dart'
    show
        OfflineOperation,
        OfflineProfile,
        OperationKind,
        QueueItem,
        QueueStatus;

const _maxExactRevision = 9007199254740991;
const _utcPattern =
    r'^([0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2})(?:\.([0-9]{1,7}))?Z$';
final _idPattern = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
);
final _shaPattern = RegExp(r'^[0-9A-F]{64}$');
final _epochTicks = BigInt.parse('621355968000000000');
final _ten = BigInt.from(10);
bool _id(String value) =>
    value.length == 36 &&
    _idPattern.hasMatch(value) &&
    value != '00000000-0000-0000-0000-000000000000';
bool _rev(int value) => value > 0 && value <= _maxExactRevision;
bool _origin(String value) {
  final uri = Uri.tryParse(value);
  return value.length <= 512 &&
      uri != null &&
      uri.scheme == 'https' &&
      uri.host.isNotEmpty &&
      uri.userInfo.isEmpty &&
      !uri.hasQuery &&
      !uri.hasFragment &&
      uri.path.isEmpty &&
      uri.origin == value;
}

Never _invalid() =>
    throw const FormatException('Invalid own-attendance operation or receipt');

/// UTC instants exactly representable by Dart. Server canonical 100ns ticks
/// are computed as BigInt rather than floating point. Never truncate a
/// nonzero seventh decimal; no local wall-time/DST inference.
final class AttendanceInstant implements Comparable<AttendanceInstant> {
  factory AttendanceInstant.utc(DateTime date) {
    if (!date.isUtc || date.year < 1 || date.year > 9999) _invalid();
    return AttendanceInstant._(date);
  }
  factory AttendanceInstant.parseExact(String value) {
    final match = RegExp(_utcPattern).firstMatch(value);
    if (match == null || match.end != value.length) _invalid();
    // The server can omit trailing zeros. Only exactly representable inputs
    // are normalized; an explicitly nonzero seventh digit is never rounded.
    final fraction = match.group(2) ?? '';
    if (fraction.length == 7 && !fraction.endsWith('0')) _invalid();
    final micros = fraction.length == 7
        ? fraction.substring(0, 6)
        : fraction.padRight(6, '0');
    final canonical = '${match.group(1)}.${micros}Z';
    final date = DateTime.tryParse(canonical);
    if (date == null) _invalid();
    final instant = AttendanceInstant.utc(date);
    if (instant.wire != canonical) _invalid();
    return instant;
  }
  const AttendanceInstant._(this.date);
  final DateTime date;
  BigInt get ticks =>
      _epochTicks + BigInt.from(date.microsecondsSinceEpoch) * _ten;
  String get wire {
    final iso = date.toIso8601String();
    return date.microsecond == 0
        ? '${iso.substring(0, iso.length - 1)}000Z'
        : iso;
  }

  @override
  int compareTo(AttendanceInstant other) => date.compareTo(other.date);
}

typedef AttendanceProfile = ({OfflineProfile profile, String membership});

enum AttendanceKind { work, travel, pause }

String _kind(AttendanceKind kind) => switch (kind) {
  AttendanceKind.work => 'Work',
  AttendanceKind.travel => 'Travel',
  AttendanceKind.pause => 'Break',
};

final class AttendanceInterval {
  const AttendanceInterval(this.kind, this.start, this.end);
  final AttendanceKind kind;
  final AttendanceInstant start, end;
  Map<String, Object> get _wire => {
    'kind': _kind(kind),
    'start': start.wire,
    'end': end.wire,
  };
}

/// Only an immutable new, own attendance recording. No order allocations,
/// money, material, corrections or automatic conversion of old queue rows.
final class OwnAttendanceOperation {
  factory OwnAttendanceOperation({
    required AttendanceProfile scope,
    required String operationId,
    required int captureRevision,
    required AttendanceInstant capturedAt,
    required AttendanceInstant start,
    required AttendanceInstant end,
    required List<AttendanceInterval> intervals,
  }) {
    final p = scope.profile;
    if (![
          p.tenant,
          p.company,
          p.user,
          scope.membership,
          p.device,
          operationId,
        ].every(_id) ||
        !_rev(captureRevision) ||
        start.compareTo(end) >= 0 ||
        capturedAt.compareTo(end) < 0 ||
        intervals.isEmpty ||
        intervals.length > 128) {
      _invalid();
    }
    final copy = List<AttendanceInterval>.unmodifiable(intervals);
    var prior = start;
    for (final item in copy) {
      if (item.start.compareTo(prior) < 0 ||
          item.end.compareTo(item.start) <= 0 ||
          item.end.compareTo(end) > 0) {
        _invalid();
      }
      prior = item.end;
    }
    return OwnAttendanceOperation._(
      scope,
      operationId,
      captureRevision,
      capturedAt,
      start,
      end,
      copy,
    );
  }
  OwnAttendanceOperation._(
    this.scope,
    this.operationId,
    this.captureRevision,
    this.capturedAt,
    this.start,
    this.end,
    this.intervals,
  );
  final AttendanceProfile scope;
  final String operationId;
  final int captureRevision;
  final AttendanceInstant capturedAt, start, end;
  final List<AttendanceInterval> intervals;
  static const expectedVersion = 0;
  Map<String, Object> get time => {
    'requestId': operationId,
    'start': start.wire,
    'end': end.wire,
    'intervals': [for (final interval in intervals) interval._wire],
  };
  late final String canonical = [
    'CraftOS mobile own-attendance operation v1',
    '${scope.profile.tenant}/${scope.profile.company}/${scope.profile.user}/${scope.membership}/${scope.profile.device}',
    '$operationId/$captureRevision/$expectedVersion',
    '${capturedAt.ticks}/${start.ticks}/${end.ticks}/${intervals.length}',
    for (final interval in intervals)
      '${_kind(interval.kind)}/${interval.start.ticks}/${interval.end.ticks}',
  ].join('\n');
  late final String digest = sha256
      .convert(ascii.encode(canonical))
      .toString()
      .toUpperCase();
}

/// Typed original capture evidence from the eventual protected durable
/// capture adapter. It must prove the original active grant and actual
/// protected capture commit; constructing this data is NOT such proof.
/// Legacy generic time payloads must never be treated as this evidence.
final class AttendanceCaptureBinding {
  factory AttendanceCaptureBinding({
    required OwnAttendanceOperation operation,
    required String origin,
    required String captureSession,
    required String captureRequest,
    required AttendanceInstant issued,
    required AttendanceInstant expires,
  }) {
    if (!_origin(origin) ||
        !_id(captureSession) ||
        !_id(captureRequest) ||
        issued.compareTo(expires) >= 0 ||
        operation.start.compareTo(issued) < 0 ||
        operation.capturedAt.compareTo(expires) >= 0) {
      _invalid();
    }
    return AttendanceCaptureBinding._(
      operation,
      origin,
      captureSession,
      captureRequest,
      issued,
      expires,
    );
  }
  AttendanceCaptureBinding._(
    this.operation,
    this.origin,
    this.captureSession,
    this.captureRequest,
    this.issued,
    this.expires,
  );
  final OwnAttendanceOperation operation;
  final String origin, captureSession, captureRequest;
  final AttendanceInstant issued, expires;

  /// Immutable prospective typed payload, never inferred from an old row.
  /// A later encrypted transaction must reserve a distinct capture marker
  /// and this exact queue row together before offering it for delivery.
  late final OfflineOperation queueOriginal = OfflineOperation(
    operation.operationId,
    OwnAttendanceOperation.expectedVersion,
    OperationKind.time,
    jsonEncode({
      'kind': 'CraftOS mobile own-attendance capture v1',
      'origin': origin,
      'tenantId': operation.scope.profile.tenant,
      'companyId': operation.scope.profile.company,
      'userId': operation.scope.profile.user,
      'membershipId': operation.scope.membership,
      'deviceId': operation.scope.profile.device,
      'captureRevision': operation.captureRevision,
      'captureSession': captureSession,
      'captureRequest': captureRequest,
      'grantIssued': issued.wire,
      'grantExpires': expires.wire,
      'capturedAt': operation.capturedAt.wire,
      'expectedVersion': OwnAttendanceOperation.expectedVersion,
      'time': operation.time,
      'digest': operation.digest,
    }),
  );
}

/// Live current grant read under the existing secure device/profile gate.
/// The future adapter must bind this to the actual same personal session,
/// current server grant, local expiry/witness and durable capture evidence.
/// This typed input is not a bearer or an authorization itself.
final class AttendanceGrantContext {
  const AttendanceGrantContext({
    required this.scope,
    required this.origin,
    required this.session,
    required this.revision,
    required this.expiresAt,
    required this.active,
    required this.bootContinuous,
  });
  final AttendanceProfile scope;
  final String origin, session;
  final int revision;
  final DateTime expiresAt;
  final bool active, bootContinuous;

  bool matches(
    AttendanceCaptureBinding capture,
    String liveOrigin,
    String liveSession,
    DateTime now,
  ) =>
      active &&
      bootContinuous &&
      now.isUtc &&
      expiresAt.isUtc &&
      now.isBefore(expiresAt) &&
      scope == capture.operation.scope &&
      origin == capture.origin &&
      origin == liveOrigin &&
      session == liveSession &&
      _id(session) &&
      _rev(revision) &&
      revision >= capture.operation.captureRevision;
  bool same(AttendanceGrantContext other) =>
      scope == other.scope &&
      origin == other.origin &&
      session == other.session &&
      revision == other.revision &&
      expiresAt == other.expiresAt &&
      active == other.active &&
      bootContinuous == other.bootContinuous;
}

/// A deliberately narrow signing request: the future native adapter must
/// validate these exact fields and reconstruct this fixed domain itself.
/// There is no generic signing or exportable private key here.
final class AttendanceSigningRequest {
  AttendanceSigningRequest._(
    this.scope,
    this.session,
    this.currentRevision,
    this.operationDigest,
  );
  final AttendanceProfile scope;
  final String session, operationDigest;
  final int currentRevision;
  String get canonical =>
      'CraftOS mobile own-attendance delivery v1\n$session/$currentRevision\n$operationDigest';
  Uint8List get canonicalBytes => Uint8List.fromList(ascii.encode(canonical));
}

typedef AttendanceDeliveryProof = ({Uint8List publicKey, Uint8List signature});
typedef AttendanceSigner = Future<AttendanceDeliveryProof> Function(
  AttendanceSigningRequest request,
);

final _p256Prefix = <int>[
  0x30,
  0x59,
  0x30,
  0x13,
  0x06,
  0x07,
  0x2a,
  0x86,
  0x48,
  0xce,
  0x3d,
  0x02,
  0x01,
  0x06,
  0x08,
  0x2a,
  0x86,
  0x48,
  0xce,
  0x3d,
  0x03,
  0x01,
  0x07,
  0x03,
  0x42,
  0x00,
  0x04,
];
bool _proofShape(AttendanceDeliveryProof proof) {
  final key = proof.publicKey, sig = proof.signature;
  if (key.length != 91 ||
      sig.length < 8 ||
      sig.length > 72 ||
      sig[0] != 0x30 ||
      sig[1] != sig.length - 2) {
    return false;
  }
  for (var i = 0; i < _p256Prefix.length; i++) {
    if (key[i] != _p256Prefix[i]) return false;
  }
  var offset = 2;
  for (var i = 0; i < 2; i++) {
    if (offset + 2 > sig.length || sig[offset++] != 0x02) return false;
    final length = sig[offset++];
    if (length < 1 ||
        length > 33 ||
        offset + length > sig.length ||
        sig[offset] & 0x80 != 0 ||
        (length > 1 && sig[offset] == 0 && sig[offset + 1] & 0x80 == 0)) {
      return false;
    }
    offset += length;
  }
  return offset == sig.length;
}

/// Prepared fixed endpoint payload. Shape checks only: the server validates
/// the P-256 proof against its own current device journal. No default test or
/// software signer exists in product. Call only under a trusted active gate.
final class AttendanceDelivery {
  AttendanceDelivery._(
    this.capture,
    this.grant,
    this._publicKey,
    this._signature,
  );
  final AttendanceCaptureBinding capture;
  final AttendanceGrantContext grant;
  final Uint8List _publicKey, _signature;
  static Future<AttendanceDelivery> prepare(
    AttendanceCaptureBinding capture,
    AttendanceGrantContext grant,
    AttendanceSigner signer,
  ) async {
    if (!grant.matches(
      capture,
      grant.origin,
      grant.session,
      DateTime.now().toUtc(),
    )) {
      _invalid();
    }
    final request = AttendanceSigningRequest._(
      grant.scope,
      grant.session,
      grant.revision,
      capture.operation.digest,
    );
    final proof = await signer(request);
    if (!_proofShape(proof)) _invalid();
    return AttendanceDelivery._(
      capture,
      grant,
      Uint8List.fromList(proof.publicKey),
      Uint8List.fromList(proof.signature),
    );
  }

  Uri get path => Uri(
    path:
        '/api/v1/tenants/${grant.scope.profile.tenant}/time-tracking/companies/${grant.scope.profile.company}/me/mobile-attendance',
  );
  Map<String, Object> get body => {
    'userId': grant.scope.profile.user,
    'membershipId': grant.scope.membership,
    'deviceId': grant.scope.profile.device,
    'captureRevision': capture.operation.captureRevision,
    'currentRevision': grant.revision,
    'expectedVersion': OwnAttendanceOperation.expectedVersion,
    'capturedAt': capture.operation.capturedAt.wire,
    'time': capture.operation.time,
    'publicKey': base64Encode(_publicKey),
    'signature': base64Encode(_signature),
  };
}

/// Verified matching terminal server receipt. 409 is NOT a terminal
/// conflict receipt; only exact successful HTTP 200/201 responses can enter.
final class AttendanceReceipt {
  AttendanceReceipt._(this.capture, this.state, this.version, this.timesheetId);
  final AttendanceCaptureBinding capture;
  final QueueStatus state;
  final int version;
  final String? timesheetId;

  static AttendanceReceipt verify(
    AttendanceCaptureBinding capture,
    OrderHttpReply reply,
  ) {
    if (reply.status != 200 && reply.status != 201 ||
        reply.body.length > 4096) {
      _invalid();
    }
    try {
      validateMobileJsonMime(reply.mime);
    } on OrderReadException {
      _invalid();
    }
    if (utf8.encode(reply.body).length > 4096) _invalid();
    final Object? raw;
    try {
      raw = decodeStrictMobileJson(reply.body);
    } on OrderReadException {
      _invalid();
    }
    if (raw is! Map<String, dynamic>) _invalid();
    const keys = {
      'tenantId',
      'companyId',
      'userId',
      'membershipId',
      'deviceId',
      'operationId',
      'captureRevision',
      'digest',
      'state',
      'version',
      'timesheetId',
    };
    final op = capture.operation;
    final p = op.scope.profile;
    if (raw.length != keys.length ||
        !keys.every(raw.containsKey) ||
        raw['tenantId'] != p.tenant ||
        raw['companyId'] != p.company ||
        raw['userId'] != p.user ||
        raw['membershipId'] != op.scope.membership ||
        raw['deviceId'] != p.device ||
        raw['operationId'] != op.operationId ||
        raw['captureRevision'] is! int ||
        raw['captureRevision'] != op.captureRevision ||
        raw['digest'] is! String ||
        !_shaPattern.hasMatch(raw['digest'] as String) ||
        raw['digest'] != op.digest ||
        raw['version'] is! int) {
      _invalid();
    }
    final version = raw['version'] as int;
    final store = raw['state'];
    final sheet = raw['timesheetId'];
    if (store == 'applied' && version == 1 && sheet is String && _id(sheet)) {
      return AttendanceReceipt._(
        capture,
        QueueStatus.acknowledged,
        version,
        sheet,
      );
    }
    if (store == 'conflict' && version == 0 && sheet == null) {
      return AttendanceReceipt._(capture, QueueStatus.conflict, version, null);
    }
    _invalid();
  }

  String get canonicalReceipt => jsonEncode({
    'tenantId': capture.operation.scope.profile.tenant,
    'companyId': capture.operation.scope.profile.company,
    'userId': capture.operation.scope.profile.user,
    'membershipId': capture.operation.scope.membership,
    'deviceId': capture.operation.scope.profile.device,
    'operationId': capture.operation.operationId,
    'captureRevision': capture.operation.captureRevision,
    'digest': capture.operation.digest,
    'state': state == QueueStatus.acknowledged ? 'applied' : 'conflict',
    'version': version,
    'timesheetId': timesheetId,
  });

  /// Only a plan; no generic recordResponse or database mutation is invoked.
  /// The future secure adapter must match its actual separate durable typed
  /// capture marker and atomically retain this receipt with queue status.
  AttendanceTerminalPlan planFor(QueueItem item) {
    final original = capture.queueOriginal;
    if (item.profile != capture.operation.scope.profile ||
        item.status != QueueStatus.pending ||
        item.server != null ||
        item.operation.id != original.id ||
        item.operation.version != original.version ||
        item.operation.kind != original.kind ||
        item.operation.payload != original.payload) {
      _invalid();
    }
    return AttendanceTerminalPlan._(item.profile, original, this);
  }
}

final class AttendanceTerminalPlan {
  const AttendanceTerminalPlan._(
    this.profile,
    this.expectedOriginal,
    this.receipt,
  );
  final OfflineProfile profile;
  final OfflineOperation expectedOriginal;
  final AttendanceReceipt receipt;
}
