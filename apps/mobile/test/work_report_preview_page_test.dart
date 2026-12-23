import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/reports/work_report_preview.dart';
import 'package:craftos_mobile/reports/work_report_preview_page.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'work_report_preview_test.dart' as fixture;

Finder input(ReportInput field) => find.byKey(ValueKey(field));
Finder status(String phrase) => find.textContaining(phrase);
Future<void> show(
  WidgetTester t,
  ReportDefinition d,
  ReportAccessSnapshot? a,
) async {
  await t.pumpWidget(
    MaterialApp(
      theme: CraftDesign.theme(Brightness.light),
      builder: (context, child) => MediaQuery(
        data: MediaQuery.of(context)
            .copyWith(textScaler: const TextScaler.linear(1.5)),
        child: child!,
      ),
      home: WorkReportPreviewPage(definition: d, access: a),
    ),
  );
  await t.pumpAndSettle();
}

Future<void> tap(WidgetTester t, Finder f) async {
  await t.ensureVisible(f);
  await t.pumpAndSettle();
  expect(f.hitTestable(), findsOneWidget);
  await t.tap(f);
  await t.pumpAndSettle();
}

Future<void> enter(WidgetTester t, ReportInput field, String value) async {
  await t.ensureVisible(input(field));
  await t.enterText(input(field), value);
  await t.pumpAndSettle();
}

Future<void> ready(WidgetTester t) async {
  await enter(t, ReportInput.work, 'Heizung geprüft');
  await enter(t, ReportInput.result, 'Anlage läuft');
  await tap(t, find.text('Keine offenen Punkte'));
}

void main() {
  testWidgets(
    'small touch view explicit findings, keyboard, semantics, oversized input and reset',
    (t) async {
      t.view.physicalSize = const Size(390, 844);
      t.view.devicePixelRatio = 1;
      addTearDown(t.view.resetPhysicalSize);
      addTearDown(t.view.resetDevicePixelRatio);
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final sem = t.ensureSemantics();
      try {
        final d = fixture.definition();
        await show(t, d, fixture.access(d));
        expect(status('Offen: Angaben'), findsOneWidget);
        await ready(t);
        expect(status('Lokal prüfbereit'), findsOneWidget);
        final selected = find.bySemanticsLabel('Keine offenen Punkte');
        await t.ensureVisible(selected);
        await t.pumpAndSettle();
        expect(
          t.getSemantics(selected),
          isSemantics(isButton: true, isSelected: true, hasTapAction: true),
        );
        final other = find.text('Offene Punkte angeben');
        await t.ensureVisible(other);
        final focus = Focus.of(t.element(other));
        focus.requestFocus();
        await t.pumpAndSettle();
        expect(focus.hasPrimaryFocus, isTrue);
        await t.sendKeyEvent(LogicalKeyboardKey.enter);
        await t.pumpAndSettle();
        expect(status('Offen: Angaben'), findsOneWidget);
        await enter(t, ReportInput.findings, 'Druck prüfen\nDichtung tauschen');
        expect(status('Lokal prüfbereit'), findsOneWidget);
        await enter(t, ReportInput.findings, 'Punkt\n\nPunkt');
        expect(status('Ungültige Eingaben'), findsOneWidget);
        await enter(t, ReportInput.findings, 'Druck prüfen');
        expect(status('Lokal prüfbereit'), findsOneWidget);
        await enter(t, ReportInput.work, 'x' * 4097);
        expect(status('Zu lange Eingabe verworfen'), findsOneWidget);
        expect(status('Ungültige Eingaben'), findsOneWidget);
        expect(status('Lokal prüfbereit'), findsNothing);
        await enter(t, ReportInput.work, 'neu');
        expect(status('Lokal prüfbereit'), findsOneWidget);
        await tap(t, find.text('Eingaben zurücksetzen'));
        expect(status('Offen: Angaben'), findsOneWidget);
        expect(input(ReportInput.findings), findsNothing);
        expect(
          t
              .widget<EditableText>(
                find.descendant(
                  of: input(ReportInput.work),
                  matching: find.byType(EditableText),
                ),
              )
              .controller
              .text,
          isEmpty,
        );
        expect(t.takeException(), isNull);
      } finally {
        sem.dispose();
      }
    },
  );
  testWidgets(
    'revoked or changed evidence hides report, clears draft and rejects stale callback',
    (t) async {
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition();
      final a = fixture.access(d);
      await show(t, d, a);
      await ready(t);
      expect(status('Lokal prüfbereit'), findsOneWidget);
      final stale = t.widget<TextField>(input(ReportInput.work)).onChanged!;
      final next = fixture.definition(
        photoRevision: 2,
        checklistRevision: 2,
        reportRevision: 1,
      );
      await show(t, next, a);
      expect(status('Gesperrt'), findsOneWidget);
      expect(find.byType(TextField), findsNothing);
      expect(status('Revisionsgebundene Belege'), findsNothing);
      await show(t, next, fixture.access(next));
      stale('Alter Bericht');
      await t.pumpAndSettle();
      await enter(t, ReportInput.result, 'Ergebnis neu');
      await tap(t, find.text('Keine offenen Punkte'));
      expect(status('Offen: Angaben'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsNothing);
      await ready(t);
      await show(t, next, fixture.access(next, completed: false));
      expect(status('Gesperrt'), findsOneWidget);
      expect(find.byType(TextField), findsNothing);
    },
  );
  testWidgets(
    'background requires fresh current authorization and discards prior draft',
    (t) async {
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition();
      final a = fixture.access(d);
      await show(t, d, a);
      await ready(t);
      expect(status('Lokal prüfbereit'), findsOneWidget);
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await t.pumpAndSettle();
      expect(status('Gesperrt'), findsOneWidget);
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await show(t, d, a);
      expect(status('Gesperrt'), findsOneWidget);
      await show(t, d, fixture.access(d));
      expect(status('Offen: Angaben'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsNothing);
    },
  );
}
