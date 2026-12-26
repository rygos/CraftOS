import 'package:craftos_mobile/measurement/rectangle_sketch.dart'
    show LengthUnit;
import 'package:craftos_mobile/measurement/sketch_calibration.dart';
import 'package:flutter_test/flutter_test.dart';

const metres = LengthUnit.metres;
const cm = LengthUnit.centimetres;
const mm = LengthUnit.millimetres;

List<SketchPoint> box(SketchRevision r, int x, int y) => [
  r.point(0, 0),
  r.point(x, 0),
  r.point(x, y),
  r.point(0, y),
  r.point(0, 0),
];

void exact(SketchMeasure? result, String unit, int n, [int d = 1]) {
  expect(result!.unit, unit);
  expect(result.numerator, BigInt.from(n));
  expect(result.denominator, BigInt.from(d));
}

void main() {
  late SketchCalibration session;
  late SketchRevision r;
  late SketchPoint origin;

  setUp(() {
    session = SketchCalibration(7);
    r = session.beginRevision(1)!;
    origin = r.point(0, 0);
  });

  ScaleReference? propose(String? input, LengthUnit? unit, {int steps = 10}) =>
      session.propose(
        start: origin,
        end: r.point(steps, 0),
        input: input,
        unit: unit,
      );

  test('no scale until reviewed, then 4 m by 3 m in either direction', () {
    final points = box(r, 40, 30);
    expect(session.rectangleArea(points), isNull);
    final ref = propose('1.000', metres)!;
    expect(session.length(origin, points[1]), isNull);
    expect(session.rectangleArea(points), isNull);
    expect(session.confirm(ref), isTrue);
    final side = session.length(points[1], origin)!;
    exact(side, 'mm', 4000);
    expect(side.derivation, '40 RE × (1000 mm / 10 RE)');
    exact(session.length(points[1], points[2]), 'mm', 3000);
    final area = session.rectangleArea(points)!;
    exact(area, 'mm²', 12000000);
    expect(area.derivation, '40 RE × 30 RE × (1000 mm / 10 RE)²');
    exact(session.rectangleArea(points.reversed.toList()), 'mm²', 12000000);
    expect(area.reference, same(ref));
    expect(ref.input, '1.000');
    expect(ref.unit, metres);
    expect(ref.start, origin);
    expect(ref.end, r.point(10, 0));
    expect(ref.start.revision.sketchId, 7);
    expect(ref.start.revision.number, 1);
  });

  test('vertical reference and fractional scale stay exact in both axes', () {
    final ref = session.propose(
      start: r.point(-1, 2),
      end: r.point(-1, -1),
      input: '100,0',
      unit: cm,
    )!;
    expect(session.confirm(ref), isTrue);
    exact(session.length(origin, r.point(-2, 0)), 'mm', 2000, 3);
    exact(session.length(origin, r.point(0, 3)), 'mm', 1000);
    exact(session.rectangleArea(box(r, -2, 5)), 'mm²', 10000000, 9);
    exact(session.rectangleArea(box(r, 3, 2)), 'mm²', 2000000, 3);
  });

  test('invalid contexts, missing, coincident or diagonal endpoints', () {
    for (final id in [null, 0, -1, 0x80000000]) {
      expect(SketchCalibration(id).beginRevision(1), isNull);
      expect(SketchCalibration(1).beginRevision(id), isNull);
    }
    for (final end in [
      null,
      origin,
      r.point(3, 4),
      r.point(-1000001, 0),
      r.point(0, 1000001),
      r.point(-9223372036854775808, 0),
    ]) {
      expect(
        session.propose(start: origin, end: end, input: '1', unit: metres),
        isNull,
      );
    }
    expect(
      session.propose(start: null, end: origin, input: '1', unit: metres),
      isNull,
    );
    expect(session.length(origin, r.point(1, 0)), isNull);
  });

  test('invalid edits retire a pending proposal and never infer a unit', () {
    for (final (input, unit) in [
      (null, metres),
      ('1', null),
      ('', mm),
      ('-1', metres),
      ('0', cm),
      ('0.0001', metres),
      ('1,000.1', metres),
      ('1e2', cm),
      ('0.01', cm),
      ('1.0', mm),
      ('1000000', mm),
      ('1000', metres),
      ('3\n', metres),
    ]) {
      final before = propose('1', metres)!;
      expect(propose(input, unit), isNull, reason: input);
      expect(session.confirm(before), isFalse);
      expect(session.confirmed, isNull);
    }
  });

  test(
    'cancellation, stale and repeated approval cannot overwrite a scale',
    () {
      final first = propose('1', metres)!;
      session.discard(first);
      expect(session.confirm(first), isFalse);
      final old = propose('1', metres)!;
      final latest = propose('1', metres)!;
      expect(session.confirm(old), isFalse);
      session.discard(old);
      expect(session.confirm(latest), isTrue);
      expect(session.confirm(latest), isFalse);
      expect(propose('2', metres), isNull);
      session.discard(latest);
      expect(session.confirmed, same(latest));
    },
  );

  test(
    'equal ids in another session do not prove point or reference identity',
    () {
      final other = SketchCalibration(7);
      final foreign = other.beginRevision(1)!;
      final end = foreign.point(10, 0);
      final theirRef = other.propose(
        start: foreign.point(0, 0),
        end: end,
        input: '1',
        unit: metres,
      )!;
      expect(
        session.propose(start: origin, end: end, input: '1', unit: metres),
        isNull,
      );
      final local = propose('1', metres)!;
      expect(session.confirm(theirRef), isFalse);
      expect(session.confirm(local), isTrue);
      expect(session.length(origin, end), isNull);
      for (var i = 0; i < 5; i++) {
        final mixed = box(r, 40, 30)..[i] = box(foreign, 40, 30)[i];
        expect(session.rectangleArea(mixed), isNull);
      }
    },
  );

  test(
    'new revision needs confirmation and cannot rewrite historical results',
    () {
      final stale = propose('1', metres)!;
      final second = session.beginRevision(2)!;
      expect(session.confirm(stale), isFalse);
      final points = box(second, 40, 30);
      final ref = session.propose(
        start: points[0],
        end: points[1],
        input: '4',
        unit: metres,
      )!;
      expect(session.confirm(ref), isTrue);
      final saved = session.rectangleArea(points)!;
      final next = session.beginRevision(3)!;
      expect(session.confirmed, isNull);
      expect(session.beginRevision(2), isNull);
      expect(session.beginRevision(3), isNull);
      expect(session.rectangleArea(points), isNull);
      expect(
        session.propose(
          start: points[0],
          end: points[1],
          input: '4',
          unit: metres,
        ),
        isNull,
      );
      final fresh = box(next, 40, 30);
      expect(session.rectangleArea(fresh), isNull);
      final newRef = session.propose(
        start: fresh[0],
        end: fresh[1],
        input: '8',
        unit: metres,
      )!;
      expect(session.confirm(newRef), isTrue);
      expect(session.rectangleArea(points), isNull);
      exact(session.rectangleArea(fresh), 'mm²', 48000000);
      points.clear();
      expect(saved.points, box(second, 40, 30));
      expect(saved.points.clear, throwsUnsupportedError);
      expect(saved.reference, same(ref));
      exact(saved, 'mm²', 12000000);
    },
  );

  test('range applies to each side before division, never by rounding', () {
    expect(session.confirm(propose('1', mm, steps: 2)!), isTrue);
    expect(session.length(origin, r.point(1, 0)), isNull);
    expect(session.rectangleArea(box(r, 1, 4)), isNull);
    exact(session.length(origin, r.point(0, 2)), 'mm', 1);
    exact(session.length(origin, r.point(0, 3)), 'mm', 3, 2);
    expect(session.length(origin, origin), isNull);
    expect(session.length(origin, r.point(3, 4)), isNull);
    final a = r.point(-1000000, 0);
    exact(session.length(a, r.point(999998, 0)), 'mm', 999999);
    expect(session.length(a, r.point(999999, 0)), isNull);
    expect(session.length(r.point(1000001, 0), origin), isNull);
  });

  test(
    'large irreducible area remains exact beyond native integer products',
    () {
      final a = r.point(-1000000, -1000000);
      final ref = session.propose(
        start: a,
        end: r.point(1000000, -1000000),
        input: '999999',
        unit: mm,
      )!;
      expect(session.confirm(ref), isTrue);
      final result = session.rectangleArea([
        a,
        r.point(999999, -1000000),
        r.point(999999, 999997),
        r.point(-1000000, 999997),
        a,
      ])!;
      expect(result.numerator, BigInt.parse('3999984000022999986000003'));
      expect(result.denominator, BigInt.parse('4000000000000'));
    },
  );

  test('only closed axis-aligned rectangles on the 3 by 3 grid have area', () {
    expect(session.confirm(propose('1', mm, steps: 1)!), isTrue);
    final open = box(r, 2, 2)..removeLast();
    expect(session.rectangleArea(open), isNull);
    expect(session.rectangleArea([...open, open[1]]), isNull);
    expect(session.rectangleArea([...open, origin, origin]), isNull);
    final grid = [
      for (var x = 0; x < 3; x++)
        for (var y = 0; y < 3; y++) r.point(x, y),
    ];
    var accepted = 0;
    for (final a in grid) {
      for (final b in grid) {
        for (final c in grid) {
          for (final d in grid) {
            final corners = {a, b, c, d};
            final loop = [a, b, c, d, a];
            final valid =
                corners.length == 4 &&
                corners.map((p) => p.x).toSet().length == 2 &&
                corners.map((p) => p.y).toSet().length == 2 &&
                a.x != c.x &&
                a.y != c.y;
            final result = session.rectangleArea(loop);
            if (valid) {
              accepted++;
              exact(result, 'mm²', (a.x - c.x).abs() * (a.y - c.y).abs());
            } else if (result != null) {
              fail('Unexpected area for $loop');
            }
          }
        }
      }
    }
    expect(accepted, 72);
  });
}
