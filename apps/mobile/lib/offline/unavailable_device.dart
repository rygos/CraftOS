import 'dart:io';
import 'dart:typed_data';

import '../orders/assigned_orders.dart';
import 'profile_store.dart';

typedef DeviceProfile = ({OfflineProfile profile, String membership});
typedef DeviceChallenge = ({String session, String request, int revision});
typedef DeviceProof = ({Uint8List publicKey, Uint8List signature});

/// Existing independent CLI store/queue workers must not link Flutter.
/// This is strictly unavailable, never a software key/clock fallback.
final class OfflineDevice {
  Future<bool> confirmFirst(DeviceProfile scope, DeviceChallenge challenge,
      Uri origin, {bool discard = false}) async => false;

  Future<Uint8List> continuity(DeviceProfile scope,{bool rotate=false}) async =>
      throw const OfflineUnavailable();

  Future<void> invalidateContinuity(DeviceProfile scope) async =>
      throw const OfflineUnavailable();

  Future<OfflineClock> clock() async => throw const OfflineUnavailable();

  Future<T> withKey<T>(
    DeviceProfile scope,
    Future<T> Function(Directory, Uint8List, DeviceProof?) use, {
    DeviceChallenge? challenge,
    bool create = false,
    String? firstOrigin,
  }) async => throw const OfflineUnavailable();
  Future<DeviceProof> signAttendanceDelivery(
    AttendanceNativeSignInput input, OrderRequest cancellation,
  ) async => throw const OfflineUnavailable();

}
