import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:craftos_mobile/auth/personal_online_page.dart';
import 'package:craftos_mobile/auth/own_device_profiles_page.dart';
import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/main.dart';
import 'package:craftos_mobile/system_connection.dart';
import 'package:craftos_mobile/system_panel.dart';
import 'package:flutter/services.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

String id(int value) =>
    '00000000-0000-0000-0000-0000000000${value.toString().padLeft(2, '0')}';

class _DirectHttp extends HttpOverrides {}

class Fixture {
  Fixture._(this.directory, this.server, this.trust);
  final Directory directory;
  final HttpServer server;
  final SecurityContext trust;
  final String access =
      'ss_${List.generate(64, (_) => Random.secure().nextInt(16).toRadixString(16)).join()}';
  final List<String> paths = [];
  final orderLists = <Uri>[];
  final List<String> completedPaths = [];
  Map<String, dynamic>? loginBody;
  bool redirect = false,
      wrongToken = false,
      duplicate = false,
      unauthorized = false,
      oversize = false;
  bool sparse = false, rejectLogin = false;
  List<String>? rawTypes;
  String? orderNumber;
  Map<String, Object?>? devicesReply;
  Future<void> Function(HttpRequest)? firstAuthorization;
  int sessionNumber = 8;
  final deviceMethods = <String>[];
  final deviceQueries = <String?>[];
  final deviceHasQuery = <bool>[];
  Completer<void>? deviceFinished;
  Duration lifetime = const Duration(minutes: 30);
  Completer<void>? arrived, release;
  Completer<void>? logoutArrived, logoutRelease;
  int logoutStatus = 204;
  Uri get origin => Uri.parse('https://127.0.0.1:${server.port}');
  static Future<Fixture> create() => createAt(0);

  static Future<Fixture> createAt(int port) async {
    final directory = Directory.systemTemp.createTempSync(
      'craftos-online-test-',
    );
    final cert = File('${directory.path}/cert.pem'),
        key = File('${directory.path}/tls.pem');
    final result = await Process.run('openssl', [
      'req',
      '-x509',
      '-newkey',
      'rsa:2048',
      '-nodes',
      '-days',
      '1',
      '-subj',
      '/CN=localhost',
      '-addext',
      'subjectAltName=IP:127.0.0.1',
      '-out',
      cert.path,
      '-keyout',
      key.path,
    ]);
    expect(result.exitCode, 0);
    final tls = SecurityContext()
      ..useCertificateChain(cert.path)
      ..usePrivateKey(key.path);
    final trust = SecurityContext(withTrustedRoots: false)
      ..setTrustedCertificates(cert.path);
    final server = await HttpServer.bindSecure(
      InternetAddress.loopbackIPv4,
      port,
      tls,
    );
    final fixture = Fixture._(directory, server, trust);
    server.listen(fixture._handle);
    return fixture;
  }

  Future<T> trusted<T>(Future<T> Function() action) => HttpOverrides.runZoned(
    action,
    createHttpClient: (_) => _DirectHttp().createHttpClient(trust),
  );
  Future<void> close() async {
    final pending = release;
    if (pending != null && !pending.isCompleted) pending.complete();
    final pendingLogout = logoutRelease;
    if (pendingLogout != null && !pendingLogout.isCompleted) pendingLogout.complete();
    await server.close(force: true);
    directory.deleteSync(recursive: true);
  }

  Future<PersonalOnlineSession> login({
    OrderRequest? request,
    String? code = '123456',
  }) => PersonalOnlineSession.signIn(
    origin,
    handle: 'synthetic',
    password: 'synthetic-password',
    code: code,
    cancellation: request ?? OrderRequest(),
  );

