// Isolated synthetic material preview. No resolver, camera, queue, stock
// writes, receipt, purchasing or authorization. The future integrator must
// establish all real current assignment/label/warehouse/action permissions.
typedef MaterialAssignment = ({
  String tenantId, String companyId, String branchId, String userId,
  String membershipId, String employeeId, String appointmentId,
  String assignmentId, String projectId, String taskId, String packageId,
  String siteId, String customerId, String orderId, String? teamId,
  int employeeRevision, int assignmentRevision, int allocationRevision,
  int projectRevision,
});

enum MaterialCodeKind { barcode, qr }
typedef MaterialScan = ({MaterialCodeKind kind, String code});
typedef MaterialPin = ({
  MaterialAssignment assignment,
  String warehouseId, String warehouseBranchId, String placeId,
  String accountId, String productId, String variantId, String labelId,
  int catalogRevision, int stockSequence, int trackingRevision,
  int policyRevision, int warehouseGrantRevision,
  String unit, bool needsSerial, bool needsBatch, String? serial, String? batch,
  String accountAvailable, String labelFree,
});
typedef MaterialMatch = ({
  MaterialScan scan, MaterialPin pin, bool active, bool mayRead,
  bool mayConsume, bool mayReportShortage,
});

enum MaterialAction { consume, reportShortage }
enum MaterialPreviewState {
  blocked, incomplete, invalid, unavailable, shortage, conflict, ready, pending,
}

final _uuid = RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$');
final _decimal = RegExp(r'^[0-9]+(?:\.[0-9]{1,6})?$');
const _zeroUuid = '00000000-0000-0000-0000-000000000000';
const _maxRevision = 9007199254740991;
final _scale = BigInt.from(1000000);
final _maxAmount = BigInt.parse('999999999999999');

bool _id(String value) =>
    value.length == 36 && _uuid.hasMatch(value) && value != _zeroUuid;
bool _revision(int value, {bool zero = false}) =>
    value >= (zero ? 0 : 1) && value <= _maxRevision;
bool validMaterialAssignment(MaterialAssignment a) =>
    [a.tenantId, a.companyId, a.branchId, a.userId, a.membershipId, a.employeeId,
      a.appointmentId, a.assignmentId, a.projectId, a.taskId, a.packageId,
      a.siteId, a.customerId, a.orderId].every(_id) &&
    (a.teamId == null || _id(a.teamId!)) &&
    [a.employeeRevision, a.assignmentRevision, a.allocationRevision,
      a.projectRevision].every(_revision);

int materialScanLimit(MaterialCodeKind kind) =>
    kind == MaterialCodeKind.barcode ? 96 : 200;
bool validMaterialScan(MaterialScan scan) =>
    scan.code.isNotEmpty && scan.code.length <= materialScanLimit(scan.kind) &&
    scan.code.codeUnits.every((c) => c >= 33 && c <= 126);

/// Exact fixed-point arithmetic only, using StockRules.Read's ASCII decimal
/// grammar and bounds. No locale conversion, exponent, signs or rounding.
BigInt? materialMicros(String input, {bool positive = false}) {
  if (input.isEmpty || input.length > 16 || !_decimal.hasMatch(input) ||
      input.codeUnits.any((c) => !((c >= 48 && c <= 57) || c == 46))) {
    return null;
  }
  final parts = input.split('.');
  final amount = BigInt.parse(parts.first) * _scale +
      (parts.length == 2 ? BigInt.parse(parts[1].padRight(6, '0')) : BigInt.zero);
  if (amount > _maxAmount || (positive && amount == BigInt.zero)) return null;
  return amount;
}

String materialAmount(BigInt amount) {
  if (amount < BigInt.zero || amount > _maxAmount) {
    throw ArgumentError('Invalid synthetic quantity');
  }
  final remainder = (amount % _scale).toString().padLeft(6, '0')
      .replaceFirst(RegExp(r'0+$'), '');
  return '${amount ~/ _scale}${remainder.isEmpty ? '' : '.$remainder'}';
}

// Conservative ASCII-only synthetic subset of StockRules.Text/Unit/Label:
// no implicit trim, Unicode normalization, casing or conversion. Real
// server text/label rules remain authoritative and may accept a wider set.
bool _text(String value, int limit) =>
    value.isNotEmpty && value.length <= limit && value.trim() == value &&
    value.codeUnits.every((c) => c >= 32 && c <= 126);
