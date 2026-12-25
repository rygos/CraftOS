// QA-only source. Never part of the ordinary CraftOS application target.
import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';

const labPort = 5443;
const labStatusPath = '/api/v1/system/info';
const _maximumCaBytes = 8192;
const _maximumReplyBytes = 4096;
const _expectedReply = '{"product":"CraftOS","apiVersion":"v1"}';

final class LabConfigurationError implements Exception {
  const LabConfigurationError();
}

final class LabRunIdentity {
  LabRunIdentity._(this.run, this.caPin, Uint8List ca)
    : _ca = Uint8List.fromList(ca);
  final String run;
  final String caPin;
  final Uint8List _ca;

  factory LabRunIdentity.fromBuild({
    required String run,
    required String caPemBase64,
    required String expectedCaPin,
  }) {
    if (run.length != 32 ||
        !RegExp(r'^[0-9a-f]{32}$').hasMatch(run) ||
        expectedCaPin.length != 64 ||
        !RegExp(r'^[0-9a-f]{64}$').hasMatch(expectedCaPin) ||
        caPemBase64.isEmpty ||
        caPemBase64.length > 10924) {
      throw const LabConfigurationError();
    }
    try {
      final ca = base64Decode(caPemBase64);
      if (ca.isEmpty ||
          ca.length > _maximumCaBytes ||
          base64Encode(ca) != caPemBase64 ||
          sha256.convert(ca).toString() != expectedCaPin ||
          !_singleCertificatePem(ca)) {
        throw const LabConfigurationError();
      }
      return LabRunIdentity._(run, expectedCaPin, ca);
    } catch (_) {
      throw const LabConfigurationError();
    }
  }

  String get host => 'craftos-$run.test';

  Uri get endpoint => Uri(
    scheme: 'https',
    host: host,
    port: labPort,
    path: labStatusPath,
  );

  // A pure policy check used both before a request and at socket creation.
  // Never decode arbitrary route text or accept a proxy.
  bool permits(Uri uri, {String? proxyHost, int? proxyPort}) =>
      proxyHost == null &&
      proxyPort == null &&
      uri.scheme == 'https' &&
      uri.host == host &&
      uri.port == labPort &&
      uri.userInfo.isEmpty &&
      !uri.hasQuery &&
      !uri.hasFragment &&
      uri.path == labStatusPath &&
      uri.toString() == endpoint.toString();

  static bool _singleCertificatePem(List<int> ca) {
    final lines = ascii.decode(ca).split('\n');
    if (lines.length < 4 ||
        lines.first != '-----BEGIN CERTIFICATE-----' ||
        lines[lines.length - 2] != '-----END CERTIFICATE-----' ||
        lines.last.isNotEmpty) {
      return false;
    }
    final content = lines.sublist(1, lines.length - 2);
    final encoded = content.join();
    if (content.any(
          (line) => line.isEmpty ||
              line.length > 64 ||
              !RegExp(r'^[A-Za-z0-9+/=]+$').hasMatch(line),
        ) ||
        encoded.isEmpty ||
        base64Encode(base64Decode(encoded)) != encoded) {
      return false;
    }
    return true;
  }
}

enum LabProbeResult { ready, unavailable, sealed }

/// A single status observation from the one approved synthetic lab endpoint.
/// No generic HTTP method/path, DNS, authentication or reusable transport.
/// There is no network action on construction, and no retry after use/seal.
final class LabStatusProbe {
  LabStatusProbe(this.identity);
  final LabRunIdentity identity;
  HttpClient? _active;
  ConnectionTask<Socket>? _connecting;
  bool _used = false;
  bool _connectStarted = false;
  bool _sealed = false;

  void seal() {
    _sealed = true;
    _close();
  }

  void _close() {
    final pending = _connecting;
    _connecting = null;
    final client = _active;
    _active = null;
    try {
      pending?.cancel();
    } catch (_) {
      // A completed or already canceled task is still closed below.
    }
    try {
      client?.close(force: true);
    } catch (_) {
      // No raw platform diagnostics are exposed by this one-use QA probe.
    }
  }

  Future<LabProbeResult> readOnce() async {
    if (_used || _sealed) return LabProbeResult.sealed;
    _used = true;
    // This source is a disposable Android QA target, not a Linux host client.
    if (!Platform.isAndroid) return LabProbeResult.unavailable;
    try {
      final context = SecurityContext(withTrustedRoots: false)
        ..setTrustedCertificatesBytes(identity._ca);
      final client = HttpClient(context: context)
        ..connectionTimeout = const Duration(seconds: 5)
        ..idleTimeout = const Duration(seconds: 1)
        ..maxConnectionsPerHost = 1
        ..autoUncompress = false;
      _active = client;
      client.findProxy = (uri) {
        if (_sealed || !identity.permits(uri)) {
          throw const LabConfigurationError();
        }
        return 'DIRECT';
      };
      // The HttpClient still performs ordinary TLS certificate and hostname
      // validation for the exact .test URI. Only its raw TCP address changes.
      // No callback can accept a failed certificate validation.
      client.connectionFactory = (uri, proxyHost, proxyPort) async {
        if (_sealed ||
            _connectStarted ||
            !identity.permits(uri, proxyHost: proxyHost, proxyPort: proxyPort)) {
          throw const LabConfigurationError();
        }
        _connectStarted = true;
        final pending = await Socket.startConnect(
          InternetAddress.loopbackIPv4,
          labPort,
        );
        if (_sealed || !identical(_active, client)) {
          pending.cancel();
          throw const LabConfigurationError();
        }
        _connecting = pending;
        return pending;
      };
      final ok = await _read(client).timeout(const Duration(seconds: 12));
      if (_sealed) return LabProbeResult.sealed;
      return ok ? LabProbeResult.ready : LabProbeResult.unavailable;
    } catch (_) {
      return _sealed ? LabProbeResult.sealed : LabProbeResult.unavailable;
    } finally {
      _close();
    }
  }

  Future<bool> _read(HttpClient client) async {
    final endpoint = identity.endpoint;
    if (_sealed || !identity.permits(endpoint)) return false;
    final request = await client.getUrl(endpoint);
    if (_sealed) return false;
    request.followRedirects = false;
    request.maxRedirects = 0;
    request.persistentConnection = false;
    request.headers.set(HttpHeaders.acceptHeader, 'application/json');
    request.headers.set(HttpHeaders.acceptEncodingHeader, 'identity');
    final response = await request.close();
    if (_sealed || response.statusCode != 200) return false;
    final types = response.headers[HttpHeaders.contentTypeHeader];
    if (types == null ||
        types.length != 1 ||
        !RegExp(
          r'^application/json(?:;[ \t]*charset=(?:utf-8|"utf-8"))?$',
          caseSensitive: false,
        ).hasMatch(types.single) ||
        response.contentLength > _maximumReplyBytes ||
        response.headers[HttpHeaders.contentEncodingHeader] != null) {
      return false;
    }
    final bytes = <int>[];
    await for (final chunk in response) {
      if (_sealed || bytes.length + chunk.length > _maximumReplyBytes) {
        return false;
      }
      bytes.addAll(chunk);
    }
    // The existing status API has this exact documented, non-private JSON
    // body. Never display or log unrecognized content.
    return !_sealed && utf8.decode(bytes) == _expectedReply;
  }
}
