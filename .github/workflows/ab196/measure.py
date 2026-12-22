"""Single-use measurement for #196. This file is confined to the QA branch."""
from pathlib import Path
import hashlib
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time
from urllib.request import build_opener, ProxyHandler

BASE = '01ad0c9c9e6a15e62d1c40409ebbc9fc079d2548'
HERE = Path(__file__).resolve().parent
MARKERS = {
    'seed': ('tools/test_lab.py', 'Sam Beispiel', 'Sam Laborprobe'),
    'web': ('apps/web/index.html', '<title>CraftOS</title>', '<title>CraftOS Laborprobe</title>'),
    'backend': ('src/Api/SystemEndpoints.cs', 'new SystemInfo("CraftOS",', 'new SystemInfo("CraftOS Laborprobe",'),
}
E_HEADERS = {
    b'[1/4] STEP 4/6: RUN': 'web.dependencies',
    b'[1/4] STEP 6/6: RUN': 'web.build',
    b'[2/4] STEP 4/5: COPY': 'code.source',
    b'[2/4] STEP 5/5: RUN': 'backend.publish',
    b'[4/4] STEP 11/14: RUN': 'runtime.assemble',
}


def need(ok, label):
    if not ok:
        raise RuntimeError(label)


def out(*args):
    return subprocess.check_output(args, timeout=90, text=True, stderr=subprocess.DEVNULL).strip()


def setup(work, variant):
    need(out('git', 'rev-parse', BASE) == BASE, 'Expected the pinned product tree')
    root = work / 'lab'
    root.mkdir()
    with subprocess.Popen(['git', 'archive', BASE], stdout=subprocess.PIPE) as pipe:
        subprocess.run(['tar', '-xf', '-', '-C', root], stdin=pipe.stdout, check=True)
        need(pipe.wait() == 0, 'Archive failed')
    recipe = root / 'infrastructure/docker/Lab.Containerfile'
    if variant == 'E':
        old = recipe.read_text()
        new = (HERE / 'E.Containerfile').read_text()
        for pattern in [r'^FROM .*@sha256:[a-f0-9]{64}', r'--mount=type=secret,id=lab_ca', r'^USER .*', r'^ENTRYPOINT .*']:
            need(re.findall(pattern, old, re.M) == re.findall(pattern, new, re.M), 'Build invariant changed')
        recipe.write_text(new)
    print('product', BASE, 'recipe', hashlib.sha256(recipe.read_bytes()).hexdigest(), flush=True)
    return root


def profile(work, engine):
    # One new hosted VM per recipe. Let the runner create its regular rootless session,
    # like the official CI. No custom cgroup configuration or driver.
    need(os.environ.get('GITHUB_ACTIONS') == 'true', 'Fresh hosted runner required')
    if engine == 'podman':
        need(out('podman', 'info', '--format', '{{.Host.Security.Rootless}}') == 'true', 'Rootless required')
    home = Path.home().resolve()
    runtime = os.environ.get('XDG_RUNTIME_DIR') or f'/run/user/{os.geteuid()}'
    os.environ.clear()
    os.environ.update(HOME=str(home), XDG_RUNTIME_DIR=runtime, PATH='/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin', LANG='C.UTF-8')
    print('runner_cores', os.cpu_count(), 'cpu_family', out('uname', '-m'), flush=True)
    if engine == 'podman':
        cli = ['podman', '--remote=false']
        info = json.loads(out(*cli, 'info', '--format', 'json'))
        store = Path(info['store']['graphRoot']).resolve()
        need(info['host']['security']['rootless'] and store.is_relative_to(home), 'Expected private rootless graph')
        need(not out(*cli, 'images', '-aq'), 'Expected cold store')
        print('engine', out(*cli, '--version'), 'buildah', info['host'].get('buildahVersion'),
              'storage', info['store']['graphDriverName'], 'private_empty_store=yes', flush=True)
        print('uid_ranges', len(info['host'].get('idMappings', {}).get('uidmap', [])),
              'manager', info['host'].get('cgroupManager'), 'overlay_helper', bool(info['store'].get('graphOptions', {}).get('overlay.mount_program')),
              'fuse_available', bool(shutil.which('fuse-overlayfs')), flush=True)
        return cli, store
    need(not Path(f'/run/user/{os.geteuid()}/docker.sock').is_socket()
         and Path('/var/run/docker.sock').is_socket(), 'Expected hosted local Docker')
    cli = ['docker']
    security = out(*cli, 'info', '--format', '{{json .SecurityOptions}}')
    need(not out(*cli, 'ps', '-aq'), 'Expected a fresh hosted daemon')
    cache = out(*cli, 'system', 'df', '--format', '{{if eq .Type "Build Cache"}}{{.TotalCount}}{{end}}')
    need(cache == '0', 'Expected an empty Docker build cache')
    print('engine', out(*cli, 'version', '--format', '{{.Server.Version}}'),
          'rootless', 'rootless' in security, 'empty_cache', True,
          'storage', out(*cli, 'info', '--format', '{{.Driver}}'), flush=True)
    return cli, None


