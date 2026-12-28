import 'package:craftos_mobile/checklists/checklist_preview.dart';
import 'package:craftos_mobile/checklists/checklist_preview_page.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'checklist_preview_page_test.dart' as harness;
import 'checklist_preview_test.dart' as fixture;
import 'checklist_review_test.dart' as review;

Finder summary(String text) => find.text(text);

void main() {
  testWidgets('inline checklist diagnoses and required progress remain only a local preview', (tester) async {
    tester.view.physicalSize = const Size(390, 844);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final d = fixture.definition(fields: [
      ...fixture.definition().fields,
      review.optionalStep(),
    ]);
    await harness.show(tester, d, fixture.access(d));
    expect(summary('0 von 3 Pflichtangaben gültig'), findsOneWidget);
    expect(summary('Pflichtangabe fehlt'), findsNWidgets(3));
    expect(summary('Optional nicht ausgefüllt'), findsNWidgets(2));
    await harness.complete(tester);
    expect(summary('3 von 3 Pflichtangaben gültig'), findsOneWidget);
    expect(summary('Angabe gültig'), findsNWidgets(3));
    expect(harness.status('Lokal prüfbereit. Keine serverseitige Abnahme.'), findsOneWidget);
    await harness.tap(tester, harness.option(22, 'Nein'));
    expect(summary('3 von 3 Pflichtangaben gültig'), findsOneWidget);
    expect(summary('Ausdrücklich offene Schritte: 1 · Ungültige Angaben: 0'), findsOneWidget);
    expect(summary('Schritt offen'), findsOneWidget);
    expect(harness.status('Lokal prüfbereit'), findsNothing);
    await harness.tap(tester, harness.option(22, 'Offen'));
    await tester.ensureVisible(harness.input(16));
    await tester.enterText(harness.input(16), '1e3');
    await tester.pumpAndSettle();
    expect(summary('2 von 3 Pflichtangaben gültig'), findsOneWidget);
    expect(summary('Ungültige Eingabe'), findsOneWidget);
    expect(summary('Zahlenformat oder zulässigen Bereich prüfen.'), findsOneWidget);
    await tester.enterText(harness.input(16), '0');
    await tester.pumpAndSettle();
    await tester.ensureVisible(harness.input(17));
    await tester.enterText(harness.input(17), ' ' * 3);
    await tester.pumpAndSettle();
    expect(summary('3 von 3 Pflichtangaben gültig'), findsOneWidget);
    expect(summary('Ausdrücklich offene Schritte: 0 · Ungültige Angaben: 1'), findsOneWidget);
    expect(summary('Textformat oder Länge prüfen.'), findsOneWidget);
    expect(harness.status('Lokal prüfbereit'), findsNothing);
    await harness.tap(tester, summary('Eingaben zurücksetzen'));
    expect(summary('0 von 3 Pflichtangaben gültig'), findsOneWidget);
    expect(summary('Ausdrücklich offene Schritte: 0 · Ungültige Angaben: 0'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('exact edit semantics and counts disappear on revoked or replaced binding', (tester) async {
    final semantics = tester.ensureSemantics();
    try {
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition();
      final a = fixture.access(d);
      await harness.show(tester, d, a);
      await harness.complete(tester);
      await tester.ensureVisible(harness.input(16));
      await tester.enterText(harness.input(16), '0,5');
      await tester.pumpAndSettle();
      final field = find.bySemanticsIdentifier('craftos.checklist.field.2');
      expect(field, findsOneWidget);
      final data = tester.getSemantics(field).getSemanticsData();
      expect(data.value, '0,5');
      expect(data.label, contains('Messwert (Pflicht)'));
      expect(RegExp(r'Messwert \(Pflicht\)').allMatches(data.label), hasLength(1));
      await tester.ensureVisible(harness.input(17));
      await tester.pumpAndSettle();
      expect(
        find.bySemanticsIdentifier('craftos.checklist.field.3'),
        findsOneWidget,
      );
      final stale = tester.widget<TextField>(harness.input(16)).onChanged!;
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pumpAndSettle();
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpAndSettle();
      void blocked() {
        expect(harness.status('Gesperrt'), findsOneWidget);
        expect(find.textContaining('Pflichtangaben gültig'), findsNothing);
        expect(find.textContaining('Ungültige Angaben:'), findsNothing);
        expect(find.text('Montage'), findsNothing);
        expect(find.byType(TextField), findsNothing);
        expect(find.bySemanticsIdentifier('craftos.checklist.field.2'), findsNothing);
      }
      blocked();
      await harness.show(tester, d, a);
      stale('2');
      await tester.pumpAndSettle();
      blocked();
      await harness.show(tester, d, fixture.access(d));
      expect(summary('0 von 3 Pflichtangaben gültig'), findsOneWidget);
      stale('2');
      await tester.pumpAndSettle();
      expect(summary('0 von 3 Pflichtangaben gültig'), findsOneWidget);
      final replacement = fixture.definition();
      await harness.show(tester, replacement, a);
      blocked();
      await harness.show(tester, replacement, fixture.access(replacement, released: false));
      blocked();
      await tester.pumpWidget(const SizedBox.shrink());
      await tester.pumpAndSettle();
      stale('3');
      expect(tester.takeException(), isNull);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('hundred fields at 320 px 200 percent text keep exact last edit identity', (tester) async {
    tester.view.physicalSize = const Size(320, 480);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    final semantics = tester.ensureSemantics();
    try {
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition(fields: List.generate(100, (index) => (
        id: fixture.id(100 + index),
        title: 'Messwert ${index + 1}',
        kind: ChecklistFieldKind.number,
        required: true,
      )));
      await tester.pumpWidget(MaterialApp(
        theme: CraftDesign.theme(Brightness.light),
        builder: (context, child) => MediaQuery(
          data: MediaQuery.of(context).copyWith(textScaler: const TextScaler.linear(2)),
          child: child!,
        ),
        home: ChecklistPreviewPage(definition: d, access: fixture.access(d)),
      ));
      await tester.pumpAndSettle();
      expect(summary('0 von 100 Pflichtangaben gültig'), findsOneWidget);
      expect(find.byType(TextField), findsNWidgets(100));
      final last = harness.input(199);
      await tester.ensureVisible(last);
      await tester.enterText(last, '0');
      await tester.pumpAndSettle();
      final target = find.bySemanticsIdentifier('craftos.checklist.field.99');
      expect(target, findsOneWidget);
      final data = tester.getSemantics(target).getSemanticsData();
      expect(data.label, contains('Messwert 100 (Pflicht)'));
      expect(data.value, '0');
      expect(summary('1 von 100 Pflichtangaben gültig'), findsOneWidget);
      expect(harness.status('Lokal prüfbereit'), findsNothing);
      expect(tester.takeException(), isNull);
    } finally {
      semantics.dispose();
    }
  });
}
