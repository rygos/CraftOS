import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/signatures/synthetic_signature.dart';
import 'package:craftos_mobile/signatures/synthetic_signature_page.dart';
import 'package:flutter/gestures.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'synthetic_signature_test.dart' as fixture;

Finder canvas() => find.byKey(const ValueKey('synthetic-signature-canvas'));
Finder status(String phrase) => find.textContaining(phrase);
Future<void> show(
  WidgetTester t,
  SyntheticSignatureDefinition d,
  SyntheticSignatureAccess? a,
) async {
  await t.pumpWidget(
    MaterialApp(
      theme: CraftDesign.theme(Brightness.light),
      builder: (context, child) => MediaQuery(
        data: MediaQuery.of(context)
            .copyWith(textScaler: const TextScaler.linear(1.5)),
        child: child!,
      ),
      home: SyntheticSignaturePage(definition: d, access: a),
    ),
  );
  await t.pumpAndSettle();
}

Future<void> tap(WidgetTester t, String label) async {
  final f = find.text(label);
  await t.ensureVisible(f);
  await t.pumpAndSettle();
  expect(f.hitTestable(), findsOneWidget);
  await t.tap(f);
  await t.pumpAndSettle();
}

Future<TestGesture> start(WidgetTester t) async {
  await t.ensureVisible(canvas());
  await t.pumpAndSettle();
  return t.startGesture(t.getCenter(canvas()) - const Offset(30, 20));
}

Future<void> draw(WidgetTester t) async {
  final g = await start(t);
  await t.pump();
  await g.moveBy(const Offset(20, -15));
  await t.pump();
  await g.moveBy(const Offset(35, 25));
  await t.pump();
  await g.up();
  await t.pumpAndSettle();
}

Future<void> ready(WidgetTester t) async {
  await tap(t, 'Test-Kundenrolle');
  await draw(t);
  await tap(t, 'Nur Test-Vorschau bestätigen');
}

