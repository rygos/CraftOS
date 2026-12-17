import 'dart:async';

import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

void main() {
  testWidgets(
    'status announces changes and the focused retry cannot start a second request',
    (tester) async {
      final pending = Completer<SystemConnection>();
      var calls = 0;
      await tester.pumpWidget(
        MainApp(
          connection: () async {
            calls++;
            if (calls == 1) return const SystemConnection.unreachable();
            return pending.future;
          },
        ),
      );
      await tester.pumpAndSettle();
      expect(
        find.bySemanticsLabel('System-API nicht erreichbar'),
        findsOneWidget,
      );
      final retry = find.widgetWithText(
        OutlinedButton,
        'Verbindung erneut prüfen',
      );
      expect(retry, findsOneWidget);
      await tester.sendKeyEvent(LogicalKeyboardKey.tab);
      await tester.pump();
      await tester.sendKeyEvent(LogicalKeyboardKey.tab);
      await tester.pump();
      await tester.sendKeyEvent(LogicalKeyboardKey.enter);
      await tester.pumpAndSettle();
      final loading = find.bySemanticsLabel('Verbindung wird geprüft');
      expect(loading, findsOneWidget);
      expect(
        tester.getSemantics(loading),
        matchesSemantics(isLiveRegion: true, label: 'Verbindung wird geprüft'),
      );
      expect(
        tester.getSemantics(find.bySemanticsLabel('Verbindung erneut prüfen')),
        matchesSemantics(
          label: 'Verbindung erneut prüfen',
          isButton: true,
          isFocusable: true,
          isFocused: true,
          hasEnabledState: true,
          isEnabled: false,
        ),
      );
      await tester.sendKeyEvent(LogicalKeyboardKey.enter);
      expect(calls, 2);
      pending.complete(const SystemConnection.ready());
      await tester.pumpAndSettle();
      expect(find.textContaining('System-API bereit'), findsOneWidget);
      await tester.sendKeyEvent(LogicalKeyboardKey.enter);
      await tester.pumpAndSettle();
      expect(calls, 3);
    },
  );

  testWidgets(
    'at 320 logical pixels and 200 percent text scaling the action remains reachable',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(320, 400));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      await tester.pumpWidget(
        MainApp(connection: () async => const SystemConnection.degraded()),
      );
      await tester.pumpAndSettle();
      final retry = find.widgetWithText(
        OutlinedButton,
        'Verbindung erneut prüfen',
      );
      await tester.scrollUntilVisible(retry, 100);
      await Scrollable.ensureVisible(tester.element(retry), alignment: 0.5);
      await tester.pumpAndSettle();
      expect(retry.hitTestable(), findsOneWidget);
      expect(tester.getSize(retry).height, greaterThanOrEqualTo(48));
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets(
    'light is the default and switching the palette keeps the same connection',
    (tester) async {
      var calls = 0;
      await tester.pumpWidget(
        MainApp(
          connection: () async {
            calls++;
            return const SystemConnection.ready();
          },
        ),
      );
      await tester.pumpAndSettle();
      final retry = find.widgetWithText(
        OutlinedButton,
        'Verbindung erneut prüfen',
      );
      expect(tester.getSize(retry).height, greaterThanOrEqualTo(48));
      final control = find.byTooltip('Dunkelmodus');
      expect(control, findsOneWidget);
      expect(tester.getSize(control).shortestSide, greaterThanOrEqualTo(48));
      ColorScheme palette() =>
          Theme.of(tester.element(find.byType(Scaffold))).colorScheme;
      expect(palette().brightness, Brightness.light);
      expect(palette().surface, const Color(0xffffffff));
      await tester.tap(control);
      await tester.pumpAndSettle();
      expect(palette().brightness, Brightness.dark);
      expect(palette().surface, const Color(0xff192327));
      expect(find.textContaining('System-API bereit'), findsOneWidget);
      expect(
        tester.widget<IconButton>(find.byType(IconButton)).isSelected,
        isTrue,
      );
      await tester.tap(control);
      await tester.pumpAndSettle();
      expect(palette().brightness, Brightness.light);
      expect(calls, 1);
    },
  );

  testWidgets(
    'keeps the mode switch and retry reachable on a narrow dark screen',
    (tester) async {
      await tester.binding.setSurfaceSize(const Size(320, 400));
      addTearDown(() => tester.binding.setSurfaceSize(null));
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      await tester.pumpWidget(
        MainApp(connection: () async => const SystemConnection.unreachable()),
      );
      await tester.pumpAndSettle();
      await tester.sendKeyEvent(LogicalKeyboardKey.tab);
      await tester.sendKeyEvent(LogicalKeyboardKey.enter);
      await tester.pumpAndSettle();
      expect(
        tester.widget<IconButton>(find.byType(IconButton)).isSelected,
        isTrue,
      );
      final retry = find.widgetWithText(
        OutlinedButton,
        'Verbindung erneut prüfen',
      );
      await tester.scrollUntilVisible(retry, 80);
      await tester.pumpAndSettle();
      expect(retry.hitTestable(), findsOneWidget);
      expect(find.byTooltip('Dunkelmodus').hitTestable(), findsOneWidget);
      expect(tester.takeException(), isNull);
    },
  );
}