def storage(cli, store):
    if store:
        used = int(out(*cli, 'unshare', 'du', '-sk', store).split()[0])
        count = len(set(out(*cli, 'images', '-aq', '--no-trunc').splitlines()))
        return f'graph_KiB={used} images={count}'
    # No daemon reconfiguration or pruning. Report the size of the local Docker build cache.
    sizes = out(*cli, 'system', 'df', '--format', '{{.Type}}={{.Size}}').splitlines()
    return ' '.join(s.replace(' ', '_') for s in sizes
                    if re.fullmatch(r'(Images|Build Cache)=[0-9.]+ *[kKMGT]?i?B', s))


def markers(output, cli, expected):
    from local_lab_smoke import lab_access_commands, read_access, PERIODS
    from tenancy_smoke import client
    _, show, _, _ = lab_access_commands(output, cli)
    access = read_access(show, output)
    origin = re.search(r'http://127\.0\.0\.1:[0-9]+(?=/mandanten)', output).group()
    op = build_opener(ProxyHandler({}))
    with op.open(origin + '/api/v1/system/info', timeout=10) as response:
        product = json.load(response)['product']
    need(product == ('CraftOS Laborprobe' if 'backend' in expected else 'CraftOS'), 'Backend marker stale')
    with op.open(origin + '/mandanten', timeout=10) as response:
        html = response.read().decode()
    need(MARKERS['web'][1 + int('web' in expected)] in html, 'Web marker stale')
    call = client(origin, None)
    tenant, = [row['id'] for row in call(None, '/choices', access=access)['items'] if row['name'] == PERIODS]
    firm, = call(None, '/' + tenant + '/organization/search', access=access, method='POST', body={'query': ''})['items']
    staff = f"/{tenant}/personnel/companies/{firm['id']}/employees?term=MW-01"
    row, = call(None, staff, access=access)['employees']
    need(row['name'] == MARKERS['seed'][1 + int('seed' in expected)], 'Seed marker stale')
    return tenant


def cleanup_check(cli):
    for args in (['ps', '-aq'], ['network', 'ls', '-q']):
        need(not out(*cli, *args, '--filter', 'label=org.craftos.lab'), 'Lab resource retained')


def failure(output):
    # Emit only literal categories. Starter output can include parts of the private build log.
    reasons = {
        "Container-Build fehlgeschlagen": "build-failed",
        "Rootless Podman": "engine-unavailable",
        "PostgreSQL-Image konnte": "database-pull",
        "Frische Testdatenbank starten": "starting-db",
        "Datenbankeinrichtung fehlgeschlagen": "database-setup",
        "Migrationen und Beispieldaten": "seeding",
        "fehlgeschlagen.": "starter",
        "too long": "path-length", "socket": "socket", "bind:": "bind",
        "no space left": "disk-space", "insufficient": "insufficient", "permission denied": "permission",
        "operation not permitted": "operation", "cannot clone": "userns", "not found": "missing",
        "no such file": "file", "authorization": "registry", "pulling image": "pull", "manifest": "manifest",
        "429": "429", "toomanyrequests": "rate-limit", "timeout": "timeout", "x509": "tls",
        "lookup": "dns", "connection": "connection", "HTTP status": "http", "unexpected EOF": "eof",
        "npm error": "npm", "dotnet publish": "dotnet", "error NU": "nuget",
        "STEP": "build-step", "Trying to pull": "base-image", "Copying blob": "base-blob",
        "error building at step": "instruction", "mount": "mount", "namespace": "namespace",
        "exit status": "exit", "chown": "chown", "tar: ": "archive", "overlay": "driver",
        "fusermount": "fusemount", "fuse-overlayfs": "fuse", "mounting storage": "storage-mount",
        "rootfs": "root-fs", "re-exec": "reexec", "creating build container": "build-container",
        "crun": "crun", "runc": "runc", "creating container": "container", "proc/": "proc",
        "cannot open": "cannot-open", "unpacking": "unpack", "writing blob": "write-blob",
        "mountpoint": "mountpoint", "failed to create": "create", "temporary": "temporary",
        "config.json": "config", "helper": "helper", "executable": "executable",
        "subuid": "subuid", "bind mount": "bind-mount", "exec:": "exec", "user namespace": "userns",
        "pivot_root": "pivot-root", "mounting": "mounting", "loading": "load",
        "cgroup": "cgroup", "resolv.conf": "resolve", "sysfs": "sysfs", "devpts": "devpts",
        "mount proc": "mount-proc", "proc/self/fd": "self-fd", "dev/shm": "shm", "hostname": "hostname",
        "run/secrets": "build-secrets", "secrets": "secrets", "run/containers": "containers",
        "mount source": "source", "mount destination": "target", "mount_setattr": "set-attr",
        "systemd": "systemd", "private": "private", "remount": "remount",
        "dev/null": "device", "OCI runtime": "oci", "creating container for": "runtime",
        "find:": "find", "node_modules": "web", "Error:": "engine",
    }
    return ','.join(key for match, key in reasons.items() if match.lower() in output.lower()) or 'other'


