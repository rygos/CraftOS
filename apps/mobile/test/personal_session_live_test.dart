import 'dart:convert';
import 'dart:io';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/main.dart';
import 'package:crypto/crypto.dart' show sha256;
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'fixtures/first_registration_lab.dart';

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
    final marker = File('${dir.path}/$name.tmp');
    await marker.writeAsString(id ?? '', flush: true);
    await marker.rename('${dir.path}/$name.request');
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

// Count calls to the real transport, without capturing headers, request
// bodies or identifiers in a trace. The database row alone cannot rule out
// an identical replay. This peer neither synthesizes nor alters a response.
final class _CountingClient implements HttpClient {
  _CountingClient(this._inner, this._observe);
  final HttpClient _inner;
  final void Function(String, Uri) _observe;

  @override
  set connectionTimeout(Duration? value) => _inner.connectionTimeout = value;

  @override
  Future<HttpClientRequest> openUrl(String method, Uri url) {
    _observe(method, url);
    return _inner.openUrl(method, url);
  }

  @override
  void close({bool force = false}) => _inner.close(force: force);

  @override
  dynamic noSuchMethod(Invocation invocation) =>
      throw UnsupportedError('Unexpected client operation');
}

Future<void> _firstUse(String path) async {
  final (data, origin, trust, dir, step) = await _fixture(path);
  final lab = FirstUseLab(dir, live: true)..install();
  var opened = 0;
  String? expected;
  void observe(String method, Uri url) {
    if (url.origin != origin.origin) {
      throw StateError('Unexpected first-use origin');
    }
    if (!url.path.endsWith('/authorizations')) return;
    opened++;
    if (method != 'POST' || url.path != expected || url.hasQuery ||
        url.hasFragment || opened != 1) {
      throw StateError('Unexpected first-use request');
    }
  }
  try {
    await HttpOverrides.runZoned(() async {
      final owner = await PersonalOnlineSession.signIn(
        origin,
        handle: data['handle'] as String,
        password: data['password'] as String,
        cancellation: OrderRequest(),
      );
      try {
        await owner.tenants();
        await owner.companies(data['tenant'] as String);
        owner.selectCompany(data['company'] as String);
        final page = await owner.ownDeviceProfiles(cancellation: OrderRequest());
        expect(page.count, 0);
        expect(lab.calls, isEmpty);
        final intent = owner.prepareOwnDeviceEnrollment(page, cancellation: OrderRequest())!;
        final candidate = intent.candidateDeviceId!;
        expected = '/api/v1/tenants/${data['tenant']}/identity/companies/'
            '${data['company']}/offline-access/$candidate/authorizations';
        expect(opened, 0);
        expect(lab.calls, isEmpty);
        expect(await intent.confirmFirstRegistration(), FirstRegistrationResult.verifiedButLocked);
        expect(lab.calls, ['probe', 'vacancy', 'reserve', 'presence', 'create', 'dispatch', 'seal', 'inspect']);
        expect(lab.creations, 1);
        expect(lab.count, 1);
        lab.reopen();
        expect(lab.phase, 'sealed');
        expect(lab.privateEvidence, isTrue);
        expect(lab.evidence['remaining'], 0);
        expect(await intent.confirmFirstRegistration(), FirstRegistrationResult.unavailable);
        expect(lab.calls.where((step) => step == 'dispatch'), hasLength(1));
        final fingerprint = sha256.convert(ascii.encode([
          owner.sessionId, candidate, lab.request, lab.evidence['keyDigest'],
          lab.evidence['issuedUtc'], lab.evidence['expiresUtc'],
        ].join('/')));
        await step('first-use-sealed', fingerprint.toString());
        expect(await owner.logout(), isTrue);
        expect(owner.isValid, isFalse);
        expect(await intent.confirmFirstRegistration(), FirstRegistrationResult.unavailable);
        expect(opened, 1);
        await step('first-use-logout');
      } finally {
        owner.invalidate();
      }
    }, createHttpClient: (_) =>
        _CountingClient(_DirectHttp().createHttpClient(trust), observe));
  } finally {
    lab.close();
  }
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
  if (path != null && Platform.environment['CRAFTOS_LIVE_FIRST_USE'] == '1') {
    TestWidgetsFlutterBinding.ensureInitialized();
    test(
      'synthetic first use through the current personal HTTPS owner, sealed only',
      () => _firstUse(path),
    );
  }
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
