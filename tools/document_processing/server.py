"""Local socket broker. Each document job runs in a fresh, offline mount and PID namespace."""
import argparse
import os
from pathlib import Path
import socket
import struct
import subprocess
import tempfile

WORKER = Path(__file__).with_name('worker.py').resolve()
MAX_OUTPUT = 262144
COMMANDS = {b'O': 'odt', b'P': 'png', b'D': 'pdf', b'Z': 'zugferd', b'X': 'extract'}


def process(kind, data):
    command = [
        'bwrap', '--unshare-all', '--die-with-parent', '--new-session', '--cap-drop', 'ALL',
        '--ro-bind', '/usr', '/usr', '--symlink', 'usr/lib', '/lib', '--symlink', 'usr/lib64', '/lib64',
        '--symlink', 'usr/bin', '/bin', '--ro-bind', str(WORKER), '/worker.py',
        '--ro-bind', str(WORKER.with_name('hybrid.py')), '/hybrid.py',
        '--proc', '/proc', '--dev', '/dev', '--size', '134217728', '--tmpfs', '/tmp', '--chdir', '/tmp',
        '--clearenv', '--setenv', 'PATH', '/usr/bin', '--setenv', 'LANG', 'C.UTF-8',
        '--setenv', 'HOME', '/tmp', '--setenv', 'OMP_THREAD_LIMIT', '1',
        '/usr/bin/python3', '-IB', '/worker.py', kind,
    ]
    with tempfile.TemporaryFile() as output:
        subprocess.run(command, input=data, stdout=output, stderr=subprocess.DEVNULL, check=True, timeout=40)
        output.seek(0)
        limit = 4194304 if kind == 'zugferd' else 786432 if kind == 'extract' else MAX_OUTPUT
        result = output.read(limit + 1)
        if not result or len(result) > limit:
            raise ValueError('Unexpected processing result size')
        return result


def read_exact(connection, size):
    data = bytearray()
    while len(data) < size:
        chunk = connection.recv(min(65536, size - len(data)))
        if not chunk:
            raise EOFError
        data.extend(chunk)
    return bytes(data)


def serve(path):
    if not path.is_absolute() or path.parent.stat().st_mode & 0o077:
        raise ValueError('An absolute socket path in a private directory is required')
    os.umask(0o077)
    with socket.socket(socket.AF_UNIX) as server:
        server.bind(str(path))
        try:
            server.listen(4)
            while True:
                connection, _ = server.accept()
                with connection:
                    connection.settimeout(8)
                    try:
                        code, size = struct.unpack('!cI', read_exact(connection, 5))
                        if code not in COMMANDS or not 8 <= size <= 4194304:
                            continue
                        result = process(COMMANDS[code], read_exact(connection, size))
                        connection.sendall(struct.pack('!I', len(result)) + result)
                    except (EOFError, OSError, ValueError, subprocess.SubprocessError):
                        # A missing or incomplete response keeps the original unmodified.
                        continue
        finally:
            path.unlink(missing_ok=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--socket', type=Path, required=True)
    serve(parser.parse_args().socket)
