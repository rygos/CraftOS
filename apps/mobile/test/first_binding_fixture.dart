import 'dart:convert';
import 'dart:typed_data';

import 'package:crypto/crypto.dart' show sha256;

// Synthetic channel reply for the existing Dart fixtures only. The actual
// platform must read back protected bytes before returning this digest.
Uint8List firstBinding(Map<dynamic, dynamic> args) {
  final profile = (args['profile'] as List).join('/');
  final challenge = (args['challenge'] as List).join('/');
  final origin = args['firstOrigin'] as String;
  final record = 'CraftOS first v1\n$origin\n$profile\n$challenge';
  return Uint8List.fromList(sha256.convert(ascii.encode(record)).bytes);
}
