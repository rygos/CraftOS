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
  ReportAccessSnapshot? a, {
  double scale = 1.5,
  Brightness brightness = Brightness.light,
}) async {
  await t.pumpWidget(
    MaterialApp(
      theme: CraftDesign.theme(brightness),
      builder: (context, child) => MediaQuery(
        data: MediaQuery.of(context)
            .copyWith(textScaler: TextScaler.linear(scale)),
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
    'a byte overflow and invalid finding name the field or line until corrected',
    (t) async {
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition(reportRevision: 7);
      final head = d.head;
      await show(t, d, fixture.access(d));
      await ready(t);
      expect(
        status('nichts gespeichert, synchronisiert oder bestätigt'),
        findsOneWidget,
      );
      await enter(t, ReportInput.result, 'ä' * 2049);
      expect(status('Ungültige Eingaben'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsNothing);
      expect(status('4098 UTF-8-Bytes, erlaubt sind 4096'), findsOneWidget);
      expect(status('2049/4096'), findsNothing);
      expect(status('2 von 3 Pflichtangaben gültig'), findsOneWidget);
      await enter(t, ReportInput.result, 'ä' * 2048);
      expect(status('4096 von 4096 UTF-8-Bytes'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsOneWidget);
      await tap(t, find.text('Offene Punkte angeben'));
      expect(status('2 von 3 Pflichtangaben gültig'), findsOneWidget);
      await enter(t, ReportInput.findings, 'Prüfen\n  \nTauschen');
      expect(status('Zeile 2 ist leer'), findsOneWidget);
      await enter(t, ReportInput.findings, 'Prüfen\n${'ä' * 257}');
      expect(status('Zeile 2 ist zu lang'), findsOneWidget);
      expect(status('Zeile 2 ist leer'), findsNothing);
      await enter(t, ReportInput.findings, 'Prüfen\nTauschen');
      expect(status('Lokal prüfbereit'), findsOneWidget);
      expect(status('3 von 3 Pflichtangaben gültig'), findsOneWidget);
      expect(status('Zeile 2 ist zu lang'), findsNothing);
      expect(status('Berichtsstand 7'), findsOneWidget);
      expect(status('Dieser Stand bleibt unverändert'), findsOneWidget);
      expect(d.head, head);
      expect(d.media.single, fixture.photo());
      expect(d.checklists.single, fixture.checklist(d.assignment.scope));
      expect(t.takeException(), isNull);
    },
  );

  testWidgets(
    'complete inputs cannot stand in for missing mandatory evidence',
    (t) async {
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition(noEvidence: true);
      final pin = fixture.checklist(d.assignment.scope);
      final a = fixture.access(
        d,
        checklists: [
          (
            assignment: d.assignment,
            pin: pin,
            mayRead: true,
            completionVerified: true,
          ),
        ],
        requiredChecklists: [pin],
      );
      await show(t, d, a);
      await ready(t);
      expect(status('3 von 3 Pflichtangaben gültig'), findsOneWidget);
      expect(status('Pflichtbelege fehlen'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsNothing);
      expect(status(pin.listId), findsNothing);
      expect(status(pin.digest), findsNothing);
      await show(t, d, null);
      expect(status('Gesperrt'), findsOneWidget);
      expect(status('Pflichtangaben'), findsNothing);
      expect(status('Pflichtbelege'), findsNothing);
      expect(status('UTF-8-Bytes'), findsNothing);
      expect(find.byType(TextField), findsNothing);
    },
  );

  testWidgets(
    'narrow dark form exposes the focused error and progress at double text size',
    (t) async {
      t.view.physicalSize = const Size(320, 640);
      t.view.devicePixelRatio = 1;
      addTearDown(t.view.resetPhysicalSize);
      addTearDown(t.view.resetDevicePixelRatio);
      addTearDown(t.view.resetViewInsets);
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final semantics = t.ensureSemantics();
      try {
        final d = fixture.definition();
        await show(
          t,
          d,
          fixture.access(d),
          scale: 2,
          brightness: Brightness.dark,
        );
        await enter(t, ReportInput.work, 'Heizung geprüft');
        t.view.viewInsets = const FakeViewPadding(bottom: 240);
        await t.pumpAndSettle();
        await t.sendKeyEvent(LogicalKeyboardKey.tab);
        await t.pumpAndSettle();
        final result = find.bySemanticsIdentifier('craftos.report.result');
        expect(
          t.getSemantics(result),
          isSemantics(
            isTextField: true,
            isFocused: true,
            hasSetTextAction: true,
            label: 'Ergebnis (Pflicht)',
          ),
        );
        await enter(t, ReportInput.result, '   ');
        const error = 'Bitte Text eingeben. Leerzeichen allein reichen nicht.';
        await t.ensureVisible(find.text(error));
        await t.pumpAndSettle();
        expect(t.getTopLeft(find.text(error)).dy, greaterThanOrEqualTo(0));
        expect(t.getBottomLeft(find.text(error)).dy, lessThanOrEqualTo(400));
        final invalid = t.getSemantics(result).getSemanticsData();
        expect(invalid.label, contains('Ergebnis (Pflicht)'));
        expect(
          invalid.label.contains(error) ||
              invalid.hint.contains(error) ||
              find
                  .bySemanticsLabel(RegExp(RegExp.escape(error)))
                  .evaluate()
                  .isNotEmpty,
          isTrue,
        );
        await enter(t, ReportInput.result, 'Anlage läuft');
        expect(status(error), findsNothing);
        expect(
          t.getSemantics(result),
          isSemantics(
            isTextField: true,
            isFocused: true,
            value: 'Anlage läuft',
            hasSetSelectionAction: true,
          ),
        );
        t.view.resetViewInsets();
        await t.pumpAndSettle();
        await tap(t, find.text('Keine offenen Punkte'));
        await t.ensureVisible(status('Lokal prüfbereit'));
        await t.pumpAndSettle();
        expect(
          t.getSemantics(
            find.bySemanticsLabel(RegExp('3 von 3 Pflichtangaben gültig')),
          ),
          isSemantics(isLiveRegion: true),
        );
        expect(t.takeException(), isNull);
      } finally {
        semantics.dispose();
      }
    },
  );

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
        expect(status('0 von 3 Pflichtangaben gültig'), findsOneWidget);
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
        expect(
          status('Mindestens eine Feststellung eintragen'),
          findsOneWidget,
        );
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
        expect(status('0 von 3 Pflichtangaben gültig'), findsOneWidget);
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
      expect(status('Ausgeführte Arbeit beschreiben'), findsOneWidget);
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
      expect(status('0 von 3 Pflichtangaben gültig'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsNothing);
    },
  );
}
