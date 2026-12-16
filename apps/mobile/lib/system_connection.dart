import 'dart:convert';
import 'dart:io';

final class SystemConnection {
  final String state;

  const SystemConnection._(this.state);
  const SystemConnection.ready() : this._('ready');
  const SystemConnection.degraded() : this._('degraded');
  const SystemConnection.unreachable() : this._('unreachable');

  @override
  bool operator ==(Object other) => other is SystemConnection && other.state == state;

  @override
  int get hashCode => state.hashCode;

  @override
  String toString() => 'SystemConnection($state)';
}

Uri? _endpoint(Uri base, String path) {
  if (base.userInfo.isNotEmpty || (base.scheme != 'http' && base.scheme != 'https') || !base.hasAuthority) {
    return null;
  }
  return base.replace(path: '/$path', query: '', fragment: '');
}

Future<({int status, String mime, String body})?> _read(Uri url) async {
  final client = HttpClient();
  try {
    final request = await client.getUrl(url).timeout(const Duration(seconds: 5));
    request.followRedirects = false;
    final response = await request.close().timeout(const Duration(seconds: 5));
    final body = await response.transform(utf8.decoder).join().timeout(const Duration(seconds: 5));
    return (status: response.statusCode, mime: response.headers.contentType?.mimeType ?? '', body: body);
  } catch (_) {
    return null;
  } finally {
    client.close(force: true);
  }
}

Future<SystemConnection> readSystemConnection(Uri base) async {
  final infoUrl = _endpoint(base, 'api/v1/system/info');
  final readyUrl = _endpoint(base, 'health/ready');
  if (infoUrl == null || readyUrl == null) return const SystemConnection.unreachable();
  final info = await _read(infoUrl);
  if (info == null || info.status != 200 || info.mime != 'application/json') {
    return const SystemConnection.unreachable();
  }
  Object? parsed;
  try {
    parsed = jsonDecode(info.body);
  } catch (_) {
    return const SystemConnection.unreachable();
  }
  if (parsed is! Map || parsed['product'] != 'CraftOS' || parsed['apiVersion'] != 'v1') {
    return const SystemConnection.unreachable();
  }
  final ready = await _read(readyUrl);
  if (ready != null && ready.status == 200 && ready.body == 'Healthy') return const SystemConnection.ready();
  return const SystemConnection.degraded();
}
