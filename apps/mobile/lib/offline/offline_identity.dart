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
