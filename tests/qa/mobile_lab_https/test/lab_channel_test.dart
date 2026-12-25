import 'dart:convert';
import 'dart:io';

import 'package:craftos_mobile/lab_channel.dart';
import 'package:crypto/crypto.dart';
import 'package:flutter_test/flutter_test.dart';

const run = '11111111111111111111111111111111';
const other = '22222222222222222222222222222222';
// Intentionally not an actual certificate. These tests are only for inert
// configuration and URI policy; actual TLS requires the generated CA/leaf.
const shapedPem = '-----BEGIN CERTIFICATE-----\nAQID\n-----END CERTIFICATE-----\n';

String encode(String value) => base64Encode(utf8.encode(value));
String digest(String value) => sha256.convert(utf8.encode(value)).toString();

LabRunIdentity config({
  String identity = run,
  String pem = shapedPem,
  String? pin,
  String? encoded,
}) => LabRunIdentity.fromBuild(
  run: identity,
  caPemBase64: encoded ?? encode(pem),
  expectedCaPin: pin ?? digest(pem),
);

void main() {
  test('run and independent public CA pin are exact and bounded', () {
    final actual = config();
    expect(actual.run, run);
    expect(actual.caPin, digest(shapedPem));
    expect(actual.host, 'craftos-$run.test');
    expect(actual.endpoint.toString(), 'https://craftos-$run.test:5443/api/v1/system/info');
    for (final invalid in ['', '1' * 31, '1' * 33, 'A' * 32, '../other']) {
      expect(() => config(identity: invalid), throwsA(isA<LabConfigurationError>()));
    }
    expect(() => config(pin: '0' * 64), throwsA(isA<LabConfigurationError>()));
    expect(() => config(pin: digest(shapedPem).toUpperCase()), throwsA(isA<LabConfigurationError>()));
    expect(() => config(encoded: 'invalid!'), throwsA(isA<LabConfigurationError>()));
    expect(() => config(pem: shapedPem + shapedPem), throwsA(isA<LabConfigurationError>()));
    expect(() => config(pem: '$shapedPem-----BEGIN PRIVATE KEY-----\nAQID\n-----END PRIVATE KEY-----\n'), throwsA(isA<LabConfigurationError>()));
    expect(() => config(pem: 'x' * 8193), throwsA(isA<LabConfigurationError>()));
  });

  test('exact one reserved test origin and fixed status path, no proxy', () {
    final actual = config();
    final endpoint = actual.endpoint;
    expect(actual.permits(endpoint), isTrue);
    expect(actual.permits(endpoint, proxyHost: 'localhost'), isFalse);
    expect(actual.permits(endpoint, proxyPort: 5443), isFalse);
    for (final rejected in [
      endpoint.replace(scheme: 'http'),
      endpoint.replace(host: 'craftos-$other.test'),
      endpoint.replace(host: '127.0.0.1'),
      endpoint.replace(host: 'localhost'),
      endpoint.replace(port: 443),
      endpoint.replace(port: 5444),
      endpoint.replace(path: '/health/ready'),
      endpoint.replace(path: '/api/v1/auth/login'),
      endpoint.replace(path: '/api/v1/system/info/'),
      Uri.parse('https://craftos-$run.test:5443/api%2Fv1/system/info'),
      endpoint.replace(queryParameters: {'extra': '1'}),
      endpoint.replace(queryParameters: const <String, String>{}),
      endpoint.replace(fragment: 'other'),
      endpoint.replace(userInfo: 'other'),
      Uri(path: labStatusPath),
    ]) {
      expect(actual.permits(rejected), isFalse);
    }
  });

  test('host unit tests never connect and sealed probe cannot reopen', () async {
    // This is a desktop unit fixture, not an Android network test.
    expect(Platform.isAndroid, isFalse);
    final one = LabStatusProbe(config());
    expect(await one.readOnce(), LabProbeResult.unavailable);
    expect(await one.readOnce(), LabProbeResult.sealed);
    final sealed = LabStatusProbe(config())..seal();
    expect(await sealed.readOnce(), LabProbeResult.sealed);
  });
}
