import '../auth/personal_session.dart';
import '../orders/assigned_orders.dart';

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
    PersonalOfflineGrantAuthority login,
    DeviceProfile scope,
    OfflineDevice device,
    DeviceChallenge challenge,
    DeviceProof proof,
  ) async {
    final p = scope.profile;
    if (login.scope != scope || challenge.session != login.session ||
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
    final response = await login.issue(challenge, proof);
    final after = await device.clock();
    login.requireCurrent();
    try {
      final issued = response.grant.issued;
      final expires = response.grant.expires;
      final server = response.server;
      if (expires == null) throw const OfflineUnavailable();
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
readDeviceHead(PersonalOfflineGrantAuthority login, DeviceProfile scope, {OrderRequest? cancellation}) async {
  if (login.scope != scope) throw const OfflineUnavailable();
  final p = scope.profile;
  String? after;
  for (var page = 0; page < 64; page++) {
    final body = await login.directory(after, cancellation:cancellation);
    login.requireCurrent();
    for (final item in body.devices) {
      if (item.device == p.device) {
        return (
          revision: item.revision,
          issued: item.issued,
          expires: item.expires,
          state: item.state,
          server: body.server,
        );
      }
    }
    final next = body.next;
    if (next == null) throw const OfflineOnlineFailure(authoritative: true);
    after = next;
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
  PersonalOfflineGrantAuthority login,
  DeviceProfile scope,
  OfflineDevice device,
  OfflineClock before, {
  OrderRequest? cancellation,
}) async {
  final head = await readDeviceHead(login, scope, cancellation:cancellation);
  final observed = await device.clock();
  login.requireCurrent();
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
