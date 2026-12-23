import 'dart:async';

import 'package:craftos_mobile/design_system.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:craftos_mobile/orders/assigned_orders_page.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'assigned_orders_test.dart' show id, detail, page, summary;

final class Pending {
  Pending(this.uri, this.request);
  final Uri uri;
  final OrderRequest request;
  final reply = Completer<OrderHttpReply>();
}

final class Transport implements AssignedOrderTransport {
  final calls = <Pending>[];

  @override
  Future<OrderHttpReply> get(Uri path, OrderRequest request) {
    final pending = Pending(path, request);
    calls.add(pending);
    // Deliberately ignores abort for the late-response adversarial tests.
    return pending.reply.future;
  }
}

AssignedOrderSession session(Transport transport, {int company = 2}) =>
    AssignedOrderSession(
      tenantId: id(1),
      companyId: id(company),
      transport: transport,
    );

Widget view(AssignedOrderSession? active) => MaterialApp(
  theme: CraftDesign.theme(Brightness.light),
  home: AssignedOrdersPage(session: active),
);

Future<void> answer(
  WidgetTester tester,
  Pending pending,
  OrderHttpReply reply,
) async {
  pending.reply.complete(reply);
  await tester.pump();
}

void main() {
  testWidgets(
    'empty, bounded next page, distinct same-number visits and exact detail',
    (tester) async {
      final transport = Transport();
      final active = session(transport);
      await tester.pumpWidget(view(active));
      expect(find.text('Aufträge werden geladen.'), findsOneWidget);
      await answer(tester, transport.calls.single, page([]));
      expect(find.text('Keine zugewiesenen Aufträge.'), findsOneWidget);
      await tester.tap(find.text('Liste neu laden'));
      await tester.pump();
      expect(transport.calls.last.uri.query, isEmpty);
      await answer(
        tester,
        transport.calls.last,
        page(List.generate(25, (i) => summary(i + 1)), next: id(25)),
      );
      expect(find.text('Seite 1'), findsOneWidget);
      expect(find.text('Zuordnung 1 · Stand 1'), findsOneWidget);
      expect(find.text('Zuordnung 2 · Stand 1'), findsOneWidget);
      final next = find.text('Nächste Seite');
      await tester.scrollUntilVisible(next, 400);
      await tester.tap(next);
      await tester.pump();
      expect(transport.calls.last.uri.queryParameters, {'after': id(25)});
      expect(find.text('Auftrag A-01'), findsNothing);
      await answer(
        tester,
        transport.calls.last,
        page([summary(26, number: 'B-01')]),
      );
      expect(find.text('Seite 2'), findsOneWidget);
      await tester.tap(find.text('Auftrag B-01'));
      await tester.pump();
      expect(
        transport.calls.last.uri.path,
        endsWith('/mobile-orders/${id(26)}'),
      );
      await answer(tester, transport.calls.last, detail(26, number: 'B-01'));
      expect(find.text('Projektstand: 7'), findsOneWidget);
      expect(find.text('Besetzungsstand: 2'), findsOneWidget);
      await tester.tap(find.text('Zur Auftragsliste'));
      await tester.pump();
      expect(transport.calls.last.uri.query, isEmpty);
      await answer(tester, transport.calls.last, page([]));
      expect(find.text('Keine zugewiesenen Aufträge.'), findsOneWidget);
    },
  );

  testWidgets('withdrawn detail is cleared; retry starts a fresh list', (
    tester,
  ) async {
    final transport = Transport();
    await tester.pumpWidget(view(session(transport)));
    await answer(tester, transport.calls.single, page([summary(3)]));
    await tester.tap(find.text('Auftrag A-01'));
    await tester.pump();
    await answer(
      tester,
      transport.calls.last,
      const OrderHttpReply(404, 'text/plain', 'customer details'),
    );
    expect(find.text('Auftrag A-01'), findsNothing);
    expect(find.textContaining('customer details'), findsNothing);
    expect(
      find.text('Zuordnung oder Seite nicht mehr verfügbar.'),
      findsOneWidget,
    );
    await tester.tap(find.text('Liste neu laden'));
    await tester.pump();
    expect(transport.calls.last.uri.query, isEmpty);
    expect(transport.calls.last.uri.path, endsWith('/mobile-orders'));
    await answer(tester, transport.calls.last, page([]));
  });

  testWidgets(
    'account and scope switches cancel and suppress late list/detail replies',
    (tester) async {
      final first = Transport(), second = Transport(), third = Transport();
      await tester.pumpWidget(view(session(first)));
      final oldList = first.calls.single;
      await tester.pumpWidget(view(session(second, company: 9)));
      expect(oldList.request.isCancelled, isTrue);
      expect(second.calls.single.uri.path, contains('/companies/${id(9)}/'));
      await answer(tester, oldList, page([summary(3, number: 'OLD')]));
      expect(find.text('Auftrag OLD'), findsNothing);
      await answer(
        tester,
        second.calls.single,
        page([summary(8, number: 'ACTIVE')]),
      );
      await tester.tap(find.text('Auftrag ACTIVE'));
      await tester.pump();
      final oldDetail = second.calls.last;
      // Same company but different personal session: the object itself changes.
      await tester.pumpWidget(view(session(third, company: 9)));
      expect(oldDetail.request.isCancelled, isTrue);
      await answer(tester, oldDetail, detail(8, number: 'ACTIVE'));
      expect(find.text('Auftrag ACTIVE'), findsNothing);
      await answer(
        tester,
        third.calls.single,
        page([summary(9, number: 'NEW')]),
      );
      expect(find.text('Auftrag NEW'), findsOneWidget);
      await tester.pumpWidget(view(null));
      expect(find.text('Auftrag NEW'), findsNothing);
      expect(
        find.text('Persönliche Online-Sitzung erforderlich.'),
        findsOneWidget,
      );
    },
  );

  testWidgets('background cancels; resume reads fresh; disposal cancels', (
    tester,
  ) async {
    final transport = Transport();
    await tester.pumpWidget(view(session(transport)));
    final first = transport.calls.single;
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    await tester.pump();
    expect(first.request.isCancelled, isTrue);
    await answer(tester, first, page([summary(3, number: 'STALE')]));
    expect(find.text('Auftrag STALE'), findsNothing);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pump();
    expect(transport.calls, hasLength(2));
    await answer(
      tester,
      transport.calls.last,
      page([summary(4, number: 'FRESH')]),
    );
    await tester.pumpAndSettle();
    expect(find.text('Auftrag FRESH'), findsOneWidget);
    await tester.tap(find.text('Auftrag FRESH'));
    await tester.pump();
    final pending = transport.calls.last;
    await tester.pumpWidget(const MaterialApp(home: SizedBox()));
    expect(pending.request.isCancelled, isTrue);
    await answer(tester, pending, detail(4, number: 'FRESH'));
    expect(tester.takeException(), isNull);
  });

  testWidgets(
    '403, malformed reply, transport failure and timeout allow fresh retry',
    (tester) async {
      final transport = Transport();
      await tester.pumpWidget(view(session(transport)));
      for (final (reply, message) in [
        (
          const OrderHttpReply(403, 'text/plain', 'secret'),
          'Kein Zugriff auf diese Auswahl.',
        ),
        (
          const OrderHttpReply(200, 'application/json', '{'),
          'Antwort konnte nicht sicher gelesen werden.',
        ),
      ]) {
        await answer(tester, transport.calls.last, reply);
        expect(find.text(message), findsOneWidget);
        expect(find.text('secret'), findsNothing);
        await tester.tap(find.text('Liste neu laden'));
        await tester.pump();
      }
      transport.calls.last.reply.completeError(
        StateError('private network error'),
      );
      await tester.pump();
      expect(find.text('Online-Abruf fehlgeschlagen.'), findsOneWidget);
      expect(find.textContaining('private'), findsNothing);
      await tester.tap(find.text('Liste neu laden'));
      await tester.pump();
      final pending = transport.calls.last;
      await tester.pump(const Duration(seconds: 16));
      expect(pending.request.isCancelled, isTrue);
      expect(find.text('Online-Abruf fehlgeschlagen.'), findsOneWidget);
      await answer(tester, pending, page([summary(3, number: 'LATE')]));
      expect(find.text('Auftrag LATE'), findsNothing);
    },
  );

  testWidgets(
    '401 clears details and seals session across retries and resume until new login',
    (tester) async {
      final transport = Transport();
      final active = session(transport);
      await tester.pumpWidget(view(active));
      await answer(
        tester,
        transport.calls.single,
        page([summary(3, number: 'OLD')]),
      );
      await tester.tap(find.text('Auftrag OLD'));
      await tester.pump();
      await answer(
        tester,
        transport.calls.last,
        const OrderHttpReply(401, 'text/plain', 'secret'),
      );
      expect(active.isValid, isFalse);
      expect(
        find.text('Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.'),
        findsOneWidget,
      );
      expect(find.text('Auftrag OLD'), findsNothing);
      expect(find.text('Liste neu laden'), findsNothing);
      expect(find.text('secret'), findsNothing);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pump();
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pump();
      expect(transport.calls, hasLength(2));
      expect(
        find.text('Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.'),
        findsOneWidget,
      );
      await tester.pumpWidget(view(null));
      await tester.pumpWidget(view(active));
      expect(transport.calls, hasLength(2));
      expect(
        find.text('Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.'),
        findsOneWidget,
      );
      // Only the auth owner can supply a replacement after a fresh personal login.
      final freshTransport = Transport();
      await tester.pumpWidget(view(session(freshTransport)));
      await answer(
        tester,
        freshTransport.calls.single,
        page([summary(4, number: 'NEW')]),
      );
      expect(find.text('Auftrag NEW'), findsOneWidget);
    },
  );

  testWidgets(
    'a late 401 from an obsolete request cannot invalidate a new session',
    (tester) async {
      final oldTransport = Transport(), newTransport = Transport();
      final oldSession = session(oldTransport);
      final newSession = session(newTransport);
      await tester.pumpWidget(view(oldSession));
      final obsolete = oldTransport.calls.single;
      await tester.pumpWidget(view(newSession));
      expect(obsolete.request.isCancelled, isTrue);
      await answer(
        tester,
        obsolete,
        const OrderHttpReply(401, 'application/json', ''),
      );
      expect(oldSession.isValid, isFalse);
      expect(newSession.isValid, isTrue);
      await answer(
        tester,
        newTransport.calls.single,
        page([summary(8, number: 'NEW')]),
      );
      expect(find.text('Auftrag NEW'), findsOneWidget);
      expect(find.textContaining('neu anmelden'), findsNothing);
    },
  );

  testWidgets(
    'late 401 after background/resume seals same session and clears newer visible rows',
    (tester) async {
      final transport = Transport();
      final active = session(transport);
      await tester.pumpWidget(view(active));
      final prior = transport.calls.single;
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pump();
      expect(prior.request.isCancelled, isTrue);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pump();
      expect(transport.calls, hasLength(2));
      await answer(
        tester,
        transport.calls.last,
        page([summary(8, number: 'CURRENT')]),
      );
      await tester.pumpAndSettle();
      expect(find.text('Auftrag CURRENT'), findsOneWidget);
      await answer(
        tester,
        prior,
        const OrderHttpReply(401, 'application/json', ''),
      );
      expect(active.isValid, isFalse);
      // The late response schedules a new layout frame while settling the
      // Future chain. The session itself is already irrevocably invalid.
      await tester.pumpAndSettle();
      expect(find.text('Auftrag CURRENT'), findsNothing);
      expect(find.text('Liste neu laden'), findsNothing);
      expect(
        find.text('Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.'),
        findsOneWidget,
      );
      expect(transport.calls, hasLength(2));
    },
  );

  testWidgets(
    'late 401 after deadline invalidates captured session and cancels retry',
    (tester) async {
      final transport = Transport();
      final active = session(transport);
      await tester.pumpWidget(view(active));
      final timedOut = transport.calls.single;
      await tester.pump(const Duration(seconds: 16));
      expect(timedOut.request.isCancelled, isTrue);
      expect(find.text('Online-Abruf fehlgeschlagen.'), findsOneWidget);
      await tester.tap(find.text('Liste neu laden'));
      await tester.pump();
      final retry = transport.calls.last;
      expect(transport.calls, hasLength(2));
      await answer(
        tester,
        timedOut,
        const OrderHttpReply(401, 'application/json', ''),
      );
      expect(active.isValid, isFalse);
      expect(retry.request.isCancelled, isTrue);
      expect(find.text('Liste neu laden'), findsNothing);
      await answer(tester, retry, page([summary(8, number: 'LATE')]));
      expect(find.text('Auftrag LATE'), findsNothing);
      expect(
        find.text('Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.'),
        findsOneWidget,
      );
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets(
    'late transport error after timeout is consumed and typed unauthorized seals old session',
    (tester) async {
      final transport = Transport();
      final active = session(transport);
      await tester.pumpWidget(view(active));
      final first = transport.calls.single;
      await tester.pump(const Duration(seconds: 16));
      first.reply.completeError(StateError('late network error'));
      await tester.pump();
      expect(active.isValid, isTrue);
      expect(tester.takeException(), isNull);
      await tester.tap(find.text('Liste neu laden'));
      await tester.pump();
      final second = transport.calls.last;
      await tester.pump(const Duration(seconds: 16));
      second.reply.completeError(
        const OrderReadException(OrderFailure.unauthorized),
      );
      await tester.pump();
      expect(active.isValid, isFalse);
      await tester.pumpAndSettle();
      expect(
        find.text('Sitzung nicht mehr gültig. Bitte persönlich neu anmelden.'),
        findsOneWidget,
      );
      expect(tester.takeException(), isNull);
    },
  );

  testWidgets(
    'external invalidation immediately clears current list and detail',
    (tester) async {
      final listTransport = Transport();
      final listSession = session(listTransport);
      await tester.pumpWidget(view(listSession));
      await answer(
        tester,
        listTransport.calls.single,
        page([summary(8, number: 'LIST')]),
      );
      expect(find.text('Auftrag LIST'), findsOneWidget);
      listSession.invalidate();
      await tester.pump();
      expect(find.text('Auftrag LIST'), findsNothing);
      expect(find.text('Liste neu laden'), findsNothing);
      expect(listTransport.calls, hasLength(1));

      final detailTransport = Transport();
      final detailSession = session(detailTransport);
      await tester.pumpWidget(view(detailSession));
      await answer(
        tester,
        detailTransport.calls.single,
        page([summary(9, number: 'DETAIL')]),
      );
      await tester.tap(find.text('Auftrag DETAIL'));
      await tester.pump();
      await answer(
        tester,
        detailTransport.calls.last,
        detail(9, number: 'DETAIL'),
      );
      expect(find.text('Projektstand: 7'), findsOneWidget);
      detailSession.invalidate();
      await tester.pump();
      expect(find.text('Auftrag DETAIL'), findsNothing);
      expect(find.text('Projektstand: 7'), findsNothing);
      expect(find.text('Zur Auftragsliste'), findsNothing);
      expect(find.text('Liste neu laden'), findsNothing);
      expect(detailTransport.calls, hasLength(2));
    },
  );

  testWidgets(
    'small viewport at large text supports touch-target and semantic guidelines',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      tester.platformDispatcher.textScaleFactorTestValue = 2;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      final semantics = tester.ensureSemantics();
      try {
        final transport = Transport();
        await tester.pumpWidget(view(session(transport)));
        await answer(tester, transport.calls.single, page([summary(3)]));
        expect(find.text('Auftrag A-01'), findsOneWidget);
        await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
        await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
        expect(tester.takeException(), isNull);
      } finally {
        semantics.dispose();
      }
    },
  );
}