void main() {
  testWidgets(
    'small synthetic touch canvas, explicit role and keyboard confirmation, invalid retry and cancel',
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
        expect(status('Offen: Testrolle'), findsOneWidget);
        expect(
          t
              .widget<OutlinedButton>(
                find.widgetWithText(
                  OutlinedButton,
                  'Nur Test-Vorschau bestätigen',
                ),
              )
              .onPressed,
          isNull,
        );
        await tap(t, 'Test-Kundenrolle');
        await draw(t);
        expect(status('Erfasste Teststriche: 1'), findsOneWidget);
        expect(status('Offen: Test-Vorschau'), findsOneWidget);
        final chosen = find.bySemanticsLabel('Test-Kundenrolle');
        await t.ensureVisible(chosen);
        await t.pumpAndSettle();
        expect(
          t.getSemantics(chosen),
          isSemantics(isButton: true, isSelected: true, hasTapAction: true),
        );
        final action = find.text('Nur Test-Vorschau bestätigen');
        await t.ensureVisible(action);
        final focus = Focus.of(t.element(action));
        focus.requestFocus();
        await t.pumpAndSettle();
        expect(focus.hasPrimaryFocus, isTrue);
        await t.sendKeyEvent(LogicalKeyboardKey.enter);
        await t.pumpAndSettle();
        expect(status('Nur lokal prüfbereit'), findsOneWidget);
        final g = await start(t);
        await t.pump();
        expect(status('Nur lokal prüfbereit'), findsNothing);
        await g.cancel();
        await t.pumpAndSettle();
        expect(status('Ungültiger oder abgebrochener Strich'), findsOneWidget);
        await tap(t, 'Zeichnung erneut versuchen');
        expect(status('Erfasste Teststriche: 0'), findsOneWidget);
        expect(status('Offen: Testrolle'), findsOneWidget);
        await draw(t);
        await tap(t, 'Nur Test-Vorschau bestätigen');
        expect(status('Nur lokal prüfbereit'), findsOneWidget);
        await tap(t, 'Zeichnung löschen');
        expect(status('Erfasste Teststriche: 0'), findsOneWidget);
        expect(status('Nur lokal prüfbereit'), findsNothing);
        await tap(t, 'Vorschau abbrechen');
        expect(status('Abgebrochen'), findsOneWidget);
        expect(canvas(), findsNothing);
        await tap(t, 'Neue Vorschau starten');
        expect(canvas(), findsOneWidget);
        expect(status('Erfasste Teststriche: 0'), findsOneWidget);
        expect(t.takeException(), isNull);
      } finally {
        sem.dispose();
      }
    },
  );
  testWidgets('out-of-canvas or simultaneous pointer rejects whole stroke', (
    t,
  ) async {
    t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    final d = fixture.definition();
    await show(t, d, fixture.access(d));
    await tap(t, 'Test-Kundenrolle');
    final first = await start(t);
    await t.pump();
    await first.moveBy(const Offset(0, 300));
    await first.up();
    await t.pumpAndSettle();
    expect(status('Ungültiger oder abgebrochener Strich'), findsOneWidget);
    expect(status('Erfasste Teststriche: 0'), findsOneWidget);
    await tap(t, 'Zeichnung erneut versuchen');
    final g = await start(t);
    await t.pump();
    final second = await t.startGesture(
      t.getCenter(canvas()) + const Offset(30, 20),
    );
    await t.pump();
    await second.up();
    await g.up();
    await t.pumpAndSettle();
    expect(status('Ungültiger oder abgebrochener Strich'), findsOneWidget);
    expect(status('Erfasste Teststriche: 0'), findsOneWidget);
    await tap(t, 'Zeichnung erneut versuchen');
    await t.ensureVisible(canvas());
    final secondary = await t.startGesture(
      t.getCenter(canvas()),
      kind: PointerDeviceKind.mouse,
      buttons: kSecondaryMouseButton,
    );
    await t.pump();
    await secondary.up();
    await t.pumpAndSettle();
    expect(status('Ungültiger oder abgebrochener Strich'), findsOneWidget);
    await tap(t, 'Zeichnung erneut versuchen');
    await t.ensureVisible(canvas());
    final origin = t.getCenter(canvas());
    final mouse = await t.startGesture(
      origin,
      pointer: 991,
      kind: PointerDeviceKind.mouse,
      buttons: kPrimaryButton,
    );
    await t.pump();
    await t.sendEventToBinding(
      PointerMoveEvent(
        pointer: 991,
        kind: PointerDeviceKind.mouse,
        buttons: kPrimaryButton | kSecondaryMouseButton,
        position: origin + const Offset(10, 0),
        delta: const Offset(10, 0),
      ),
    );
    await t.pump();
    await mouse.up();
    await t.pumpAndSettle();
    expect(status('Ungültiger oder abgebrochener Strich'), findsOneWidget);
    expect(status('Erfasste Teststriche: 0'), findsOneWidget);
    await tap(t, 'Zeichnung erneut versuchen');
    await t.ensureVisible(canvas());
    final pen = await t.startGesture(
      t.getCenter(canvas()),
      kind: PointerDeviceKind.stylus,
      buttons: kPrimaryButton,
    );
    await t.pump();
    await pen.moveBy(const Offset(20, 10));
    await t.pump();
    await pen.up();
    await t.pumpAndSettle();
    expect(status('Erfasste Teststriche: 1'), findsOneWidget);
    await tap(t, 'Zeichnung löschen');
    final oversized = await start(t);
    await t.pump();
    for (var i = 0; i < 129; i++) {
      await oversized.moveBy(const Offset(1, 0));
    }
    await oversized.up();
    await t.pumpAndSettle();
    expect(status('Ungültiger oder abgebrochener Strich'), findsOneWidget);
    expect(status('Erfasste Teststriche: 0'), findsOneWidget);
  });
  testWidgets(
    'changed report and permission, stale pointer callback, background clear original capture',
    (t) async {
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      final d = fixture.definition();
      final a = fixture.access(d);
      await show(t, d, a);
      await ready(t);
      expect(status('Nur lokal prüfbereit'), findsOneWidget);
      final stale = t.widget<Listener>(canvas()).onPointerDown!;
      final next = fixture.definition(reportRevision: 2, digest: 'b' * 64);
      await show(t, next, a);
      expect(status('Gesperrt'), findsOneWidget);
      expect(canvas(), findsNothing);
      expect(status('Vorgegebener Test-Berichtsstand'), findsNothing);
      await show(t, next, fixture.access(next));
      stale(const PointerDownEvent(pointer: 999, position: Offset(30, 30)));
      await t.pumpAndSettle();
      expect(status('Erfasste Teststriche: 0'), findsOneWidget);
      expect(status('Offen: Testrolle'), findsOneWidget);
      await ready(t);
      await show(t, next, fixture.access(next, mayCapture: false));
      expect(status('Gesperrt'), findsOneWidget);
      expect(canvas(), findsNothing);
      final current = fixture.access(next);
      await show(t, next, current);
      await ready(t);
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await t.pumpAndSettle();
      expect(status('Gesperrt'), findsOneWidget);
      t.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await show(t, next, current);
      expect(status('Gesperrt'), findsOneWidget);
      await show(t, next, fixture.access(next));
      expect(status('Erfasste Teststriche: 0'), findsOneWidget);
      expect(status('Nur lokal prüfbereit'), findsNothing);
    },
  );
}
