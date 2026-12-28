"""QA only. Read a freshly built target by immutable ID. Never run copied executables."""

from datetime import datetime, timezone
import gzip
from pathlib import Path
import re
import shutil
import sys
import tempfile

from lineage import DEB, DERIVED, FILES, ORIGINAL, ORIG, ROOT, manifest, pinned, regular, require, run, sha
from preflight import METADATA
from receipt import instant, measurement
from reconcile import decode
from verify_image import COMPILER, verify_copy

sys.path.insert(0, str(ROOT))
from tests.integration.routing_binary import dynamic, libraries
from tools.ci_native import PROGRAMS, REFERENCE, ROUTING, digest, sums, write_json
from tools.ci_routing import BUILDER


def tree(folder):
    index = {}
    require(folder.is_dir() and not folder.is_symlink(), 'missing build stage')
    for file in sorted(folder.rglob('*')):
        require(not file.is_symlink(), 'linked build record')
        if not file.is_dir():
            index[file.relative_to(folder).as_posix()] = sha(regular(file))
    require(index, 'missing metadata')
    return index


def identity(value):
    require(re.fullmatch('(?:sha256:)?[0-9a-f]{64}', value), 'invalid immutable ID')
    return value.removeprefix('sha256:')


def verify_programs(programs, tools, live):
    require(programs.keys() == tools.keys() == PROGRAMS.keys(), 'wrong set of programs')
    for name, program in programs.items():
        tool = tools[name]
        require(program['sha256'] == tool['sha256'] == PROGRAMS[name]
                and program['needed'] == sorted(tool['needed'])
                and {k: v['sha256'] for k, v in program['closure'].items()}
                == {k: v['sha256'] for k, v in tool['libraries'].items()},
                'stage and image ELF measurements differ')
    require(programs['osrm-routed']['closure'] == live['libraries'], 'different runtime dependencies')


def inspect(engine, image, out):
    require(engine in ('docker', 'podman') and not out.exists(), 'expected fresh per-engine target')
    cli = ['podman', '--remote=false'] if engine == 'podman' else ['docker', '--host', 'unix:///var/run/docker.sock']
    identity(image)
    metadata, = decode(run(*cli, 'image', 'inspect', image))
    config = metadata['Config']
    require(identity(metadata['Id']) == identity(image) and metadata['Os'] == 'linux'
            and metadata['Architecture'] == 'amd64' and config['User'] == '1654:1654'
            and metadata['RootFS']['Layers'][:len(BUILDER)] == BUILDER,
            'wrong source stage, platform or builder')
    container = run(*cli, 'create', '--pull=never', '--network=none', '--read-only', '--cap-drop=ALL',
                    '--security-opt=no-new-privileges', '--entrypoint=/bin/true', image).decode().strip()
    require(re.fullmatch('[0-9a-f]{64}', container), 'invalid container ID')
    try:
        with tempfile.TemporaryDirectory() as scratch:
            work = Path(scratch)

            def copy(path, name):
                target = work / name
                target.parent.mkdir(parents=True, exist_ok=True)
                run(*cli, 'cp', container + ':' + path, str(target))
                return target

            for name in (DEB, ORIG):
                pinned(copy('/src/' + name, name), FILES[name][1])
            copy('/src/headers/usr/include/rapidjson', 'before/rapidjson')
            copy('/usr/include/rapidjson', 'after/rapidjson')
            manifest(work / 'before', ORIGINAL)
            manifest(work / 'after', DERIVED)
            for path, expected in METADATA.items():
                if path.startswith('cmake/'):
                    pinned(copy('/usr/share/' + path, path), expected)
            meta = copy('/out/usr/share/doc/osrm/native-build', 'native')
            compiler = {path: digest(copy(path, 'compiler' + path)) for path in COMPILER}
            require(compiler == COMPILER == sums(regular(meta / 'rapidjson/compiler.sha256').decode()),
                    'unexpected stage compiler')
            check = copy('/build/rapidjson/check', 'check')
            require(sums(regular(meta / 'rapidjson/check.sha256').decode()) == {'check': digest(check)},
                    'wrong schema test output')
            # Resolve each ELF graph again from the actual stage files. This
            # includes extraction-only libraries absent from the running daemon.
            directory = copy('/usr/lib/x86_64-linux-gnu', 'lib')
            loaded = {name: {} for name in PROGRAMS}
            for line in regular(meta / 'libraries.tsv').decode().splitlines():
                tool, link, _, value = line.split('\t')
                require(link not in loaded[tool], 'duplicate build library')
                loaded[tool][link] = value
            programs = {}
            for name in PROGRAMS:
                path = copy('/build/' + name, name)
                closure = libraries(path, directory, set(loaded[name]))
                require(loaded[name] == {lib: item['sha256'] for lib, item in closure.items()},
                        'build library differs from package record')
                programs[name] = {'sha256': digest(path), 'needed': dynamic(path), 'closure': closure}
            measured = tree(meta)
            write_json(out, {
                'releaseApproved': False, 'commit': run('git', 'rev-parse', 'HEAD', cwd=ROOT).decode().strip(),
                'engine': engine, 'image': image, 'layers': metadata['RootFS']['Layers'],
                'programs': programs, 'compilerSha256': compiler, 'native': measured,
            })
            require({name: program['sha256'] for name, program in programs.items()} == PROGRAMS and
                    all(measured[k] == v for k, v in REFERENCE.items()), 'unreviewed native outputs')
    finally:
        run(*cli, 'rm', '-v', container)