def run(root, cli, store, label, expected, previous):
    import lab_build
    from local_lab_smoke import inspect_lab, lab_timing
    observer = lab_build.BuildObservation() if store else None
    free = shutil.disk_usage(root).free
    need(free > 2800 * 1024**2, 'Stop before low disk space')
    start = time.monotonic()
    low = free
    warm_start = None
    before_database = None
    print('starting', label, flush=True)
    with tempfile.TemporaryFile() as stream, subprocess.Popen(
            ['./test.sh', '--engine', cli[0]], cwd=root, stdout=stream, stderr=subprocess.STDOUT,
            start_new_session=True) as proc:
        try:
            while True:
                low = min(low, shutil.disk_usage(root).free)
                data = os.pread(stream.fileno(), 65536, 0).decode(errors='replace')
                # The starter records integer seconds. For an unchanged warm run also
                # time build announcement to DB start (including local image inspection).
                if label == 'warm' and before_database is None:
                    if warm_start is None and 'Build-Fortschritt' in data:
                        warm_start = time.monotonic()
                    if warm_start is not None and 'Frische Testdatenbank starten' in data:
                        before_database = time.monotonic() - warm_start
                if observer:
                    observer.poll(data)
                if proc.poll() is not None:
                    if observer:
                        observer.report(label == 'cold')
                    raise RuntimeError('Starter exited, ' + failure(data))
                if 'Zugang privat halten' in data:
                    break
                need(time.monotonic() - start < 1000, 'Readiness timeout')
                time.sleep(.025 if label == 'warm' and before_database is None else .25)
            elapsed = time.monotonic() - start
            build, startup = lab_timing(data)
            tenant = markers(data, cli, expected)
            need(tenant not in previous, 'Expected a new database')
            previous.add(tenant)
            name = inspect_lab(data, cli, label == 'cold', False)
            size = int(out(*cli, 'image', 'inspect', out(*cli, 'inspect', '--format', '{{.Image}}',
                                                         name + '-app'), '--format', '{{.Size}}'))
        finally:
            if proc.poll() is None:
                proc.send_signal(signal.SIGINT)
            proc.wait(timeout=60)
    need(proc.returncode == 0, 'Unexpected exit')
    cleanup_check(cli)
    if before_database is not None:
        print(f'warm_build_to_db_s={before_database:.3f}', flush=True)
    print(f'result phase={label} build_s={build} startup_s={startup} ready_s={elapsed:.2f} '
          f'image_MiB={size / 1024**2:.1f} peak_delta_MiB={(free-low) / 1024**2:.1f} '
          f'free_MiB={shutil.disk_usage(root).free / 1024**2:.1f} {storage(cli, store)} '
          'backend_web_seed=verified fresh_db=yes cleanup=yes', flush=True)
    if observer:
        observer.report(label == 'cold')


def main(engine, variant, plan):
    need(engine in ('docker', 'podman') and variant in ('A', 'E') and plan in ('all', 'pair'), 'Invalid parameters')
    # A short private prefix also fits AF_UNIX paths inside rootless storage.
    work = Path(tempfile.mkdtemp(dir=Path.home(), prefix='q'))
    root = setup(work, variant)
    sys.path.insert(0, str(root / 'tests/integration'))
    import lab_build
    if variant == 'E':
        lab_build.STEPS = E_HEADERS
    cli, store = profile(work, engine)
    cleanup_check(cli)
    initial = shutil.disk_usage(root).free
    stats = 'images=0' if store else storage(cli, store)
    print(f'variant={variant} available_MiB={initial / 1024**2:.1f} {stats}', flush=True)
    expected, previous, orig = set(), set(), {}
    for key, (path, old, new) in MARKERS.items():
        orig[key] = (root / path).read_text()
        need(orig[key].count(old) == 1 and new not in orig[key], 'Marker mismatch')
    phases = ['cold', 'warm']
    if plan == 'all':
        phases += ['seed', 'web', 'backend', 'restore']
    for label in phases:
        if label in MARKERS:
            path, old, new = MARKERS[label]
            (root / path).write_text(orig[label].replace(old, new))
            expected.add(label)
        elif label == 'restore':
            for key, (path, _, _) in MARKERS.items():
                (root / path).write_text(orig[key])
            expected.clear()
        run(root, cli, store, label, expected, previous)
        print('disk_delta_MiB=%.1f' % ((initial - shutil.disk_usage(root).free) / 1024**2), flush=True)


if __name__ == '__main__':
    main(*sys.argv[1:])
