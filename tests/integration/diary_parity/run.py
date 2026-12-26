"""Offline, disposable Berlin fixture check. No Host, Flutter app or device."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from xml.etree import ElementTree

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
VERSION = '2026c'
BERLIN = '5ee475f71a0fc1a32faeb849f8c39c6e7aa66d6d41ec742b97b3a7436b3b0701'
VECTORS = '755834b5bda64ff24478f2c087949650c0a9bbfa481ebabe0828209d4785e6e2'


def zones(target):
    source = Path(os.environ.get('TZDIR', '/usr/share/zoneinfo'))
    try:
        with (source / 'tzdata.zi').open('rb') as data:
            header = data.readline(80).strip()
        binary = (source / 'Europe/Berlin').read_bytes()
    except OSError as exc:
        raise SystemExit(f'Missing tzdata {VERSION} or Europe/Berlin: {exc}') from exc
    digest = hashlib.sha256(binary).hexdigest()
    print(f'{header.decode("ascii", "replace")}, Europe/Berlin SHA-256 {digest}', flush=True)
    if header != f'# version {VERSION}'.encode() or digest != BERLIN:
        raise SystemExit(f'Unreviewed timezone data. Expected tzdata {VERSION}, Berlin {BERLIN}')
    # Use only the exact bytes just verified, even if the system updates mid-run.
    (target / 'Europe').mkdir(parents=True)
    (target / 'Europe/Berlin').write_bytes(binary)


def compare(work):
    zones(work / 'zones')
    if not os.environ.get('FLUTTER_ROOT'):
        raise SystemExit('Set FLUTTER_ROOT to the cached Flutter 3.50.3 SDK.')
    flutter = Path(os.environ['FLUTTER_ROOT']).resolve() / 'bin/cache'
    dart = flutter / 'dart-sdk/bin/dart'
    version = json.loads((flutter / 'flutter.version.json').read_text())
    if (version['frameworkVersion'], version['dartSdkVersion']) != ('3.50.3', '3.14.3'):
        raise SystemExit('Expected cached Flutter 3.50.3 and Dart 3.14.3')
    env = dict(PATH=os.environ['PATH'], HOME=str(work), TMPDIR=str(work), CI='true',
               DOTNET_NOLOGO='1', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_EnableDiagnostics='0',
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true', DART_SUPPRESS_ANALYTICS='true',
               TZDIR=str(work / 'zones'), TZ='UTC')

    def run(*args):
        subprocess.run(args, cwd=work, env=env, check=True, timeout=180)

    for name in ('global.json', 'Directory.Build.props'):
        shutil.copy(ROOT / name, work)
    for module in ('CRM/Contracts', 'FieldService/Application'):
        shutil.copytree(ROOT / 'src/Modules' / module, work / module,
                        ignore=shutil.ignore_patterns('bin', 'obj'))
    app = work / 'FieldService/Application'
    project = app / 'CraftOS.FieldService.csproj'
    # Only the disposable copy gains a Main. No public API or friend assembly.
    tree = ElementTree.parse(project)
    group = ElementTree.SubElement(tree.getroot(), 'PropertyGroup')
    ElementTree.SubElement(group, 'OutputType').text = 'Exe'
    tree.write(project)
    shutil.copy(HERE / 'Export.cs', app)
    feed = work / 'empty'
    feed.mkdir()
    run('dotnet', '--version')
    actual = subprocess.check_output([dart, '--version'], cwd=work, env=env, text=True, timeout=30)
    if not actual.startswith('Dart SDK version: 3.14.3 '):
        raise SystemExit(f'Unexpected Dart runtime: {actual.strip()}')
    print(f'Flutter {version["frameworkVersion"]}, {actual.strip()}', flush=True)
    run('dotnet', 'restore', project, '--locked-mode', '--source', feed,
        '-p:NuGetAudit=true', '-p:NuGetAuditMode=all', '-m:1')
    run('dotnet', 'build', project, '-c', 'Release', '--no-restore', '-m:1',
        '-p:UseSharedCompilation=false')
    vectors = work / 'windows.txt'
    run('dotnet', app / 'bin/Release/net10.0/CraftOS.FieldService.dll', vectors)
    run(dart, HERE / 'compare.dart', vectors)
    digest = hashlib.sha256(vectors.read_bytes()).hexdigest()
    if digest != VECTORS:
        raise SystemExit(f'Berlin vector digest changed: {digest}, expected {VECTORS}')
    print(f'PASS tzdata {VERSION}, vector SHA-256 {digest}')


if __name__ == '__main__':
    with tempfile.TemporaryDirectory(prefix='craftos-diary-') as folder:
        compare(Path(folder))
