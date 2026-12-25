import 'package:craftos_mobile/measurement/rectangle_sketch.dart';
import 'package:flutter_test/flutter_test.dart';

LShapeSketch sketch({
  LengthUnit? unit = LengthUnit.metres,
  String length = '5',
  String width = '4',
  String notchLength = '2',
  String notchWidth = '1',
  String height = '2,5',
  bool closed = true,
}) => LShapeSketch(
  unit: unit,
  length: length,
  width: width,
  notchLength: notchLength,
  notchWidth: notchWidth,
  height: height,
  closed: closed,
);

void main() {
  test('fixed six-edge orthogonal outline and exact reference totals', () {
    final measured = sketch();
    expect(
      measured.edgesMm,
      [3000, 1000, 2000, 3000, 5000, 4000].map(BigInt.from).toList(),
    );
    expect(measured.totals, (perimeter: '18', area: '18', volume: '45'));
    expect(() => measured.edgesMm!.clear(), throwsUnsupportedError);
  });

  test('metres centimetres and millimetres preserve exact L totals', () {
    final expected = sketch().totals;
    expect(
      sketch(
        unit: LengthUnit.centimetres,
        length: '500',
        width: '400',
        notchLength: '200',
        notchWidth: '100',
        height: '250,0',
      ).totals,
      expected,
    );
    expect(
      sketch(
        unit: LengthUnit.millimetres,
        length: '5000',
        width: '4000',
        notchLength: '2000',
        notchWidth: '1000',
        height: '2500',
      ).totals,
      expected,
    );
  });

  test('blank height permits footprint only; invalid entered height does not', () {
    expect(
      sketch(height: '').totals,
      (perimeter: '18', area: '18', volume: null),
    );
    for (final height in [' ', '0', '-1', '0,0001', '1000', '2 m']) {
      expect(sketch(height: height).totals, isNull);
    }
  });

  test('strict positive smaller corner dimensions, no degenerate outline', () {
    for (final invalid in ['', '0', '-1', '0,0001', '5', '5,001', '1000']) {
      final result = sketch(notchLength: invalid);
      expect(result.validOutline, isFalse, reason: invalid);
      expect(result.edgesMm, isNull);
      expect(result.totals, isNull);
    }
    for (final invalid in ['', '0', '4', '4,001', '1000']) {
      expect(sketch(notchWidth: invalid).totals, isNull);
    }
    expect(sketch(length: '').totals, isNull);
    expect(sketch(width: '0').totals, isNull);
    expect(sketch(unit: null).totals, isNull);
  });

  test('open contour shows measured sides but never totals', () {
    final open = sketch(closed: false);
    expect(open.edgesMm, hasLength(6));
    expect(open.totals, isNull);
    expect(sketch(closed: false, height: '').totals, isNull);
  });

  test('millimetre boundaries and maximum products remain exact', () {
    expect(
      sketch(
        unit: LengthUnit.millimetres,
        length: '2',
        width: '2',
        notchLength: '1',
        notchWidth: '1',
        height: '1',
      ).totals,
      (perimeter: '0,008', area: '0,000003', volume: '0,000000003'),
    );
    expect(
      sketch(
        unit: LengthUnit.millimetres,
        length: '999999',
        width: '999999',
        notchLength: '1',
        notchWidth: '1',
        height: '999999',
      ).totals,
      (perimeter: '3999,996', area: '999998', volume: '999997000,002'),
    );
    expect(
      sketch(
        unit: LengthUnit.millimetres,
        length: '1000000',
        width: '999999',
        notchLength: '1',
        notchWidth: '1',
        height: '999999',
      ).totals,
      isNull,
    );
  });
}
