"""Lifecycle of temporary, rootless projects owned by this single rehearsal."""
from contextlib import contextmanager
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys
import tempfile

from history import ATTACHMENT, PAYLOAD, seed
from prepare import MIGRATOR, RELEASE, ROOT, STACK, require
from recovery.drill import run_host, service_ports
from recovery.source import Objects, PODMAN, command, database, project, sql
from recovery.vault import encode, private_directory, read_file, write_file


def resources():
    require(command([*PODMAN, 'info', '--format', '{{.Host.Security.Rootless}}']).strip() == b'true')
    return tuple(sorted(command([*PODMAN, *query]).splitlines()) for query in (
        ['ps', '-aq'], ['volume', 'ls', '-q'], ['network', 'ls', '--format', '{{.ID}}']))


def volumes(root):
    label = project(root)
    names = command([*PODMAN, 'volume', 'ls', '-q', '--filter',
                     'label=com.docker.compose.project=' + label]).decode().splitlines()
    require(set(names) <= {label + '_pgdata', label + '_s3data'})
    return names


def local(root, action):
    private_directory(root)
    ports = json.loads(read_file(root / 'ports.json', private=True))
    require(set(ports) == {'CRAFTOS_POSTGRES_PORT', 'CRAFTOS_VALKEY_PORT', 'CRAFTOS_S3_PORT'})
    env = os.environ | ports
    if action == 'bootstrap':
        return command([sys.executable, '-B', root / 'tools/bootstrap_host_db.py'], env=env)
    require(action in ('up', 'down'))
    return command([sys.executable, '-B', root / 'tools/dev.py', action], env=env, timeout=150)


@contextmanager
def disposable(root):
    label = project(root)
    require(not os.path.lexists(root))
    for resource in (['ps', '-aq'], ['volume', 'ls', '-q'], ['network', 'ls', '-q']):
        for pattern in ('label=com.docker.compose.project=' + label, 'name=^' + label + '_'):
            require(not command([*PODMAN, *resource, '--filter', pattern]).strip())
    try:
        yield root
    finally:
        cleanup(root)


def cleanup(root):
    if not (root / 'ports.json').exists():
        return
    private_directory(root)
    require(all(read_file(root / item) == read_file(ROOT / item) for item in STACK))
    label = project(root)
    occupied = command([*PODMAN, 'ps', '-aq', '--filter', 'label=com.docker.compose.project=' + label])
    if occupied.strip() or command([*PODMAN, 'network', 'ls', '-q', '--filter', 'name=^' + label + '_']).strip():
        local(root, 'down')
    names = volumes(root)
    if names:
        command([*PODMAN, 'volume', 'rm', *names])
    require(not volumes(root))


def run_backup(args, folder):
    # Keep the CLI's internal temporary drill directory under a unique
    # parent as well. A timed-out CLI must not strand its Host or project.
    with tempfile.TemporaryDirectory(prefix='cli-', dir=folder) as temp:
        try:
            with subprocess.Popen(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE, start_new_session=True,
                                  env=os.environ | {'TMPDIR': temp}) as child:
                try:
                    output, errors = child.communicate(timeout=420)
                except BaseException:
                    if child.poll() is None:
                        try:
                            os.killpg(child.pid, signal.SIGKILL)
                        except ProcessLookupError:
                            pass
                    raise
                return subprocess.CompletedProcess(args, child.returncode, output, errors)
        finally:
            for orphan in Path(temp).glob('craftos-drill-*/recovered'):
                cleanup(orphan)


@contextmanager
def installation(sets):
    with disposable(sets.folder / 'source') as root:
        root.mkdir(mode=0o700)
        source = sets.work / sets.label
        for name in STACK:
            (root / name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source / name, root / name)
        write_file(root / 'ports.json', encode(service_ports()))
        local(root, 'up')
        local(root, 'bootstrap')
        state = root / '.craftos-dev'
        migrator = (source / MIGRATOR).parent / RELEASE / 'CraftOS.Host.Migrator.dll'
        env = {key: os.environ[key] for key in ('PATH', 'HOME', 'DOTNET_ROOT', 'DOTNET_CLI_HOME') if key in os.environ}
        command(['dotnet', migrator], env=env | {'CRAFTOS_DB_MIGRATION_FILE': str(state / 'host-migration.conn')},
                timeout=180)
        db = database(root)
        seed(db, sets.label == 'active')
        run_host(root, sets.app)  # readiness + system info only, then SIGTERM and wait
        extra = state / 'recovery-config'
        extra.mkdir(mode=0o700)
        write_file(extra / 'site.json', encode({'synthetic': True}))
        store = Objects(root)
        require(not store.list())
        store.put(ATTACHMENT, PAYLOAD)
        require(store.get(ATTACHMENT) == PAYLOAD)
        yield root, db
        require(sql(db, "SELECT NOT EXISTS(SELECT FROM pg_stat_activity WHERE usename='craftos_host_runtime');") == 't')


@contextmanager
def restored(sets, generation, name):
    with disposable(sets.folder / name) as target:
        sets.recover(generation, target)
        require(len(volumes(target)) == 2)
        local(target, 'up')
        db = database(target)
        require(sql(db, 'SHOW server_version_num;') == '180007')
        generation.verify_db(db, sets.profile)
        require(Objects(target).get(ATTACHMENT) == PAYLOAD)
        yield target, db
