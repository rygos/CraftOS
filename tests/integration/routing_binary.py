"""Inspect the actual running Linux/amd64 router. Never execute its binaries on the CI host."""

import hashlib
from pathlib import Path
import re
import subprocess
import tempfile


def dynamic(file):
    table = subprocess.check_output(['readelf', '-dW', file], timeout=15, text=True)
    if re.search(r'\((?:RPATH|RUNPATH)\)', table):
        raise ValueError('unexpected ELF search path')
    needed = re.findall(r'\(NEEDED\).+?\[([^]]+)]', table)
    if len(needed) != table.count('(NEEDED)') or not all(
            re.fullmatch(r'[A-Za-z0-9._+-]+\.so(?:\.[0-9]+)*', n) for n in needed):
        raise ValueError('unexpected ELF dependency')
    return sorted(needed)


def libraries(daemon, directory, loaded):
    expected = set(dynamic(daemon)) | {'ld-linux-x86-64.so.2'}
    files = {}
    while expected:
        name = expected.pop()
        if name in files:
            continue
        file = (directory / name).resolve(strict=True)
        if file.parent != directory.resolve() or not file.is_file():
            raise ValueError('library outside the copied Ubuntu directory')
        files[name] = {'sha256': hashlib.sha256(file.read_bytes()).hexdigest(), 'needed': dynamic(file)}
        expected.update(files[name]['needed'])
    if set(files) != loaded:
        raise ValueError('ELF closure differs from the runtime loader')
    return files


def evidence_hash(docs):
    # Bind the build and regional records to the same live copy as the ELF census.
    root = docs / 'osrm'
    if root.is_symlink() or not root.is_dir():
        raise ValueError('missing routing evidence')
    result = hashlib.sha256()
    for path in sorted(root.rglob('*')):
        if path.is_symlink() or not (path.is_dir() or path.is_file()):
            raise ValueError('unexpected routing evidence type')
        if path.is_file():
            result.update(path.relative_to(root).as_posix().encode() + b'\0')
            result.update(hashlib.sha256(path.read_bytes()).digest())
    return result.hexdigest()


def inspect_native(cli, router, evidence):
    loader = '/lib64/ld-linux-x86-64.so.2'
    program = '/usr/local/bin/osrm-routed'
    result = subprocess.check_output([*cli, 'exec', router, loader, '--inhibit-cache', '--list', program],
                                     text=True, timeout=15)
    loaded = set()
    for line in result.strip().splitlines():
        name = Path(line.split()[0]).name
        if name != 'linux-vdso.so.1':
            loaded.add(name)

    def copy(source, destination):
        subprocess.run([*cli, 'cp', f'{router}:{source}', str(destination)], check=True,
                       timeout=30, stdout=subprocess.DEVNULL)

    with tempfile.TemporaryDirectory() as scratch:
        daemon = Path(scratch) / 'osrm-routed'
        directory = Path(scratch) / 'lib'
        copy(program, daemon)
        copy('/usr/lib/x86_64-linux-gnu', directory)
        closure = libraries(daemon, directory, loaded)
        digest = hashlib.sha256(daemon.read_bytes()).hexdigest()
    copy('/usr/share/doc', evidence)
    return digest, closure
