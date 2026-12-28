"""Optional native compatibility experiment. Never supplies OCI or CI reference hashes."""

import gzip
import json
import os
from pathlib import Path
import shlex
import subprocess
import sys

from lineage import LOCK, ROOT, apply, pinned, regular, require, run, sha
from preflight import COMMON, check_outputs, consumption, encode, main

sys.path.insert(0, str(ROOT))
from tools.ci_native import PROGRAMS, ROUTING, verify_link


def build_source(inputs, work):
    # Reuse only hash-checked archive inputs, never an existing object or executable.
    recipe = pinned(ROOT / ROUTING / 'build.sh',
                    'f6e06bbcb150137834cee0b4efe63ce62fe6e42741a3edbc9c359a2fd1521ec1').decode()
    lock = pinned(ROOT / ROUTING / 'sources.lock',
                  'b393e7b2664d7a87623ff5bbabdcb53edf928e3ac2df755d88146a6ff93b6a1d')
    for line in lock.decode().splitlines():
        digest, distro, path = line.split()
        if distro == 'ubuntu':
            archive = inputs / Path(path).name
            pinned(archive, digest)
            if path.endswith('.deb'):
                run('dpkg-deb', '-x', archive, work / 'libs')
            else:
                run('tar', '--no-same-owner', '-xf', archive, cwd=work)
    root = work / 'osrm-backend-26.5.0'
    patches = work / 'debian/patches'
    for patch in regular(patches / 'series').decode().splitlines():
        apply(root, regular(patches / patch))
    # Exactly the reviewed PBF-only edits and build flags, with local paths.
    lines = recipe.replace('\\\n', '').splitlines()
    for line in lines:
        if line.startswith('sed -i '):
            run(*shlex.split(line), cwd=root)
    cmake, = (line for line in lines if line.startswith('cmake '))
    return root, shlex.split(cmake)[5:]


def linked(obj, tool):
    path = obj / tool
    run('strip', '--strip-unneeded', path)
    digest = sha(regular(path))
    dynamic = run('readelf', '-dW', path)
    (obj / (tool + '.dynamic')).write_bytes(dynamic)
    ldd = run('ldd', path).decode()
    require('not found' not in ldd and 'libexpat' not in ldd, 'unexpected dependency')
    loaded = {}
    for line in ldd.splitlines():
        fields = line.split()
        if len(fields) >= 3 and fields[1] == '=>':
            name, library = fields[0], Path(fields[2])
        elif fields and fields[0].startswith('/'):
            library = Path(fields[0])
            name = library.name
        else:
            require(fields and fields[0] == 'linux-vdso.so.1', 'unexpected ldd row')
            continue
        require(library.is_absolute() and name not in loaded, 'unexpected library mapping')
        loaded[name] = sha(library.read_bytes())
    data = regular(obj / (tool + '.map'))
    (obj / (tool + '.link')).write_bytes(b''.join(l for l in data.splitlines(True) if l.startswith(b'LOAD ')))
    (obj / (tool + '.map.gz')).write_bytes(gzip.compress(data, mtime=0))
    evidence = verify_link(obj, tool, loaded)
    require(run(path, '--version').strip() == b'v26.5.0', 'unexpected native program')
    pinned(path, digest)
    return evidence | {'sha256': digest, 'loadedSha256': loaded,
                       'matchesExistingOciDigest': PROGRAMS[tool] == digest}


def check_native(folder, record):
    require(record['programs'].keys() == PROGRAMS.keys() and record['releaseApproved'] is False,
            'incomplete local evidence')
    pinned(folder / 'source.json', record['sourceEvidenceSha256'])
    pinned(folder / 'native-local.json', sha(encode(record)))
    for name, program in record['programs'].items():
        pinned(folder / 'objects' / name, program['sha256'])
        pinned(folder / 'objects' / (name + '.map.gz'), program['mapSha256'])


def compile_native(folder, inputs, prefix):
    reports = main(folder)
    os.environ.update(LC_ALL='C', SOURCE_DATE_EPOCH='1777939200')
    source, flags = build_source(inputs, folder)
    obj = folder / 'objects'
    obj.mkdir()
    candidate = folder / 'candidate'
    include = candidate / 'include'
    sysroots = [include, folder / 'libs/usr/include', prefix / 'include', prefix / 'include/x86_64-linux-gnu']
    run('cmake', '-S', source, '-B', obj, *flags, '-DCMAKE_EXPORT_COMPILE_COMMANDS=ON',
        '-DCMAKE_PREFIX_PATH=' + str(prefix), '-DRapidJSON_DIR=' + str(candidate / 'cmake/RapidJSON'),
        '-DCMAKE_CXX_FLAGS=' + ' '.join('-isystem ' + str(path) for path in sysroots), cwd=source)
    commands = json.loads(regular(obj / 'compile_commands.json'))
    require(commands and all('RAPIDJSON_NO_SIZETYPEDEFINE' not in c['command'] and
                             '-isystem ' + str(include) + ' ' in c['command'] for c in commands),
            'unexpected compiler arguments')
    require(not any((obj / p).exists() for p in PROGRAMS), 'old executable')
    subprocess.run(['ninja', '-j3', *PROGRAMS], check=True, cwd=obj, timeout=1800)
    deps = run('ninja', '-t', 'deps', cwd=obj).decode()
    require('(STALE)' not in deps and not any(p.endswith(('/expat.h', '/expat_external.h', '/xml_input.hpp'))
                                             for p in deps.split()), 'unexpected compiler dependency')
    headers = consumption(include, deps.split(), COMMON | {'istreamwrapper.h', 'error/en.h'})
    objects = sorted(block.split(':')[0] for block in deps.split('\n\n') if '/rapidjson/' in block)
    require(objects == ['CMakeFiles/EXTRACTOR.dir/src/extractor/location_dependent_data.cpp.o',
                        'CMakeFiles/UPDATER.dir/src/updater/updater.cpp.o',
                        'CMakeFiles/UTIL.dir/src/util/timezones.cpp.o'], 'unexpected consumers')
    programs = {name: linked(obj, name) for name in PROGRAMS}
    check_outputs(folder, reports)
    result = {'releaseApproved': False, 'programs': programs, 'headers': headers, 'objects': objects,
              'sourceEvidenceSha256': sha(regular(folder / 'source.json'))}
    with (folder / 'native-local.json').open('xb') as output:
        output.write(encode(result))
    check_native(folder, result)
    print('Native compatibility only:', len(programs), 'programs;', len(headers), 'RapidJSON headers.')


if __name__ == '__main__':
    compile_native(*(Path(arg).resolve() for arg in sys.argv[1:]))
