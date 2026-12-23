import 'package:craftos_mobile/checklists/checklist_preview.dart';
import 'package:craftos_mobile/checklists/checklist_preview_page.dart';
import 'package:craftos_mobile/design_system.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'checklist_preview_test.dart' as fixture;

Finder option(int field, String label) =>
    find.byKey(ValueKey('${fixture.id(field)}:$label'));
Finder input(int field) => find.byKey(ValueKey(fixture.id(field)));
Finder status(String phrase) => find.textContaining(phrase);

Future<void> show(
  WidgetTester tester,
  ChecklistDefinition definition,
  ChecklistAccessSnapshot? access,
) async {
  await tester.pumpWidget(
    MaterialApp(
      theme: CraftDesign.theme(Brightness.light),
      builder: (context, child) => MediaQuery(
        data: MediaQuery.of(context)
            .copyWith(textScaler: const TextScaler.linear(1.5)),
        child: child!,
      ),
      home: ChecklistPreviewPage(definition: definition, access: access),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> tap(WidgetTester tester, Finder target) async {
  await Scrollable.ensureVisible(tester.element(target), alignment: 0.5);
  await tester.pumpAndSettle();
  expect(target.hitTestable(), findsOneWidget);
  await tester.tap(target);
  await tester.pumpAndSettle();
}

Future<void> complete(WidgetTester tester) async {
  await tap(tester, option(14, 'Ja'));
  await tap(tester, option(15, 'Nein'));
  await tester.ensureVisible(input(16));
  await tester.enterText(input(16), '0');
  await tester.pumpAndSettle();
}

void main() {
  testWidgets(
    'small touch view distinguishes false, zero, missing, invalid and provisional',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      final semantics = tester.ensureSemantics();
      try {
        tester.binding.handleAppLifecycleStateChanged(
          AppLifecycleState.resumed,
        );
        final d = fixture.definition();
        await show(tester, d, fixture.access(d));
        expect(status('Offen: Angaben'), findsOneWidget);
        expect(find.text('Montage'), findsOneWidget);
        await complete(tester);
        expect(
          status('Lokal prüfbereit. Keine serverseitige Abnahme.'),
          findsOneWidget,
        );
        await tester.ensureVisible(option(15, 'Nein'));
        await tester.pumpAndSettle();
        expect(
          tester.getSemantics(find.bySemanticsLabel('Undicht (Pflicht): Nein')),
          isSemantics(isButton: true, isSelected: true, hasTapAction: true),
        );
        await tester.ensureVisible(option(14, 'Nein'));
        final label = find.descendant(
          of: option(14, 'Nein'),
          matching: find.text('Nein'),
        );
        final focus = Focus.of(tester.element(label));
        focus.requestFocus();
        await tester.pumpAndSettle();
        expect(focus.hasPrimaryFocus, isTrue);
        await tester.sendKeyEvent(LogicalKeyboardKey.enter);
        await tester.pumpAndSettle();
        expect(status('Offen: Angaben'), findsOneWidget);
        await tap(tester, option(14, 'Ja'));
        await tester.ensureVisible(input(16));
        await tester.enterText(input(16), '1e3');
        await tester.pumpAndSettle();
        expect(status('Ungültige Eingaben'), findsOneWidget);
        await tester.enterText(input(16), '0');
        await tester.pumpAndSettle();
        expect(status('Lokal prüfbereit'), findsOneWidget);
        await tester.enterText(input(16), '1' * 40);
        await tester.pumpAndSettle();
        expect(status('Zu lange Eingabe verworfen'), findsOneWidget);
        expect(status('Ungültige Eingaben'), findsOneWidget);
        expect(status('Lokal prüfbereit'), findsNothing);
        await tester.enterText(input(16), '1');
        await tester.pumpAndSettle();
        expect(status('Lokal prüfbereit'), findsOneWidget);
        await tap(tester, find.text('Eingaben zurücksetzen'));
        expect(status('Offen: Angaben'), findsOneWidget);
        expect(
          tester
              .widget<EditableText>(
                find.descendant(
                  of: input(16),
                  matching: find.byType(EditableText),
                ),
              )
              .controller
              .text,
          isEmpty,
        );
        expect(tester.takeException(), isNull);
      } finally {
        semantics.dispose();
      }
    },
  );

  testWidgets(
    'revoked or changed authorization erases input and hides foreign context',
    (tester) async {
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition(kind: ChecklistKind.maintenance);
      final access = fixture.access(d);
      await show(tester, d, access);
      await complete(tester);
      expect(status('Lokal prüfbereit'), findsOneWidget);
      final staleTap = tester
          .widget<OutlinedButton>(option(14, 'Ja'))
          .onPressed!;
      final changed = fixture.definition(sheetVersion: 2);
      await show(tester, changed, access);
      expect(status('Gesperrt'), findsOneWidget);
      expect(find.text('Montage'), findsNothing);
      expect(find.textContaining('Listenstand 1'), findsNothing);
      expect(input(16), findsNothing);
      expect(option(15, 'Nein'), findsNothing);
      await show(tester, changed, fixture.access(changed));
      staleTap();
      await tester.pumpAndSettle();
      await tap(tester, option(15, 'Nein'));
      await tester.ensureVisible(input(16));
      await tester.enterText(input(16), '0');
      await tester.pumpAndSettle();
      expect(status('Offen: Angaben'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsNothing);
      await complete(tester);
      await show(tester, changed, fixture.access(changed, released: false));
      expect(status('Gesperrt'), findsOneWidget);
      expect(find.byType(TextField), findsNothing);
    },
  );

  testWidgets(
    'background discards drafts; resumed stale snapshot stays blocked',
    (tester) async {
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition(kind: ChecklistKind.inspection);
      final access = fixture.access(d);
      await show(tester, d, access);
      await complete(tester);
      expect(status('Lokal prüfbereit'), findsOneWidget);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pumpAndSettle();
      expect(status('Gesperrt'), findsOneWidget);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpAndSettle();
      expect(status('Gesperrt'), findsOneWidget);
      await show(tester, d, access);
      expect(status('Gesperrt'), findsOneWidget);
      await show(tester, d, fixture.access(d));
      expect(status('Offen: Angaben'), findsOneWidget);
      expect(status('Lokal prüfbereit'), findsNothing);
    },
  );
}
