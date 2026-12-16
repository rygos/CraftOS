import 'dart:convert';
import 'dart:io';

import 'package:craftos_mobile/system_connection.dart';
import 'package:flutter_test/flutter_test.dart';

Future<HttpServer> serve(Future<void> Function(HttpRequest request) handler) {
  return HttpServer.bind(InternetAddress.loopbackIPv4, 0).then((server) {
    server.listen(handler);
    return server;
  });
}

void main() {
  const secret = 'db-password-should-not-surface';

  test('reads only the allowlisted contract and readiness', () async {
    final server = await serve((request) async {
      if (request.uri.path == '/api/v1/system/info') {
        request.response
          ..statusCode = 200
          ..headers.contentType = ContentType.json
          ..write(jsonEncode({'product': 'CraftOS', 'apiVersion': 'v1', 'connectionString': secret}));
      } else if (request.uri.path == '/health/ready') {
        request.response
          ..statusCode = 200
          ..write('Healthy');
      } else {
        request.response
          ..statusCode = 404
          ..write(secret);
      }
      await request.response.close();
    });
    try {
      final status = await readSystemConnection(Uri.parse('http://127.0.0.1:${server.port}'));
      expect(status, const SystemConnection.ready());
      expect(status.toString(), isNot(contains('db-password')));
    } finally {
      await server.close(force: true);
    }
  });

  test('does not echo an unhealthy body', () async {
    final server = await serve((request) async {
      if (request.uri.path == '/api/v1/system/info') {
        request.response
          ..statusCode = 200
          ..headers.contentType = ContentType.json
          ..write(jsonEncode({'product': 'CraftOS', 'apiVersion': 'v1'}));
      } else {
        request.response
          ..statusCode = 503
          ..write('Unhealthy $secret');
      }
      await request.response.close();
    });
    try {
      final status = await readSystemConnection(Uri.parse('http://127.0.0.1:${server.port}'));
      expect(status, const SystemConnection.degraded());
      expect(status.toString(), isNot(contains('db-password')));
    } finally {
      await server.close(force: true);
    }
  });

  test('rejects a foreign product and unsafe base URLs', () async {
    final server = await serve((request) async {
      request.response
        ..statusCode = 200
        ..headers.contentType = ContentType.json
        ..write(jsonEncode({'product': 'Other', 'apiVersion': 'v1'}));
      await request.response.close();
    });
    try {
      expect(
        await readSystemConnection(Uri.parse('http://127.0.0.1:${server.port}')),
        const SystemConnection.unreachable(),
      );
    } finally {
      await server.close(force: true);
    }
    expect(await readSystemConnection(Uri.parse('file:///tmp/craftos')), const SystemConnection.unreachable());
    expect(
      await readSystemConnection(Uri.parse('http://user:secret@127.0.0.1:5180')),
      const SystemConnection.unreachable(),
    );
  });

  test('rejects a json body that is not application/json', () async {
    final server = await serve((request) async {
      request.response
        ..statusCode = 200
        ..headers.contentType = ContentType('application', 'jsonp')
        ..write(jsonEncode({'product': 'CraftOS', 'apiVersion': 'v1'}));
      await request.response.close();
    });
    try {
      expect(
        await readSystemConnection(Uri.parse('http://127.0.0.1:${server.port}')),
        const SystemConnection.unreachable(),
      );
    } finally {
      await server.close(force: true);
    }
  });

  test('does not follow redirects', () async {
    var secretHits = 0;
    final server = await serve((request) async {
      if (request.uri.path == '/secret') secretHits += 1;
      request.response
        ..statusCode = 302
        ..headers.set(HttpHeaders.locationHeader, '/secret')
        ..write(secret);
      await request.response.close();
    });
    try {
      expect(
        await readSystemConnection(Uri.parse('http://127.0.0.1:${server.port}')),
        const SystemConnection.unreachable(),
      );
      expect(secretHits, 0);
    } finally {
      await server.close(force: true);
    }
  });

  test(
    'reads a running local host when explicitly enabled',
    () async {
      final port = int.tryParse(
        Platform.environment['CRAFTOS_LIVE_API_PORT'] ?? '5180',
      );
      if (port == null || port < 1024 || port > 65535) {
        fail('CRAFTOS_LIVE_API_PORT must be a non-privileged loopback port');
      }
      expect(
        await readSystemConnection(Uri.parse('http://127.0.0.1:$port')),
        const SystemConnection.ready(),
      );
    },
    skip: Platform.environment['CRAFTOS_LIVE_API'] != '1'
        ? 'Requires a migrated test host'
        : false,
  );
}
