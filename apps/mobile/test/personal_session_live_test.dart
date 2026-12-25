import 'dart:convert';
import 'dart:io';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';

class _DirectHttp extends HttpOverrides {}

void main() {
  final path = Platform.environment['CRAFTOS_LIVE_MOBILE_FILE'];
  test(
    'actual local Kestrel HTTPS personal access and current assignment',
    () async {
      final input = File(path!);
      expect(await input.stat().then((s) => s.mode & 0x3f), 0);
      final data =
          jsonDecode(await input.readAsString()) as Map<String, dynamic>;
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
