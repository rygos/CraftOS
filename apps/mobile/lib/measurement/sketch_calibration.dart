import 'package:craftos_mobile/measurement/rectangle_sketch.dart'
    show LengthUnit;

/// Identity is local to one synthetic sketch. Equal numbers do not transfer it.
final class SketchRevision {
  SketchRevision._(this.sketchId, this.number);
  final int sketchId;
  final int number;

  SketchPoint point(int x, int y) => (revision: this, x: x, y: y);
}

typedef SketchPoint = ({SketchRevision revision, int x, int y});

/// The original input and both endpoints stay attached to every result.
final class ScaleReference {
  ScaleReference._(
    this.start,
    this.end,
    this.steps,
    this.input,
    this.unit,
    this.mm,
  );

  final SketchPoint start;
  final SketchPoint end;
  final BigInt steps;
  final String input;
  final LengthUnit unit;
  final BigInt mm;
}

final class SketchMeasure {
  SketchMeasure._(
    this.reference,
    this.points,
    this.numerator,
    this.denominator,
    this.unit,
    this.derivation,
  );

  final ScaleReference reference;
  final List<SketchPoint> points;
  final BigInt numerator;
  final BigInt denominator;
  final String unit;
  final String derivation;

  static SketchMeasure _derive(
    ScaleReference ref,
    List<SketchPoint> points,
    BigInt along, [
    BigInt? across,
  ]) {
    final scale = '(${ref.mm} mm / ${ref.steps} RE)';
    final area = across != null;
    final factor = along * (across ?? BigInt.one);
    final power = area ? 2 : 1;
    final n = factor * ref.mm.pow(power);
    final d = ref.steps.pow(power);
    final gcd = n.gcd(d);
    return SketchMeasure._(
      ref,
      List.unmodifiable(points),
      n ~/ gcd,
      d ~/ gcd,
      area ? 'mm²' : 'mm',
      area ? '$along RE × $across RE × $scale²' : '$along RE × $scale',
    );
  }
}

/// One isotropic synthetic grid. No default scale, DPI or file metadata.
final class SketchCalibration {
  SketchCalibration(this.sketchId);

  final int? sketchId;
  SketchRevision? _current;
  ScaleReference? _pending;
  ScaleReference? _confirmed;

  ScaleReference? get confirmed => _confirmed;

  SketchRevision? beginRevision(int? number) {
    final id = sketchId;
    if (id == null ||
        id < 1 ||
        id > 0x7fffffff ||
        number == null ||
        number <= (_current?.number ?? 0) ||
        number > 0x7fffffff) {
      return null;
    }
    _pending = null;
    _confirmed = null;
    return _current = SketchRevision._(id, number);
  }

  bool _valid(SketchPoint p) =>
      identical(p.revision, _current) &&
      p.x >= -1000000 &&
      p.x <= 1000000 &&
      p.y >= -1000000 &&
      p.y <= 1000000;

  BigInt? _steps(SketchPoint a, SketchPoint b) {
    if (!_valid(a) || !_valid(b) || a == b) return null;
    if (a.x == b.x) return BigInt.from((a.y - b.y).abs());
    if (a.y == b.y) return BigInt.from((a.x - b.x).abs());
    return null; // Never substitute Manhattan distance for a diagonal.
  }

  ScaleReference? propose({
    required SketchPoint? start,
    required SketchPoint? end,
    required String? input,
    required LengthUnit? unit,
  }) {
    if (_confirmed != null) return null;
    // Every edit supersedes the previous unconfirmed preview, even if invalid.
    _pending = null;
    if (start == null || end == null || input == null || unit == null) {
      return null;
    }
    final steps = _steps(start, end);
    final mm = unit.parse(input);
    if (steps == null || mm == null) return null;
    return _pending = ScaleReference._(start, end, steps, input, unit, mm);
  }

  bool confirm(ScaleReference preview) {
    if (!identical(preview, _pending)) return false;
    _confirmed = preview;
    _pending = null;
    return true;
  }

  void discard(ScaleReference preview) {
    if (identical(preview, _pending)) _pending = null;
  }

  // Keep each exact side within the manual length range, before any division.
  BigInt? _side(SketchPoint a, SketchPoint b, ScaleReference ref) {
    final steps = _steps(a, b);
    if (steps == null) return null;
    final n = steps * ref.mm;
    return n >= ref.steps && n <= BigInt.from(999999) * ref.steps
        ? steps
        : null;
  }

  SketchMeasure? length(SketchPoint a, SketchPoint b) {
    final ref = _confirmed;
    if (ref == null) return null;
    final steps = _side(a, b, ref);
    return steps == null ? null : SketchMeasure._derive(ref, [a, b], steps);
  }

  /// Exactly four axis-aligned edges in traversal order, then the start again.
  SketchMeasure? rectangleArea(List<SketchPoint> outline) {
    if (outline case [final a, final b, final c, final d, final last]) {
      final ref = _confirmed;
      if (ref == null || last != a || !_valid(d)) return null;
      final along = _side(a, b, ref);
      final across = _side(b, c, ref);
      if (along == null || across == null) return null;
      final rectangle = a.x == b.x
          ? b.y == c.y && c.x == d.x && d.y == a.y
          : b.x == c.x && c.y == d.y && d.x == a.x;
      if (rectangle) {
        return SketchMeasure._derive(ref, [a, b, c, d, last], along, across);
      }
    }
    return null;
  }
}
