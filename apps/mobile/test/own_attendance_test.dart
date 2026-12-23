import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';
import 'dart:typed_data';

import 'package:craftos_mobile/auth/personal_session.dart';
import 'package:craftos_mobile/offline/own_attendance.dart';
import 'package:craftos_mobile/offline/profile_store.dart';
import 'package:craftos_mobile/orders/assigned_orders.dart';
import 'package:flutter_test/flutter_test.dart';

String id(int n) => '00000000-0000-4000-8000-${n.toString().padLeft(12, '0')}';
final scope = (
  profile: (tenant: id(1), company: id(2), user: id(3), device: id(5)),
  membership: id(4),
);
final start = AttendanceInstant.parseExact('2026-12-01T10:00:00.123456Z');
final mid = AttendanceInstant.parseExact('2026-12-01T10:05:00.123456Z');
final end = AttendanceInstant.parseExact('2026-12-01T10:10:00.654321Z');
final captured = AttendanceInstant.parseExact('2026-12-01T10:10:01.000001Z');
OwnAttendanceOperation operation({
  String? operationId,
  int revision = 2,
  List<AttendanceInterval>? intervals,
  AttendanceInstant? capture,
}) => OwnAttendanceOperation(
  scope: scope,
  operationId: operationId ?? id(6),
  captureRevision: revision,
  capturedAt: capture ?? captured,
  start: start,
  end: end,
  intervals:
      intervals ??
      [
        AttendanceInterval(AttendanceKind.work, start, mid),
        AttendanceInterval(AttendanceKind.pause, mid, end),
      ],
);
AttendanceCaptureBinding binding({
  String origin = 'https://synthetic.invalid',
  OwnAttendanceOperation? op,
}) => AttendanceCaptureBinding(
  operation: op ?? operation(),
  origin: origin,
  captureSession: id(7),
  captureRequest: id(9),
  issued: AttendanceInstant.parseExact('2026-12-01T09:00:00.000000Z'),
  expires: AttendanceInstant.parseExact('2026-12-02T09:00:00.000000Z'),
);
AttendanceGrantContext grant(
  AttendanceCaptureBinding capture, {
  String? session,
  int revision = 3,
  bool active = true,
  bool boot = true,
  DateTime? expiry,
}) => AttendanceGrantContext(
  scope: capture.operation.scope,
  origin: capture.origin,
  session: session ?? id(8),
  revision: revision,
  expiresAt: expiry ?? DateTime.now().toUtc().add(const Duration(minutes: 10)),
  active: active,
  bootContinuous: boot,
);
Map<String, Object?> receipt(
  AttendanceCaptureBinding capture, {
  bool conflict = false,
}) => {
  'tenantId': id(1),
  'companyId': id(2),
  'userId': id(3),
  'membershipId': id(4),
  'deviceId': id(5),
  'operationId': capture.operation.operationId,
  'captureRevision': capture.operation.captureRevision,
  'digest': capture.operation.digest,
  'state': conflict ? 'conflict' : 'applied',
  'version': conflict ? 0 : 1,
  'timesheetId': conflict ? null : id(10),
};
OrderHttpReply reply(
  AttendanceCaptureBinding capture, {
  bool conflict = false,
  int status = 201,
}) => OrderHttpReply(
  status,
  'application/json',
  jsonEncode(receipt(capture, conflict: conflict)),
);
final denied = throwsA(isA<PersonalSessionException>());

class _Direct extends HttpOverrides {}

