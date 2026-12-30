import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'assigned_orders_page_test.dart' show Transport, answer, session, view;
import 'assigned_orders_test.dart' show id, orderLabels, page, summary;

Future<void> nextPage(WidgetTester tester, Transport transport, int start) async {
  final rows = List.generate(25, (i) => summary(start + i));
  await answer(tester, transport.calls.last, page(rows, next: id(start + 24)));
  final next = find.text('Nächste Seite');
  await tester.scrollUntilVisible(next, 350);
  await tester.tap(next);
  await tester.pump();
  expect(transport.calls.last.uri.queryParameters, {'after': id(start + 24)});
  expect(find.text('Auftrag A-01'), findsNothing);
}

void main() {
  testWidgets('page 2 returns fresh by keyboard and keeps distinct visits', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(320, 760);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    final transport = Transport();
    final active = session(transport);
    await tester.pumpWidget(view(active));
    await nextPage(tester, transport, 1);
    await answer(tester, transport.calls.last, page([summary(26), summary(27)]));
    // The list just went from the end of 25 rows to two. Let the viewport
    // and its semantics settle only after the page request has completed.
    final semantics = tester.ensureSemantics();
    final second = find.text('Zeile 2 · Stand 1');
    try {
      await tester.pumpAndSettle();
      expect(find.text('Seite 2'), findsOneWidget);
      expect(find.text('Auftrag A-01'), findsNWidgets(2));
      expect(find.text('Zeile 1 · Stand 1'), findsOneWidget);
      expect(second, findsOneWidget);
      await tester.ensureVisible(second);
      await tester.pumpAndSettle();
      final visits = <int>{};
      for (final row in ['Zeile 1 · Stand 1', 'Zeile 2 · Stand 1']) {
        expect(find.text(row).hitTestable(), findsOneWidget);
        final label = find.bySemanticsLabel(RegExp(RegExp.escape(row)));
        expect(label, findsOneWidget);
        final node = tester.getSemantics(label);
        expect(node, isSemantics(isButton: true, hasTapAction: true));
        expect(node.getSemanticsData().label, contains('Auftrag A-01'));
        visits.add(node.id);
      }
      expect(visits, hasLength(2));
      expect(transport.calls, hasLength(2));
    } finally {
      semantics.dispose();
    }
    await tester.tap(second);
    await tester.pump();
    expect(transport.calls.last.uri, active.labels(id(27)));
    await answer(tester, transport.calls.last, orderLabels(27));
    expect(find.bySemanticsLabel('Kunde: Nordhafen GmbH'), findsOneWidget);
    expect(find.bySemanticsLabel('Baustelle: Heizraum West'), findsOneWidget);
    final back = find.text('Zur Auftragsliste');
    await tester.ensureVisible(back);
    final focus = Focus.of(tester.element(back));
    focus.requestFocus();
    await tester.pumpAndSettle();
    expect(focus.hasPrimaryFocus, isTrue);
    await tester.sendKeyEvent(LogicalKeyboardKey.enter);
    await tester.pump();
    expect(transport.calls, hasLength(4));
    expect(transport.calls.last.uri, active.list(after: id(25)));
    expect(find.textContaining('Nordhafen'), findsNothing);
    expect(find.text('Auftrag A-01'), findsNothing);
    await answer(tester, transport.calls.last, page([summary(28, number: 'NEU')]));
    expect(find.text('Seite 2'), findsOneWidget);
    expect(find.text('Auftrag NEU'), findsOneWidget);
    expect(find.text('Auftrag A-01'), findsNothing);
    expect(find.bySemanticsLabel('Vorherige Seite'), findsOneWidget);
    await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
    await tester.tap(find.text('Vorherige Seite'));
    await tester.pump();
    expect(transport.calls.last.uri, active.list());
    await answer(tester, transport.calls.last, page([]));
    expect(find.text('Vorherige Seite'), findsNothing);
    expect(tester.takeException(), isNull);
  });

  testWidgets('previous uses observed cursor and next uses fresh successor', (
    tester,
  ) async {
    final transport = Transport();
    await tester.pumpWidget(view(session(transport)));
    await nextPage(tester, transport, 1);
    await nextPage(tester, transport, 26);
    await answer(tester, transport.calls.last, page([summary(51)]));
    expect(find.text('Seite 3'), findsOneWidget);
    await tester.tap(find.text('Vorherige Seite'));
    await tester.pump();
    expect(transport.calls.last.uri.queryParameters, {'after': id(25)});
    await nextPage(tester, transport, 30);
    await answer(tester, transport.calls.last, page([summary(55)]));
    expect(find.text('Seite 3'), findsOneWidget);
    expect(transport.calls, hasLength(5));
  });

  testWidgets('only stale list cursor restarts once, never a revoked detail', (
    tester,
  ) async {
    final transport = Transport();
    final active = session(transport);
    const missing = OrderHttpReply(404, 'text/plain', 'private');
    await tester.pumpWidget(view(active));
    await nextPage(tester, transport, 1);
    await answer(tester, transport.calls.last, missing);
    expect(transport.calls.last.uri, active.list());
    expect(find.textContaining('Zurück zu Seite 1'), findsOneWidget);
    await answer(tester, transport.calls.last, missing);
    expect(transport.calls, hasLength(3));
    await tester.tap(find.text('Liste neu laden'));
    await tester.pump();
    await nextPage(tester, transport, 1);
    await answer(tester, transport.calls.last, page([summary(26)]));
    await tester.tap(find.text('Auftrag A-01'));
    await tester.pump();
    await answer(tester, transport.calls.last, missing);
    expect(transport.calls, hasLength(6));
    expect(find.textContaining('nicht mehr verfügbar.'), findsOneWidget);
    expect(find.textContaining('private'), findsNothing);
    await tester.tap(find.text('Liste neu laden'));
    await tester.pump();
    expect(transport.calls.last.uri, active.list());
    await answer(tester, transport.calls.last, page([]));
  });

  testWidgets('invalid continuation cannot supply rows or trigger a retry', (
    tester,
  ) async {
    final transport = Transport();
    await tester.pumpWidget(view(session(transport)));
    await nextPage(tester, transport, 1);
    await answer(tester, transport.calls.last, page([summary(25)]));
    expect(find.text('Antwort konnte nicht sicher gelesen werden.'), findsOneWidget);
    expect(find.text('Auftrag A-01'), findsNothing);
    expect(find.text('Vorherige Seite'), findsNothing);
    expect(transport.calls, hasLength(2));
  });

  for (final status in [401, 403]) {
    testWidgets('held return denied with $status never retries', (tester) async {
      final transport = Transport();
      final active = session(transport);
      await tester.pumpWidget(view(active));
      await nextPage(tester, transport, 1);
      await answer(tester, transport.calls.last, page([summary(26)]));
      await tester.tap(find.text('Auftrag A-01'));
      await tester.pump();
      final detail = transport.calls.last;
      await tester.tap(find.text('Zur Auftragsliste'));
      await tester.pump();
      expect(detail.request.isCancelled, isTrue);
      final held = transport.calls.last;
      expect(held.uri, active.list(after: id(25)));
      await answer(tester, held, OrderHttpReply(status, 'text/plain', 'private'));
      await answer(tester, detail, orderLabels(26));
      expect(transport.calls, hasLength(4));
      expect(find.textContaining('Kunde:'), findsNothing);
      expect(find.text('Vorherige Seite'), findsNothing);
      expect(find.textContaining('private'), findsNothing);
      expect(active.isValid, status != 401);
      if (status == 403) {
        expect(find.text('Kein Zugriff auf diese Auswahl.'), findsOneWidget);
        await tester.tap(find.text('Liste neu laden'));
        await tester.pump();
        expect(transport.calls.last.uri, active.list());
        await answer(tester, transport.calls.last, page([]));
      } else {
        expect(find.text('Liste neu laden'), findsNothing);
      }
    });
  }

  testWidgets('background and new scope discard cursors and old callbacks', (
    tester,
  ) async {
    final transport = Transport();
    final active = session(transport);
    await tester.pumpWidget(view(active));
    await nextPage(tester, transport, 1);
    await answer(tester, transport.calls.last, page([summary(26)]));
    final previous = tester.widget<OutlinedButton>(find.ancestor(
      of: find.text('Vorherige Seite'),
      matching: find.byType(OutlinedButton),
    )).onPressed!;
    await tester.tap(find.text('Auftrag A-01'));
    await tester.pump();
    await tester.tap(find.text('Zur Auftragsliste'));
    await tester.pump();
    final held = transport.calls.last;
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    await tester.pump();
    expect(held.request.isCancelled, isTrue);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pump();
    expect(transport.calls.last.uri, active.list());
    await answer(tester, held, const OrderHttpReply(404, 'text/plain', ''));
    expect(transport.calls, hasLength(5));
    await nextPage(tester, transport, 1);
    final old = transport.calls.last;
    final fresh = Transport();
    final replacement = session(fresh, company: 9);
    await tester.pumpWidget(view(replacement));
    expect(old.request.isCancelled, isTrue);
    expect(fresh.calls.single.uri, replacement.list());
    await answer(tester, fresh.calls.single, page([summary(3, number: 'NEU')]));
    previous();
    await answer(tester, old, const OrderHttpReply(403, 'text/plain', ''));
    await answer(tester, transport.calls[2], const OrderHttpReply(401, '', ''));
    expect(active.isValid, isFalse);
    expect(replacement.isValid, isTrue);
    expect(fresh.calls, hasLength(1));
    expect(find.text('Auftrag NEU'), findsOneWidget);
    expect(find.text('Vorherige Seite'), findsNothing);
  });
}
