/// A real length, never a distance inferred from a picture or screen pixels.
enum LengthUnit {
  metres('m', 'Meter', 3),
  centimetres('cm', 'Zentimeter', 1),
  millimetres('mm', 'Millimeter', 0);

  const LengthUnit(this.symbol, this.label, this.decimals);

  final String symbol;
  final String label;
  final int decimals;
  static final _number = RegExp(r'^([0-9]{1,6})(?:[,.]([0-9]{1,3}))?$');

  BigInt? parse(String input) {
    if (input.length > 10) return null;
    final match = _number.firstMatch(input);
    if (match == null) return null;
    final fraction = match[2] ?? '';
    if (fraction.length > decimals) return null;
    final mm = BigInt.parse(match[1]! + fraction.padRight(decimals, '0'));
    return mm > BigInt.zero && mm <= BigInt.from(999999) ? mm : null;
  }

  String format(BigInt mm) => _decimal(mm, decimals);
}

// Keep the full product in mm, mm² or mm³ until decimal placement for display.
String _decimal(BigInt value, int places) {
  if (places == 0) return value.toString();
  final digits = value.toString().padLeft(places + 1, '0');
  final split = digits.length - places;
  final whole = digits.substring(0, split);
  final fraction = digits.substring(split).replaceFirst(RegExp(r'0+$'), '');
  return fraction.isEmpty ? whole : '$whole,$fraction';
}

final class RectangleSketch {
  RectangleSketch({
    required LengthUnit? unit,
    required String length,
    required String width,
    required String height,
    required this.closed,
  }) : lengthMm = unit?.parse(length),
       widthMm = unit?.parse(width),
       heightMm = unit?.parse(height),
       heightProvided = height.isNotEmpty;

  final BigInt? lengthMm;
  final BigInt? widthMm;
  final BigInt? heightMm;
  final bool heightProvided;
  final bool closed;

  ({String perimeter, String area, String? volume})? get totals {
    final a = lengthMm, b = widthMm, h = heightMm;
    if (!closed || a == null || b == null || (heightProvided && h == null)) {
      return null;
    }
    final area = a * b;
    return (
      perimeter: _decimal((a + b) * BigInt.two, 3),
      area: _decimal(area, 6),
      volume: h == null ? null : _decimal(area * h, 9),
    );
  }
}

/// Fixed orthogonal outline: remove the upper-right corner of a rectangle.
/// Every input is a directly measured length in the same explicitly chosen unit.
final class LShapeSketch {
  LShapeSketch({
    required LengthUnit? unit,
    required String length,
    required String width,
    required String notchLength,
    required String notchWidth,
    required String height,
    required this.closed,
  }) : lengthMm = unit?.parse(length),
       widthMm = unit?.parse(width),
       notchLengthMm = unit?.parse(notchLength),
       notchWidthMm = unit?.parse(notchWidth),
       heightMm = unit?.parse(height),
       heightProvided = height.isNotEmpty;

  final BigInt? lengthMm;
  final BigInt? widthMm;
  final BigInt? notchLengthMm;
  final BigInt? notchWidthMm;
  final BigInt? heightMm;
  final bool heightProvided;
  final bool closed;

  bool get validOutline {
    final a = lengthMm, b = widthMm, x = notchLengthMm, y = notchWidthMm;
    return a != null && b != null && x != null && y != null && x < a && y < b;
  }

  /// In traversal order, starting at the upper-left corner and moving right.
  /// A valid open outline still has known dimensions, but is not a result.
  List<BigInt>? get edgesMm {
    if (!validOutline) return null;
    final a = lengthMm!, b = widthMm!, x = notchLengthMm!, y = notchWidthMm!;
    return List<BigInt>.unmodifiable([a - x, y, x, b - y, a, b]);
  }

  ({String perimeter, String area, String? volume})? get totals {
    if (!closed || !validOutline || (heightProvided && heightMm == null)) {
      return null;
    }
    final area = lengthMm! * widthMm! - notchLengthMm! * notchWidthMm!;
    final perimeter = edgesMm!.fold(BigInt.zero, (sum, edge) => sum + edge);
    final h = heightMm;
    return (
      perimeter: _decimal(perimeter, 3),
      area: _decimal(area, 6),
      volume: h == null ? null : _decimal(area * h, 9),
    );
  }
}
