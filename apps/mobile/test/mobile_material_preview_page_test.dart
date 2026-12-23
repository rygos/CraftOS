import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/material/mobile_material_preview.dart';
import 'package:craftos_mobile/material/mobile_material_preview_page.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'mobile_material_preview_test.dart' as sample;

Finder field(String name) => find.byKey(ValueKey(name));
Finder text(String phrase) => find.textContaining(phrase);
Future<void> show(WidgetTester t, MaterialAssignment assignment,
    MaterialFixture? fixture) async {
  await t.pumpWidget(MaterialApp(
    theme: CraftDesign.theme(Brightness.light),
    builder: (context, child) => MediaQuery(
      data: MediaQuery.of(context).copyWith(textScaler: const TextScaler.linear(1.5)),
      child: child!,
    ),
    home: MobileMaterialPreviewPage(assignment: assignment, fixture: fixture),
  ));
  await t.pumpAndSettle();
}
Future<void> enter(WidgetTester t, String name, String value) async {
  await t.ensureVisible(field(name));
  await t.enterText(field(name), value);
  await t.pumpAndSettle();
}
Future<void> tap(WidgetTester t, Finder f) async {
  await t.ensureVisible(f);
  await t.pumpAndSettle();
  expect(f.hitTestable(), findsOneWidget);
  await t.tap(f);
  await t.pumpAndSettle();
}
Future<void> fill(WidgetTester t, String quantity) async {
  await enter(t, 'code', sample.barcode.code);
  await tap(t, find.text('Verbrauch prüfen'));
  await enter(t, 'quantity', quantity);
  await enter(t, 'unit', 'STK');
  await enter(t, 'reason', 'Dichtung ersetzt');
}

