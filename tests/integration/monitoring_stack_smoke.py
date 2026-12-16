#!/usr/bin/env python3
"""Run the optional monitoring pod against the built host with disposable data."""

import argparse
import base64
import json
import os
from pathlib import Path
import secrets
import subprocess
import tempfile
import time
from urllib.parse import urlencode
from urllib.request import Request

from host_smoke import ROOT, free_ports, require
from monitoring_smoke import OPENER, request

MONITORING = ROOT / 'infrastructure/monitoring/monitoring.sh'


def until(check, label, timeout=30):
    until_time = time.monotonic() + timeout
    while time.monotonic() < until_time:
        try:
            if check():
                require(True, label)
                return
        except OSError:
            pass
        time.sleep(.5)
    raise RuntimeError(label)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--configuration', default='Release', choices=['Debug', 'Release'])
    args = parser.parse_args()
    host = ROOT / 'src/Host/Web/bin' / args.configuration / 'net10.0/CraftOS.Host.dll'
    require(host.is_file(), 'Found the built host')
    with tempfile.TemporaryDirectory(prefix='craftos-monitoring-stack-') as temp:
        state = Path(temp)
        web_port, otlp_port, ui_port, db_port = free_ports(4)
        pod = 'craftos-monitoring-' + secrets.token_hex(6)
        env = os.environ | {'CRAFTOS_MONITORING_NAME': pod, 'CRAFTOS_MONITORING_OTLP_PORT': str(otlp_port),
                            'CRAFTOS_MONITORING_GRAFANA_PORT': str(ui_port)}
        password = secrets.token_hex(24)
        password_file = state / 'grafana-admin'
        password_file.touch(mode=0o600)
        password_file.write_text(password)
        db = state / 'runtime.conn'
        db.touch(mode=0o600)
        db.write_text(f'Host=127.0.0.1;Port={db_port};Database=fixture;Username=craftos_host_runtime;Password={secrets.token_hex(24)}')
        base = f'http://127.0.0.1:{web_port}'
        grafana = f'http://127.0.0.1:{ui_port}'
        docker = ['podman', '--remote=false']
        try:
            bad_password = state / 'invalid-grafana-admin'
            bad_password.touch(mode=0o600)
            bad_password.write_text(' ' * 32)
            rejected = subprocess.run(['bash', str(MONITORING), 'up', str(bad_password)],
                                      env=env, capture_output=True, timeout=10)
            require(rejected.returncode == 1 and b'private regular file' in rejected.stderr,
                    'Grafana startup rejects an unusable password before creating a pod')
            subprocess.run(['bash', str(MONITORING), 'up', str(password_file)], env=env, check=True, timeout=75)
            pod_info = json.loads(subprocess.check_output([*docker, 'pod', 'inspect', pod], text=True))
            if isinstance(pod_info, list):
                pod_info, = pod_info
            bindings = pod_info['InfraConfig']['PortBindings']
            expected = {'4318/tcp': [{'HostIp': '127.0.0.1', 'HostPort': str(otlp_port)}],
                        '3000/tcp': [{'HostIp': '127.0.0.1', 'HostPort': str(ui_port)}]}
            require(bindings == expected, 'Only Grafana UI and OTLP are published, both exclusively on loopback')
            require(request(grafana, '/api/dashboards/uid/craftos-host') == 401, 'Dashboard is not anonymous')
            auth = 'Basic ' + base64.b64encode(f'admin:{password}'.encode()).decode()

            def grafana_json(path):
                with OPENER.open(Request(grafana + path, headers={'Authorization': auth}), timeout=5) as response:
                    return json.load(response)

            dashboard = grafana_json('/api/dashboards/uid/craftos-host')['dashboard']
            require(len(dashboard['panels']) == 3, 'Provisioned dashboard has three panels')
            plugins = grafana_json('/api/plugins')
            require(all('jaeger' not in p['id'].lower() for p in plugins),
                    'Grafana does not register a Jaeger plugin')
            with (state / 'host.log').open('w+') as log:
                with subprocess.Popen(['dotnet', str(host), '--urls', base, '--CRAFTOS_DB_RUNTIME_FILE', str(db),
                                       '--CRAFTOS_OTLP_ENDPOINT', f'http://127.0.0.1:{otlp_port}'],
                                      cwd=state, stdout=log, stderr=subprocess.STDOUT) as process:
                    try:
                        until(lambda: request(base, '/health/live') == 200, 'Host started')
                        require(request(base, '/api/v1/system/info') == 200 and request(base, '/health/ready') == 503,
                                'Generated synthetic 200 and 503 requests')

                        def sample():
                            result = grafana_json('/api/datasources/proxy/uid/craftos-prometheus/api/v1/query?' +
                                                  urlencode({'query': 'craftos_http_requests_total{http_route="/health/ready",http_response_status_code="503"}'}))
                            return any(float(row['value'][1]) > 0 for row in result['data']['result'])

                        until(sample, 'OTLP → Collector → Prometheus → Grafana returns real 503 metrics')
                        for expression in ('craftos_http_duration_seconds_bucket', 'up{job="craftos-collector"}'):
                            result = grafana_json('/api/datasources/proxy/uid/craftos-prometheus/api/v1/query?' +
                                                  urlencode({'query': expression}))
                            require(bool(result['data']['result']), 'Prometheus sample exists: ' + expression)
                    finally:
                        if process.poll() is None:
                            process.terminate()
                            try:
                                process.wait(timeout=12)
                            except subprocess.TimeoutExpired:
                                process.kill()
                                process.wait()
                                raise RuntimeError('Host did not shut down gracefully')
            logs = subprocess.check_output([*docker, 'logs', f'{pod}-collector'], text=True, stderr=subprocess.STDOUT)
            entries = [json.loads(line) for line in logs.splitlines() if line.startswith('{')]
            require(any(entry.get('msg') == 'Traces' and entry.get('spans', 0) > 0 for entry in entries) and
                    password not in logs, 'Collector received traces without logging credentials')
        finally:
            subprocess.run(['bash', str(MONITORING), 'down'], env=env, check=True, timeout=45)
            for kind, name in (('pod', pod), ('secret', f'{pod}-grafana-admin')):
                test = subprocess.run([*docker, kind, 'inspect', name], capture_output=True)
                require(test.returncode != 0, f'Temporary monitoring {kind} removed')


if __name__ == '__main__':
    main()
