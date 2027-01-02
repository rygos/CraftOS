import 'dart:convert';
import 'dart:io';
import 'dart:typed_data' show Int64List;

import 'package:crypto/crypto.dart' show sha256;
import 'package:flutter/services.dart';

import '../orders/assigned_orders.dart';
import 'profile_store.dart';

typedef DeviceProfile = ({OfflineProfile profile, String membership});
typedef DeviceChallenge = ({String session, String request, int revision});
typedef DeviceProof = ({Uint8List publicKey, Uint8List signature});

/// A successful system prompt proves local device access only. It does not
/// issue an offline grant or allow this caller to send business operations.
final class OfflineDevice {
  static const _channel = MethodChannel('de.craftos/offline-device/v1');
  static final _id = RegExp(
    r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
  );

  static bool _valid(String value) =>
      value.length == 36 &&
      _id.hasMatch(value) &&
      value != '00000000-0000-0000-0000-000000000000';

  static List<String> _scope(DeviceProfile scope) {
    final p = scope.profile;
    final ids = [p.tenant,p.company,p.user,scope.membership,p.device];
    if (!ids.every(_valid)) throw const OfflineUnavailable();
    return ids;
  }

  /// Opaque device-only witness: never a data key or authorization by itself.
  /// A missing/invalid value has no local fallback.
  Future<Uint8List> continuity(DeviceProfile scope, {bool rotate = false}) async {
    try {
      final result = await _channel.invokeMethod<Object>(
        rotate ? 'rotateContinuity' : 'continuity',
        {'profile':_scope(scope),'create':false},
      );
      if (result is Uint8List && result.length == 32) return result;
    } catch (_) {}
    throw const OfflineUnavailable();
  }

  /// No key prompt. Failure is never reported as a successful durable deny.
  Future<void> invalidateContinuity(DeviceProfile scope) async {
    try {
      final result = await _channel.invokeMethod<Object>('invalidateContinuity',
        {'profile':_scope(scope),'create':false});
      if (result == true) return;
    } catch (_) {}
    throw const OfflineUnavailable();
  }

  /// Wall time is a local observation, never the authority for issuance.
  Future<OfflineClock> clock() async {
    try {
      final raw = await _channel.invokeMethod<Object>('clock');
      if (raw case {'utc': int utc, 'uptime': int elapsed, 'boot': String boot}
          when elapsed >= 0 && boot.trim().isNotEmpty) {
        return (
          utc: DateTime.fromMicrosecondsSinceEpoch(utc, isUtc: true),
          uptime: Duration(microseconds: elapsed),
          boot: boot,
        );
      }
    } catch (_) {
      // Do not forward native diagnostics, identifiers or file names.
    }
    throw const OfflineUnavailable();
  }

  // No profile creation in this step. Use the identical typed inputs again
  // for access only after the independent second confirmation.
  Future<bool> confirmFirst(DeviceProfile scope, DeviceChallenge challenge,
      Uri origin, {bool discard = false}) async {
    try {
      if (challenge.revision != 0 || !_valid(challenge.session) ||
          !_valid(challenge.request) || origin.scheme != 'https') return false;
      final reply = await _channel.invokeMethod<bool>(
        discard ? 'discardFirst' : 'confirmFirst', {
          'profile': _scope(scope),
          'create': true,
          'firstOrigin': sha256.convert(utf8.encode(origin.origin)).toString(),
          'challenge': [challenge.session, challenge.request, 0],
        },
      );
      return !discard && reply == true;
    } catch (_) {
      return false;
    }
  }

