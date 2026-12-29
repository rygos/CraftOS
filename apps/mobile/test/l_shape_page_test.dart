import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

Finder button(String text) => find.widgetWithText(OutlinedButton, text);
Finder field(int i) => find.byType(TextField).at(i);

Future<void> tap(WidgetTester tester, Finder target) async {
  await Scrollable.ensureVisible(tester.element(target), alignment: 0.5);
  await tester.pumpAndSettle();
  expect(target.hitTestable(), findsOneWidget);
  await tester.tap(target);
  await tester.pumpAndSettle();
}

Future<void> fill(WidgetTester tester, List<String> values) async {
  for (var i = 0; i < values.length; i++) {
    await tester.enterText(field(i), values[i]);
    await tester.pumpAndSettle();
  }
}

List<String> values(WidgetTester tester) => tester
    .widgetList<TextField>(find.byType(TextField))
    .map((field) => field.controller!.text)
    .toList();

void noTotals() {
  for (final name in ['Umfang', 'Fläche', 'Volumen']) {
    expect(find.text(name), findsNothing);
  }
}

Future<void> openMeasurement(WidgetTester tester) async {
  await tester.pumpWidget(
    MainApp(connection: () async => const SystemConnection.unreachable()),
  );
  await tester.pumpAndSettle();
  await tap(tester, button('Manuelles Aufmaß'));
}

void main() {
  testWidgets('separate L and rectangle drafts survive mode switches and local reset', (tester) async {
    await openMeasurement(tester);
    await tap(tester, button('m'));
    await fill(tester, ['4', '3', '2,5']);
    await tap(tester, find.text('Kontur schließen'));
    expect(find.text('30 m³'), findsOneWidget);
    await tap(tester, button('L-förmigen Raum ausmessen'));
    expect(values(tester), ['', '', '', '', '']);
    expect(tester.widget<TextField>(field(0)).enabled, isFalse);
    noTotals();
    await tap(tester, button('m'));
    await fill(tester, ['5', '4', '2', '1']);
    noTotals();
    await tap(tester, find.text('Kontur schließen'));
    expect(find.text('18 m'), findsOneWidget);
    expect(find.text('18 m²'), findsOneWidget);
    expect(find.text('Volumen'), findsNothing);
    expect(find.text('Ohne Höhe kein Volumenergebnis.'), findsOneWidget);
    await tester.enterText(field(4), '2,5');
    await tester.pumpAndSettle();
    expect(find.text('45 m³'), findsOneWidget);
    await tap(tester, button('cm'));
    expect(values(tester), ['500', '400', '200', '100', '250']);
    await tap(tester, button('mm'));
    expect(values(tester), ['5000', '4000', '2000', '1000', '2500']);
    expect(find.text('45 m³'), findsOneWidget);
    await tap(tester, button('Zum Rechteck'));
    expect(values(tester), ['4', '3', '2,5']);
    expect(find.text('30 m³'), findsOneWidget);
    await tap(tester, button('L-förmigen Raum ausmessen'));
    expect(values(tester), ['5000', '4000', '2000', '1000', '2500']);
    expect(find.text('45 m³'), findsOneWidget);
    await tap(tester, button('L-Form zurücksetzen'));
    noTotals();
    expect(values(tester), ['', '', '', '', '']);
    await tap(tester, button('Zum Rechteck'));
    expect(values(tester), ['4', '3', '2,5']);
    expect(find.text('30 m³'), findsOneWidget);
    await tap(tester, find.byTooltip('Zurück'));
    await tap(tester, button('Manuelles Aufmaß'));
    expect(values(tester), ['', '', '']);
    await tap(tester, button('L-förmigen Raum ausmessen'));
    expect(values(tester), ['', '', '', '', '']);
  });

  testWidgets('invalid edits hide results, exact semantic fields and no rounding', (tester) async {
    final semantics = tester.ensureSemantics();
    try {
      await openMeasurement(tester);
      await tap(tester, button('L-förmigen Raum ausmessen'));
      await tap(tester, button('m'));
      await fill(tester, ['5', '4', '2', '1', '2,5']);
      await tap(tester, find.text('Kontur schließen'));
      const ids = ['length', 'width', 'notchLength', 'notchWidth', 'height'];
      const names = [
        'Außenlänge',
        'Außenbreite',
        'Ausschnittlänge',
        'Ausschnittbreite',
        'Höhe (optional)',
      ];
      for (var i = 0; i < ids.length; i++) {
        await Scrollable.ensureVisible(tester.element(field(i)), alignment: 0.5);
        await tester.pumpAndSettle();
        final id = 'craftos.measurement.lshape.${ids[i]}';
        final target = find.bySemanticsIdentifier(id);
        expect(target, findsOneWidget);
        expect(
          tester.getSemantics(target),
          isSemantics(
            identifier: id,
            isTextField: true,
            isEnabled: true,
            label: '${names[i]}, Meter',
            value: values(tester)[i],
          ),
        );
        expect(find.bySemanticsLabel('${names[i]}, Meter'), findsOneWidget);
      }
      expect(find.bySemanticsIdentifier('craftos.measurement.length'), findsNothing);
      expect(find.text('45 m³'), findsOneWidget);
      await tester.enterText(field(2), '5');
      await tester.pumpAndSettle();
      noTotals();
      expect(find.text('Muss kleiner als die Außenlänge sein.'), findsOneWidget);
      await tester.enterText(field(2), '2');
      await tester.pumpAndSettle();
      expect(find.text('45 m³'), findsOneWidget);
      await tester.enterText(field(4), '2,5001');
      await tester.pumpAndSettle();
      noTotals();
      expect(tester.widget<OutlinedButton>(button('cm')).onPressed, isNull);
      expect(values(tester).last, '2,5001');
      await tester.enterText(field(4), '');
      await tester.pumpAndSettle();
      expect(find.text('18 m²'), findsOneWidget);
      expect(find.text('Volumen'), findsNothing);
      await tap(tester, find.text('Kontur schließen'));
      noTotals();
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('L-shape controls and result readable at 320 px and 200 percent text', (tester) async {
    await tester.binding.setSurfaceSize(const Size(320, 480));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await openMeasurement(tester);
    await tap(tester, button('L-förmigen Raum ausmessen'));
    for (final unit in ['m', 'cm', 'mm']) {
      expect(
        tester.getSize(button(unit)).shortestSide,
        greaterThanOrEqualTo(48),
      );
    }
    await tap(tester, button('mm'));
    await fill(tester, ['999999', '999999', '1', '1', '999999']);
    await tap(tester, find.text('Kontur schließen'));
    final result = find.text('999997000,002 m³');
    expect(result, findsOneWidget);
    await Scrollable.ensureVisible(tester.element(result), alignment: 0.5);
    await tester.pumpAndSettle();
    expect(result.hitTestable(), findsOneWidget);
    await tap(tester, button('L-Form zurücksetzen'));
    noTotals();
    expect(tester.takeException(), isNull);
  });
}
