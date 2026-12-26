import 'package:craftos_mobile/measurement/rectangle_sketch.dart'
    show LengthUnit;
import 'package:craftos_mobile/measurement/synthetic_reading.dart';
import 'package:flutter_test/flutter_test.dart';

const laser = ReadingOrigin.simulatedLaser;
const metres = LengthUnit.metres;
const cm = LengthUnit.centimetres;
const mm = LengthUnit.millimetres;

SimulationAttempt start(LengthDraft draft) =>
    draft.beginSimulation(laser, simulatedGrant: true)!;

LengthReading? reply(LengthDraft draft, SimulationAttempt attempt) =>
    draft.receive(attempt, SimulatedResult.value, input: '1.000', unit: metres);

void main() {
  test('each simulated origin stays visible through explicit confirmation', () {
    for (final (origin, name) in [
      (laser, 'Bluetooth-Laser'),
      (ReadingOrigin.simulatedLidar, 'LiDAR'),
      (ReadingOrigin.simulatedAr, 'AR'),
    ]) {
      final draft = LengthDraft();
      final attempt = draft.beginSimulation(origin, simulatedGrant: true)!;
      expect(draft.pending, isNull);
      expect(draft.accepted, isNull);
      final preview = reply(draft, attempt)!;
      expect(preview.origin, origin);
      expect(preview.label, 'Simulation · $name · 1 m');
      expect(preview.input, '1.000');
      expect(preview.unit, metres);
      expect(preview.millimetres, BigInt.from(1000));
      expect(draft.pending, same(preview));
      expect(draft.accepted, isNull);
      expect(draft.confirm(preview, currentSimulatedGrant: true), isTrue);
      expect(draft.pending, isNull);
      expect(draft.accepted, same(preview));
    }
  });

  test('manual and simulated lengths keep exact mm and original unit', () {
    for (final (unit, input, expected) in [
      (metres, '0,001', 1),
      (metres, '999.999', 999999),
      (cm, '0.1', 1),
      (cm, '99999,9', 999999),
      (mm, '1', 1),
      (mm, '999999', 999999),
      (metres, '000001,001', 1001),
      (cm, '100,1', 1001),
      (mm, '1001', 1001),
    ]) {
      final manual = LengthDraft();
      final simulation = LengthDraft();
      final shown = simulation.receive(
        start(simulation),
        SimulatedResult.value,
        input: input,
        unit: unit,
      )!;
      final typed = manual.proposeManual(input, unit)!;
      for (final reading in [shown, typed]) {
        expect(reading.input, input);
        expect(reading.unit, unit);
        expect(reading.millimetres, BigInt.from(expected));
        expect(reading.label, endsWith(' ${unit.symbol}'));
      }
      expect(manual.accepted, isNull);
      expect(manual.confirm(typed), isTrue);
      expect(manual.accepted!.origin, ReadingOrigin.manual);
      expect(simulation.accepted, isNull);
    }
  });

  test('invalid input consumes the attempt without rounding or defaulting', () {
    for (final (unit, input) in [
      (null, '2'),
      (metres, null),
      (metres, ''),
      (metres, '0'),
      (metres, '1.000,2'),
      (metres, '1,2.0'),
      (metres, '4 m'),
      (metres, '-1'),
      (metres, '+1'),
      (metres, '1e2'),
      (metres, 'NaN'),
      (metres, 'Infinity'),
      (metres, '3\n'),
      (metres, ' 3'),
      (metres, '1000'),
      (metres, '0,0001'),
      (metres, '9' * 2000),
      (cm, '100000'),
      (cm, '0,01'),
      (mm, '1000000'),
      (mm, '1.0'),
    ]) {
      final draft = LengthDraft();
      final attempt = start(draft);
      expect(
        draft.receive(attempt, SimulatedResult.value, input: input, unit: unit),
        isNull,
        reason: input,
      );
      expect(reply(draft, attempt), isNull);
      expect(draft.proposeManual(input, unit), isNull);
      expect(draft.pending, isNull);
      expect(draft.accepted, isNull);
      expect(draft.proposeManual('1', mm), isNotNull);
    }
  });

  test('unknown origin, manual masquerade or absent grant cannot start', () {
    final draft = LengthDraft();
    for (final origin in [null, ReadingOrigin.manual]) {
      expect(draft.beginSimulation(origin, simulatedGrant: true), isNull);
    }
    for (final grant in [null, false]) {
      expect(draft.beginSimulation(laser, simulatedGrant: grant), isNull);
    }
    expect(draft.pending, isNull);
    expect(draft.accepted, isNull);
    final manual = draft.proposeManual('1.5', cm)!;
    expect(manual.label, 'Manuelle Eingabe · 1,5 cm');
    expect(draft.beginSimulation(laser, simulatedGrant: true), isNull);
    expect(draft.confirm(manual), isTrue);
  });

  test('no reply, failure or revocation never supplies a fallback value', () {
    for (final result in [
      null,
      SimulatedResult.unknown,
      SimulatedResult.aborted,
      SimulatedResult.denied,
      SimulatedResult.withdrawn,
    ]) {
      for (final afterPreview in [false, true]) {
        final draft = LengthDraft();
        final attempt = start(draft);
        final old = afterPreview ? reply(draft, attempt)! : null;
        expect(draft.receive(attempt, result, input: '3', unit: cm), isNull);
        expect(reply(draft, attempt), isNull);
        if (old != null) {
          expect(draft.confirm(old, currentSimulatedGrant: true), isFalse);
        }
        expect(draft.pending, isNull);
        expect(draft.accepted, isNull);
        final manual = draft.proposeManual('4', metres)!;
        expect(draft.confirm(manual), isTrue);
        expect(draft.accepted!.label, 'Manuelle Eingabe · 4 m');
      }
    }
  });

  test(
    'missing or withdrawn grant at confirmation invalidates the preview',
    () {
      for (final grant in [null, false]) {
        final draft = LengthDraft();
        final preview = reply(draft, start(draft))!;
        expect(draft.confirm(preview, currentSimulatedGrant: grant), isFalse);
        expect(draft.confirm(preview, currentSimulatedGrant: true), isFalse);
        expect(draft.pending, isNull);
        expect(draft.accepted, isNull);
      }
    },
  );

  test('exact replay is ignored and accepted data cannot be replaced', () {
    final draft = LengthDraft();
    final attempt = start(draft);
    expect(draft.beginSimulation(laser, simulatedGrant: true), isNull);
    final preview = reply(draft, attempt)!;
    expect(reply(draft, attempt), isNull);
    expect(draft.proposeManual('4', mm), isNull);
    expect(draft.pending, same(preview));
    expect(draft.confirm(preview, currentSimulatedGrant: true), isTrue);
    expect(draft.confirm(preview, currentSimulatedGrant: true), isFalse);
    expect(reply(draft, attempt), isNull);
    draft.receive(attempt, SimulatedResult.withdrawn);
    draft.discard(preview);
    expect(draft.proposeManual('1', mm), isNull);
    expect(draft.beginSimulation(laser, simulatedGrant: true), isNull);
    expect(draft.accepted, same(preview));
  });

  test('contradictory second value or unit invalidates the attempt', () {
    for (final (unit, input) in [
      (metres, '2'),
      (cm, '1.000'),
      (mm, '1000'),
      (metres, '1,000'),
    ]) {
      final draft = LengthDraft();
      final attempt = start(draft);
      final preview = reply(draft, attempt)!;
      expect(
        draft.receive(attempt, SimulatedResult.value, input: input, unit: unit),
        isNull,
      );
      expect(draft.confirm(preview, currentSimulatedGrant: true), isFalse);
      expect(draft.pending, isNull);
      expect(draft.accepted, isNull);
    }
  });

  test('equal lengths do not transfer attempts or approval across drafts', () {
    final draft = LengthDraft();
    final other = LengthDraft();
    final first = start(draft);
    final old = reply(draft, first)!;
    draft.discard(old);
    final next = start(draft);
    final foreign = start(other);
    expect(reply(draft, first), isNull);
    expect(reply(draft, foreign), isNull);
    final current = reply(draft, next)!;
    final theirPreview = reply(other, foreign)!;
    draft.receive(first, SimulatedResult.aborted);
    draft.discard(old);
    expect(draft.confirm(old, currentSimulatedGrant: true), isFalse);
    expect(draft.confirm(theirPreview, currentSimulatedGrant: true), isFalse);
    expect(draft.pending, same(current));
    expect(draft.confirm(current, currentSimulatedGrant: true), isTrue);
    expect(other.accepted, isNull);
  });
}