def readback(reports, live):
    # Reconstruct only the measured live evidence, never run any archived code.
    build = decode(regular(reports / 'routing-rapidjson.json'))['imageBuild']
    meta = reports / 'routing-build'
    inputs = sums(gzip.decompress(regular(meta / 'inputs.sha256.gz')).decode())
    owners = {name: owner.partition(':')[0] for name, owner in
              (line.split('\t') for line in regular(meta / 'headers.tsv').decode().splitlines())}
    with tempfile.TemporaryDirectory() as scratch:
        docs = Path(scratch)
        shutil.copytree(meta, docs / 'osrm/native-build')
        (docs / 'rapidjson-dev').mkdir()
        shutil.copyfile(meta / 'rapidjson/copyright', docs / 'rapidjson-dev/copyright')
        for name in ('NOTICE.txt', 'OSRM-LICENSE.txt'):
            shutil.copyfile(ROOT / ROUTING / name, docs / 'osrm' / name)
        for name in ('region-proof.txt', 'verify_table.d'):
            (docs / 'osrm' / name).write_bytes(build['region'][name].encode('ascii'))
        headers = manifest(meta / 'rapidjson/include', DERIVED)
        require(verify_copy(docs, live, headers, inputs, owners) == build, 'live build evidence mismatch')


def compare(first, second):
    # Compare independent measurements, not engine-specific layer encodings.
    matching = []
    commit = run('git', 'rev-parse', 'HEAD', cwd=ROOT).decode().strip()
    tree_id = run('git', 'rev-parse', 'HEAD^{tree}', cwd=ROOT).decode().strip()
    for engine, reports in [('docker', first), ('podman', second)]:
        job = decode(regular(reports / 'routing-job.json'))
        require(job['commit'] == commit and job['tree'] == tree_id and
                re.fullmatch('[0-9a-f]{40}', job['workflow']) and
                all(re.fullmatch('[1-9][0-9]*', job[key]) for key in ('run', 'attempt')),
                'wrong measurement origin')
        stage = decode(regular(reports / 'routing-stage.json'))
        receipt = decode(regular(reports / 'routing-measurement.json'))
        require(stage['engine'] == receipt['engine'] == engine and
                stage['releaseApproved'] is receipt['releaseApproved'] is False, 'wrong measurement pair')
        live = decode(regular(reports / 'routing-tested.json'))
        require(stage['commit'] == commit and receipt['image'] == live['image']
                and identity(receipt['image']) != identity(stage['image'])
                and stage['layers'][:len(BUILDER)] == BUILDER
                and stage['compilerSha256'] == COMPILER
                and {n: p['sha256'] for n, p in stage['programs'].items()} == PROGRAMS
                and all(stage['native'][n] == v for n, v in REFERENCE.items()), 'wrong stage or source')
        when = instant(receipt['measuredAt'])
        require(when <= datetime.now(timezone.utc) and 'routing-stage.json' in receipt['records']
                and measurement(reports, engine, when) == receipt, 'incomplete or changed measurement')
        require(stage['native'] == tree(reports / 'routing-build'), 'build and live evidence differ')
        readback(reports, live)
        actual = decode(regular(reports / 'routing-native.json'))['tools']
        verify_programs(stage['programs'], actual, live)
        matching.append((job, stage['programs'], stage['compilerSha256'], stage['native']))
    require(matching[0] == matching[1], 'cross-engine native outputs differ')
    print('Matching preliminary measurements only. No release or CI approval.')


if __name__ == '__main__':
    if len(sys.argv) == 4 and sys.argv[1] == 'compare':
        compare(Path(sys.argv[2]), Path(sys.argv[3]))
    elif len(sys.argv) == 4:
        inspect(sys.argv[1], sys.argv[2], Path(sys.argv[3]))
    else:
        raise SystemExit('stage.py ENGINE IMAGE_ID OUTPUT | compare DOCKER_REPORTS PODMAN_REPORTS')
