import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/sketch_calibration_preview.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

const check = 'Referenz prüfen';
const confirm = 'Maßstab bestätigen';
Finder button(String name) => find.widgetWithText(OutlinedButton, name);

Future<void> show(WidgetTester t, int? revision) async {
  await t.pumpWidget(
    MaterialApp(
      theme: CraftDesign.theme(Brightness.light),
      home: SketchCalibrationPreview(revision: revision),
    ),
  );
  await t.pumpAndSettle();
  expect(find.textContaining('Fläche'), findsNothing);
}

Future<void> tap(WidgetTester t, String name) async {
  final target = button(name);
  await Scrollable.ensureVisible(t.element(target), alignment: 0.5);
  await t.pumpAndSettle();
  expect(target.hitTestable(), findsOneWidget);
  expect(t.getSize(target).shortestSide, greaterThanOrEqualTo(48));
  await t.tap(target);
  await t.pumpAndSettle();
}

void main() {
  testWidgets('rapid taps at the same review position never approve', (
    t,
  ) async {
    await show(t, 1);
    await tap(t, 'm');
    await t.enterText(find.byType(TextField), '1');
    await t.pumpAndSettle();
    final point = t.getCenter(button(check).hitTestable());
    await t.tapAt(point);
    await t.pump();
    await t.pump(const Duration(milliseconds: 80));
    expect(find.textContaining('Vorschlag · 1 m'), findsOneWidget);
    await t.tapAt(point);
    await t.pumpAndSettle();
    expect(find.textContaining('Bestätigt'), findsNothing);
    expect(find.textContaining('Fläche'), findsNothing);
    await tap(t, confirm);
    expect(find.textContaining('12000000 mm²'), findsOneWidget);
  });

  testWidgets(
    'queued actions cannot replace a newer proposal in one revision',
    (t) async {
      await show(t, 1);
      await tap(t, 'm');
      await t.enterText(find.byType(TextField), '1');
      await t.pumpAndSettle();
      final staleCheck = t.widget<OutlinedButton>(button(check)).onPressed!;
      final staleUnit = t.widget<OutlinedButton>(button('cm')).onPressed!;
      await tap(t, check);
      final staleConfirm = t.widget<OutlinedButton>(button(confirm)).onPressed!;
      await t.enterText(find.byType(TextField), '2');
      await tap(t, check);
      final current = t.widget<OutlinedButton>(button(confirm)).onPressed!;
      staleCheck();
      staleUnit();
      staleConfirm();
      await t.pumpAndSettle();
      expect(find.textContaining('Vorschlag · 2 m'), findsOneWidget);
      expect(find.textContaining('Fläche'), findsNothing);
      current();
      await t.pumpAndSettle();
      expect(find.textContaining('48000000 mm²'), findsOneWidget);
    },
  );

  testWidgets('returning to metres rejects input from the old editor', (
    t,
  ) async {
    await show(t, 1);
    final field = find.byType(TextField);
    EditableText editor() => t.widget<EditableText>(find.byType(EditableText));
    await tap(t, 'm');
    await t.enterText(field, '1');
    await t.pumpAndSettle();
    final stale = t.widget<TextField>(field).onChanged!;
    await tap(t, 'cm');
    expect(editor().controller.text, isEmpty);
    await t.enterText(field, '100');
    await t.pumpAndSettle();
    await tap(t, 'm');
    final current = editor().controller;
    expect(current.text, isEmpty);
    await t.enterText(field, '20');
    await t.pump();
    expect(editor().controller.text, '20');
    await t.enterText(field, '2');
    await t.pumpAndSettle();
    expect(editor().controller, same(current));
    expect(editor().controller.text, '2');

    stale('1');
    await t.pumpAndSettle();
    expect(editor().controller.text, '2');
    expect(button(confirm), findsNothing);
    await tap(t, check);
    expect(find.text('Vorschlag · 2 m\n2000 mm / 10 RE'), findsOneWidget);
    expect(find.textContaining('Vorschlag · 1 m'), findsNothing);
    expect(find.textContaining('Bestätigt'), findsNothing);
    expect(find.textContaining('Fläche'), findsNothing);
    await tap(t, confirm);
    expect(find.textContaining('48000000 mm²'), findsOneWidget);
  });

  testWidgets('touch, exact derivation and live result at 320 px and 200%', (
    t,
  ) async {
    await t.binding.setSurfaceSize(const Size(320, 480));
    addTearDown(() => t.binding.setSurfaceSize(null));
    t.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(t.platformDispatcher.clearTextScaleFactorTestValue);
    await show(t, 1);
    await tap(t, check);
    expect(button(confirm), findsNothing);
    await tap(t, 'm');
    await t.enterText(find.byType(TextField), '1.000');
    await tap(t, check);
    expect(find.textContaining('Vorschlag · 1.000 m'), findsOneWidget);
    expect(find.textContaining('Fläche'), findsNothing);
    final again = t.widget<OutlinedButton>(button(confirm)).onPressed!;
    await tap(t, confirm);
    again();
    await t.pumpAndSettle();
    const result =
        'Bestätigt · 1.000 m\n1000 mm / 10 RE\n'
        'Länge\n40 RE × (1000 mm / 10 RE) = 4000 mm\n'
        'Breite\n30 RE × (1000 mm / 10 RE) = 3000 mm\n'
        'Fläche\n40 RE × 30 RE × (1000 mm / 10 RE)² = 12000000 mm²';
    expect(find.text(result), findsOneWidget);
    await t.ensureVisible(find.text(result));
    await t.pumpAndSettle();
    expect(
      t.getSemantics(find.bySemanticsLabel(result)),
      isSemantics(isLiveRegion: true, label: result),
    );
    expect(button(confirm), findsNothing);
    expect(t.takeException(), isNull);
  });

  testWidgets(
    'invalid edits, stale callbacks and revision changes fail closed',
    (t) async {
      await show(t, null);
      await show(t, 1);
      await tap(t, 'cm');
      await t.enterText(find.byType(TextField), '100');
      await tap(t, check);
      final old = t.widget<OutlinedButton>(button(confirm)).onPressed!;
      await t.enterText(find.byType(TextField), '0');
      await tap(t, check);
      old();
      expect(button(confirm), findsNothing);
      await t.enterText(find.byType(TextField), '100');
      await tap(t, check);
      old();
      await t.pumpAndSettle();
      expect(find.textContaining('Fläche'), findsNothing);
      final stale = t.widget<OutlinedButton>(button(confirm)).onPressed!;
      await show(t, 2);
      await tap(t, 'mm');
      await t.enterText(find.byType(TextField), '500');
      await tap(t, check);
      stale();
      await t.pumpAndSettle();
      expect(find.textContaining('Fläche'), findsNothing);
      await tap(t, confirm);
      expect(find.textContaining('3000000 mm²'), findsOneWidget);
      await show(t, 3);
      expect(button(confirm), findsNothing);
      await tap(t, 'm');
      expect(
        t.widget<EditableText>(find.byType(EditableText)).controller.text,
        isEmpty,
      );
      await show(t, 2);
      expect(find.textContaining('Keine gültige'), findsOneWidget);
      expect(button(check), findsNothing);
    },
  );

  testWidgets('keyboard separates reviewing from confirming', (t) async {
    await show(t, 1);
    Future<void> key(LogicalKeyboardKey k) async {
      await t.sendKeyEvent(k);
      await t.pumpAndSettle();
    }

    await key(LogicalKeyboardKey.tab);
    await key(LogicalKeyboardKey.enter);
    for (var i = 0; i < 3; i++) {
      await key(LogicalKeyboardKey.tab);
    }
    expect(t.testTextInput.hasAnyClients, isTrue);
    t.testTextInput.enterText('1');
    await t.pumpAndSettle();
    await key(LogicalKeyboardKey.tab);
    await key(LogicalKeyboardKey.space);
    expect(find.textContaining('Vorschlag'), findsOneWidget);
    expect(find.textContaining('Fläche'), findsNothing);
    await key(LogicalKeyboardKey.tab);
    await key(LogicalKeyboardKey.enter);
    expect(find.textContaining('12000000 mm²'), findsOneWidget);
  });
}
