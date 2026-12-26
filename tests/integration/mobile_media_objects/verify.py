"""Run only inside the disposable network namespace created by run.py."""
from contextlib import ExitStack
from hashlib import sha256
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
from struct import pack
import time
from xml.etree import ElementTree
from zlib import crc32

import document_scanner
from document_scanner import MARKER, scanner

# Match compose.dev.yaml, except that the pinned mini runs exclusively on private loopback.
STORE = [
    'bwrap', '--unshare-all', '--share-net', '--die-with-parent', '--new-session', '--cap-drop', 'ALL',
    '--ro-bind', '/weed', '/weed', '--ro-bind', '/tmp/s3.json', '/run/craftos-s3.json',
    '--proc', '/proc', '--dev', '/dev', '--tmpfs', '/tmp', '--tmpfs', '/data', '--chdir', '/data',
    '--clearenv', '--setenv', 'GOMAXPROCS', '2', '/weed', 'mini', '-dir=/data', '-ip=127.0.0.1',
    '-ip.bind=127.0.0.1', '-bucket=craftos-dev', '-s3.config=/run/craftos-s3.json', '-s3.region=us-east-1',
    '-s3.iam=false', '-s3.port.iceberg=0', '-s3.port.lance=0', '-s3.autoCreateBucket=false',
    '-master.telemetry=false', '-master.volumeSizeLimitMB=64', '-volume.max=12',
    '-admin.allowInsecureBind=false', '-admin.ui=false', '-webdav=false', '-mq.broker=false', '-vector=false',
]


def healthy(port, path):
    conn = http.client.HTTPConnection('127.0.0.1', port, timeout=1)
    try:
        conn.request('GET', path)
        return conn.getresponse().status == 200
    except (OSError, http.client.HTTPException):
        return False
    finally:
        conn.close()


CASES = (
    'QuarantineScanAndCanonicalObject',
    'RejectedPngLeavesNoObjectAndPreservesPriorOriginal',
    'ProposalAndReplayBindExistingExactEvidence',
    'MissingTruncatedOrChangedObjectsStayUnavailable',
    'WithdrawalAndCancellationDuringIo',
)


def rejection_png():
    # A valid grayscale PNG like the transfer vector, with the unchanged harmless
    # text marker in its tEXt field. Match the complete file, never a substring.
    header = bytes.fromhex('89504e470d0a1a0a0000000d49484452000000010000000108000000003a7e9b55')
    tail = bytes.fromhex('0000000a49444154789c63a8070000810080d394534a0000000049454e44ae426082')
    chunk = b'tEXtNote\0' + MARKER + b'a' * (131072 - 5 - len(MARKER))
    png = header + pack('>I', len(chunk) - 4) + chunk + pack('>I', crc32(chunk)) + tail
    if sha256(png).hexdigest() != '0a594597c65da8c5c5c10fbdd78e2545730602f170911ecc9fd59a3963051b49':
        raise SystemExit('Unexpected rejection fixture')
    return png


def probe():
    Path('/tmp/marker').write_bytes(MARKER)
    png = rejection_png()
    Path('/tmp/marked.png').write_bytes(png)
    with ExitStack() as stack:
        def start():
            return stack.enter_context(scanner(Path('/tmp'), {'CRAFTOS_S3_PORT': '8333'}))['CRAFTOS_CLAMD_SOCKET']

        primary = start()
        # The existing helper writes one immutable .hsb at startup. Set only
        # that fixture input, in this disposable process, for the second daemon.
        try:
            document_scanner.MARKER = png
            secondary = start()
        finally:
            document_scanner.MARKER = MARKER
        env = dict(os.environ, CRAFTOS_CLAMD_SOCKET=primary, CRAFTOS_QA_PNG_SOCKET=secondary)
        result = subprocess.run(['/sdk/dotnet', '/probe/CraftOS.Host.Tests.dll', '-class',
                                 'CraftOS.Host.Tests.MobileMediaObjectProbe', '-explicit', 'only',
                                 '-failSkips', '-result-xml', '/tmp/results.xml'], env=env, capture_output=True, timeout=75)
        report = Path('/tmp/results.xml')
        if not report.is_file():
            raise SystemExit('Missing media probe report')
        tests = list(ElementTree.parse(report).iter('test'))
        if sorted(t.get('method', '') for t in tests) != sorted(CASES):
            raise SystemExit('Unexpected probe selection')
        for name in CASES:
            passed = next(t for t in tests if t.get('method') == name).get('result') == 'Pass'
            print(name, 'passed' if passed else 'failed', flush=True)
        if result.returncode or any(t.get('result') != 'Pass' for t in tests):
            raise SystemExit('Private media probe failed')


def main():
    if Path(__file__) != Path('/qa/verify.py') or [n for _, n in socket.if_nameindex()] != ['lo']:
        raise SystemExit('Private sandbox required')
    os.umask(0o077)
    with Path('/tmp/s3.json').open('x') as config:
        json.dump({'identities': [{
            'name': 'craftos-dev',
            'credentials': [{'accessKey': secrets.token_hex(10), 'secretKey': secrets.token_hex(24)}],
            'actions': ['Read:craftos-dev', 'Write:craftos-dev', 'List:craftos-dev'],
        }]}, config)
    with subprocess.Popen(STORE, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as store:
        try:
            deadline = time.monotonic() + 35
            while time.monotonic() < deadline and store.poll() is None:
                if healthy(8333, '/healthz') and healthy(8888, '/buckets/craftos-dev/'):
                    probe()
                    if store.poll() is not None:
                        raise SystemExit('Private object store stopped during the probe')
                    return
                time.sleep(.2)
            raise SystemExit('Private object store unavailable')
        finally:
            store.terminate()
            try:
                store.wait(timeout=5)
            except subprocess.TimeoutExpired:
                store.kill()
                store.wait()


if __name__ == '__main__':
    main()
