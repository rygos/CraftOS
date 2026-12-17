"""Private clamd fixture with a single inert test fingerprint, no network or access to the checkout."""
from contextlib import contextmanager
import hashlib
from pathlib import Path
import shutil
import socket
import subprocess
import tempfile
import time

MARKER = b'CraftOS harmless scanner fixture for rejection only.\n'


def exchange(path, command):
    with socket.socket(socket.AF_UNIX) as sock:
        sock.settimeout(4)
        sock.connect(str(path))
        sock.sendall(command)
        return sock.recv(1024)


@contextmanager
def scanner(checkout, env):
    daemon = shutil.which('clamd') or '/usr/sbin/clamd'
    with tempfile.TemporaryDirectory(prefix='craftos-scan-', dir='/tmp') as tmp:
        root = Path(tmp)
        local, database = root / 'run', root / 'definitions'
        local.mkdir(mode=0o700)
        database.mkdir(mode=0o700)
        path = local / 'clamd.ctl'
        (database / 'fixture.hsb').write_text(f'{hashlib.sha256(MARKER).hexdigest()}:{len(MARKER)}:CraftOS.InertFixture\n')
        config = root / 'clamd.conf'
        config.write_text("""Foreground yes
LocalSocket /run/clamav/clamd.ctl
LocalSocketMode 600
DatabaseDirectory /var/lib/clamav
TemporaryDirectory /tmp
StreamMaxLength 5M
MaxFileSize 5M
MaxScanSize 20M
AlertExceedsMax yes
AlertEncrypted yes
MaxThreads 3
MaxQueue 8
""")
        command = ['bwrap', '--unshare-all', '--die-with-parent', '--new-session', '--cap-drop', 'ALL',
                   '--ro-bind', '/usr', '/usr', '--symlink', 'usr/lib', '/lib', '--symlink', 'usr/lib64', '/lib64',
                   '--symlink', 'usr/bin', '/bin', '--symlink', 'usr/sbin', '/sbin',
                   '--ro-bind', str(config), '/etc/clamav/clamd.conf',
                   '--ro-bind', str(database), '/var/lib/clamav', '--bind', str(local), '/run/clamav',
                   '--proc', '/proc', '--dev', '/dev', '--tmpfs', '/tmp', '--chdir', '/tmp',
                   '--clearenv', '--setenv', 'TZ', 'UTC', daemon, '--config-file=/etc/clamav/clamd.conf']
        if Path('/etc/clamav/certs').is_dir():
            command[1:1] = ['--ro-bind', '/etc/clamav/certs', '/etc/clamav/certs']
        with subprocess.Popen(command, stdout=subprocess.DEVNULL) as process:
            try:
                for _ in range(100):
                    if process.poll() is not None:
                        raise RuntimeError('Isolated ClamAV stopped before readiness')
                    try:
                        if exchange(path, b'zPING\0') == b'PONG\0':
                            break
                    except OSError:
                        pass
                    time.sleep(.05)
                else:
                    raise RuntimeError('Isolated ClamAV unavailable')
                yield dict(CRAFTOS_CLAMD_SOCKET=str(path), CRAFTOS_CLAMD_FIXTURE='synthetic-hsb',
                           CRAFTOS_DOCUMENT_S3_FILE=str(checkout / '.craftos-dev/s3.json'),
                           CRAFTOS_DOCUMENT_S3_URL='http://127.0.0.1:' + env['CRAFTOS_S3_PORT'])
            finally:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()
