import 'dart:convert';

import 'unavailable_device.dart' if (dart.library.ui) 'device_access.dart';
import 'offline_identity.dart';
import 'profile_store.dart';

/// An observed server grant, not business authorization. Only an authenticated
/// HTTPS response for the matching native proof can construct this value.
final class OnlineReceipt {
  const OnlineReceipt._(
    this.scope,
    this.origin,
    this.session,
    this.request,
    this.revision,
    this.issued,
    this.expires,
    this.observed,
    this.remaining,
  );

  final DeviceProfile scope;
  final Uri origin;
  /// The exact personal session validated against the server's receipt scope.
  /// It is not inferred from a later directory read or fresh login.
  final String session;
  final String request;
  final int revision;
  final DateTime issued;
  final DateTime expires;
  final OfflineClock observed;
  final Duration remaining;

  static Future<OnlineReceipt> issue(
    OfflineLogin login,
    DeviceProfile scope,
    OfflineDevice device,
    DeviceChallenge challenge,
    DeviceProof proof,
  ) async {
    final p = scope.profile;
    if (challenge.session != login.session ||
        !validOfflineId(login.session) ||
        challenge.revision < 0 ||
        challenge.revision >= 9223372036854775807 ||
        ![
          p.tenant,
          p.company,
          p.user,
          scope.membership,
          p.device,
          challenge.request,
        ].every(validOfflineId)) {
      throw const OfflineUnavailable();
    }
    final before = await device.clock();
    final body = await login.request(
      '/api/v1/tenants/${p.tenant}/identity/companies/${p.company}/offline-access/${p.device}/authorizations',
      body: {
        'requestId': challenge.request,
        'revision': challenge.revision,
        'publicKey': base64Encode(proof.publicKey),
        'signature': base64Encode(proof.signature),
      },
    );
    final after = await device.clock();
    try {
      final identity = body['scope'];
      final grant = body['grant'];
      if (identity is! Map ||
          identity['tenantId'] != p.tenant ||
          identity['companyId'] != p.company ||
          identity['userId'] != p.user ||
          identity['membershipId'] != scope.membership ||
          identity['sessionId'] != login.session ||
          body['requestId'] != challenge.request ||
          grant is! Map ||
          grant['deviceId'] != p.device ||
          grant['revision'] != challenge.revision + 1 ||
          grant['state'] != 'active') {
        throw const OfflineUnavailable();
      }
      final issued = offlineUtc(grant['recordedAt']);
      final expires = offlineUtc(grant['expiresAt']);
      final server = offlineUtc(body['serverTime']);
      final wall = after.utc.difference(before.utc);
      final uptime = after.uptime - before.uptime;
      if (before.boot != after.boot ||
          wall.isNegative ||
          uptime.isNegative ||
          server.isBefore(issued) ||
          !expires.isAfter(server) ||
          expires.difference(issued) > const Duration(hours: 720)) {
        throw const OfflineUnavailable();
      }
      final remaining =
          expires.difference(server) - (wall > uptime ? wall : uptime);
      if (remaining <= Duration.zero) throw const OfflineUnavailable();
      return OnlineReceipt._(
        scope,
        login.origin,
        login.session,
        challenge.request,
        challenge.revision + 1,
        issued,
        expires,
        after,
        remaining,
      );
    } catch (_) {
      throw const OfflineOnlineFailure(authoritative: true);
    }
  }
}

/// Authenticated directory head. For renewal reconciliation only, an expired
/// or reauthorization-required head is useful version evidence, not permission.
Future<
  ({
    int revision,
    DateTime issued,
    DateTime? expires,
    String state,
    DateTime server,
  })
>
readDeviceHead(OfflineLogin login, DeviceProfile scope) async {
  final p = scope.profile;
  String? after;
  for (var page = 0; page < 64; page++) {
    final body = await login.request(
      '/api/v1/tenants/${p.tenant}/identity/companies/${p.company}/offline-access'
      '${after == null ? '' : '?after=$after'}',
    );
    try {
      final identity = body['scope'];
      final devices = body['devices'];
      if (identity is! Map ||
          identity['tenantId'] != p.tenant ||
          identity['companyId'] != p.company ||
          identity['userId'] != p.user ||
          identity['membershipId'] != scope.membership ||
          identity['sessionId'] != login.session ||
          devices is! List ||
          devices.length > 25) {
        throw const OfflineUnavailable();
      }
      String? last = after;
      Map? found;
      for (final item in devices) {
        if (item is! Map || item['deviceId'] is! String) {
          throw const OfflineUnavailable();
        }
        final id = item['deviceId'] as String;
        if (!validOfflineId(id) || (last != null && id.compareTo(last) <= 0)) {
          throw const OfflineUnavailable();
        }
        last = id;
        if (id == p.device) found = item;
      }
      if (found != null) {
        final revision = found['revision'];
        final state = found['state'];
        final issued = offlineUtc(found['recordedAt']);
        final server = offlineUtc(body['serverTime']);
        final expires = found['expiresAt'] == null
            ? null
            : offlineUtc(found['expiresAt']);
        if (revision is! int ||
            revision <= 0 ||
            state is! String ||
            ![
              'active',
              'expired',
              'reauthorization-required',
              'revoked',
            ].contains(state) ||
            (state == 'revoked' ? expires != null : expires == null) ||
            (expires != null &&
                (!expires.isAfter(issued) ||
                    expires.difference(issued) > const Duration(hours: 720)))) {
          throw const OfflineUnavailable();
        }
        return (
          revision: revision,
          issued: issued,
          expires: expires,
          state: state,
          server: server,
        );
      }
      final next = body['next'];
      if (next is! String || next != last || next == after) {
        throw const OfflineUnavailable();
      }
      after = next;
    } catch (_) {
      throw const OfflineOnlineFailure(authoritative: true);
    }
  }
  throw const OfflineOnlineFailure(authoritative: true);
}

/// Current receipt observation never grants or extends local access.
Future<
  ({
    int revision,
    DateTime issued,
    DateTime expires,
    OfflineClock observed,
    Duration remaining,
  })
>
recheckOnlineReceipt(
  OfflineLogin login,
  DeviceProfile scope,
  OfflineDevice device,
) async {
  final before = await device.clock();
  final head = await readDeviceHead(login, scope);
  final observed = await device.clock();
  final wall = observed.utc.difference(before.utc);
  final elapsed = observed.uptime - before.uptime;
  final expires = head.expires;
  if (head.state != 'active' ||
      expires == null ||
      head.server.isBefore(head.issued) ||
      !expires.isAfter(head.server) ||
      observed.boot != before.boot ||
      wall.isNegative ||
      elapsed.isNegative) {
    throw const OfflineOnlineFailure(authoritative: true);
  }
  final remaining =
      expires.difference(head.server) - (wall > elapsed ? wall : elapsed);
  if (remaining <= Duration.zero) {
    throw const OfflineOnlineFailure(authoritative: true);
  }
  return (
    revision: head.revision,
    issued: head.issued,
    expires: expires,
    observed: observed,
    remaining: remaining,
  );
}
