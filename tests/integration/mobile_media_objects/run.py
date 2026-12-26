"""Opt-in only. Build the test-only probe and create its private, loopback-only parent."""
import argparse
import hashlib
from pathlib import Path
import shutil
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
# /usr/bin/weed from linux/amd64 of the exact Compose image. No pulls, no arbitrary server.
IMAGE = 'docker.io/chrislusf/seaweedfs@sha256:f26673b1a6c7545d8b68f70513ebe07b71d2c5d1173357039e5b679bcb5ea168'
WEED = 'bcb0e46adeb10a502e772e219f448a0ab4cd61617d2b0766296159c5660b5f8e'


def run(binary):
    if 'image: ' + IMAGE + '\n' not in (ROOT / 'infrastructure/docker/compose.dev.yaml').read_text():
        raise SystemExit('Recheck the project image and its linux/amd64 binary pin')
    dotnet = shutil.which('dotnet')
    if not dotnet or not shutil.which('bwrap'):
        raise SystemExit('The developer probe requires dotnet and bubblewrap')
    sdk = Path(dotnet).resolve().parent
    if not binary.is_file() or binary.stat().st_size != 247791460:
        raise SystemExit('Expected the pinned linux/amd64 weed binary')
    with tempfile.TemporaryDirectory(prefix='media-objects-') as tmp:
        work = Path(tmp)
        weed = work / 'weed'
        shutil.copyfile(binary, weed)
        with weed.open('rb') as handle:
            if hashlib.file_digest(handle, 'sha256').hexdigest() != WEED:
                raise SystemExit('Unexpected weed digest')
        weed.chmod(0o500)
        subprocess.run(['dotnet', 'build', 'tests/unit/CraftOS.Host.Tests', '-c', 'Release',
                        '--no-restore', '--no-dependencies', '-p:UseSharedCompilation=false',
                        '-p:CustomBeforeMicrosoftCommonTargets=' + str(HERE / 'Probe.targets'),
                        '-p:MediaProbeDir=' + tmp], cwd=ROOT, check=True, timeout=180)
        subprocess.run([
            'bwrap', '--unshare-all', '--die-with-parent', '--new-session', '--cap-drop', 'ALL',
            '--ro-bind', '/usr', '/usr', '--symlink', 'usr/lib', '/lib', '--symlink', 'usr/lib64', '/lib64',
            '--symlink', 'usr/bin', '/bin', '--symlink', 'usr/sbin', '/sbin',
            '--ro-bind', str(weed), '/weed', '--ro-bind', str(sdk / 'dotnet'), '/sdk/dotnet',
            '--ro-bind', str(sdk / 'host'), '/sdk/host', '--ro-bind', str(sdk / 'shared'), '/sdk/shared',
            '--ro-bind', str(work / 'bin'), '/probe',
            '--ro-bind', str(HERE.parent / 'document_scanner.py'), '/qa/document_scanner.py',
            '--ro-bind', str(HERE / 'verify.py'), '/qa/verify.py',
            '--dev', '/dev', '--proc', '/proc', '--tmpfs', '/tmp', '--chdir', '/tmp',
            '--clearenv', '--setenv', 'PATH', '/usr/bin:/usr/sbin', '--setenv', 'HOME', '/tmp',
            '--setenv', 'DOTNET_CLI_TELEMETRY_OPTOUT', '1', '--setenv', 'AWS_EC2_METADATA_DISABLED', 'true',
            '/usr/bin/python3', '-B', '/qa/verify.py'], check=True, timeout=135)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--weed', type=Path, required=True)
    run(parser.parse_args().weed)