bool _unit(String value) =>
    _text(value, 16) && value == value.toUpperCase() && value != 'EUR';
bool _label(String? value, bool needed) => needed
    ? value != null && _text(value, 64) && value == value.toUpperCase()
    : value == null;

BigInt? materialFree(MaterialPin p) {
  final account = materialMicros(p.accountAvailable);
  final place = materialMicros(p.labelFree);
  if (account == null || place == null) return null;
  return account < place ? account : place;
}

bool _validPin(MaterialPin p, MaterialAssignment expected) =>
    p.assignment == expected && validMaterialAssignment(expected) &&
    p.warehouseBranchId == expected.branchId &&
    [p.warehouseId, p.placeId, p.accountId, p.productId, p.variantId,
      p.labelId].every(_id) &&
    _revision(p.catalogRevision) && _revision(p.policyRevision) &&
    _revision(p.stockSequence, zero: true) &&
    _revision(p.trackingRevision, zero: true) &&
    _revision(p.warehouseGrantRevision, zero: true) &&
    (p.trackingRevision > 0 || (!p.needsSerial && !p.needsBatch)) &&
    _unit(p.unit) && _label(p.serial, p.needsSerial) &&
    _label(p.batch, p.needsBatch) && materialFree(p) != null;

/// Only explicitly marked synthetic fixtures may drive this widget. These
/// values are not real stock quantities or a proof of current permission.
/// One previously resolved scan, including all matches before filtering.
final class MaterialFixture {
  MaterialFixture({
    required this.synthetic,
    required this.assignment,
    required this.requestId,
    required this.assigned,
    required this.mayRead,
    required this.scan,
    required Iterable<MaterialMatch> matches,
  }) : matches = List.unmodifiable(matches.take(2));
  final bool synthetic, assigned, mayRead;
  final MaterialAssignment assignment;
  final String requestId;
  final MaterialScan scan;
  // At most two are needed: a second match always means ambiguous. Never
  // filter an unauthorized match away to choose the remaining one.
  final List<MaterialMatch> matches;
  bool allows(MaterialAssignment expected) =>
      synthetic && assigned && mayRead && assignment == expected &&
      validMaterialAssignment(expected) && _id(requestId) &&
      validMaterialScan(scan);

  MaterialMatch? resolve(MaterialAssignment expected, MaterialScan entered) {
    if (!allows(expected) || !validMaterialScan(entered) || entered != scan ||
        matches.length != 1) {
      return null;
    }
    final match = matches.single;
    return match.scan == entered && match.active && match.mayRead &&
        _validPin(match.pin, expected) ? match : null;
  }
}

/// Private construction; a pending candidate is only an immutable local
/// demonstration of intent. It cannot authorize or acknowledge a movement.
final class MaterialCandidate {
  const MaterialCandidate._(this.fixture, this.scan, this.pin, this.action,
      this.quantity, this.missing, this.reason);
  final MaterialFixture fixture;
  final MaterialScan scan;
  final MaterialPin pin;
  final MaterialAction action;
  final BigInt quantity, missing;
  final String reason;
  String get requestId => fixture.requestId;
}

typedef MaterialEvaluation = ({
  MaterialPreviewState state, MaterialMatch? match, BigInt? missing,
});

/// One transient attempt. A confirmed candidate cannot be edited or replaced
/// by another payload with this request ID in this attempt. No persistence or
/// deduplication claim outside this synthetic lifetime.
final class MaterialPreviewSession {
  MaterialPreviewSession(this.assignment, this.fixture);
  final MaterialAssignment assignment;
  final MaterialFixture fixture;
  MaterialCodeKind _kind = MaterialCodeKind.barcode;
  String _code = '', _quantity = '', _unitValue = '', _reason = '';
  MaterialAction? _action;
  MaterialCandidate? _candidate;
  bool _discarded = false;
  final Set<String> _rejected = {};
  MaterialCodeKind get kind => _kind;
  MaterialAction? get action => _action;
  bool get editable => !_discarded && _candidate == null &&
      fixture.allows(assignment);
  MaterialScan get scan => (kind: _kind, code: _code);
  MaterialCandidate? get candidate => _discarded ? null : _candidate;
  String get quantity => _quantity;
  String get enteredUnit => _unitValue;
  String get reason => _reason;

