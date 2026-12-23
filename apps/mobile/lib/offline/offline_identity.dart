import 'dart:convert';
import 'dart:io';

import 'profile_store.dart';

bool validOfflineId(String value) =>
    value.length == 36 &&
    RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$')
        .hasMatch(value) &&
    value != '00000000-0000-0000-0000-000000000000';

bool validOfflineOrigin(Uri origin) =>
    origin.scheme == 'https' &&
    origin.hasAuthority &&
    origin.host.isNotEmpty &&
    origin.userInfo.isEmpty &&
    !origin.hasQuery &&
    !origin.hasFragment &&
    (origin.path.isEmpty || origin.path == '/');

DateTime offlineUtc(Object? value) {
  // The server explicitly stores and issues microsecond UTC times. Never
  // truncate an unknown seventh fractional digit to authorize a grant.
  if (value is! String) throw const OfflineUnavailable();
  final match = RegExp(
    r'^([0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2})(?:\.([0-9]{1,7}))?Z$',
  ).firstMatch(value);
  if (match == null || match.end != value.length) {
    throw const OfflineUnavailable();
  }
  final fraction = match.group(2) ?? '';
  if (fraction.length == 7 && !fraction.endsWith('0')) {
    throw const OfflineUnavailable();
  }
  final micros = fraction.length == 7
      ? fraction.substring(0, 6)
      : fraction.padRight(6, '0');
  final canonical = '${match.group(1)}.${micros}Z';
  final parsed = DateTime.tryParse(canonical);
  if (parsed == null || !parsed.isUtc || parsed.year < 1 || parsed.year > 9999) {
    throw const OfflineUnavailable();
  }
  final iso = parsed.toIso8601String();
  final exact = parsed.microsecond == 0
      ? '${iso.substring(0, iso.length - 1)}000Z'
      : iso;
  if (exact != canonical) throw const OfflineUnavailable();
  return parsed;
}

/// Neutral failure, distinguishing an authoritative rejection from a temporary
/// transport outage. Never contains a response body or a URL.
final class OfflineOnlineFailure implements Exception {
  const OfflineOnlineFailure({required this.authoritative});
  final bool authoritative;
}

Future<Map<String, dynamic>> _offlineJson(
  Uri origin,
  String path, {
  Map<String, Object?>? body,
  String? access,
  int limit = 8192,
}) async {
  if (!validOfflineOrigin(origin) ||
      !path.startsWith('/api/v1/') ||
      origin.resolve(path).origin != origin.origin) {
    throw const OfflineUnavailable();
  }
  final client = HttpClient()..connectionTimeout = const Duration(seconds: 10);
  try {
    final request = await client
        .openUrl(body == null ? 'GET' : 'POST', origin.resolve(path))
        .timeout(const Duration(seconds: 10));
    request.followRedirects = false;
    request.headers.set(HttpHeaders.acceptHeader, 'application/json');
    if (access != null) {
      request.headers.set(HttpHeaders.authorizationHeader, 'Bearer $access');
    }
    if (body != null) {
      request.headers.contentType = ContentType.json;
      request.write(jsonEncode(body));
    }
    final response = await request.close().timeout(const Duration(seconds: 10));
    if (response.statusCode != 200) {
      throw OfflineOnlineFailure(
        authoritative: [400, 401, 403, 404, 409].contains(response.statusCode),
      );
    }
    if (response.headers.contentType?.mimeType != 'application/json') {
      throw const OfflineOnlineFailure(authoritative: true);
    }
    final bytes = <int>[];
    try {
      await response
          .forEach((chunk) {
            if (bytes.length + chunk.length > limit) {
              throw const OfflineOnlineFailure(authoritative: true);
            }
            bytes.addAll(chunk);
          })
          .timeout(const Duration(seconds: 10));
      final value = jsonDecode(utf8.decode(bytes));
      if (value is! Map<String, dynamic>) {
        throw const OfflineOnlineFailure(authoritative: true);
      }
      return value;
    } on OfflineOnlineFailure {
      rethrow;
    } on FormatException {
      throw const OfflineOnlineFailure(authoritative: true);
    }
  } on OfflineOnlineFailure {
    rethrow;
  } catch (_) {
    throw const OfflineOnlineFailure(authoritative: false);
  } finally {
    client.close(force: true);
  }
}

/// Access exists only in memory. No password, TOTP or bearer is persisted.
final class OfflineLogin {
  OfflineLogin._(this.origin, this.session, this._access);
  final Uri origin;
  final String session;
  final String _access;

  static Future<OfflineLogin> signIn(
    Uri origin, {
    required String handle,
    required String password,
    required String device,
    String? code,
  }) async {
    final response = await _offlineJson(
      origin,
      '/api/v1/auth/login',
      body: {
        'handle': handle,
        'password': password,
        'device': device,
        'code': ?code,
      },
      limit: 4096,
    );
    final access = response['access'];
    final session = response['sessionId'];
    if (access is! String ||
        !RegExp(r'^ss_[0-9a-f]{64}$').hasMatch(access) ||
        session is! String ||
        !validOfflineId(session)) {
      throw const OfflineUnavailable();
    }
    final expires = offlineUtc(response['expiresAt']);
    final end = offlineUtc(response['absoluteEnd']);
    if (expires.isAfter(end)) throw const OfflineUnavailable();
    return OfflineLogin._(origin, session, access);
  }

  Future<Map<String, dynamic>> request(
    String path, {
    Map<String, Object?>? body,
  }) => _offlineJson(origin, path, body: body, access: _access);
}
