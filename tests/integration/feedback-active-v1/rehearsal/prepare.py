"""Build fixed, independent trees. Never edit the checkout or relabel a built Host."""
import hashlib
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile

QA = Path(__file__).resolve().parent
ROOT = QA.parents[3]
PINS = {
    'legacy': ('45e730d0ddedc4c48ec2cdac81e39f3a36e67b81', '5a526b9ea16db47330064e52776ec0a0bc4cad03'),
    'three': ('3d0934702ecf0b9b265e44553f765ce1b1acab56', '4db671c73ad5485f9647f78442c1b0e7f7b2fbb9'),
    'inert': ('f730d29e5eb1f4dfdea452fbd9701d5fdf29b8de', 'f74b70db0a29ea8845ac819fe6172b3cee716071'),
    'active': ('e77a07a83ec425ed0f8ed913c4a6929bd67ed4ad', '7d83fc5ccec720bc274ac15931f0cb4647777ecf'),
}
READER = {
    'tools/recovery/source.py': 'dc6a39c152013a713395554cd9fa90a46f2f66f2de897f5df437fdd9f1dcedb4',
    'tools/recovery/vault.py': '55d74bf4919a67fba69f014f7bb664eb3c37843e2f2536d4ef741d46f610bf5e',
}
HOST = 'src/Host/Web/CraftOS.Host.csproj'
MIGRATOR = 'src/Host/Migrator/CraftOS.Host.Migrator.csproj'
TESTS = 'tests/integration/CraftOS.PostgreSql.Tests/CraftOS.PostgreSql.Tests.csproj'
RELEASE = 'bin/Release/net10.0'
MARKER = 'portal-recovery-profile.json'
STACK = ('tools/dev.py', 'tools/bootstrap_host_db.py', 'infrastructure/docker/compose.dev.yaml',
         'infrastructure/docker/host-roles.sql')


def require(ok):
    if not ok:
        raise RuntimeError('Rehearsal invariant failed')


def run(root, *args, data=None, feed=None):
    return subprocess.run(args, cwd=root, input=data, env=os.environ | (feed or {}),
                          capture_output=True, timeout=360, check=True).stdout


def inventory(root):
    result = {}
    for entry in root.rglob('*'):
        require(not entry.is_symlink())
        if not entry.is_dir():
            require(entry.is_file() and entry.stat().st_nlink == 1)
            result[str(entry.relative_to(root))] = hashlib.sha256(entry.read_bytes()).hexdigest()
    require(result)
    return result


def extract(target, label):
    revision, tree = PINS[label]
    require(run(ROOT, 'git', 'rev-parse', revision + '^{tree}').decode().strip() == tree)
    target.mkdir(mode=0o700)
    raw = run(ROOT, 'git', 'archive', '--format=tar', revision)
    with tarfile.open(fileobj=io.BytesIO(raw)) as archive:
        require(all(entry.isfile() or entry.isdir() for entry in archive))
        archive.extractall(target, filter='data')


def reader(source, target):
    # Only the temporary tools package gets this reviewable dispatch delta.
    # No module replacement at runtime. Check the full result including all
    # unmodified code, especially the CLI, drill, crypto and profile guards.
    target.mkdir(mode=0o700)
    for name in (*STACK, 'tools/backup.py'):
        (target / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source / name, target / name)
    shutil.copytree(source / 'tools/recovery', target / 'tools/recovery')
    expected = inventory(target)
    require(READER.keys() <= expected.keys())
    patch = QA / 'private-reader.diff'
    run(target, 'git', 'apply', '--check', '--whitespace=error', patch)
    run(target, 'git', 'apply', '--whitespace=error', patch)
    require(inventory(target) == expected | READER)


def build(root, project, output=None, *, feed=None):
    if output is None:
        run(root, 'dotnet', 'restore', project, '--locked-mode', '--force', '--disable-build-servers',
            '-p:NuGetAudit=true', '-p:NuGetAuditMode=all', '-warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905', feed=feed)
        report = run(root, 'dotnet', 'package', 'list', '--project', project, '--include-transitive',
                     '--vulnerable', '--format', 'json', '--output-version', '1', '--no-restore', feed=feed)
        run(root, sys.executable, '-I', '-B', 'tools/nuget_audit.py', data=report)
        require(json.loads(report) == {'version': 1, 'parameters': '--vulnerable --include-transitive',
                                      'sources': ['https://api.nuget.org/v3/index.json'],
                                      'projects': [{'path': str(root / project)}]})
        options = []
    else:
        require(project in (HOST, TESTS) and not output.exists())
        options = ['-p:CustomBeforeMicrosoftCommonTargets=' + str(QA / 'Rehearsal.targets'),
                   '-p:RehearsalOutput=' + str(output)]
    run(root, 'dotnet', 'build', project, '--configuration', 'Release', '--no-restore', '--disable-build-servers', *options)


def prepare(work, feed):
    require(run(ROOT, 'dotnet', '--version').strip() == b'10.0.405')
    apps = {}
    for label in PINS:
        root = work / label
        extract(root, label)
        for project in (MIGRATOR, HOST):
            build(root, project, feed=feed)
        apps[label] = root / Path(HOST).parent / RELEASE
        require((apps[label] / MARKER).exists() == (label in ('active', 'inert')))
        print('PASS locked Release and transitive audit', label, flush=True)
    root = work / 'active'
    marker = (root / 'tests/integration/feedback-active-v1' / MARKER).read_bytes()
    require((QA.parent / MARKER).read_bytes() == marker)
    ordinary = inventory(apps['active'])
    require((apps['active'] / MARKER).read_bytes() == (apps['inert'] / MARKER).read_bytes() != marker)
    apps['active'] = work / 'qa-host'
    build(root, HOST, apps['active'])
    require(inventory(apps['active']) == ordinary | {MARKER: hashlib.sha256(marker).hexdigest()})
    build(root, TESTS, feed=feed)
    build(root, TESTS, work / 'worker')
    require(inventory(apps['active']) == ordinary | {MARKER: hashlib.sha256(marker).hexdigest()})
    reader(root, work / 'reader')
    print('PASS isolated Host, worker and private reader built', flush=True)
    return apps
