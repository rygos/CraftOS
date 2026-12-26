import 'package:craftos_mobile/measurement/rectangle_sketch.dart';
import 'package:flutter_test/flutter_test.dart';

RectangleSketch sketch({
  LengthUnit? unit = LengthUnit.metres,
  String length = '4',
  String width = '3',
  String height = '2,5',
  bool closed = true,
}) => RectangleSketch(
  unit: unit,
  length: length,
  width: width,
  height: height,
  closed: closed,
);

void main() {
  test('the same measured rectangle in m, cm and mm has the same totals', () {
    const expected = (perimeter: '14', area: '12', volume: '30');
    expect(sketch().totals, expected);
    expect(
      sketch(length: '4,000', width: '3.0', height: '2.5').totals,
      expected,
    );
    expect(
      sketch(
        unit: LengthUnit.centimetres,
        length: '400',
        width: '300',
        height: '250,0',
      ).totals,
      expected,
    );
    expect(
      sketch(
        unit: LengthUnit.millimetres,
        length: '4000',
        width: '3000',
        height: '2500',
      ).totals,
      expected,
    );
  });

  test('every allowed conversion preserves the exact millimetres', () {
    for (final mm in [1, 10, 105, 1001, 999999].map(BigInt.from)) {
      for (final unit in LengthUnit.values) {
        expect(unit.parse(unit.format(mm)), mm);
      }
    }
    expect(LengthUnit.centimetres.format(BigInt.from(1001)), '100,1');
    expect(LengthUnit.metres.format(BigInt.from(1001)), '1,001');
  });

  test('one cubic millimetre and the largest product display every digit', () {
    RectangleSketch cube(String side) => sketch(
      unit: LengthUnit.millimetres,
      length: side,
      width: side,
      height: side,
    );
    expect(cube('1').totals, (
      perimeter: '0,004',
      area: '0,000001',
      volume: '0,000000001',
    ));
    expect(cube('999999').totals, (
      perimeter: '3999,996',
      area: '999998,000001',
      volume: '999997000,002999999',
    ));
    expect(cube('1000000').totals, isNull);
  });

  test('an open contour or unknown unit cannot yield a result', () {
    final open = sketch(closed: false);
    expect(open.lengthMm, BigInt.from(4000));
    expect(open.totals, isNull);
    expect(sketch(unit: null).totals, isNull);
  });

  test('incomplete, ambiguous and non-positive values suppress all totals', () {
    for (final input in [
      '',
      ' ',
      '0',
      '0,000',
      '-2',
      '+3',
      '2,',
      ',2',
      '2 000',
      '1.000,2',
      '1,2.0',
      '4 m',
      '1e2',
      'NaN',
      'Infinity',
      '3\n',
      '1000',
      '0,0001',
    ]) {
      expect(sketch(length: input).totals, isNull, reason: input);
      expect(sketch(width: input).totals, isNull, reason: input);
      if (input.isNotEmpty) {
        expect(sketch(height: input).totals, isNull, reason: input);
      }
    }
  });

  test('blank rectangle height permits exact footprint without volume', () {
    const expected = (perimeter: '14', area: '12', volume: null);
    expect(sketch(height: '').totals, expected);
    expect(
      sketch(
        unit: LengthUnit.centimetres,
        length: '400',
        width: '300',
        height: '',
      ).totals,
      expected,
    );
    expect(
      sketch(
        unit: LengthUnit.millimetres,
        length: '4000',
        width: '3000',
        height: '',
      ).totals,
      expected,
    );
    expect(sketch(height: '', closed: false).totals, isNull);
    expect(sketch(height: '', length: '').totals, isNull);
    expect(sketch(height: '', width: '').totals, isNull);
    expect(sketch(height: '', unit: null).totals, isNull);
    expect(sketch(height: ' ').totals, isNull);
    expect(sketch(height: '0').totals, isNull);
    expect(sketch(height: '2,5').totals, (
      perimeter: '14',
      area: '12',
      volume: '30',
    ));
  });

  test('no sub-millimetre precision, truncation or implicit rounding', () {
    expect(LengthUnit.centimetres.parse('0,1'), BigInt.one);
    expect(LengthUnit.centimetres.parse('0,11'), isNull);
    expect(LengthUnit.centimetres.parse('100000'), isNull);
    expect(LengthUnit.millimetres.parse('2.1'), isNull);
    expect(LengthUnit.metres.parse('1,0001'), isNull);
    expect(LengthUnit.metres.parse('9' * 2000), isNull);
  });
}
