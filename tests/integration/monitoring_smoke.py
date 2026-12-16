#!/usr/bin/env python3
"""Exercise the built host with synthetic loopback traffic, log and OTLP assertions."""

import argparse
import contextlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
from pathlib import Path
import subprocess
import tempfile
import threading
import time
from urllib.error import HTTPError
from urllib.request import build_opener, ProxyHandler, Request

from host_smoke import ROOT, free_ports, require

OPENER = build_opener(ProxyHandler({}))
PASSWORD = 'p0013-test-password-canary'
QUERY = 'p0013-query-canary'
HEADER = 'p0013-header-canary'
UNKNOWN = 'p0013-path-canary'


def request(origin, path):
    try:
        headers = {'X-Private': HEADER, 'traceparent': '00-' + 'a' * 32 + '-' + 'b' * 16 + '-00',
                   'tracestate': f'private={HEADER}', 'baggage': f'private={HEADER}'}
        with OPENER.open(Request(origin + path, headers=headers), timeout=8) as response:
            return response.status
    except HTTPError as error:
        with error:
            return error.code


@contextlib.contextmanager
def receiver():
    messages = {'/v1/traces': [], '/v1/metrics': []}

    class Capture(BaseHTTPRequestHandler):
        def log_message(self, format, *args):
            pass

        def do_POST(self):
            if self.path not in messages or self.headers.get_content_type() != 'application/x-protobuf':
                self.send_error(400)
                return
            messages[self.path].append(self.rfile.read(int(self.headers['Content-Length'])))
            self.send_response(200)
            self.send_header('Content-Type', 'application/x-protobuf')
            self.send_header('Content-Length', '0')
            self.end_headers()

    with ThreadingHTTPServer(('127.0.0.1', 0), Capture) as server:
        worker = threading.Thread(target=server.serve_forever, daemon=True)
        worker.start()
        try:
            yield f'http://127.0.0.1:{server.server_port}', messages
        finally:
            server.shutdown()
            worker.join()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--configuration', default='Release', choices=['Debug', 'Release'])
    args = parser.parse_args()
    host = ROOT / 'src/Host/Web/bin' / args.configuration / 'net10.0/CraftOS.Host.dll'
    require(host.is_file(), 'Found the built host')
    with tempfile.TemporaryDirectory(prefix='craftos-monitoring-') as directory, receiver() as (sink, messages):
        state = Path(directory)
        web_port, unused_db = free_ports(2)
        db = state / 'runtime.conn'
        db.write_text(f'Host=127.0.0.1;Port={unused_db};Database=fixture;Username=craftos_host_runtime;Password={PASSWORD}')
        db.chmod(0o600)
        base = f'http://127.0.0.1:{web_port}'
        cmd = ['dotnet', str(host), '--urls', base, '--CRAFTOS_DB_RUNTIME_FILE', str(db),
               '--Logging:Console:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics', 'Information',
               '--Logging:Console:LogLevel:Microsoft.Extensions.Diagnostics.HealthChecks', 'Information']
        rejected_urls = [f'http://{HEADER}.invalid:4318', f'{sink}?secret={QUERY}',
                         sink.replace('://', f'://user:{PASSWORD}@'), f'{sink}/v1/traces',
                         'http://127.0.0.1:80', sink.replace('http:', 'https:')]
        for url in rejected_urls:
            rejected = subprocess.run([*cmd, '--CRAFTOS_OTLP_ENDPOINT', url], capture_output=True, timeout=5)
            require(rejected.returncode == 1 and b'CRAFTOS_OTLP_ENDPOINT' in rejected.stderr and all(
                value.encode() not in rejected.stderr for value in (url, HEADER, QUERY, PASSWORD)),
                'Unsafe OTLP destination rejected without echoing input')
        with (state / 'host.log').open('w+') as log:
            with subprocess.Popen([*cmd, '--CRAFTOS_OTLP_ENDPOINT', sink], cwd=state,
                                  stdout=log, stderr=subprocess.STDOUT) as process:
                try:
                    for _ in range(50):
                        if process.poll() is not None:
                            break
                        try:
                            if request(base, '/health/live') == 200:
                                break
                        except OSError:
                            pass
                        time.sleep(.1)
                    else:
                        raise RuntimeError('Host did not start')
                    require(request(base, f'/api/v1/system/info?private={QUERY}') == 200, 'System endpoint stays healthy')
                    require(request(base, '/health/ready') == 503, 'Unavailable database yields 503')
                    require(request(base, f'/{UNKNOWN}') == 404, 'Unknown route remains 404')
                finally:
                    if process.poll() is None:
                        process.terminate()
                        try:
                            process.wait(timeout=12)
                        except subprocess.TimeoutExpired:
                            process.kill()
                            process.wait()
                            raise RuntimeError('Host failed to shut down gracefully')
            log.seek(0)
            text = log.read()
        logs = [json.loads(line) for line in text.splitlines() if line.startswith('{')]
        entries = [item['State'] for item in logs if item.get('EventId') == 1301 and item.get('Category') == 'CraftOS.Host.Requests']
        require({(e['Route'], e['StatusCode']) for e in entries} >= {
            ('/health/live', 200), ('/health/ready', 503), ('/api/v1/system/info', 200), ('other', 404)},
            'JSON logs have bounded route labels and numeric status codes')
        traces = b''.join(messages['/v1/traces'])
        metrics = b''.join(messages['/v1/metrics'])
        require(all(bytes.fromhex(e['TraceId']) in traces and len(e['TraceId']) == 32 and e['TraceId'] != 'a' * 32
                    for e in entries), 'Local JSON trace IDs correlate with actual OTLP span IDs')
        require(all(token in metrics for token in (b'craftos.http.requests', b'craftos.http.duration', b'http.route', b'other')),
                'OTLP receives the request counter and duration histogram with bounded labels')
        require(all(token.encode() not in text.encode() + traces + metrics for token in
                    (PASSWORD, QUERY, HEADER, UNKNOWN, f'127.0.0.1:{unused_db}', f'127.0.0.1:{unused_db}'.replace(':', '/'))),
                'Logs and exported signals omit credentials, database endpoints, query, header and arbitrary path values')


if __name__ == '__main__':
    main()