void main() {
  testWidgets('small synthetic heating material case: explicit shortage, keyboard and pending not booking', (t) async {
    t.view.physicalSize = const Size(390, 844);
    t.view.devicePixelRatio = 1;
    addTearDown(t.view.resetPhysicalSize);
    addTearDown(t.view.resetDevicePixelRatio);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final semantics = t.ensureSemantics();
    try {
      final a = sample.assignment(), fixture = sample.fixture(sample.assignment());
      await show(t, a, fixture);
      await fill(t, '5');
      expect(text('Freie Testmenge: 3 STK'), findsOneWidget);
      expect(text('Fehlmenge: 2 STK'), findsOneWidget);
      expect(text('Keine Teilbuchung'), findsOneWidget);
      final confirm = find.widgetWithText(OutlinedButton, 'Absicht lokal bestätigen');
      expect(t.widget<OutlinedButton>(confirm).onPressed, isNull);
      final shortage = find.text('Fehlmenge melden');
      await t.ensureVisible(shortage);
      await t.pumpAndSettle();
      final focus = Focus.of(t.element(shortage));
      focus.requestFocus();
      await t.pumpAndSettle();
      expect(focus.hasPrimaryFocus, isTrue);
      await t.sendKeyEvent(LogicalKeyboardKey.enter);
      await t.pumpAndSettle();
      final selected = find.bySemanticsLabel('Fehlmenge melden');
      expect(t.getSemantics(selected),
          isSemantics(isButton: true, isSelected: true, hasTapAction: true));
      expect(text('Lokal prüfbereit'), findsOneWidget);
      await tap(t, confirm);
      expect(text('Offene Fehlmengenabsicht: 2 STK'), findsOneWidget);
      expect(text('Keine Buchung, Bestellung oder Serverquittung'), findsOneWidget);
      expect(find.byType(TextField), findsNothing);
      await tap(t, find.text('Versuch verwerfen (neue Testvorlage nötig)'));
      expect(text('Gesperrt'), findsOneWidget);
      await show(t, a, sample.fixture(a)); // same request cannot mint new local intent
      expect(text('Gesperrt'), findsOneWidget);
      await show(t, a, sample.fixture(a, request: 91));
      expect(text('Offen: Angaben'), findsOneWidget);
      expect(t.takeException(), isNull);
    } finally { semantics.dispose(); }
  });

  testWidgets('ambiguous and foreign snapshots hide pins, changed scan rejects old fields, no automatic partial booking', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final a = sample.assignment();
    final fixture = sample.fixture(a);
    await show(t, a, fixture);
    await fill(t, '1');
    expect(text('Lokal prüfbereit'), findsOneWidget);
    final oldQty = t.widget<TextField>(field('quantity')).onChanged!;
    await enter(t, 'code', '${sample.barcode.code}X');
    expect(text('Kein freigegebener eindeutiger Testtreffer'), findsOneWidget);
    expect(text('Freie Testmenge'), findsNothing);
    expect(field('quantity'), findsNothing);
    await enter(t, 'code', sample.barcode.code);
    oldQty('1');
    await t.pumpAndSettle();
    expect(text('Offen: Angaben'), findsOneWidget);
    expect(t.widget<EditableText>(find.descendant(
      of: field('quantity'), matching: find.byType(EditableText))).controller.text, isEmpty);
    await fill(t, '1');
    await enter(t, 'code', 'X' * 97);
    expect(text('Ungültige Eingaben'), findsOneWidget);
    expect(text('Freie Testmenge'), findsNothing);
    await show(t, a, sample.fixture(a, ambiguous: true));
    await enter(t, 'code', sample.barcode.code);
    expect(text('Kein freigegebener eindeutiger Testtreffer'), findsOneWidget);
    expect(text('Freie Testmenge'), findsNothing);
    await show(t, a, sample.fixture(a, selected: sample.pin(a, warehouseBranch: 99)));
    await enter(t, 'code', sample.barcode.code);
    expect(text('Kein freigegebener eindeutiger Testtreffer'), findsOneWidget);
    await show(t, sample.assignment(revision: 3), fixture);
    expect(text('Gesperrt'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
  });

  testWidgets('fresh synthetic fixture required after background or revoke, QR stays text and separate permissions', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final a = sample.assignment(), fixture = sample.fixture(sample.assignment());
    await show(t, a, fixture);
    await fill(t, '1');
    final stale = t.widget<TextField>(field('quantity')).onChanged!;
    expect(text('Lokal prüfbereit'), findsOneWidget);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    await t.pumpAndSettle();
    expect(text('Gesperrt'), findsOneWidget);
    expect(text('Freie Testmenge'), findsNothing);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await show(t, a, fixture);
    expect(text('Gesperrt'), findsOneWidget);
    final qr = sample.fixture(a, request: 91, scan: sample.qr, shortage: false);
    await show(t, a, qr);
    stale('3');
    await t.pumpAndSettle();
    expect(text('Offen: Angaben'), findsOneWidget);
    await tap(t, find.text('QR-Code'));
    await enter(t, 'code', sample.qr.code);
    expect(text('Freie Testmenge'), findsOneWidget);
    expect(t.widget<OutlinedButton>(
      find.widgetWithText(OutlinedButton, 'Fehlmenge melden')).onPressed, isNull);
    await tap(t, find.text('Verbrauch prüfen'));
    await enter(t, 'quantity', '0.000001');
    await enter(t, 'unit', 'STK');
    await enter(t, 'reason', 'Test');
    expect(text('Lokal prüfbereit'), findsOneWidget);
    await show(t, a, sample.fixture(a, request: 92, assigned: false));
    expect(text('Gesperrt'), findsOneWidget);
    expect(find.byType(TextField), findsNothing);
    expect(text('Freie Testmenge'), findsNothing);
  });
  testWidgets('retired snapshot identities never reopen through null or another fixture; local reset is allowed', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final a = sample.assignment();
    final first = sample.fixture(a);
    await show(t, a, first);
    await fill(t, '1');
    await tap(t, find.text('Eingaben zurücksetzen'));
    expect(text('Offen: Angaben'), findsOneWidget);
    await fill(t, '1');
    expect(text('Lokal prüfbereit'), findsOneWidget);
    await show(t, a, null);
    expect(text('Gesperrt'), findsOneWidget);
    await show(t, a, first);
    expect(text('Gesperrt'), findsOneWidget);
    final second = sample.fixture(a, request: 91);
    await show(t, a, second);
    await fill(t, '1');
    expect(text('Lokal prüfbereit'), findsOneWidget);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    await t.pumpAndSettle();
    await show(t, a, null);
    // Even an unused object delivered while inactive cannot be considered fresh.
    final third = sample.fixture(a, request: 92);
    await show(t, a, third);
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await t.pumpAndSettle();
    expect(text('Gesperrt'), findsOneWidget);
    await show(t, a, null);
    await show(t, a, second);
    expect(text('Gesperrt'), findsOneWidget);
    await show(t, a, third);
    expect(text('Gesperrt'), findsOneWidget);
    await show(t, a, sample.fixture(a, request: 93));
    expect(text('Offen: Angaben'), findsOneWidget);
    expect(text('Freie Testmenge'), findsNothing);
  });

  testWidgets('old code, action and enabled confirm callbacks cannot act on newer input epochs', (t) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final a = sample.assignment();
    await show(t, a, sample.fixture(a));
    final oldCode = t.widget<TextField>(field('code')).onChanged!;
    await tap(t, find.text('QR-Code'));
    await tap(t, find.text('Barcode'));
    oldCode(sample.barcode.code);
    await t.pumpAndSettle();
    expect(text('Freie Testmenge'), findsNothing);
    expect(text('Offen: Angaben'), findsOneWidget);
    await enter(t, 'code', sample.barcode.code);
    final oldAction = t.widget<OutlinedButton>(
      find.widgetWithText(OutlinedButton, 'Verbrauch prüfen')).onPressed!;
    await enter(t, 'code', '${sample.barcode.code}X');
    await enter(t, 'code', sample.barcode.code);
    oldAction();
    await t.pumpAndSettle();
    await enter(t, 'quantity', '1');
    await enter(t, 'unit', 'STK');
    await enter(t, 'reason', 'Test');
    expect(text('Offen: Angaben'), findsOneWidget);
    await tap(t, find.text('Verbrauch prüfen'));
    expect(text('Lokal prüfbereit'), findsOneWidget);
    final confirm = find.widgetWithText(OutlinedButton, 'Absicht lokal bestätigen');
    final oldConfirm = t.widget<OutlinedButton>(confirm).onPressed!;
    await enter(t, 'quantity', '2');
    expect(text('Lokal prüfbereit'), findsOneWidget);
    oldConfirm();
    await t.pumpAndSettle();
    expect(text('Lokal prüfbereit'), findsOneWidget);
    expect(text('Offene Verbrauchsabsicht'), findsNothing);
    await tap(t, confirm);
    expect(text('Offene Verbrauchsabsicht: 2 STK'), findsOneWidget);
  });

}
