import 'dart:async';

import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:flutter/services.dart';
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

void expectNoTotals() {
  for (final name in ['Umfang', 'Fläche', 'Volumen']) {
    expect(find.text(name), findsNothing);
  }
}

void expectFootprint() {
  for (final text in [
    '2 × (4 m + 3 m) =',
    '14 m',
    '4 m × 3 m =',
    '12 m²',
    'Ohne Höhe kein Volumenergebnis.',
  ]) {
    expect(find.text(text), findsOneWidget);
  }
  expect(find.text('Volumen'), findsNothing);
  expect(find.text('30 m³'), findsNothing);
}

void expectExample() {
  for (final text in [
    '2 × (4 m + 3 m) =',
    '14 m',
    '4 m × 3 m =',
    '12 m²',
    '12 m² × 2,5 m =',
    '30 m³',
  ]) {
    expect(find.text(text), findsOneWidget);
  }
}

void main() {
  testWidgets(
    'offline entry, open sketch, exact unit changes and fresh re-entry',
    (tester) async {
      var checks = 0;
      await tester.pumpWidget(
        MainApp(
          connection: () async {
            checks++;
            return const SystemConnection.unreachable();
          },
        ),
      );
      await tester.pumpAndSettle();
      await tap(tester, button('Manuelles Aufmaß'));
      expect(tester.widget<TextField>(field(0)).enabled, isFalse);
      expectNoTotals();
      await tap(tester, button('m'));
      await fill(tester, ['4', '3', '2,5']);
      expect(
        tester.getSemantics(find.bySemanticsLabel('Meter')),
        isSemantics(isButton: true, isSelected: true, hasTapAction: true),
      );
      expect(
        tester.getSemantics(find.bySemanticsLabel('Höhe, Meter')),
        isSemantics(isTextField: true, value: '2,5'),
      );
      expect(
        find.bySemanticsLabel(
          'Rechteck, Länge 4 Meter, Breite 3 Meter. Kontur offen.',
        ),
        findsOneWidget,
      );
      expectNoTotals();
      await tap(tester, find.text('Kontur schließen'));
      expectExample();
      expect(
        find.bySemanticsLabel(
          'Rechteck, Länge 4 Meter, Breite 3 Meter. Kontur geschlossen.',
        ),
        findsOneWidget,
      );
      final results = find.bySemanticsLabel(
        RegExp(r'12 Quadratmeter mal 2,5 Meter ergibt\s+30 Kubikmeter'),
      );
      expect(tester.getSemantics(results), isSemantics(isLiveRegion: true));
      for (final (unit, values) in [
        ('cm', ['400', '300', '250']),
        ('mm', ['4000', '3000', '2500']),
        ('m', ['4', '3', '2,5']),
      ]) {
        await tap(tester, button(unit));
        expect(
          tester
              .widgetList<TextField>(find.byType(TextField))
              .map((f) => f.controller!.text),
          values,
        );
        expectExample();
      }
      await tap(tester, find.text('Kontur schließen'));
      expectNoTotals();
      await tap(tester, find.byTooltip('Zurück'));
      expect(find.text('System-API nicht erreichbar'), findsOneWidget);
      await tap(tester, button('Manuelles Aufmaß'));
      expect(tester.widget<TextField>(field(0)).controller!.text, isEmpty);
      expectNoTotals();
      expect(checks, 1);
    },
  );

  testWidgets(
    'missing or invalid edits remove previous results without overwriting input',
    (tester) async {
      final pending = Completer<SystemConnection>();
      await tester.pumpWidget(MainApp(connection: () => pending.future));
      await tester.pumpAndSettle();
      await tap(tester, button('Manuelles Aufmaß'));
      await tap(tester, button('cm'));
      await fill(tester, ['400', '300']);
      await tap(tester, find.text('Kontur schließen'));
      expectFootprint();
      await tester.enterText(field(2), '250');
      pending.complete(const SystemConnection.ready());
      await tester.pumpAndSettle();
      expectExample();
      await tester.enterText(field(2), '250,01');
      await tester.pumpAndSettle();
      expectNoTotals();
      expect(find.textContaining('Nachkommastellen prüfen'), findsOneWidget);
      expect(tester.widget<OutlinedButton>(button('mm')).onPressed, isNull);
      expect(tester.widget<TextField>(field(2)).controller!.text, '250,01');
      await tester.enterText(field(2), '250,0');
      await tester.pumpAndSettle();
      expectExample();
      await tester.enterText(field(0), '');
      await tester.pumpAndSettle();
      expectNoTotals();
      expect(find.text('Länge 4 m'), findsNothing);
      await tap(tester, button('Zurücksetzen'));
      for (final item in tester.widgetList<TextField>(find.byType(TextField))) {
        expect(item.controller!.text, isEmpty);
        expect(item.enabled, isFalse);
      }
      expect(
        tester.widget<CheckboxListTile>(find.byType(CheckboxListTile)).value,
        isFalse,
      );
    },
  );

  testWidgets('native field identity and name stay on the editable node', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    try {
      await tester.pumpWidget(
        MainApp(connection: () async => const SystemConnection.unreachable()),
      );
      await tester.pumpAndSettle();
      await tap(tester, button('Manuelles Aufmaß'));

      final fields = <(String, String)>[
        ('length', 'Länge'),
        ('width', 'Breite'),
        ('height', 'Höhe'),
      ];
      Finder namedField(String id) =>
          find.bySemanticsIdentifier('craftos.measurement.$id');

      void expectNames(String? unit, List<String> values) {
        for (var i = 0; i < fields.length; i++) {
          final (id, name) = fields[i];
          final label = unit == null ? name : '$name, $unit';
          final target = namedField(id);
          expect(target, findsOneWidget);
          expect(
            tester.getSemantics(target),
            isSemantics(
              identifier: 'craftos.measurement.$id',
              isTextField: true,
              isEnabled: unit != null,
              label: label,
              value: values[i],
            ),
          );
          expect(find.bySemanticsLabel(label), findsOneWidget);
        }
      }

      expectNames(null, ['', '', '']);
      await tap(tester, button('m'));
      expectNames('Meter', ['', '', '']);
      final measured = ['4', '3', '2,5'];
      for (var i = 0; i < fields.length; i++) {
        final (id, name) = fields[i];
        await tester.enterText(field(i), measured[i]);
        await tester.pumpAndSettle();
        // The pinned EditableText only offers set-text on the focused field.
        // Verify that the identifier/name live on that same actionable node.
        expect(
          tester.getSemantics(namedField(id)),
          isSemantics(
            isTextField: true,
            isFocused: true,
            hasSetTextAction: true,
            hasSetSelectionAction: true,
            label: '$name, Meter',
            value: measured[i],
          ),
        );
      }
      expectNames('Meter', measured);
      await tap(tester, button('cm'));
      expectNames('Zentimeter', ['400', '300', '250']);
      await tester.enterText(field(2), '250,01');
      await tester.pumpAndSettle();
      final invalid = tester.getSemantics(namedField('height')).getSemanticsData();
      expect(invalid.value, '250,01');
      expect(invalid.label, contains('Höhe, Zentimeter'));
      expect(RegExp('Höhe, Zentimeter').allMatches(invalid.label), hasLength(1));
      const error = 'Maß und Nachkommastellen prüfen.';
      expect(find.text(error), findsOneWidget);
      // Material may merge its live-region error into the editable label,
      // or expose it separately. Require it in the accessible tree either way.
      expect(
        invalid.label.contains(error) ||
            invalid.hint.contains(error) ||
            find
                .bySemanticsLabel(RegExp(RegExp.escape(error)))
                .evaluate()
                .isNotEmpty,
        isTrue,
      );
      expect(tester.widget<OutlinedButton>(button('mm')).onPressed, isNull);
      await tester.enterText(field(2), '250');
      await tester.pumpAndSettle();
      await tap(tester, button('mm'));
      expectNames('Millimeter', ['4000', '3000', '2500']);
      await tap(tester, button('Zurücksetzen'));
      expectNames(null, ['', '', '']);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('keyboard from the status page to calculation and back', (
    tester,
  ) async {
    await tester.pumpWidget(
      MainApp(connection: () async => const SystemConnection.ready()),
    );
    await tester.pumpAndSettle();
    Future<void> key(LogicalKeyboardKey key) async {
      await tester.sendKeyEvent(key);
      await tester.pumpAndSettle();
    }

    Future<void> tab(int count) async {
      for (var i = 0; i < count; i++) {
        await key(LogicalKeyboardKey.tab);
      }
    }

    await tab(3); // Theme, connection check, measurement
    await key(LogicalKeyboardKey.enter);
    expect(find.text('Aufmaß'), findsOneWidget);
    await tab(5); // Back, theme, rectangle, L-shape, metres
    await key(LogicalKeyboardKey.space);
    await tab(3); // Centimetres, millimetres, length
    for (final value in ['4', '3', '2,5']) {
      expect(tester.testTextInput.hasAnyClients, isTrue);
      tester.testTextInput.enterText(value);
      await tester.pumpAndSettle();
      await tab(1);
    }
    await key(LogicalKeyboardKey.space);
    expectExample();
    await tester.binding.handlePopRoute();
    await tester.pumpAndSettle();
    expect(button('Manuelles Aufmaß'), findsOneWidget);
  });

  testWidgets(
    'touch targets and exact values remain accessible at 320 px and 200% text',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(320, 480));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      await tester.pumpWidget(
        MainApp(connection: () async => const SystemConnection.unreachable()),
      );
      await tester.pumpAndSettle();
      await tap(tester, button('Manuelles Aufmaß'));
      for (final unit in ['m', 'cm', 'mm']) {
        expect(
          tester.getSize(button(unit)).shortestSide,
          greaterThanOrEqualTo(48),
        );
      }
      await tap(tester, button('mm'));
      await fill(tester, ['999999', '999999', '999999']);
      await tap(tester, find.text('Kontur schließen'));
      await tap(tester, find.byTooltip('Dunkelmodus'));
      final total = find.text('999997000,002999999 m³');
      expect(total, findsOneWidget);
      await Scrollable.ensureVisible(tester.element(total), alignment: 0.5);
      await tester.pumpAndSettle();
      expect(total.hitTestable(), findsOneWidget);
      expect(Theme.of(tester.element(total)).brightness, Brightness.dark);
      await tap(tester, button('Zurücksetzen'));
      expectNoTotals();
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets(
    'optional rectangle height keeps exact footprint and accessible transitions',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(320, 480));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      final semantics = tester.ensureSemantics();
      try {
        await tester.pumpWidget(
          MainApp(connection: () async => const SystemConnection.unreachable()),
        );
        await tester.pumpAndSettle();
        await tap(tester, button('Manuelles Aufmaß'));
        await tap(tester, button('m'));
        await fill(tester, ['4', '3']);
        expectNoTotals();
        await tap(tester, find.text('Kontur schließen'));
        expectFootprint();
        final area = find.text('12 m²');
        await Scrollable.ensureVisible(tester.element(area), alignment: 0.5);
        await tester.pumpAndSettle();
        expect(area.hitTestable(), findsOneWidget);
        final result = find.bySemanticsLabel(
          RegExp(r'4 Meter mal 3 Meter ergibt\s+12 Quadratmeter'),
        );
        expect(tester.getSemantics(result), isSemantics(isLiveRegion: true));

        final height = find.bySemanticsIdentifier('craftos.measurement.height');
        await Scrollable.ensureVisible(tester.element(field(2)), alignment: 0.5);
        await tester.pumpAndSettle();
        expect(field(2).hitTestable(), findsOneWidget);
        expect(height, findsOneWidget);
        expect(find.bySemanticsLabel('Höhe, Meter'), findsOneWidget);
        await tester.enterText(field(2), '2,5');
        await tester.pumpAndSettle();
        expectExample();
        expect(
          tester.getSemantics(height),
          isSemantics(
            identifier: 'craftos.measurement.height',
            isTextField: true,
            isFocused: true,
            hasSetTextAction: true,
            label: 'Höhe, Meter',
            value: '2,5',
          ),
        );
        await tester.enterText(field(2), '');
        await tester.pumpAndSettle();
        expectFootprint();
        expect(tester.getSemantics(height), isSemantics(value: ''));
        for (final (unit, values) in [
          ('cm', ['400', '300', '']),
          ('mm', ['4000', '3000', '']),
          ('m', ['4', '3', '']),
        ]) {
          await tap(tester, button(unit));
          expect(
            tester
                .widgetList<TextField>(find.byType(TextField))
                .map((f) => f.controller!.text),
            values,
          );
          expectFootprint();
        }
        await Scrollable.ensureVisible(tester.element(field(2)), alignment: 0.5);
        await tester.pumpAndSettle();
        expect(field(2).hitTestable(), findsOneWidget);
        await tester.enterText(field(2), '0');
        await tester.pumpAndSettle();
        expectNoTotals();
        expect(find.text('Die eingetragene Höhe ist ungültig.'), findsOneWidget);
        expect(tester.widget<OutlinedButton>(button('mm')).onPressed, isNull);
        await tester.enterText(field(2), '');
        await tester.pumpAndSettle();
        expectFootprint();
        await tap(tester, find.text('Kontur schließen'));
        expectNoTotals();
        await tap(tester, find.text('Kontur schließen'));
        expectFootprint();
        await tap(tester, button('Zurücksetzen'));
        expectNoTotals();
        expect(tester.takeException(), isNull);
      } finally {
        semantics.dispose();
      }
    },
  );
}
