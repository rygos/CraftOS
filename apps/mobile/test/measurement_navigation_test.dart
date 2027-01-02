import 'dart:async';

import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'l_shape_page_test.dart'
    show button, field, openMeasurement, tap, values;

void main() {
  testWidgets('both shapes are directly reachable offline at 320 px and 200%', (
    tester,
  ) async {
    await tester.binding.setSurfaceSize(const Size(320, 480));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await openMeasurement(tester);

    void expectChoice(String selected) {
      for (final name in ['Rechteck', 'L-Form']) {
        final target = button(name);
        expect(target.hitTestable(), findsOneWidget);
        expect(tester.getSize(target).shortestSide, greaterThanOrEqualTo(48));
        expect(
          tester.getSemantics(find.bySemanticsLabel(name)),
          isSemantics(
            isButton: true,
            isSelected: name == selected,
            hasTapAction: true,
          ),
        );
      }
      expect(find.byTooltip('Zurück').hitTestable(), findsOneWidget);
    }

    expectChoice('Rechteck');
    final point = tester.getCenter(button('L-Form'));
    await tester.tapAt(point);
    await tester.pumpAndSettle();
    expectChoice('L-Form');
    expect(values(tester), ['', '', '', '', '']);
    await tester.tapAt(point);
    await tester.pumpAndSettle();
    expectChoice('L-Form');
    await tester.tap(button('Rechteck'));
    await tester.pumpAndSettle();
    expectChoice('Rechteck');
    expect(values(tester), ['', '', '']);
    await tester.tap(find.byTooltip('Zurück'));
    await tester.pumpAndSettle();
    expect(find.text('System-API nicht erreichbar'), findsOneWidget);
  });

  testWidgets('keyboard selects explicitly and keeps focus and invalid draft', (
    tester,
  ) async {
    final pending = Completer<SystemConnection>();
    var checks = 0;
    await tester.pumpWidget(
      MainApp(
        connection: () {
          checks++;
          return pending.future;
        },
      ),
    );
    await tester.pumpAndSettle();
    expect(find.text('Verbindung wird geprüft'), findsOneWidget);
    await tap(tester, button('Manuelles Aufmaß'));

    Future<void> key(LogicalKeyboardKey key) async {
      await tester.sendKeyEvent(key);
      await tester.pumpAndSettle();
    }

    for (var i = 0; i < 4; i++) {
      await key(LogicalKeyboardKey.tab);
    }
    final focus = Focus.of(tester.element(find.text('L-Form')));
    expect(focus.hasPrimaryFocus, isTrue);
    expect(find.text('Rechteck ausmessen'), findsOneWidget);
    await key(LogicalKeyboardKey.enter);
    expect(focus.hasPrimaryFocus, isTrue);
    expect(find.text('L-förmigen Raum ausmessen'), findsOneWidget);
    await key(LogicalKeyboardKey.tab);
    await key(LogicalKeyboardKey.space);
    await tester.enterText(field(0), '0');
    await tester.pumpAndSettle();
    expect(find.text('Maß und Nachkommastellen prüfen.'), findsOneWidget);
    await tap(tester, button('Rechteck'));
    expect(values(tester), ['', '', '']);
    expect(tester.testTextInput.hasAnyClients, isFalse);
    pending.completeError(StateError('synthetic failure'));
    await tester.pumpAndSettle();
    expect(find.text('Rechteck ausmessen'), findsOneWidget);
    await tap(tester, button('L-Form'));
    expect(values(tester), ['0', '', '', '', '']);
    expect(find.text('Maß und Nachkommastellen prüfen.'), findsOneWidget);
    expect(find.text('Fläche'), findsNothing);
    await tap(tester, find.byTooltip('Zurück'));
    expect(find.text('System-API nicht erreichbar'), findsOneWidget);
    expect(checks, 1);
  });
}