  /// [create] is reserved for a new profile during explicit online enrollment.
  /// A read error never falls back to enrollment. The callback must not keep
  /// the raw SQLCipher key. Native signing keys never leave the device.
  Future<T> withKey<T>(
    DeviceProfile scope,
    Future<T> Function(Directory, Uint8List, DeviceProof?) use, {
    DeviceChallenge? challenge,
    bool create = false,
    String? firstOrigin,
  }) async {
    final p = scope.profile;
    final ids = [p.tenant, p.company, p.user, scope.membership, p.device];
    if (!ids.every(_valid) ||
        (create && challenge?.revision != 0) ||
        (firstOrigin != null && !create) ||
        (challenge != null &&
            (!_valid(challenge.session) ||
                !_valid(challenge.request) ||
                challenge.revision < 0))) {
      throw const OfflineUnavailable();
    }
    Uint8List? secret;
    try {
      final originHash = firstOrigin == null
          ? null
          : sha256.convert(utf8.encode(firstOrigin)).toString();
      final raw = await _channel.invokeMapMethod<Object?, Object?>('access', {
        'profile': ids,
        'create': create,
        if (originHash != null) 'firstOrigin': originHash,
        if (challenge != null)
          'challenge': [
            challenge.session,
            challenge.request,
            challenge.revision,
          ],
      });
      if (originHash != null) {
        // Never accept an old platform implementation ignoring the new input.
        if (challenge == null) throw const OfflineUnavailable();
        final binding = 'CraftOS first v1\n$originHash\n${ids.join('/')}\n'
            '${challenge.session}/${challenge.request}/0';
        final expected = sha256.convert(ascii.encode(binding)).bytes;
        final stored = raw?['firstBinding'];
        if (stored is! Uint8List || stored.length != expected.length) {
          throw const OfflineUnavailable();
        }
        for (var i = 0; i < expected.length; i++) {
          if (stored[i] != expected[i]) throw const OfflineUnavailable();
        }
      }
      final material = raw?['key'];
      final directory = raw?['directory'];
      if (material is! Uint8List ||
          material.length != 32 ||
          directory is! String ||
          !directory.startsWith('/') ||
          directory.length < 2 ||
          directory.contains('/../')) {
        throw const OfflineUnavailable();
      }
      DeviceProof? proof;
      if (challenge != null) {
        final publicKey = raw?['publicKey'];
        final signature = raw?['signature'];
        if (publicKey is! Uint8List ||
            publicKey.length != 91 ||
            signature is! Uint8List ||
            signature.length < 8 ||
            signature.length > 72) {
          throw const OfflineUnavailable();
        }
        proof = (publicKey: publicKey, signature: signature);
      }
      // Flutter's engine can return a read-only view. Wipe only the buffer
      // owned by this callback, on success and on cancellation.
      secret = Uint8List.fromList(material);
      return await use(Directory(directory), secret, proof);
    } catch (_) {
      throw const OfflineUnavailable();
    } finally {
      secret?.fillRange(0, secret.length, 0);
    }
  }

  /// No generic signing arguments. The input is minted only by the active
  /// protected delivery attempt, after exact current grant/marker checks.
  /// Exact signed-64 scalar wire encoding preserves type across codecs.
  Future<DeviceProof> signAttendanceDelivery(
    AttendanceNativeSignInput input,
    OrderRequest cancellation,
  ) async {
    if (cancellation.isCancelled) throw const OfflineUnavailable();
    try {
      final pending = _channel.invokeMapMethod<Object?,Object?>(
        'signAttendanceDelivery', {
          'profile': _scope(input.scope),
          'session': input.session,
          'revision': Int64List.fromList([input.revision]),
          'digest': input.digest,
          'witness': input.witnessBytes,
          'boot': input.boot,
          'observedUtc': Int64List.fromList([input.observedUtc]),
          'observedUptime': Int64List.fromList([input.observedUptime]),
          'remaining': Int64List.fromList([input.remaining]),
        },
      );
      // A late OS dialogue/result after local navigation/logout is discarded.
      // No protected key is sent to this method and no network call starts
      // unless the active attempt revalidates after the result.
      final raw = await Future.any<Map<Object?,Object?>?>([
        pending,
        cancellation.cancelled.then<Map<Object?,Object?>?>((_) =>
            throw const OfflineUnavailable()),
      ]);
      if (cancellation.isCancelled || raw == null || raw.length != 2) {
        throw const OfflineUnavailable();
      }
      final publicKey = raw['publicKey'], signature = raw['signature'];
      if (publicKey is! Uint8List || publicKey.length != 91 ||
          signature is! Uint8List || signature.length < 8 ||
          signature.length > 72) {
        throw const OfflineUnavailable();
      }
      return (publicKey:Uint8List.fromList(publicKey),
          signature:Uint8List.fromList(signature));
    } catch (_) {
      // Unregistered platform/missing key or canceled prompt fails closed.
      throw const OfflineUnavailable();
    }
  }

}
