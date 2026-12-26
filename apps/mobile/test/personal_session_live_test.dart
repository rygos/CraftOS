import 'dart:convert';
import 'dart:io';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

class _DirectHttp extends HttpOverrides {}

typedef _Step = Future<void> Function(String, [String?]);
typedef _Fixture = (
  Map<String, dynamic>,
  Uri,
  SecurityContext,
  Directory,
  _Step,
);

Future<_Fixture> _fixture(String path) async {
  final input = File(path);
  expect(await input.stat().then((s) => s.mode & 0x3f), 0);
  final data = jsonDecode(await input.readAsString()) as Map<String, dynamic>;
  final origin = Uri.parse(data['origin'] as String);
  expect(origin.scheme, 'https');
  expect(origin.host, '127.0.0.1');
  final trust = SecurityContext(withTrustedRoots: false)
    ..setTrustedCertificates(data['ca'] as String);
  final dir = input.parent;
  Future<void> step(String name, [String? id]) async {
    await File('${dir.path}/$name.request')
        .writeAsString(id ?? '', flush: true);
    final done = File('${dir.path}/$name.done');
    final clock = Stopwatch()..start();
    while (!await done.exists()) {
      if (clock.elapsed > const Duration(seconds: 10)) {
        fail('Local fixture did not acknowledge $name');
      }
      await Future<void>.delayed(const Duration(milliseconds: 30));
    }
  }

  return (data, origin, trust, dir, step);
}

Future<void> _visits(WidgetTester tester, String path) async {
  final (data, origin, trust, _, step) = (await tester.runAsync(
    () => _fixture(path),
  ))!;
  tester.view.physicalSize = const Size(390, 844);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.resetPhysicalSize);
  addTearDown(tester.view.resetDevicePixelRatio);

  // The real TLS client and loopback host advance outside the widget clock.
  Future<void> waitFor(String label, {int count = 1}) async {
    final clock = Stopwatch()..start();
    while (find.text(label).evaluate().length != count) {
      if (clock.elapsed > const Duration(seconds: 15)) {
        fail('Missing expected synthetic visit screen: $label');
      }
      await tester.runAsync(
        () => Future<void>.delayed(const Duration(milliseconds: 25)),
      );
      await tester.pump();
    }
    await tester.pumpAndSettle();
  }

  Future<void> press(String label) async {
    final target = find.text(label);
    await tester.ensureVisible(target);
    await tester.pumpAndSettle();
    await tester.runAsync(() async {
      await tester.tap(target);
      await tester.pump();
    });
  }

  await HttpOverrides.runZoned(() async {
    await tester.runAsync(() => tester.pumpWidget(MainApp(apiOrigin: origin)));
    await waitFor('Bereit');
    await press('Persönlich anmelden');
    await waitFor('Persönliche Anmeldung');
    await tester.enterText(
      find.byType(TextField).at(0),
      data['handle'] as String,
    );
    await tester.enterText(
      find.byType(TextField).at(1),
      data['password'] as String,
    );
    await press('Persönlich anmelden');
    await waitFor('Mandant wählen');
    await press('Synthetische TLS-Montage');
    await waitFor('Gesellschaft wählen');
    await press('Nordhafen Gebäudetechnik');
    final withdrawn = data['withdrawnRow'] as int;
    expect(withdrawn, anyOf(1, 2));
    for (final row in [2, 1]) {
      await waitFor('Auftrag A-LIVE-OWN', count: 2);
      expect(find.textContaining('Reihenfolge sagt nichts'), findsOneWidget);
      expect(find.textContaining('Kunde:'), findsNothing);
      expect(find.textContaining('Geplanter Besuch'), findsNothing);
      await press('Zeile $row · Stand 1');
      await waitFor('Kunde: Synthetischer Montagebetrieb');
      expect(find.text('Baustelle: Testhalle OWN'), findsOneWidget);
      final start = row == withdrawn ? '10:00' : '08:00';
      final when = 'Geplanter Besuch · 03.02.2031 um $start Uhr (Berlin, UTC+01:00)';
      expect(find.text(when), findsOneWidget);
      expect(find.bySemanticsLabel(when), findsOneWidget);
      expect(find.text('Zuordnungsstand: 1'), findsOneWidget);
      expect(find.textContaining('Disposition fragen'), findsOneWidget);
      expect(find.textContaining('FOREIGN'), findsNothing);
      await press('Zur Auftragsliste');
    }
    await waitFor('Auftrag A-LIVE-OWN', count: 2);
    await tester.runAsync(() => step('visits-reviewed'));
    // The test driver knows which assignment it withdrew. The real app
    // never guesses a visit from its position or from a matching number.
    await press('Zeile $withdrawn · Stand 1');
    await waitFor('Zuordnung oder Seite nicht mehr verfügbar.');
    expect(find.textContaining('Kunde:'), findsNothing);
    expect(find.textContaining('Baustelle:'), findsNothing);
    expect(find.textContaining('Geplanter Besuch'), findsNothing);
    await press('Liste neu laden');
    await waitFor('Zeile 1 · Stand 1');
    expect(find.text('Auftrag A-LIVE-OWN'), findsOneWidget);
    expect(find.textContaining('Reihenfolge sagt nichts'), findsNothing);
    expect(find.textContaining('Kunde:'), findsNothing);
    await press('Zeile 1 · Stand 1');
    await waitFor('Kunde: Synthetischer Montagebetrieb');
    expect(find.text('Baustelle: Testhalle OWN'), findsOneWidget);
    expect(find.text('Geplanter Besuch · 03.02.2031 um 08:00 Uhr (Berlin, UTC+01:00)'), findsOneWidget);
    // The same signed-in person can leave the online detail and inspect
    // the existing own-device directory. No enrollment is involved.
    await press('Eigene Geräteprofile');
    await waitFor('Geräteprofile laden');
    expect(find.textContaining('Geplanter Besuch'), findsNothing);
    expect(find.textContaining('Kunde:'), findsNothing);
    expect(find.textContaining('Baustelle:'), findsNothing);
    expect(find.textContaining('Serverstand (UTC)'), findsNothing);
    await press('Geräteprofile laden');
    await waitFor('Beim Laden keine Geräteprofile vorhanden.');
    expect(find.textContaining('Serverstand (UTC)'), findsOneWidget);
    expect(find.textContaining('Ausgewählt:'), findsNothing);
    await press('Eigene Aufträge');
    await waitFor('Zeile 1 · Stand 1');
    expect(find.textContaining('Serverstand (UTC)'), findsNothing);
    expect(find.textContaining('Kunde:'), findsNothing);
    expect(find.text('Auftrag A-LIVE-OWN'), findsOneWidget);
    expect(find.textContaining('Geplanter Besuch'), findsNothing);
    await tester.runAsync(() => step('directory-read'));
    await press('Abmelden');
    await waitFor('Lokal abgemeldet.');
    expect(find.textContaining('A-LIVE-OWN'), findsNothing);
    expect(find.textContaining('Geplanter Besuch'), findsNothing);
    await tester.runAsync(() => step('visits-logout'));
    await tester.pumpWidget(const SizedBox.shrink());
  }, createHttpClient: (_) => _DirectHttp().createHttpClient(trust));
}

