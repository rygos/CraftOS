import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/measurement/synthetic_reading_preview.dart';
import 'package:flutter/gestures.dart' show kDoubleTapTimeout;
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

const laser = 'Simulation · Bluetooth-Laser';
const lidar = 'Simulation · LiDAR';
const ar = 'Simulation · AR';
const confirm = 'Im Testentwurf bestätigen';
const accepted = 'Im Testentwurf bestätigt';
const review = 'Vor Bestätigung prüfen';
const conflict = 'Zweite Antwort mit anderer Schreibweise';
const withdraw = 'Testfreigabe entziehen';

Finder button(String label) => find.widgetWithText(OutlinedButton, label);

Future<void> show(WidgetTester tester) async {
  await tester.pumpWidget(
    MaterialApp(
      theme: CraftDesign.theme(Brightness.light),
      home: SyntheticReadingPreview(key: UniqueKey()),
    ),
  );
  await tester.pumpAndSettle();
  expect(
    find.textContaining('Keine Speicherung oder Übertragung'),
    findsOneWidget,
  );
  expect(find.textContaining(accepted), findsNothing);
  expect(button(confirm), findsNothing);
}

Future<void> tap(WidgetTester tester, String label) async {
  final target = button(label);
  await Scrollable.ensureVisible(tester.element(target), alignment: 0.5);
  await tester.pumpAndSettle();
  expect(target.hitTestable(), findsOneWidget);
  expect(tester.getSize(target).shortestSide, greaterThanOrEqualTo(48));
  await tester.tap(target);
  await tester.pump();
  await tester.pump(kDoubleTapTimeout);
  await tester.pumpAndSettle();
}

void expectReading(WidgetTester tester, String status, String value) {
  final label = '$status\n$value';
  expect(find.text(label), findsOneWidget);
  expect(
    tester.getSemantics(find.bySemanticsLabel(label)),
    isSemantics(isLiveRegion: true, label: label),
  );
}

void main() {
  testWidgets(
    'touch reviews origin and original unit before local acceptance',
    (tester) async {
      for (final (source, value) in [
        (laser, '$laser · 1 m\nOriginalwert 1.000 m'),
        (lidar, '$lidar · 245,5 cm\nOriginalwert 245,5 cm'),
        (ar, '$ar · 960 mm\nOriginalwert 960 mm'),
      ]) {
        await show(tester);
        await tap(tester, source);
        expectReading(tester, review, value);
        expect(find.textContaining(accepted), findsNothing);
        expect(
          tester.getSemantics(find.bySemanticsLabel(confirm)),
          isSemantics(isButton: true, hasTapAction: true),
        );
        final duplicate = tester
            .widget<OutlinedButton>(button(confirm))
            .onPressed!;
        await tap(tester, confirm);
        duplicate();
        await tester.pumpAndSettle();
        expectReading(tester, accepted, value);
        expect(find.byType(OutlinedButton), findsNothing);
        expect(find.byType(TextField), findsNothing);
      }
      await show(tester);
      expect(
        tester.widget<TextField>(find.byType(TextField)).controller!.text,
        isEmpty,
      );
    },
  );

  testWidgets(
    'cancellation, conflicting spelling and stale actions cannot confirm',
    (tester) async {
      await show(tester);
      await tap(tester, laser);
      final staleConfirm = tester
          .widget<OutlinedButton>(button(confirm))
          .onPressed!;
      final staleReply = tester
          .widget<OutlinedButton>(button(conflict))
          .onPressed!;
      await tap(tester, 'Abbrechen');
      expect(find.text('Abgebrochen. Kein Wert bestätigt.'), findsOneWidget);
      expect(button(confirm), findsNothing);
      await tap(tester, laser);
      staleConfirm();
      staleReply();
      await tester.pumpAndSettle();
      expect(find.textContaining(review), findsOneWidget);
      expect(find.textContaining(accepted), findsNothing);
      final old = tester.widget<OutlinedButton>(button(confirm)).onPressed!;
      await tap(tester, conflict);
      old();
      await tester.pumpAndSettle();
      expect(
        find.text('Antworten widersprechen sich. Kein Wert bestätigt.'),
        findsOneWidget,
      );
      expect(button(confirm), findsNothing);
      expect(find.textContaining(accepted), findsNothing);
      expect(find.textContaining('Originalwert'), findsNothing);
      expect(
        tester.widget<TextField>(find.byType(TextField)).controller!.text,
        isEmpty,
      );
    },
  );

  testWidgets(
    'withdrawal leaves only explicit manual entry at 320 px and 200% text',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(320, 480));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      await show(tester);
      await tap(tester, lidar);
      final old = tester.widget<OutlinedButton>(button(confirm)).onPressed!;
      await tap(tester, withdraw);
      old();
      await tester.pumpAndSettle();
      expect(
        find.text('Testfreigabe entzogen. Kein Wert bestätigt.'),
        findsOneWidget,
      );
      expect(find.textContaining(accepted), findsNothing);
      expect(find.textContaining('Simulation'), findsNothing);
      final field = find.byType(TextField);
      expect(tester.widget<TextField>(field).controller!.text, isEmpty);
      await tester.enterText(field, '1.000,1');
      await tap(tester, 'Eingabe prüfen');
      expect(find.textContaining('Nachkommastellen'), findsOneWidget);
      expect(button(confirm), findsNothing);
      await tester.enterText(field, '0.001');
      await tap(tester, 'Eingabe prüfen');
      const value = 'Manuelle Eingabe · 0,001 m\nOriginalwert 0.001 m';
      expect(find.text('$review\n$value'), findsOneWidget);
      expect(find.textContaining(accepted), findsNothing);
      await tap(tester, confirm);
      expect(find.text('$accepted\n$value'), findsOneWidget);
      expect(find.textContaining('Simulation'), findsNothing);
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets('a second tap at the source cannot confirm the new preview', (
    tester,
  ) async {
    for (final source in [laser, lidar, ar]) {
      await show(tester);
      final point = tester.getCenter(button(source));
      await tester.tapAt(point);
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 80));
      expect(find.textContaining(review), findsOneWidget);
      await tester.tapAt(point);
      await tester.pump(kDoubleTapTimeout);
      await tester.pumpAndSettle();
      expect(find.textContaining(accepted), findsNothing, reason: source);
      expect(find.textContaining(review), findsOneWidget, reason: source);
      await tap(tester, confirm);
      expect(find.textContaining(accepted), findsOneWidget);
    }
  });

  testWidgets('keyboard requires a distinct confirmation action', (
    tester,
  ) async {
    await show(tester);
    Future<void> key(LogicalKeyboardKey key) async {
      await tester.sendKeyEvent(key);
      await tester.pumpAndSettle();
    }

    await key(LogicalKeyboardKey.tab);
    await key(LogicalKeyboardKey.enter);
    expect(find.textContaining('$review\n$laser'), findsOneWidget);
    await key(LogicalKeyboardKey.tab); // Cancel
    await key(LogicalKeyboardKey.tab); // Confirm
    expect(find.textContaining(accepted), findsNothing);
    await key(LogicalKeyboardKey.space);
    expect(find.textContaining('$accepted\n$laser'), findsOneWidget);
  });
}
