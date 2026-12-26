import 'package:flutter/services.dart';

import 'personal_session.dart' show FirstRegistrationCommand;

/// No Android/iOS handler is enabled. Only the synthetic test messenger
/// implements this protocol. No fallback to access/create or raw signing.
Future<Object?> firstRegistrationDevice(FirstRegistrationCommand command) =>
    const MethodChannel('de.craftos/offline-device/v1')
        .invokeMethod<Object>('firstRegistration', command.fields);
