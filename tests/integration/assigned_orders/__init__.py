"""Use the host smoke's disposable database and a private in-process test client."""
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ElementTree

from .verify import verify


def verify_assigned_orders(base, accounts, runtime, require, configuration):
    root = Path(__file__).resolve().parents[3]
    web = root / 'src/Host/Web'
    # Keep the real session middleware and DI composition. The disposable copy never starts Kestrel.
    with tempfile.TemporaryDirectory(prefix='craftos-assigned-') as folder:
        scratch = Path(folder)
        target = scratch / 'Web'
        shutil.copytree(web, target, ignore=shutil.ignore_patterns('bin', 'obj'))
        shutil.copy(root / 'Directory.Build.props', scratch)
        shutil.copy(root / 'global.json', scratch)
        shutil.copy(Path(__file__).with_name('Probe.cs'), target)
        entry = target / 'Program.cs'
        program = entry.read_text()
        if program.count('await app.RunAsync();') != 1:
            raise RuntimeError('Check host startup before using the in-process fixture')
        entry.write_text(program.replace('await app.RunAsync();', 'await AssignedOrdersProbe.Run(app);'))
        project = target / 'CraftOS.Host.csproj'
        definition = ElementTree.parse(project)
        for reference in definition.iter('ProjectReference'):
            reference.set('Include', str((web / reference.attrib['Include']).resolve()))
        definition.write(project, encoding='utf-8')
        # Reuse the locked packages and module binaries of the normal host build.
        empty = scratch / 'empty'
        empty.mkdir()
        subprocess.run(['dotnet', 'restore', project, '--locked-mode', '--source', empty, '--no-dependencies'],
                       cwd=scratch, check=True, timeout=120)
        subprocess.run(['dotnet', 'build', project, '-c', configuration, '--no-restore', '--no-dependencies'],
                       cwd=scratch, check=True, timeout=120)
        dll = target / 'bin' / configuration / 'net10.0' / 'CraftOS.Host.dll'
        # Framework logging uses stdout. The response channel is an anonymous pipe, never a log file.
        with subprocess.Popen(['dotnet', dll], cwd=scratch, env=runtime,
                              stdin=subprocess.PIPE, stdout=subprocess.DEVNULL,
                              stderr=subprocess.PIPE, text=True) as process:
            try:
                sensitive = verify(base, accounts, process, require)
            finally:
                process.stdin.close()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()
            require(process.wait() == 0, 'Internal probe completed without a listener')
            return sensitive