  Future<void> _handle(HttpRequest request) async {
    final path = request.uri.path;
    Completer<void>? finished;
    paths.add(path);
    final response = request.response;
    response.headers.contentType = ContentType.json;
    if (rawTypes case final types?) {
      response.headers.removeAll(HttpHeaders.contentTypeHeader);
      for (final value in types) {
        response.headers.add(HttpHeaders.contentTypeHeader, value);
      }
    }
    if (path == '/redirected') {
      response.statusCode = 404;
      await response.close();
      return;
    }
    if (path == '/api/v1/auth/login') {
      expect(request.headers.value(HttpHeaders.authorizationHeader), isNull);
      loginBody = jsonDecode(
        await utf8.decoder.bind(request).join(),
      ) as Map<String, dynamic>;
      if (redirect) {
        response.statusCode = 302;
        response.headers.set(HttpHeaders.locationHeader, '/redirected');
      } else if (rejectLogin) {
        response.statusCode = 401;
        response.write('synthetic internal details never shown');
      } else {
        final now = DateTime.now().toUtc();
        final result = {
          'access': wrongToken ? access.replaceFirst('ss_', 'at_') : access,
          'sessionId': id(sessionNumber),
          'expiresAt': now.add(lifetime).toIso8601String(),
          'absoluteEnd': now.add(const Duration(hours: 12)).toIso8601String(),
        };
        final json = jsonEncode(result);
        if (rawTypes case final types? when types.length > 1) {
          final socket = await response.detachSocket(writeHeaders: false);
          final bytes = utf8.encode(json);
          socket.write('HTTP/1.1 200 OK\r\n');
          for (final type in types) {
            socket.write('Content-Type: $type\r\n');
          }
          socket.write(
            'Content-Length: ${bytes.length}\r\nConnection: close\r\n\r\n',
          );
          socket.add(bytes);
          await socket.flush();
          await socket.close();
          return;
        }
        response.write(
          duplicate
              ? json.replaceFirst('"access":', '"access":"bad","access":')
              : json,
        );
      }
    } else {
      expect(
        request.headers.value(HttpHeaders.authorizationHeader),
        'Bearer $access',
      );
      if (path == '/api/v1/sessions/${id(sessionNumber)}' && request.method == 'DELETE') {
        logoutArrived?.complete();
        await logoutRelease?.future;
        response.statusCode = logoutStatus;
      } else if (unauthorized) {
        response.statusCode = 401;
      } else if (firstAuthorization != null && request.method == 'POST' &&
          path.startsWith('/api/v1/tenants/${id(4)}/identity/companies/${id(6)}/offline-access/') &&
          path.endsWith('/authorizations')) {
        await firstAuthorization!(request);
        return;
      } else if (path == '/api/v1/tenants/choices') {
        response.write(
          jsonEncode({
            'items': sparse
                ? [
                    {'id': id(4), 'name': 'Nord'},
                  ]
                : [
                    {'id': id(4), 'name': 'Nord'},
                    {'id': id(2), 'name': 'Süd'},
                  ],
            'next': sparse ? id(3) : null,
          }),
        );
      } else if (path == '/api/v1/tenants/${id(4)}/organization') {
        response.write(
          jsonEncode({
            'revision': 1,
            'groups': [],
            'companies': [
              {'id': id(6), 'name': 'Werkstatt', 'groupId': null},
              {'id': id(7), 'name': 'Service', 'groupId': null},
            ],
            'selected': null,
          }),
        );
      } else if (path ==
              '/api/v1/tenants/${id(4)}/scheduling/companies/${id(6)}/mobile-orders/${id(9)}' ||
          path ==
              '/api/v1/tenants/${id(4)}/scheduling/companies/${id(6)}/mobile-orders/${id(9)}/labels-v1') {
        expect(request.method, 'GET');
        expect(request.uri.hasQuery, isFalse);
        final labels = path.endsWith('/labels-v1');
        response.write(
          jsonEncode({
            if (labels) 'schemaVersion': 1,
            'projectRevision': 7,
            'assignment': {
              'assignmentId': id(9),
              'assignmentRevision': 1,
              'allocationRevision': 2,
              'taskId': id(10),
              'packageId': id(11),
              'orderId': id(12),
              'orderNumber': 'A-01',
              'siteId': id(13),
            },
            if (labels) 'customer': {'name': 'Nordhafen GmbH', 'revision': 8},
            if (labels) 'site': {'name': 'Heizraum West', 'revision': 9},
          }),
        );
      } else if (path == '/api/v1/tenants/${id(4)}/identity/companies/${id(6)}/offline-access') {
        deviceMethods.add(request.method);
        deviceQueries.add(request.uri.queryParameters['after']);
        deviceHasQuery.add(request.uri.hasQuery);
        // Keep this response independent of a newer in-flight request.
        final body = jsonEncode(devicesReply);
        finished = deviceFinished;
        arrived?.complete();
        await release?.future;
        response.write(body);
      } else if (path.contains('/mobile-orders')) {
        expect(request.method, 'GET');
        orderLists.add(request.uri);
        arrived?.complete();
        await release?.future;
        if (oversize) {
          response.write('a' * (assignedOrderBodyLimit + 1));
        } else {
          response.write(
            jsonEncode({
              'items': [
                if (orderNumber case final value?)
                  {
                    'assignmentId': id(9),
                    'assignmentRevision': 1,
                    'orderNumber': value,
                  },
              ],
              'next': null,
            }),
          );
        }
      } else {
        response.statusCode = 404;
      }
    }
    try {
      await response.close();
      completedPaths.add(path);
    } catch (_) {
      /* canceled test request */
    } finally {
      finished?.complete();
    }
  }
}

Map<String, Object?> deviceReply(List<int> devices, {String? next,
    int account = 10, int membership = 11, int company = 6, int session = 8,
    String state = 'active', String observed = '2026-12-01T10:00:00Z'}) => {
  'scope': {'tenantId': id(4), 'companyId': id(company), 'userId': id(account),
    'membershipId': id(membership), 'sessionId': id(session)},
  'hours': 72,
  'serverTime': observed,
  'devices': [
    for (final device in devices)
      {'deviceId': id(device), 'revision': 1,
        'recordedAt': '2026-12-01T09:00:00Z',
        'expiresAt': state == 'revoked' ? null : '2026-12-04T09:00:00Z',
        'state': state},
  ],
  'next': next,
};