/// Test-only ephemeral TLS and P-256 file keys. Product has no file signer.
final class TlsFixture {
  TlsFixture._(
    this.directory,
    this.server,
    this.trust,
    this.publicKey,
    this.keyFile,
  );
  final Directory directory;
  final HttpServer server;
  final SecurityContext trust;
  final Uint8List publicKey;
  final String keyFile;
  final token =
      'ss_${List.generate(64, (_) => Random.secure().nextInt(16).toRadixString(16)).join()}';
  int posts = 0, signs = 0, status = 201;
  bool conflict = false, wrongDigest = false;
  Map<String, dynamic>? lastBody;
  Completer<void>? arrived, release;
  Uri get origin => Uri.parse('https://127.0.0.1:${server.port}');
  static Future<TlsFixture> create() async {
    final directory = Directory.systemTemp.createTempSync(
      'craftos-attendance-tls-',
    );
    final cert = '${directory.path}/cert.pem',
        tlsKey = '${directory.path}/tls.pem',
        key = '${directory.path}/sign.pem';
    try {
      Future<void> run(List<String> args) async {
        final result = await Process.run('openssl', args);
        expect(result.exitCode, 0);
      }

      await run([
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
        cert,
        '-keyout',
        tlsKey,
      ]);
      await run([
        'ecparam',
        '-name',
        'prime256v1',
        '-genkey',
        '-noout',
        '-out',
        key,
      ]);
      final pub = await Process.run('openssl', [
        'pkey',
        '-in',
        key,
        '-pubout',
        '-outform',
        'DER',
      ], stdoutEncoding: null);
      expect(pub.exitCode, 0);
      final context = SecurityContext()
        ..useCertificateChain(cert)
        ..usePrivateKey(tlsKey);
      final trust = SecurityContext(withTrustedRoots: false)
        ..setTrustedCertificates(cert);
      final server = await HttpServer.bindSecure(
        InternetAddress.loopbackIPv4,
        0,
        context,
      );
      final fixture = TlsFixture._(
        directory,
        server,
        trust,
        Uint8List.fromList(pub.stdout as List<int>),
        key,
      );
      server.listen(fixture._handle);
      return fixture;
    } catch (_) {
      directory.deleteSync(recursive: true);
      rethrow;
    }
  }

  Future<AttendanceDeliveryProof> sign(AttendanceSigningRequest request) async {
    signs++;
    expect(request.scope, scope);
    expect(request.session, id(8));
    expect(request.currentRevision, 3);
    expect(
      request.canonical,
      'CraftOS mobile own-attendance delivery v1\n${id(8)}/3\n${operation().digest}',
    );
    final proc = await Process.start('openssl', [
      'dgst',
      '-sha256',
      '-sign',
      keyFile,
    ]);
    final output = proc.stdout.expand((x) => x).toList();
    final error = proc.stderr.drain<void>();
    proc.stdin.add(request.canonicalBytes);
    await proc.stdin.close();
    expect(await proc.exitCode, 0);
    await error;
    return (publicKey: publicKey, signature: Uint8List.fromList(await output));
  }

  Future<T> trusted<T>(Future<T> Function() task) => HttpOverrides.runZoned(
    task,
    createHttpClient: (_) => _Direct().createHttpClient(trust),
  );
  Future<PersonalOnlineSession> login() async {
    final session = await PersonalOnlineSession.signIn(
      origin,
      handle: 'synthetic',
      password: 'synthetic-pass',
      cancellation: OrderRequest(),
    );
    await session.tenants();
    await session.companies(id(1));
    session.selectCompany(id(2));
    return session;
  }

  Future<void> close() async {
    if (release case final wait? when !wait.isCompleted) wait.complete();
    await server.close(force: true);
    directory.deleteSync(recursive: true);
  }

  Future<void> _handle(HttpRequest request) async {
    final path = request.uri.path;
    final response = request.response;
    response.headers.contentType = ContentType.json;
    try {
      if (path == '/api/v1/auth/login') {
        expect(request.headers.value(HttpHeaders.authorizationHeader), isNull);
        await request.drain<void>();
        final now = DateTime.now().toUtc();
        response.write(
          jsonEncode({
            'access': token,
            'sessionId': id(8),
            'expiresAt': now.add(const Duration(minutes: 30)).toIso8601String(),
            'absoluteEnd': now.add(const Duration(hours: 12)).toIso8601String(),
          }),
        );
      } else {
        expect(
          request.headers.value(HttpHeaders.authorizationHeader),
          'Bearer $token',
        );
        if (path == '/api/v1/tenants/choices') {
          response.write(
            jsonEncode({
              'items': [
                {'id': id(1), 'name': 'Synthetic'},
              ],
              'next': null,
            }),
          );
        } else if (path == '/api/v1/tenants/${id(1)}/organization') {
          response.write(
            jsonEncode({
              'revision': 1,
              'groups': [],
              'companies': [
                {'id': id(2), 'name': 'Synthetic', 'groupId': null},
              ],
              'selected': null,
            }),
          );
        } else if (path ==
            '/api/v1/tenants/${id(1)}/time-tracking/companies/${id(2)}/me/mobile-attendance') {
          expect(request.method, 'POST');
          posts++;
          lastBody = jsonDecode(
            await utf8.decoder.bind(request).join(),
          ) as Map<String, dynamic>;
          expect(lastBody!['time'], operation().time);
          expect(lastBody!['captureRevision'], 2);
          expect(lastBody!['currentRevision'], 3);
          expect(base64Decode(lastBody!['publicKey'] as String), publicKey);
          arrived?.complete();
          await release?.future;
          response.statusCode = status;
          if (status == 200 || status == 201) {
            final value = receipt(
              binding(origin: origin.origin),
              conflict: conflict,
            );
            if (wrongDigest) value['digest'] = '0' * 64;
            response.write(jsonEncode(value));
          }
        } else if (path == '/api/v1/sessions/${id(8)}') {
          response.statusCode = 204;
        } else {
          response.statusCode = 404;
        }
      }
      await response.close();
    } on SocketException {
      /* canceled synthetic connection */
    }
  }
}

