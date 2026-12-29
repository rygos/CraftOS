import 'package:craftos_mobile/measurement/rectangle_sketch.dart'
    show LengthUnit;

enum ReadingOrigin {
  manual('Manuelle Eingabe'),
  simulatedLaser('Simulation · Bluetooth-Laser'),
  simulatedLidar('Simulation · LiDAR'),
  simulatedAr('Simulation · AR');

  const ReadingOrigin(this.label);
  final String label;
}

enum SimulatedResult { value, aborted, denied, withdrawn, unknown }

/// Identity binds a synthetic reply to one attempt in one draft.
final class SimulationAttempt {
  SimulationAttempt._(this.origin);
  final ReadingOrigin origin;
}

final class LengthReading {
  LengthReading._(this.origin, this.input, this.unit, this.millimetres);

  final ReadingOrigin origin;
  final String input;
  final LengthUnit unit;
  final BigInt millimetres;

  // Use the original unit and an unambiguous German decimal separator.
  String get label =>
      '${origin.label} · ${unit.format(millimetres)} ${unit.symbol}';

  static LengthReading? _parse(
    ReadingOrigin origin,
    String? input,
    LengthUnit? unit,
  ) {
    if (input == null || unit == null) return null;
    final mm = unit.parse(input);
    return mm == null ? null : LengthReading._(origin, input, unit, mm);
  }
}

/// One in-memory length. Simulation flags are test inputs, never device rights.
final class LengthDraft {
  SimulationAttempt? _attempt;
  LengthReading? _pending;
  LengthReading? _accepted;

  LengthReading? get pending => _pending;
  LengthReading? get accepted => _accepted;
  bool get _empty => _attempt == null && _pending == null && _accepted == null;

  LengthReading? proposeManual(String? input, LengthUnit? unit) {
    if (!_empty) return null;
    return _pending = LengthReading._parse(ReadingOrigin.manual, input, unit);
  }

  SimulationAttempt? beginSimulation(
    ReadingOrigin? origin, {
    required bool? simulatedGrant,
  }) {
    if (!_empty ||
        simulatedGrant != true ||
        origin == null ||
        origin == ReadingOrigin.manual) {
      return null;
    }
    return _attempt = SimulationAttempt._(origin);
  }

  /// A non-value outcome ends the attempt even after a preview was shown.
  LengthReading? receive(
    SimulationAttempt attempt,
    SimulatedResult? result, {
    String? input,
    LengthUnit? unit,
  }) {
    if (!identical(attempt, _attempt)) return null;
    final previous = _pending;
    if (result == SimulatedResult.value) {
      if (previous == null) {
        final reading = LengthReading._parse(attempt.origin, input, unit);
        if (reading != null) return _pending = reading;
      } else if (input == previous.input && unit == previous.unit) {
        return null; // Exact replay. Keep the original preview.
      }
    }
    // Conflicting replies cannot establish a single measurement.
    _clear();
    return null;
  }

  void discard(LengthReading preview) {
    if (identical(preview, _pending)) _clear();
  }

  /// A separate action on the exact reviewed object. Missing grant fails closed.
  bool confirm(LengthReading preview, {bool? currentSimulatedGrant}) {
    if (!identical(preview, _pending)) return false;
    if (preview.origin != ReadingOrigin.manual &&
        currentSimulatedGrant != true) {
      _clear();
      return false;
    }
    _accepted = preview;
    _clear();
    return true;
  }

  void _clear() {
    _pending = null;
    _attempt = null;
  }
}
