"""Run only inside the disposable network namespace created by run.py."""
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import time
from xml.etree import ElementTree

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
    'ProposalAndReplayBindExistingExactEvidence',
    'MissingTruncatedOrChangedObjectsStayUnavailable',
    'WithdrawalAndCancellationDuringIo',
)


def probe():
    Path('/tmp/marker').write_bytes(MARKER)
    with scanner(Path('/tmp'), {'CRAFTOS_S3_PORT': '8333'}) as scan:
        env = dict(os.environ, CRAFTOS_CLAMD_SOCKET=scan['CRAFTOS_CLAMD_SOCKET'])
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
