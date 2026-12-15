#!/usr/bin/env python3
"""Vite dev proxy and page shell against a disposable system-API stand-in."""

import json
import os
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
WEB = ROOT / 'apps' / 'web'
SECRET = 'db-password-should-not-surface'


def free_port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]


class ApiHandler(BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path == '/api/v1/system/info':
            body = json.dumps({'product': 'CraftOS', 'apiVersion': 'v1', 'connectionString': SECRET}).encode()
            self.send_response(200)
            self.send_header('content-type', 'application/json')
            self.send_header('content-length', str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return
        if self.path == '/health/ready':
            body = b'Healthy'
            self.send_response(200)
            self.send_header('content-type', 'text/plain')
            self.send_header('content-length', str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return
        self.send_response(404)
        self.end_headers()

    def log_message(self, format, *args):
        del format, args
        return


def get(url):
    with urllib.request.urlopen(url, timeout=5) as response:
        return response.status, response.read()


def check(kind, command):
    web_port = free_port()
    api_port = free_port()
    api = ThreadingHTTPServer(('127.0.0.1', api_port), ApiHandler)
    process = subprocess.Popen(
        [*command, '--host', '127.0.0.1', '--port', str(web_port), '--strictPort'],
        cwd=WEB,
        env=os.environ | {'CRAFTOS_DEV_API_TARGET': f'http://127.0.0.1:{api_port}'},
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
    )
    try:
        import threading
        threading.Thread(target=api.serve_forever, daemon=True).start()
        deadline = time.monotonic() + 20
        page = None
        while time.monotonic() < deadline:
            if process.poll() is not None:
                output = process.stdout.read() if process.stdout else ''
                raise RuntimeError(f'{kind} exited {process.returncode}: {output}')
            try:
                page = get(f'http://127.0.0.1:{web_port}/')
                break
            except (urllib.error.URLError, ConnectionError, TimeoutError):
                time.sleep(0.1)
        if page is None:
            raise RuntimeError(f'{kind} did not accept a loopback connection')
        info = get(f'http://127.0.0.1:{web_port}/api/v1/system/info')
        ready = get(f'http://127.0.0.1:{web_port}/health/ready')
        html = page[1].decode()
        if page[0] != 200 or 'id="root"' not in html or 'CraftOS' not in html:
            raise RuntimeError(f'{kind} shell did not load')
        payload = json.loads(info[1])
        if info[0] != 200 or payload.get('product') != 'CraftOS' or payload.get('apiVersion') != 'v1':
            raise RuntimeError(f'{kind} proxied system info did not match the contract')
        if ready != (200, b'Healthy'):
            raise RuntimeError(f'{kind} proxied readiness did not match the contract')
        if SECRET.encode() in page[1]:
            raise RuntimeError(f'{kind} page shell contains the stand-in secret')
        print(f'ok - vite {kind} shell and proxy')
    finally:
        process.terminate()
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            process.kill()
        api.shutdown()


def main():
    subprocess.run(['./node_modules/.bin/vite', 'build'], cwd=WEB, check=True)
    check('dev', ['./node_modules/.bin/vite'])
    check('preview', ['./node_modules/.bin/vite', 'preview'])


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        print(f'FAIL {error}', file=sys.stderr)
        sys.exit(1)
