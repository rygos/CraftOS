"""Opt-in only. Build the test-only probe and create its private, loopback-only parent."""
import argparse
import filecmp
import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import tarfile
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
# /usr/bin/weed from linux/amd64 of the exact Compose image. No pulls, no arbitrary server.
IMAGE = 'docker.io/chrislusf/seaweedfs@sha256:f26673b1a6c7545d8b68f70513ebe07b71d2c5d1173357039e5b679bcb5ea168'
WEED = 'bcb0e46adeb10a502e772e219f448a0ab4cd61617d2b0766296159c5660b5f8e'


def source_at(work, commit):
    def git(*args):
        return subprocess.check_output(['git', '--no-optional-locks', '--no-replace-objects', *args], cwd=ROOT)

    if not re.fullmatch('[0-9a-f]{40}', commit) or git('rev-parse', 'HEAD').decode().strip() != commit:
        raise SystemExit('Expected the exact reviewed HEAD')
    if git('status', '--porcelain=v1', '--untracked-files=all'):
        raise SystemExit('A clean checkout is required')

    # Export the selected tree. Ignored local bin/obj files never enter the build.
    source = work / 'source'
    source.mkdir()
    archive = work / 'source.tar'
    git('archive', '--format=tar', '--output=' + str(archive), commit)
    with tarfile.open(archive, 'r:') as tree:
        for member in tree:
            if not (member.isfile() or member.isdir()) or {'bin', 'obj'} & set(Path(member.name).parts):
                raise SystemExit('Expected plain source files without build output')
            tree.extract(member, source, filter='data')
    git('--work-tree=' + str(source), 'diff', '--exit-code', '--quiet', '--no-ext-diff', commit, '--')
    tree_id = git('rev-parse', commit + '^{tree}').decode().strip()
    print('Verified build source:', commit, tree_id, flush=True)
    return source


def build(work, source, sdk):
    # No inherited build properties or cached project assemblies. Use the repository's
    # global.json, package locks and ordinary CI audit policy in a disposable profile.
    build_settings = ('PATH', 'LANG', 'DOTNET_PROCESSOR_COUNT', 'SSL_CERT_FILE', 'SSL_CERT_DIR',
                      'http_proxy', 'https_proxy', 'no_proxy', 'HTTP_PROXY', 'HTTPS_PROXY', 'NO_PROXY')
    env = {k: os.environ[k] for k in build_settings if k in os.environ}
    env.update(HOME=str(work), DOTNET_ROOT=str(sdk), DOTNET_CLI_HOME=str(work),
               NUGET_PACKAGES=str(work / 'packages'), DOTNET_CLI_TELEMETRY_OPTOUT='1',
               DOTNET_NOLOGO='1', DOTNET_GENERATE_ASPNET_CERTIFICATE='false',
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1', MSBUILDDISABLENODEREUSE='1')
    probe = source / HERE.relative_to(ROOT)

    def dotnet(*args):
        subprocess.run([str(sdk / 'dotnet'), *args], cwd=source, env=env, check=True, timeout=420)

    dotnet('restore', 'CraftOS.slnx', '--locked-mode', '-p:NuGetAudit=true', '-p:NuGetAuditMode=all',
           '-warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905')
    dotnet('build', 'CraftOS.slnx', '-c', 'Release', '--no-restore', '-p:UseSharedCompilation=false')
    dotnet('build', 'tests/unit/CraftOS.Host.Tests', '-c', 'Release', '--no-restore', '--no-dependencies',
           '-p:UseSharedCompilation=false', '-p:CustomBeforeMicrosoftCommonTargets=' + str(probe / 'Probe.targets'),
           '-p:MediaProbeDir=' + str(work))
    host = source / 'src/Host/Web/bin/Release/net10.0'
    for library in ('CraftOS.Documents', 'CraftOS.Documents.Contracts', 'CraftOS.Context',
                    'AWSSDK.Core', 'AWSSDK.Extensions.Numerics', 'AWSSDK.S3'):
        name = library + '.dll'
        if not filecmp.cmp(host / name, work / 'bin' / name, shallow=False):
            raise SystemExit('Probe library differs from the clean Host Release build')
    return probe


def run(binary, commit):
    dotnet = shutil.which('dotnet')
    if not dotnet or not shutil.which('bwrap'):
        raise SystemExit('The developer probe requires dotnet and bubblewrap')
    sdk = Path(dotnet).resolve().parent
    if not binary.is_file() or binary.stat().st_size != 247791460:
        raise SystemExit('Expected the pinned linux/amd64 weed binary')
    with tempfile.TemporaryDirectory(prefix='media-objects-') as tmp:
        work = Path(tmp)
        source = source_at(work, commit)
        if 'image: ' + IMAGE + '\n' not in (source / 'infrastructure/docker/compose.dev.yaml').read_text():
            raise SystemExit('Recheck the project image and its linux/amd64 binary pin')
        weed = work / 'weed'
        shutil.copyfile(binary, weed)
        with weed.open('rb') as handle:
            if hashlib.file_digest(handle, 'sha256').hexdigest() != WEED:
                raise SystemExit('Unexpected weed digest')
        weed.chmod(0o500)
        probe = build(work, source, sdk)
        subprocess.run([
            'bwrap', '--unshare-all', '--die-with-parent', '--new-session', '--cap-drop', 'ALL',
            '--ro-bind', '/usr', '/usr', '--symlink', 'usr/lib', '/lib', '--symlink', 'usr/lib64', '/lib64',
            '--symlink', 'usr/bin', '/bin', '--symlink', 'usr/sbin', '/sbin',
            '--ro-bind', str(weed), '/weed', '--ro-bind', str(sdk / 'dotnet'), '/sdk/dotnet',
            '--ro-bind', str(sdk / 'host'), '/sdk/host', '--ro-bind', str(sdk / 'shared'), '/sdk/shared',
            '--ro-bind', str(work / 'bin'), '/probe',
            '--ro-bind', str(probe.parent / 'document_scanner.py'), '/qa/document_scanner.py',
            '--ro-bind', str(probe / 'verify.py'), '/qa/verify.py',
            '--dev', '/dev', '--proc', '/proc', '--tmpfs', '/tmp', '--chdir', '/tmp',
            '--clearenv', '--setenv', 'PATH', '/usr/bin:/usr/sbin', '--setenv', 'HOME', '/tmp',
            '--setenv', 'DOTNET_CLI_TELEMETRY_OPTOUT', '1', '--setenv', 'AWS_EC2_METADATA_DISABLED', 'true',
            '/usr/bin/python3', '-B', '/qa/verify.py'], check=True, timeout=135)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--weed', type=Path, required=True)
    parser.add_argument('--commit', required=True)
    args = parser.parse_args()
    run(args.weed, args.commit)