  void chooseCode(MaterialCodeKind kind) {
    if (!editable || kind == _kind) return;
    _kind = kind;
    _code = '';
    _unitValue = '';
    _quantity = '';
    _reason = '';
    _action = null;
    _rejected.clear();
  }

  void chooseAction(MaterialAction action) {
    if (editable) _action = action;
  }

  void edit(String field, String value) {
    if (!editable) return;
    final limit = switch (field) {
      'code' => materialScanLimit(_kind),
      'quantity' => 16,
      'unit' => 16,
      'reason' => 300,
      _ => throw ArgumentError('Unknown preview field'),
    };
    if (value.length > limit) {
      _rejected.add(field);
      if (field == 'code') {
        _unitValue = _quantity = _reason = '';
        _action = null;
        _rejected.removeAll({'quantity','unit','reason'});
      }
      return;
    }
    _rejected.remove(field);
    switch (field) {
      case 'code':
        if (value != _code) {
          _unitValue = '';
          _quantity = '';
          _reason = '';
          _action = null;
          _rejected.removeAll({'quantity','unit','reason'});
        }
        _code = value;
      case 'quantity':
        _quantity = value;
      case 'unit':
        _unitValue = value;
      case 'reason':
        _reason = value;
    }
  }

  MaterialMatch? previewMatch(MaterialFixture? current) =>
      !_discarded && !_rejected.contains('code') && identical(current, fixture)
          ? fixture.resolve(assignment, scan) : null;

  MaterialEvaluation evaluate(MaterialFixture? current) {
    MaterialEvaluation result(MaterialPreviewState state,
        {MaterialMatch? match, BigInt? missing}) =>
        (state: state, match: match, missing: missing);
    if (_discarded || !identical(current, fixture) ||
        !fixture.allows(assignment)) {
      return result(MaterialPreviewState.blocked);
    }
    if (_rejected.isNotEmpty) return result(MaterialPreviewState.invalid);
    if (_code.isEmpty) return result(MaterialPreviewState.incomplete);
    if (!validMaterialScan(scan)) return result(MaterialPreviewState.invalid);
    final match = fixture.resolve(assignment, scan);
    if (match == null) return result(MaterialPreviewState.unavailable);
    final pin = match.pin;
    if (_action == null || _quantity.isEmpty || _unitValue.isEmpty ||
        _reason.isEmpty) {
      return result(MaterialPreviewState.incomplete, match: match);
    }
    // Consumption and shortage are two separate permissions; lookup alone
    // never grants either, and denial exposes no projected shortage.
    if (_action == MaterialAction.consume ? !match.mayConsume : !match.mayReportShortage) {
      return result(MaterialPreviewState.unavailable);
    }
    final amount = materialMicros(_quantity, positive: true);
    if (amount == null || _unitValue != pin.unit || !_text(_reason, 300) ||
        (pin.needsSerial && amount != _scale)) {
      return result(MaterialPreviewState.invalid, match: match);
    }
    final free = materialFree(pin)!;
    final missing = amount > free ? amount - free : BigInt.zero;
    if (_action == MaterialAction.consume && missing > BigInt.zero) {
      return result(MaterialPreviewState.shortage, match: match, missing: missing);
    }
    if (_action == MaterialAction.reportShortage && missing == BigInt.zero) {
      return result(MaterialPreviewState.conflict, match: match);
    }
    if (_candidate != null) {
      return result(MaterialPreviewState.pending, match: match, missing: missing);
    }
    return result(MaterialPreviewState.ready, match: match, missing: missing);
  }

  MaterialCandidate? confirm(MaterialFixture? current) {
    final result = evaluate(current);
    if (result.state == MaterialPreviewState.pending) return _candidate;
    if (result.state != MaterialPreviewState.ready) return null;
    return _candidate = MaterialCandidate._(
        fixture, scan, result.match!.pin, _action!,
        materialMicros(_quantity, positive: true)!, result.missing!, _reason);
  }

  void discard() {
    _discarded = true;
    _candidate = null;
    _code = _quantity = _unitValue = _reason = '';
    _action = null;
    _rejected.clear();
  }
}