void main() {
  test('100ns server golden vector, microsecond precision, UTC only and immutable order', () {
    final op = operation();
    expect(
      op.digest,
      '67306E3986CF9C6D102B337ADAE014EDF506E230D0D98A80D6FAB891D0C8B62F',
    );
    expect(start.ticks.toString(), '639317160001234560');
    expect(
      AttendanceInstant.parseExact('2026-12-01T10:00:00.1234560Z').ticks,
      start.ticks,
    );
    expect(AttendanceInstant.utc(DateTime.utc(1)).ticks, BigInt.zero);
    expect(
      AttendanceInstant.parseExact('2026-12-01T10:00:00Z').wire,
      '2026-12-01T10:00:00.000000Z',
    );
    expect(
      AttendanceInstant.parseExact('2026-12-01T10:00:00.12Z').wire,
      '2026-12-01T10:00:00.120000Z',
    );
    for (final invalid in [
      '2026-12-01T10:00:00.1234561Z',
      '2026-12-01T10:00:00.123456Z\n',
      '2026-12-01T10:00:00.123456+01:00',
      '2026-02-31T10:00:00.000000Z',
      '0000-01-01T00:00:00.000000Z',
    ]) {
      expect(
        () => AttendanceInstant.parseExact(invalid),
        throwsFormatException,
      );
    }
    expect(
      () => AttendanceInstant.utc(DateTime(2026, 1, 1)),
      throwsFormatException,
    );
    expect(() => operation(revision: 0), throwsFormatException);
    expect(() => operation(capture: mid), throwsFormatException);
    expect(
      () => operation(
        intervals: [
          AttendanceInterval(AttendanceKind.work, mid, end),
          AttendanceInterval(AttendanceKind.travel, start, mid),
        ],
      ),
      throwsFormatException,
    );
    expect(() => operation(intervals: []), throwsFormatException);
    expect(
      () => operation(
        intervals: List.filled(
          129,
          AttendanceInterval(AttendanceKind.work, start, mid),
        ),
      ),
      throwsFormatException,
    );
    expect(() => op.intervals.clear(), throwsUnsupportedError);
    expect(op.canonical.endsWith('\n'), false);
  });
  test('exact capture grant and receipt; applied vs terminal conflict never generic 409', () {
    final b = binding();
    expect(
      () => AttendanceCaptureBinding(
        operation: operation(),
        origin: b.origin,
        captureSession: id(7),
        captureRequest: id(9),
        issued: start,
        expires: captured,
      ),
      throwsFormatException,
    );
    expect(
      () => AttendanceCaptureBinding(
        operation: operation(),
        origin: b.origin,
        captureSession: id(7),
        captureRequest: id(9),
        issued: mid,
        expires: b.expires,
      ),
      throwsFormatException,
    );
    final applied = AttendanceReceipt.verify(b, reply(b));
    expect(applied.state, QueueStatus.acknowledged);
    expect(applied.timesheetId, id(10));
    final conflict = AttendanceReceipt.verify(
      b,
      reply(b, conflict: true, status: 200),
    );
    expect(conflict.state, QueueStatus.conflict);
    expect(conflict.version, 0);
    expect(conflict.timesheetId, isNull);
    for (final bad in [
      reply(b, status: 409),
      reply(b, status: 401),
      reply(b, status: 403),
      OrderHttpReply(201, 'text/plain', jsonEncode(receipt(b))),
      OrderHttpReply(
        201,
        'application/json',
        '${jsonEncode(receipt(b)).substring(0, jsonEncode(receipt(b)).length - 1)},"version":1}',
      ),
      for (final change in [
        {'digest': '0' * 64},
        {'digest': b.operation.digest.toLowerCase()},
        {'tenantId': id(99)},
        {'companyId': id(99)},
        {'membershipId': id(99)},
        {'userId': id(99)},
        {'deviceId': id(99)},
        {'operationId': id(99)},
        {'captureRevision': 3},
        {'captureRevision': '2'},
        {'version': 0},
        {'version': '1'},
        {'timesheetId': null},
        {'state': 'conflict'},
        {'extra': true},
      ])
        OrderHttpReply(
          201,
          'application/json',
          jsonEncode({...receipt(b), ...change}),
        ),
    ]) {
      expect(() => AttendanceReceipt.verify(b, bad), throwsFormatException);
    }
    final row = QueueItem(
      scope.profile,
      b.queueOriginal,
      QueueStatus.pending,
      null,
    );
    final plan = applied.planFor(row);
    expect(plan.expectedOriginal.payload, b.queueOriginal.payload);
    expect(plan.receipt.canonicalReceipt, applied.canonicalReceipt);
    expect(conflict.planFor(row).receipt.state, QueueStatus.conflict);
    expect(
      () => applied.planFor(
        QueueItem(
          scope.profile,
          OfflineOperation(
            b.operation.operationId,
            0,
            OperationKind.time,
            'legacy',
          ),
          QueueStatus.pending,
          null,
        ),
      ),
      throwsFormatException,
    );
    expect(
      () => applied.planFor(
        QueueItem(
          scope.profile,
          b.queueOriginal,
          QueueStatus.acknowledged,
          ServerSnapshot(1, b.queueOriginal.payload),
        ),
      ),
      throwsFormatException,
    );
    expect(row.status, QueueStatus.pending);
  });
  test('actual TLS current session typed sender verifies exact applied replay, terminal conflict and 409 rejection', () async {
    final f = await TlsFixture.create();
    try {
      await f.trusted(() async {
        final session = await f.login();
        final b = binding(origin: f.origin.origin);
        final current = grant(b);
        Future<AttendanceReceipt> send() => session.deliverOwnAttendance(
          capture: b,
          currentGrant: () => current,
          signer: f.sign,
          cancellation: OrderRequest(),
        );
        final first = await send();
        expect(first.state, QueueStatus.acknowledged);
        f.status = 200;
        expect((await send()).canonicalReceipt, first.canonicalReceipt);
        expect(f.posts, 2);
        f.wrongDigest = true;
        await expectLater(send(), denied);
        f.wrongDigest = false;
        f.status = 409;
        await expectLater(send(), denied);
        f.status = 201;
        f.conflict = true;
        final conflict = await send();
        expect(conflict.state, QueueStatus.conflict);
        expect(session.isValid, isTrue);
        expect(await session.logout(), isTrue);
      });
    } finally {
      await f.close();
    }
  });
  test('actual TLS refuses wrong current grant before sign, invalidates 401 and never returns late canceled receipt', () async {
    final f = await TlsFixture.create();
    try {
      await f.trusted(() async {
        final session = await f.login();
        final b = binding(origin: f.origin.origin);
        final good = grant(b);
        Future<AttendanceReceipt> send(
          AttendanceGrantContext current,
          OrderRequest cancel,
        ) => session.deliverOwnAttendance(
          capture: b,
          currentGrant: () => current,
          signer: f.sign,
          cancellation: cancel,
        );
        for (final wrong in [
          grant(b, session: id(90)),
          grant(b, revision: 1),
          grant(b, active: false),
          grant(b, boot: false),
        ]) {
          await expectLater(send(wrong, OrderRequest()), denied);
        }
        expect(f.signs, 0);
        expect(f.posts, 0);
        f.arrived = Completer<void>();
        f.release = Completer<void>();
        final cancel = OrderRequest();
        final waiting = expectLater(send(good, cancel), denied);
        await f.arrived!.future.timeout(const Duration(seconds: 5));
        cancel.cancel();
        await waiting;
        f.release!.complete();
        f.release = null;
        f.arrived = null;
        expect(session.isValid, isTrue);
        f.status = 401;
        await expectLater(send(good, OrderRequest()), denied);
        expect(session.isValid, isFalse);
        final before = f.posts;
        await expectLater(send(good, OrderRequest()), denied);
        expect(f.posts, before);
      });
    } finally {
      await f.close();
    }
  });
  test('actual signer in flight cannot deliver after grant revision changes or expires', () async {
    final f = await TlsFixture.create();
    final forbidden = throwsA(
      isA<PersonalSessionException>().having(
        (e) => e.failure,
        'failure',
        PersonalFailure.forbidden,
      ),
    );
    try {
      await f.trusted(() async {
        final session = await f.login();
        final b = binding(origin: f.origin.origin);
        final row = QueueItem(
          scope.profile,
          b.queueOriginal,
          QueueStatus.pending,
          null,
        );
        for (final expire in [false, true]) {
          final expiry = DateTime.now().toUtc().add(const Duration(seconds: 2));
          var current = grant(b, expiry: expiry);
          final entered = Completer<void>();
          final releaseSign = Completer<void>();
          final pending = expectLater(
            session.deliverOwnAttendance(
              capture: b,
              currentGrant: () => current,
              signer: (request) async {
                entered.complete();
                await releaseSign.future;
                return f.sign(request);
              },
              cancellation: OrderRequest(),
            ),
            forbidden,
          );
          try {
            await entered.future.timeout(const Duration(seconds: 5));
            if (expire) {
              // Real wall clock, same in-flight grant. No fake time or
              // replacement grant is used to prove an actual expiry.
              while (DateTime.now().toUtc().isBefore(expiry)) {
                await Future<void>.delayed(const Duration(milliseconds: 20));
              }
            } else {
              // Both contexts are otherwise valid for this exact session.
              // A new revision is not the grant that was signed.
              current = grant(b, revision: 4, expiry: expiry);
              expect(
                current.matches(
                  b,
                  f.origin.origin,
                  session.sessionId,
                  DateTime.now().toUtc(),
                ),
                isTrue,
              );
            }
          } finally {
            releaseSign.complete();
          }
          await pending;
          expect(f.posts, 0);
          expect(row.status, QueueStatus.pending);
          expect(row.operation, b.queueOriginal);
          expect(session.isValid, isTrue);
        }
        expect(f.signs, 2);
        // A subsequent explicit valid attempt can reuse the same original.
        final valid = grant(b);
        final receipt = await session.deliverOwnAttendance(
          capture: b,
          currentGrant: () => valid,
          signer: f.sign,
          cancellation: OrderRequest(),
        );
        expect(receipt.planFor(row).expectedOriginal, b.queueOriginal);
        expect(f.posts, 1);
        expect(await session.logout(), isTrue);
      });
    } finally {
      await f.close();
    }
  });
  test('actual HTTPS response in flight cannot acknowledge a changed or expired grant', () async {
    final f = await TlsFixture.create();
    final forbidden = throwsA(
      isA<PersonalSessionException>().having(
        (e) => e.failure,
        'failure',
        PersonalFailure.forbidden,
      ),
    );
    try {
      await f.trusted(() async {
        final session = await f.login();
        final b = binding(origin: f.origin.origin);
        final row = QueueItem(
          scope.profile,
          b.queueOriginal,
          QueueStatus.pending,
          null,
        );
        for (final expire in [false, true]) {
          final expiry = DateTime.now().toUtc().add(const Duration(seconds: 3));
          var current = grant(b, expiry: expiry);
          f.arrived = Completer<void>();
          f.release = Completer<void>();
          final expectPosts = f.posts + 1;
          final pending = expectLater(
            session.deliverOwnAttendance(
              capture: b,
              currentGrant: () => current,
              signer: f.sign,
              cancellation: OrderRequest(),
            ),
            forbidden,
          );
          try {
            await f.arrived!.future.timeout(const Duration(seconds: 5));
            expect(f.posts, expectPosts);
            if (expire) {
              while (DateTime.now().toUtc().isBefore(expiry)) {
                await Future<void>.delayed(const Duration(milliseconds: 20));
              }
            } else {
              current = grant(b, revision: 4, expiry: expiry);
              expect(
                current.matches(
                  b,
                  f.origin.origin,
                  session.sessionId,
                  DateTime.now().toUtc(),
                ),
                isTrue,
              );
            }
          } finally {
            if (!f.release!.isCompleted) f.release!.complete();
          }
          await pending;
          f.release = null;
          f.arrived = null;
          expect(row.status, QueueStatus.pending);
          expect(row.operation, b.queueOriginal);
          expect(session.isValid, isTrue);
        }
        // Two real requests reached the test server, but neither completed
        // for the caller. A subsequent same-ID replay is the only safe plan.
        expect(f.posts, 2);
        f.status = 200;
        final valid = grant(b);
        final receipt = await session.deliverOwnAttendance(
          capture: b,
          currentGrant: () => valid,
          signer: f.sign,
          cancellation: OrderRequest(),
        );
        expect(receipt.planFor(row).expectedOriginal, b.queueOriginal);
        expect(f.posts, 3);
        expect(await session.logout(), isTrue);
      });
    } finally {
      await f.close();
    }
  });
}