void main() {
  test('own device directory is GET only, exact selected scope and bounded cursor', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        try {
          await session.tenants();
          await session.companies(id(4));
          session.selectCompany(id(6));
          final denied = throwsA(isA<PersonalSessionException>());
          Future<OwnDeviceProfilePage> loadFirst(OrderRequest request) {
            fixture.devicesReply = deviceReply(
              List.generate(25, (i) => i + 20), next: id(44),
            );
            return session.ownDeviceProfiles(cancellation: request);
          }

          void expectRetired(OwnDeviceProfilePage page) {
            expect(page.isCurrent, isFalse);
            expect(page.count, 0);
            expect(page.hasNext, isFalse);
            expect(page.displayAt(0), isNull);
            expect(page.observedAt, isNull);
          }

          final first = await loadFirst(OrderRequest());
          expect(first.count, 25);
          expect(first.observedAt, DateTime.utc(2026, 12, 1, 10));
          expect(first.displayAt(0)?.device, id(20));
          expect(first.hasNext, isTrue);
          fixture.devicesReply = deviceReply([45], account: 12);
          await expectLater(session.ownDeviceProfiles(previous: first,
              cancellation: OrderRequest()), throwsA(isA<PersonalSessionException>()));
          expectRetired(first);
          await expectLater(session.ownDeviceProfiles(previous: first,
              cancellation: OrderRequest()), denied);
          final retry = await loadFirst(OrderRequest());
          fixture.devicesReply = deviceReply([44]);
          await expectLater(session.ownDeviceProfiles(previous: retry,
              cancellation: OrderRequest()), throwsA(isA<PersonalSessionException>()));
          expectRetired(retry);

          final token = OrderRequest();
          final current = await loadFirst(token);
          await expectLater(session.ownDeviceProfiles(cancellation: token), denied);
          await expectLater(session.ownDeviceProfiles(previous: current,
              cancellation: token), denied);
          expect(current.hasNext, isTrue);
          fixture.devicesReply = deviceReply([45]);
          final loading = session.ownDeviceProfiles(previous: current,
              cancellation: OrderRequest());
          expectRetired(current);
          final second = await loading;
          expectRetired(current);
          await expectLater(session.ownDeviceProfiles(previous: current,
              cancellation: OrderRequest()), denied);
          await expectLater(session.ownDeviceProfiles(cancellation: token), denied);
          expect(second.displayAt(0)?.device, id(45));
          expect(second.hasNext, isFalse);
          final reloaded = await loadFirst(OrderRequest());
          expectRetired(second);
          expect(reloaded.count, 25);
          expect(fixture.deviceMethods, everyElement('GET'));
          expect(fixture.deviceQueries, [
            null, id(44), null, id(44), null, id(44), null,
          ]);
          session.selectCompany(id(6));
          expectRetired(reloaded);
          expect(first.count, 0);
          expect(first.observedAt, isNull);
          expect(second.displayAt(0), isNull);
          await expectLater(session.ownDeviceProfiles(previous: first,
              cancellation: OrderRequest()), throwsA(isA<PersonalSessionException>()));
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test('device reply rejects foreign scope/session, duplicate IDs and invalid cursor', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        try {
          await session.tenants();
          await session.companies(id(4));
          session.selectCompany(id(6));
          for (final reply in [
            deviceReply([20], company: 7),
            deviceReply([20], session: 9),
            deviceReply([20, 20]),
            deviceReply([20], next: id(20)),
            deviceReply([], account: 0),
            deviceReply([], membership: 0),
            deviceReply([])..['extra'] = true,
            deviceReply([])..['serverTime'] = '2026-12-01T10:00:00.0000001Z',
            deviceReply([])..['hours'] = 721,
            deviceReply([])..['devices'] = [{'deviceId': id(20)}],
            deviceReply(List.generate(26, (i) => i + 20)),
          ]) {
            fixture.devicesReply = reply;
            await expectLater(session.ownDeviceProfiles(cancellation: OrderRequest()),
                throwsA(isA<PersonalSessionException>()));
          }
          fixture.devicesReply = deviceReply([]);
          final empty = await session.ownDeviceProfiles(cancellation: OrderRequest());
          expect(empty.count, 0);
          expect(empty.hasNext, isFalse);
          fixture.devicesReply = deviceReply([20]);
          fixture.arrived = Completer<void>();
          fixture.release = Completer<void>();
          final pending = session.ownDeviceProfiles(cancellation: OrderRequest());
          final denied = expectLater(pending, throwsA(isA<PersonalSessionException>()));
          await fixture.arrived!.future;
          session.selectCompany(id(6));
          fixture.release!.complete();
          await denied;
          expect(empty.isCurrent, isFalse);
          expect(fixture.deviceMethods, everyElement('GET'));
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test('directory keeps its owner on reload and rejects shared in-flight GETs', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        try {
          final denied = throwsA(isA<PersonalSessionException>());
          await expectLater(
            session.ownDeviceProfiles(cancellation: OrderRequest()),
            denied,
          );
          await session.tenants();
          await session.companies(id(4));
          final orders = session.selectCompany(id(6));
          final request = OrderRequest();
          fixture.devicesReply = deviceReply([20]);
          fixture.arrived = Completer<void>();
          fixture.release = Completer<void>();
          final pending = session.ownDeviceProfiles(cancellation: request);
          await fixture.arrived!.future.timeout(const Duration(seconds: 5));
          try {
            await expectLater(orders.transport.get(orders.list(), request), denied);
            await expectLater(session.ownDeviceProfiles(cancellation: request), denied);
            await expectLater(session.ownDeviceProfiles(cancellation: OrderRequest()), denied);
            expect(fixture.paths.where((path) => path.endsWith('/mobile-orders')), isEmpty);
          } finally {
            fixture.release!.complete();
          }
          final page = await pending;
          fixture.arrived = null;
          fixture.release = null;
          expect(page.count, 1);
          request.cancel();
          expect(page.displayAt(0), isNull);
          expect(page.observedAt, isNull);
          for (final changed in [
            deviceReply([21], membership: 12),
            deviceReply([21], account: 12),
          ]) {
            fixture.devicesReply = changed;
            await expectLater(
              session.ownDeviceProfiles(cancellation: OrderRequest()),
              denied,
            );
          }
          expect(fixture.deviceMethods, ['GET', 'GET', 'GET']);
          expect(fixture.deviceHasQuery, [false, false, false]);
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test('a held canceled directory read cannot block or replace a fresh page', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        final release = Completer<void>();
        final finished = Completer<void>();
        try {
          await session.tenants();
          await session.companies(id(4));
          session.selectCompany(id(6));
          fixture.devicesReply = deviceReply([20]);
          fixture.arrived = Completer<void>();
          fixture.release = release;
          fixture.deviceFinished = finished;
          final token = OrderRequest();
          final denied = expectLater(session.ownDeviceProfiles(cancellation: token),
              throwsA(isA<PersonalSessionException>()));
          await fixture.arrived!.future.timeout(const Duration(seconds: 5));
          fixture.arrived = null;
          fixture.release = null;
          fixture.deviceFinished = null;
          fixture.devicesReply = deviceReply([21]);
          token.cancel();
          final fresh = await session.ownDeviceProfiles(cancellation: OrderRequest());
          expect(fresh.displayAt(0)?.device, id(21));
          expect(finished.isCompleted, isFalse);
          release.complete();
          await finished.future.timeout(const Duration(seconds: 5));
          await denied;
          expect(fresh.displayAt(0)?.device, id(21));
          expect(fixture.deviceMethods, ['GET', 'GET']);
        } finally {
          if (!release.isCompleted) release.complete();
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test('directory state must match the server observation, including rollback', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        try {
          await session.tenants();
          await session.companies(id(4));
          session.selectCompany(id(6));
          const before = '2026-12-01T08:59:59.999999Z';
          const issued = '2026-12-01T09:00:00Z';
          const expires = '2026-12-04T09:00:00Z';
          const after = '2026-12-04T09:00:00.000001Z';
          Future<OwnDeviceProfilePage> read(String state, String observed) {
            fixture.devicesReply = deviceReply([20], state: state, observed: observed);
            return session.ownDeviceProfiles(cancellation: OrderRequest());
          }

          for (final (state, time) in [
            ('active', issued),
            ('expired', expires),
            ('reauthorization-required', before),
            ('revoked', after),
          ]) {
            final page = await read(state, time);
            expect(page.displayAt(0)?.state, state);
            expect(page.observedAt, DateTime.parse(time));
          }
          for (final (state, time) in [
            ('active', before),
            ('active', expires),
            ('expired', issued),
            ('reauthorization-required', expires),
            ('reauthorization-required', after),
          ]) {
            final page = await read('active', issued);
            expect(page.count, 1);
            await expectLater(read(state, time), throwsA(isA<PersonalSessionException>()));
            expect(page.isCurrent, isFalse);
            expect(page.displayAt(0), isNull);
          }
          fixture.devicesReply = deviceReply([21], membership: 12);
          await expectLater(session.ownDeviceProfiles(cancellation: OrderRequest()),
              throwsA(isA<PersonalSessionException>()));
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test('observed device page is invalidated on actual 401', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        try {
          await session.tenants();
          await session.companies(id(4));
          session.selectCompany(id(6));
          fixture.devicesReply = deviceReply([20]);
          final observed = await session.ownDeviceProfiles(cancellation: OrderRequest());
          expect(observed.displayAt(0)?.device, id(20));
          fixture.unauthorized = true;
          await expectLater(session.ownDeviceProfiles(cancellation: OrderRequest()),
              throwsA(isA<PersonalSessionException>()));
          expect(session.isValid, isFalse);
          expect(observed.displayAt(0), isNull);
          expect(observed.observedAt, isNull);
          expect(observed.count, 0);
          expect(fixture.paths.last,
              '/api/v1/tenants/${id(4)}/identity/companies/${id(6)}/offline-access');
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  testWidgets('explicit device row selection is only a server observation', (tester) async {
    final fixture = (await tester.runAsync(Fixture.create))!;
    try {
      await fixture.trusted(() async {
        final session = (await tester.runAsync(() async {
          final session = await fixture.login();
          await session.tenants();
          await session.companies(id(4));
          session.selectCompany(id(6));
          return session;
        }))!;
        try {
          fixture.devicesReply = deviceReply([20]);
          await tester.pumpWidget(MaterialApp(
            home: Scaffold(body: OwnDeviceProfilesPage(session: session)),
          ));
          final unconfirmed = find.textContaining(
            'Die Registrierung auf diesem Gerät bleibt hier unbestätigt.',
          );
          expect(unconfirmed, findsOneWidget);
          expect(fixture.deviceMethods, isEmpty);
          await tester.runAsync(() async {
            await tester.tap(find.text('Geräteprofile laden'));
          });
          final row = find.textContaining(id(20));
          final deadline = DateTime.now().add(const Duration(seconds: 5));
          while (row.evaluate().isEmpty) {
            if (DateTime.now().isAfter(deadline)) {
              throw StateError('Expected actual TLS device directory');
            }
            await tester.runAsync(() async {
              await Future<void>.delayed(const Duration(milliseconds: 20));
            });
            await tester.pump();
          }
          expect(unconfirmed, findsOneWidget);
          final reads = List<String>.of(fixture.paths);
          await tester.tap(row);
          await tester.pump();
          expect(unconfirmed, findsOneWidget);
          expect(
            find.textContaining('Die Auswahl erteilt keine Offline-Freigabe.'),
            findsOneWidget,
          );
          expect(find.textContaining('Lokaler Schlüssel nicht geprüft'), findsOneWidget);
          expect(find.textContaining('Beim Laden serverseitig aktiv'), findsOneWidget);
          expect(find.textContaining('Serverstand (UTC): 2026-12-01T10:00:00.000Z'), findsOneWidget);
          expect(find.textContaining('Gemeldeter Ablauf (UTC): 2026-12-04T09:00:00.000Z'), findsOneWidget);
          expect(fixture.paths, reads);
          expect(fixture.deviceMethods, ['GET']);
          session.selectCompany(id(6));
          await tester.pump();
          expect(find.textContaining(id(20)), findsNothing);
          expect(find.textContaining('Serverstand (UTC)'), findsNothing);
          expect(find.textContaining('Die Auswahl erteilt'), findsNothing);
          expect(find.text('Geräteauswahl geschlossen.'), findsOneWidget);
          await tester.pumpWidget(const SizedBox.shrink());
          // Reopen the view only. This does not simulate a process restart.
          await tester.pumpWidget(MaterialApp(
            home: Scaffold(body: OwnDeviceProfilesPage(session: session)),
          ));
          await tester.pumpAndSettle();
          expect(unconfirmed, findsOneWidget);
          expect(row, findsNothing);
          expect(find.textContaining('Ausgewählt:'), findsNothing);
          expect(fixture.paths, reads);
          expect(fixture.deviceMethods, ['GET']);
          await tester.pumpWidget(const SizedBox.shrink());
        } finally {
          await tester.runAsync(session.logout);
        }
      });
    } finally {
      await tester.runAsync(fixture.close);
    }
  });

  test('HTTPS personal login TOTP, server scopes, own-order transport and logout', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        expect(fixture.loginBody, {
          'handle': 'synthetic',
          'password': 'synthetic-password',
          'device': 'CraftOS Mobil',
          'code': '123456',
        });
        await expectLater(
          session.companies(id(9)),
          throwsA(isA<PersonalSessionException>()),
        );
        final page = await session.tenants();
        expect(page.choices.map((x) => x.id), [id(4), id(2)]);
        final companies = await session.companies(id(4));
        expect(companies.map((x) => x.name), ['Werkstatt', 'Service']);
        expect(
          () => session.selectCompany(id(9)),
          throwsA(isA<PersonalSessionException>()),
        );
        final orders = session.selectCompany(id(6));
        expect(
          AssignedOrderPage.fromReply(
            await orders.transport.get(orders.list(), OrderRequest()),
          ).items,
          isEmpty,
        );
        final second = session.selectCompany(id(7));
        expect(orders.isValid, isFalse);
        await expectLater(
          orders.transport.get(
            Uri(
              path:
                  '/api/v1/tenants/${id(4)}/scheduling/companies/${id(6)}/mobile-orders',
            ),
            OrderRequest(),
          ),
          throwsA(isA<PersonalSessionException>()),
        );
        expect(second.isValid, isTrue);
        expect(await session.logout(), isTrue);
        expect(session.isValid, isFalse);
        expect(second.isValid, isFalse);
        expect(fixture.paths.last, '/api/v1/sessions/${id(8)}');
      });
    } finally {
      await fixture.close();
    }
  });

  test('HTTPS exact labels GET stays within selected company and prior route grammar', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        await session.tenants();
        await session.companies(id(4));
        final orders = session.selectCompany(id(6));
        fixture.orderNumber = 'A-01';
        final selected = AssignedOrderPage.fromReply(
          await orders.transport.get(orders.list(), OrderRequest()),
        ).items.single;
        final base = '/api/v1/tenants/${id(4)}/scheduling/companies/${id(6)}/mobile-orders';
        final detailUri = orders.detail(selected.assignmentId);
        final labelsUri = orders.labels(selected.assignmentId);
        expect(labelsUri.toString(), '$base/${id(9)}/labels-v1');
        expect(
          AssignedOrderDetail.fromReply(
            await orders.transport.get(detailUri, OrderRequest()),
            selected,
          ).allocationRevision,
          2,
        );
        final labels = AssignedOrderLabels.fromReply(
          await orders.transport.get(labelsUri, OrderRequest()),
          selected,
        );
        expect(labels.customer.name, 'Nordhafen GmbH');
        expect(labels.site.name, 'Heizraum West');
        expect(labels.detail.assignment.assignmentId, selected.assignmentId);
        expect(fixture.paths.last, labelsUri.path);
        final cursor = orders.list(after: id(8));
        final refreshed = AssignedOrderPage.fromReply(
          await orders.transport.get(cursor, OrderRequest()),
          after: id(8),
        );
        expect(refreshed.items.single.assignmentId, id(9));
        expect(fixture.orderLists, [orders.list(), cursor]);
        final before = fixture.paths.length;
        final denied = throwsA(isA<PersonalSessionException>());
        for (final uri in [
          Uri(path: '$base/${id(9)}/labels-v1/extra'),
          Uri(path: '$base/${id(9)}/labels-v2'),
          Uri(path: '$base/${id(9)}/LABELS-v1'),
          Uri(path: '$base/${id(9)}/edit'),
          Uri(path: '$base//${id(9)}/labels-v1'),
          Uri(path: '$base/${id(9)}/labels-v1/'),
          Uri.parse('$base/${id(9)}%2Flabels-v1'),
          Uri.parse('$base/${id(9)}/labels-v1%2Fextra'),
          Uri(path: '$base/invalid/labels-v1'),
          labelsUri.replace(queryParameters: const <String, String>{}),
          labelsUri.replace(queryParameters: {'after': id(9)}),
          labelsUri.replace(fragment: 'other'),
          fixture.origin.resolveUri(labelsUri),
          Uri(path: labelsUri.path.replaceFirst('/companies/${id(6)}/', '/companies/${id(7)}/')),
          Uri(path: labelsUri.path.replaceFirst('/tenants/${id(4)}/', '/tenants/${id(2)}/')),
        ]) {
          await expectLater(
            orders.transport.get(uri, OrderRequest()),
            denied,
          );
          expect(fixture.paths, hasLength(before));
        }
        final next = session.selectCompany(id(7));
        expect(orders.isValid, isFalse);
        for (final transport in [orders.transport, next.transport]) {
          await expectLater(transport.get(cursor, OrderRequest()), denied);
        }
        expect(fixture.orderLists, hasLength(2));
        await expectLater(
          orders.transport.get(labelsUri, OrderRequest()),
          denied,
        );
        expect(fixture.paths, hasLength(before));
        fixture.unauthorized = true;
        await expectLater(
          next.transport.get(next.labels(id(9)), OrderRequest()),
          denied,
        );
        expect(session.isValid, isFalse);
        expect(next.isValid, isFalse);
        expect(fixture.paths, hasLength(before + 1));
      });
    } finally {
      await fixture.close();
    }
  });

  test('reject HTTP, redirects, API token, duplicate response and failed login without fallback', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final denied = throwsA(isA<PersonalSessionException>());
        await expectLater(
          PersonalOnlineSession.signIn(
            fixture.origin.replace(scheme: 'http'),
            handle: 'x',
            password: 'x',
            cancellation: OrderRequest(),
          ),
          denied,
        );
        expect(fixture.paths, isEmpty);
        fixture.redirect = true;
        await expectLater(fixture.login(), denied);
        expect(fixture.paths, ['/api/v1/auth/login']);
        fixture.redirect = false;
        fixture.wrongToken = true;
        await expectLater(fixture.login(), denied);
        fixture.wrongToken = false;
        fixture.duplicate = true;
        await expectLater(fixture.login(), denied);
        fixture.duplicate = false;
        fixture.rejectLogin = true;
        await expectLater(fixture.login(), denied);
        expect(fixture.paths.every((p) => p == '/api/v1/auth/login'), isTrue);
      });
    } finally {
      await fixture.close();
    }
  });

  test('sparse authorized tenant pages retain exclusive cursor, no arbitrary company selection', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login(code: null);
        try {
          expect(fixture.loginBody!.containsKey('code'), isFalse);
          fixture.sparse = true;
          final page = await session.tenants();
          expect(page.next, id(3));
          expect(page.choices.single.id, id(4));
          await expectLater(
            session.companies(id(3)),
            throwsA(isA<PersonalSessionException>()),
          );
          expect(
            fixture.paths.contains('/api/v1/tenants/${id(3)}/organization'),
            isFalse,
          );
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test(
    '401 clears captured personal and order scope, no subsequent requests',
    () async {
      final fixture = await Fixture.create();
      try {
        await fixture.trusted(() async {
          final session = await fixture.login();
          await session.tenants();
          await session.companies(id(4));
          final orders = session.selectCompany(id(6));
          final path = orders.list();
          fixture.unauthorized = true;
          await expectLater(
            orders.transport.get(path, OrderRequest()),
            throwsA(isA<PersonalSessionException>()),
          );
          expect(session.isValid, isFalse);
          expect(orders.isValid, isFalse);
          final count = fixture.paths.length;
          await expectLater(
            session.tenants(),
            throwsA(isA<PersonalSessionException>()),
          );
          expect(fixture.paths.length, count);
        });
      } finally {
        await fixture.close();
      }
    },
  );

  test('canceled request and context transition do not return late data, same session can continue', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        try {
          await session.tenants();
          await session.companies(id(4));
          final orders = session.selectCompany(id(6));
          fixture.arrived = Completer<void>();
          fixture.release = Completer<void>();
          final request = OrderRequest();
          final waiting = expectLater(
            orders.transport.get(orders.list(), request),
            throwsA(isA<PersonalSessionException>()),
          );
          await fixture.arrived!.future;
          request.cancel();
          await waiting;
          fixture.release!.complete();
          fixture.release = null;
          fixture.arrived = null;
          expect(session.isValid, isTrue);
          final next = session.selectCompany(id(7));
          expect(orders.isValid, isFalse);
          expect(
            AssignedOrderPage.fromReply(
              await next.transport.get(next.list(), OrderRequest()),
            ).items,
            isEmpty,
          );
        } finally {
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test('short server expiry invalidates order scope; oversized response cannot become visible', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        var session = await fixture.login();
        await session.tenants();
        await session.companies(id(4));
        final orders = session.selectCompany(id(6));
        fixture.oversize = true;
        await expectLater(
          orders.transport.get(orders.list(), OrderRequest()),
          throwsA(isA<PersonalSessionException>()),
        );
        expect(session.isValid, isTrue);
        await session.logout();
        fixture.oversize = false;
        fixture.lifetime = const Duration(seconds: 1);
        session = await fixture.login();
        await session.invalidations.first;
        expect(session.isValid, isFalse);
        final count = fixture.paths.length;
        await expectLater(
          session.tenants(),
          throwsA(isA<PersonalSessionException>()),
        );
        expect(fixture.paths.length, count);
      });
    } finally {
      await fixture.close();
    }
  });

  testWidgets('personal login screen refuses cleartext origin', (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        home: PersonalOnlinePage(origin: Uri.parse('http://127.0.0.1:5180')),
      ),
    );
    expect(
      find.textContaining('HTTPS-Serveradresse erforderlich'),
      findsOneWidget,
    );
    expect(find.byType(TextField), findsNothing);
    expect(find.text('Persönlich anmelden'), findsNothing);
  });
  testWidgets(
    'personal page performs real TLS login, scoped choice and local logout',
    (tester) async {
      final fixture = (await tester.runAsync(Fixture.create))!;
      Future<void> waitPath(String path) async {
        final deadline = DateTime.now().add(const Duration(seconds: 5));
        while (!fixture.paths.contains(path)) {
          if (DateTime.now().isAfter(deadline)) {
            throw StateError('Expected test request');
          }
          await Future<void>.delayed(const Duration(milliseconds: 20));
        }
        await Future<void>.delayed(const Duration(milliseconds: 80));
      }

      // Real HTTP I/O is not driven by WidgetTester's fake clock. Wait for
      // the new response and its actual rendered result, not a fixed sleep.
      Future<void> waitResult(String path, int before, Finder result) async {
        final deadline = DateTime.now().add(const Duration(seconds: 5));
        while (fixture.completedPaths.where((p) => p == path).length <=
                before ||
            result.evaluate().isEmpty) {
          if (DateTime.now().isAfter(deadline)) {
            throw StateError(
              'Expected completed test response and rendered result: $path',
            );
          }
          await tester.runAsync(() async {
            await Future<void>.delayed(const Duration(milliseconds: 20));
          });
          await tester.pump();
        }
      }

      try {
        await fixture.trusted(() async {
          await tester.pumpWidget(
            MaterialApp(home: PersonalOnlinePage(origin: fixture.origin)),
          );
          await tester.enterText(find.byType(TextField).at(0), 'synthetic');
          await tester.enterText(
            find.byType(TextField).at(1),
            'synthetic-password',
          );
          await tester.enterText(find.byType(TextField).at(2), '123456');
          await tester.runAsync(() async {
            await tester.tap(find.text('Persönlich anmelden'));
            await waitPath('/api/v1/tenants/choices');
          });
          await tester.pumpAndSettle();
          expect(find.text('Mandant wählen'), findsOneWidget);
          expect(find.text('Nord'), findsOneWidget);
          expect(find.text('synthetic-password'), findsNothing);
          await tester.runAsync(() async {
            await tester.tap(find.text('Nord'));
            await waitPath('/api/v1/tenants/${id(4)}/organization');
          });
          await tester.pumpAndSettle();
          expect(find.text('Gesellschaft wählen'), findsOneWidget);
          fixture.orderNumber = 'STALE';
          await tester.runAsync(() async {
            fixture.arrived = Completer<void>();
            fixture.release = Completer<void>();
            await tester.tap(find.text('Werkstatt'));
            await tester.pump();
            await waitPath(
              '/api/v1/tenants/${id(4)}/scheduling/companies/${id(6)}/mobile-orders',
            );
            expect(fixture.arrived!.isCompleted, isTrue);
          });
          tester.binding.handleAppLifecycleStateChanged(
            AppLifecycleState.inactive,
          );
          await tester.pump();
          expect(
            find.text('Online-Ansicht im Hintergrund gesperrt.'),
            findsOneWidget,
          );
          expect(find.text('Auftrag STALE'), findsNothing);
          fixture.release!.complete();
          fixture.release = null;
          fixture.arrived = null;
          final priorChoices = fixture.paths
              .where((p) => p == '/api/v1/tenants/choices')
              .length;
          await tester.runAsync(() async {
            tester.binding.handleAppLifecycleStateChanged(
              AppLifecycleState.resumed,
            );
            final deadline = DateTime.now().add(const Duration(seconds: 5));
            while (fixture.paths
                    .where((p) => p == '/api/v1/tenants/choices')
                    .length <=
                priorChoices) {
              if (DateTime.now().isAfter(deadline)) {
                throw StateError('Expected renewed context query');
              }
              await Future<void>.delayed(const Duration(milliseconds: 20));
            }
            await Future<void>.delayed(const Duration(milliseconds: 80));
          });
          await tester.pumpAndSettle();
          expect(find.text('Mandant wählen'), findsOneWidget);
          expect(find.text('Auftrag STALE'), findsNothing);
          fixture.orderNumber = null;
          final companyPath = '/api/v1/tenants/${id(4)}/organization';
          final priorCompany = fixture.completedPaths
              .where((p) => p == companyPath)
              .length;
          await tester.runAsync(() async {
            await tester.tap(find.text('Nord'));
          });
          await waitResult(
            companyPath,
            priorCompany,
            find.text('Gesellschaft wählen'),
          );
          await tester.pumpAndSettle();
          expect(find.text('Gesellschaft wählen'), findsOneWidget);
          final orderPath =
              '/api/v1/tenants/${id(4)}/scheduling/companies/${id(6)}/mobile-orders';
          final priorOrder = fixture.completedPaths
              .where((p) => p == orderPath)
              .length;
          await tester.runAsync(() async {
            fixture.arrived = Completer<void>();
            fixture.release = Completer<void>();
            await tester.tap(find.text('Werkstatt'));
            await tester.pump();
            await fixture.arrived!.future.timeout(const Duration(seconds: 5));
          });
          // Real TLS response intentionally held: the old empty result must
          // not be asserted before the server has actually answered.
          expect(find.text('Keine zugewiesenen Aufträge.'), findsNothing);
          fixture.release!.complete();
          await waitResult(
            orderPath,
            priorOrder,
            find.text('Keine zugewiesenen Aufträge.'),
          );
          fixture.release = null;
          fixture.arrived = null;
          await tester.pumpAndSettle();
          expect(find.text('Keine zugewiesenen Aufträge.'), findsOneWidget);
          await tester.runAsync(() async {
            await tester.tap(find.text('Abmelden'));
            await waitPath('/api/v1/sessions/${id(8)}');
          });
          await tester.pumpAndSettle();
          expect(find.text('Keine zugewiesenen Aufträge.'), findsNothing);
          expect(find.text('Lokal abgemeldet.'), findsOneWidget);
          expect(find.text('synthetic-password'), findsNothing);
          await tester.pumpWidget(const SizedBox.shrink());
        });
      } finally {
        await tester.runAsync(fixture.close);
      }
    },
  );
  testWidgets('application navigation retains one session; hidden requests cancel and logout warning persists', (tester) async {
    final fixture = (await tester.runAsync(Fixture.create))!;
    const loginPath = '/api/v1/auth/login';
    const choicesPath = '/api/v1/tenants/choices';
    final logoutPath = '/api/v1/sessions/${id(8)}';
    int count(String path) => fixture.paths.where((p) => p == path).length;

    Future<void> waitResult(Finder result, String path, int expected) async {
      final deadline = DateTime.now().add(const Duration(seconds: 5));
      while (result.evaluate().isEmpty ||
          fixture.completedPaths.where((p) => p == path).length < expected) {
        if (DateTime.now().isAfter(deadline)) {
          throw StateError('Expected response and rendered result: $path');
        }
        await tester.runAsync(() async {
          await Future<void>.delayed(const Duration(milliseconds: 20));
        });
        await tester.pump();
      }
    }

    try {
      await fixture.trusted(() async {
        await tester.pumpWidget(MainApp(
          connection: () async => const SystemConnection.ready(),
          apiOrigin: fixture.origin,
        ));
        await tester.pump();
        await tester.tap(find.text('Persönlich anmelden'));
        await tester.pump();
        await tester.enterText(find.byType(TextField).at(0), 'synthetic');
        await tester.enterText(find.byType(TextField).at(1), 'synthetic-password');
        await tester.runAsync(() async {
          await tester.tap(find.text('Persönlich anmelden'));
        });
        await waitResult(find.text('Mandant wählen'), choicesPath, 1);
        // The offstage home cannot receive focus or start its routes.
        final hiddenHome = find.byType(SystemPanel, skipOffstage: false);
        expect(tester.widget<SystemPanel>(hiddenHome).visible, isFalse);
        final hiddenMeasure = find.ancestor(
          of: find.text('Manuelles Aufmaß', skipOffstage: false),
          matching: find.byWidgetPredicate(
            (widget) => widget is OutlinedButton,
            skipOffstage: false,
          ),
        );
        expect(tester.widget<OutlinedButton>(hiddenMeasure).onPressed, isNull);
        for (var i = 0; i < 8; i++) {
          await tester.sendKeyEvent(LogicalKeyboardKey.tab);
          await tester.pump();
          expect(FocusManager.instance.primaryFocus?.context
              ?.findAncestorWidgetOfExactType<SystemPanel>(), isNull);
        }
        // Hold an actual scoped order query across the navigation transition.
        final companyPath = '/api/v1/tenants/${id(4)}/organization';
        await tester.runAsync(() async {
          await tester.tap(find.text('Nord'));
        });
        await waitResult(find.text('Gesellschaft wählen'), companyPath, 1);
        fixture.orderNumber = 'STALE';
        await tester.runAsync(() async {
          // Keep the TLS barrier futures in the real async zone, as in the
          // standalone held-order test. Fake-async futures do not drain here.
          fixture.arrived = Completer<void>();
          fixture.release = Completer<void>();
          await tester.tap(find.text('Werkstatt'));
          await tester.pump();
          await fixture.arrived!.future.timeout(const Duration(seconds: 5));
        });
        expect(fixture.arrived!.isCompleted, isTrue);
        expect(fixture.release!.isCompleted, isFalse);
        // Actual application back, not a second independent login page.
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        expect(find.text('Systemstatus'), findsOneWidget);
        expect(find.text('Abmelden'), findsNothing);
        expect(count(logoutPath), 0);
        fixture.release!.complete();
        fixture.release = null;
        fixture.arrived = null;
        await tester.tap(find.text('Manuelles Aufmaß'));
        await tester.pumpAndSettle();
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        expect(find.text('Systemstatus'), findsOneWidget);
        await tester.runAsync(() async {
          await tester.tap(find.text('Persönlich anmelden'));
          await tester.pump();
        });
        await waitResult(find.text('Mandant wählen'), choicesPath, 2);
        expect(count(loginPath), 1);
        expect(count(logoutPath), 0);
        expect(find.text('Auftrag STALE'), findsNothing);
        // Existing app-background lock still clears previously authorized view.
        tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
        await tester.pump();
        expect(find.text('Online-Ansicht im Hintergrund gesperrt.'), findsOneWidget);
        expect(find.text('Nord'), findsNothing);
        await tester.runAsync(() async {
          tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
        });
        await waitResult(find.text('Mandant wählen'), choicesPath, 3);

        // A logout response can arrive while the user is on the home screen.
        fixture.logoutStatus = 503;
        await tester.runAsync(() async {
          fixture.logoutArrived = Completer<void>();
          fixture.logoutRelease = Completer<void>();
          await tester.tap(find.text('Abmelden'));
          await fixture.logoutArrived!.future.timeout(const Duration(seconds: 5));
        });
        expect(fixture.logoutArrived!.isCompleted, isTrue);
        expect(fixture.logoutRelease!.isCompleted, isFalse);
        await tester.binding.handlePopRoute();
        await tester.pumpAndSettle();
        expect(find.text('Systemstatus'), findsOneWidget);
        fixture.logoutRelease!.complete();
        await tester.tap(find.text('Persönlich anmelden'));
        await tester.pump();
        await waitResult(find.text('Lokal abgemeldet. Server-Widerruf nicht bestätigt.'), logoutPath, 1);
        expect(count(logoutPath), 1);
        expect(find.byType(TextField), findsNWidgets(3));
        await tester.pumpWidget(const SizedBox.shrink());
      });
    } finally {
      await tester.runAsync(fixture.close);
    }
  });

  testWidgets('origin replacement disposes old workspace and requires a fresh login', (tester) async {
    final fixture = (await tester.runAsync(Fixture.create))!;
    final logoutPath = '/api/v1/sessions/${id(8)}';
    Future<void> waitFor(String path, Finder result) async {
      final deadline = DateTime.now().add(const Duration(seconds: 5));
      while (!fixture.completedPaths.contains(path) || result.evaluate().isEmpty) {
        if (DateTime.now().isAfter(deadline)) throw StateError('Expected test result: $path');
        await tester.runAsync(() async {
          await Future<void>.delayed(const Duration(milliseconds: 20));
        });
        await tester.pump();
      }
    }
    try {
      await fixture.trusted(() async {
        Future<SystemConnection> connection() async => const SystemConnection.ready();
        await tester.pumpWidget(MainApp(connection: connection, apiOrigin: fixture.origin));
        await tester.pump();
        await tester.tap(find.text('Persönlich anmelden'));
        await tester.pump();
        await tester.enterText(find.byType(TextField).at(0), 'synthetic');
        await tester.enterText(find.byType(TextField).at(1), 'synthetic-password');
        await tester.runAsync(() async {
          await tester.tap(find.text('Persönlich anmelden'));
        });
        await waitFor('/api/v1/tenants/choices', find.text('Mandant wählen'));
        // Replace configured origin while the old personal workspace is live.
        // No network request is made to the replacement unless explicitly signed in.
        await tester.runAsync(() async {
          await tester.pumpWidget(MainApp(
            connection: connection,
            apiOrigin: fixture.origin.replace(port: 1),
          ));
          await tester.pump();
        });
        await waitFor(logoutPath, find.text('Persönliche Anmeldung'));
        expect(find.text('Nord'), findsNothing);
        expect(find.byType(TextField), findsNWidgets(3));
        expect(fixture.paths.where((p) => p == '/api/v1/auth/login'), hasLength(1));
        expect(fixture.paths.where((p) => p == logoutPath), hasLength(1));
        await tester.pumpWidget(const SizedBox.shrink());
      });
    } finally {
      await tester.runAsync(fixture.close);
    }
  });

  test('logout cancels a held order request before server revoke; foreign URI never sent', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final session = await fixture.login();
        await session.tenants();
        await session.companies(id(4));
        final orders = session.selectCompany(id(6));
        final denied = throwsA(isA<PersonalSessionException>());
        final count = fixture.paths.length;
        await expectLater(
          orders.transport.get(
            Uri.parse('https://example.invalid${orders.list().path}'),
            OrderRequest(),
          ),
          denied,
        );
        expect(fixture.paths.length, count);
        fixture.arrived = Completer<void>();
        fixture.release = Completer<void>();
        final waiting = expectLater(
          orders.transport.get(orders.list(), OrderRequest()),
          denied,
        );
        await fixture.arrived!.future;
        final logout = session.logout();
        expect(session.isValid, isFalse);
        expect(orders.isValid, isFalse);
        expect(await logout, isTrue);
        await waiting;
        fixture.release!.complete();
        fixture.release = null;
        fixture.arrived = null;
        expect(fixture.paths.last, '/api/v1/sessions/${id(8)}');
      });
    } finally {
      await fixture.close();
    }
  });

  test('401 during authorized tenant selection invalidates only its personal session', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final old = await fixture.login();
        fixture.unauthorized = true;
        await expectLater(
          old.tenants(),
          throwsA(isA<PersonalSessionException>()),
        );
        expect(old.isValid, isFalse);
        fixture.unauthorized = false;
        final current = await fixture.login();
        try {
          expect((await current.tenants()).choices, isNotEmpty);
          expect(old.isValid, isFalse);
          expect(current.isValid, isTrue);
        } finally {
          await current.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });
  test('actual TLS duplicate MIME parameters, final non-JSON header and non-JSON order rejected', () async {
    final fixture = await Fixture.create();
    try {
      await fixture.trusted(() async {
        final denied = throwsA(isA<PersonalSessionException>());
        fixture.rawTypes = ['application/json; charset=utf-8; charset=utf-8'];
        await expectLater(fixture.login(), denied);
        fixture.rawTypes = ['application/json', 'text/plain'];
        await expectLater(fixture.login(), denied);
        fixture.rawTypes = null;
        final session = await fixture.login();
        try {
          await session.tenants();
          await session.companies(id(4));
          final orders = session.selectCompany(id(6));
          fixture.rawTypes = ['text/plain'];
          await expectLater(
            orders.transport.get(orders.list(), OrderRequest()),
            denied,
          );
          fixture.rawTypes = ['application/json; charset=utf-8; charset=utf-8'];
          await expectLater(
            orders.transport.get(orders.list(), OrderRequest()),
            denied,
          );
          expect(session.isValid, isTrue);
        } finally {
          fixture.rawTypes = null;
          await session.logout();
        }
      });
    } finally {
      await fixture.close();
    }
  });

  test(
    'untrusted actual self-signed TLS is refused before HTTP login',
    () async {
      final fixture = await Fixture.create();
      try {
        await HttpOverrides.runZoned(() async {
          await expectLater(
            fixture.login(),
            throwsA(isA<PersonalSessionException>()),
          );
          expect(fixture.paths, isEmpty);
        }, createHttpClient: (_) => _DirectHttp().createHttpClient(null));
      } finally {
        await fixture.close();
      }
    },
  );
}