void main() {
  final path = Platform.environment['CRAFTOS_LIVE_MOBILE_FILE'];
  if (path != null && Platform.environment['CRAFTOS_LIVE_VISITS'] == '1') {
    testWidgets(
      'MainApp checks exact follow-up visit starts over Kestrel HTTPS',
      (tester) => _visits(tester, path),
    );
  }
  test(
    'actual local Kestrel HTTPS personal access and current assignment',
    () async {
      final (data, origin, trust, dir, step) = await _fixture(path!);

      Future<PersonalOnlineSession> login(String password) =>
          PersonalOnlineSession.signIn(
            origin,
            handle: data['handle'] as String,
            password: password,
            cancellation: OrderRequest(),
          );
      final denied = throwsA(isA<PersonalSessionException>());
      // Not even a certificate-valid connection exists under normal trust until
      // this *test* explicitly supplies its locally generated CA.
      await HttpOverrides.runZoned(() async {
        await expectLater(login(data['password'] as String), denied);
      }, createHttpClient: (_) => _DirectHttp().createHttpClient(null));
      await HttpOverrides.runZoned(() async {
        await expectLater(login('synthetic-wrong-password'), denied);
        final session = await login(data['password'] as String);
        try {
          final tenant = data['tenant'] as String;
          final company = data['company'] as String;
          final page = await session.tenants();
          expect(page.next, isNull);
          expect(page.choices.map((x) => x.id), [tenant]);
          expect((await session.companies(tenant)).map((x) => x.id), [company]);
          final orders = session.selectCompany(company);
          Future<AssignedOrderPage> list() async => AssignedOrderPage.fromReply(
            await orders.transport.get(orders.list(), OrderRequest()),
          );
          final assigned = await list();
          expect(assigned.items.map((row) => row.orderNumber), ['A-LIVE-OWN']);
          final item = assigned.items.single;
          final own = AssignedOrderDetail.fromReply(
            await orders.transport.get(
              orders.detail(item.assignmentId),
              OrderRequest(),
            ),
            item,
          );
          expect(own.assignment.assignmentId, item.assignmentId);
          expect(own.assignment.orderNumber, 'A-LIVE-OWN');
          final foreign = await orders.transport.get(
            orders.detail(data['foreignAssignment'] as String),
            OrderRequest(),
          );
          expect(foreign.status, 404);
          final labels = AssignedOrderLabels.fromReply(
            await orders.transport.get(
              orders.labels(item.assignmentId),
              OrderRequest(),
            ),
            item,
          );
          expect(labels.detail.projectRevision, own.projectRevision);
          expect(labels.detail.allocationRevision, own.allocationRevision);
          expect(labels.detail.taskId, own.taskId);
          expect(labels.detail.packageId, own.packageId);
          expect(labels.detail.orderId, own.orderId);
          expect(labels.detail.siteId, own.siteId);
          expect(labels.detail.assignment.assignmentId, item.assignmentId);
          expect(
            labels.detail.assignment.assignmentRevision,
            item.assignmentRevision,
          );
          expect(labels.detail.assignment.orderNumber, item.orderNumber);
          expect(labels.customer.name, 'Synthetischer Montagebetrieb');
          expect(labels.customer.revision, 1);
          expect(labels.site.name, 'Testhalle OWN');
          expect(labels.site.revision, 1);
          final foreignLabels = await orders.transport.get(
            orders.labels(data['foreignAssignment'] as String),
            OrderRequest(),
          );
          expect(foreignLabels.status, 404);
          expect(foreignLabels.body, isEmpty);
          final visit = AssignedOrderVisit.fromReply(
            await orders.transport.get(orders.visit(item.assignmentId), OrderRequest()),
            item,
          );
          expect(visit.labels.detail.allocationRevision, own.allocationRevision);
          expect(visit.startLabel, 'Geplanter Besuch · 03.02.2031 um 08:00 Uhr (Berlin, UTC+01:00)');
          final foreignVisit = await orders.transport.get(
            orders.visit(data['foreignAssignment'] as String),
            OrderRequest(),
          );
          expect(foreignVisit.status, 404);
          expect(foreignVisit.body, isEmpty);
          await step('labels-own');
          await step('withdraw');
          expect((await list()).items, isEmpty);
          final withdrawn = await orders.transport.get(
            orders.detail(item.assignmentId),
            OrderRequest(),
          );
          expect(withdrawn.status, 404);
          final withdrawnLabels = await orders.transport.get(
            orders.labels(item.assignmentId),
            OrderRequest(),
          );
          expect(withdrawnLabels.status, 404);
          expect(withdrawnLabels.body, isEmpty);
          final withdrawnVisit = await orders.transport.get(
            orders.visit(item.assignmentId),
            OrderRequest(),
          );
          expect(withdrawnVisit.status, 404);
          expect(withdrawnVisit.body, isEmpty);
          await step('labels-withdrawn');
          expect(session.isValid, isTrue);
          final logout = session.logout();
          expect(session.isValid, isFalse);
          expect(orders.isValid, isFalse);
          expect(await logout, isTrue);
          await step('logout', session.sessionId);
        } finally {
          if (session.isValid) await session.logout();
        }
        final expired = await login(data['password'] as String);
        try {
          await expired.tenants();
          await step('expire', expired.sessionId);
          await expectLater(expired.tenants(), denied);
          expect(expired.isValid, isFalse);
        } finally {
          if (expired.isValid) await expired.logout();
        }
        Future<PersonalOnlineSession> mfaLogin([String? code]) =>
            PersonalOnlineSession.signIn(
              origin,
              handle: data['mfaHandle'] as String,
              password: data['mfaPassword'] as String,
              code: code,
              cancellation: OrderRequest(),
            );
        await expectLater(mfaLogin(), denied);
        await step('mfa');
        final code = await File('${dir.path}/mfa.code').readAsString();
        final mfa = await mfaLogin(code);
        try {
          final tenant = data['tenant'] as String;
          final company = data['company'] as String;
          await mfa.tenants();
          await mfa.companies(tenant);
          final orders = mfa.selectCompany(company);
          final page = AssignedOrderPage.fromReply(
            await orders.transport.get(orders.list(), OrderRequest()),
          );
          expect(page.items.map((row) => row.orderNumber), ['A-LIVE-FOREIGN']);
          final item = page.items.single;
          final labels = AssignedOrderLabels.fromReply(
            await orders.transport.get(
              orders.labels(item.assignmentId),
              OrderRequest(),
            ),
            item,
          );
          expect(item.assignmentId, data['foreignAssignment']);
          expect(labels.detail.assignment.assignmentId, item.assignmentId);
          expect(
            labels.detail.assignment.assignmentRevision,
            item.assignmentRevision,
          );
          expect(labels.detail.assignment.orderNumber, item.orderNumber);
          expect(labels.customer.name, 'Synthetischer Montagebetrieb');
          expect(labels.customer.revision, 1);
          expect(labels.site.name, 'Testhalle FOREIGN');
          expect(labels.site.revision, 1);
          final visit = AssignedOrderVisit.fromReply(
            await orders.transport.get(orders.visit(item.assignmentId), OrderRequest()),
            item,
          );
          expect(visit.startLabel, 'Geplanter Besuch · 03.02.2031 um 09:00 Uhr (Berlin, UTC+01:00)');
          expect(visit.labels.site.name, 'Testhalle FOREIGN');
          await step('labels-mfa');
          await expectLater(mfaLogin(code), denied);
          expect(await mfa.logout(), isTrue);
        } finally {
          if (mfa.isValid) await mfa.logout();
        }
      }, createHttpClient: (_) => _DirectHttp().createHttpClient(trust));
    },
    skip: path == null,
  );
}
