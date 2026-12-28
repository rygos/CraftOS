"""Shared source checks for one candidate. The standalone run grants no CI exemption."""

import json
import os
from pathlib import Path
import platform
import sys

from advisories import BACKPORT, FIXES, current
from lineage import (CONTROL, DEB, DERIVED, FILES, HERE, NEW, NIX_PATCH, NOTICE, OLD, ORIGINAL, PATCH,
                     VERSION, acquire, derive, manifest, pinned, regular, require, run, sha)


METADATA = {
    'rapidjson-dev.control': CONTROL, 'copyright': NOTICE, 'rapidjson.patch': PATCH,
    'license.txt': 'a140e5d46fe734a1c78f1a3c3ef207871dd75648be71fdda8e309b23ab8b1f32',
    'cmake/RapidJSON/RapidJSONConfig.cmake': 'a9dbd55962500549dcb933d8bce44a5c20eb3aca77e4ff45870d32f0d66bf948',
    'cmake/RapidJSON/RapidJSONConfigVersion.cmake': 'c48d9a87162d1d9c011059e377b440d2b296a8999f7905405d757f01b880c73a',
}
SCHEMA = 'rapidjson/schema.h'
COMMON = set(('allocators.h document.h encodedstream.h encodings.h error/error.h internal/biginteger.h '
              'internal/diyfp.h internal/ieee754.h internal/meta.h internal/pow10.h internal/stack.h '
              'internal/strfunc.h internal/strtod.h internal/swap.h memorystream.h rapidjson.h reader.h stream.h').split())
PROBE = COMMON | {'internal/dtoa.h', 'internal/itoa.h', 'internal/regex.h', 'pointer.h',
                  'schema.h', 'stringbuffer.h', 'writer.h'}


def inventory(candidate):
    headers = manifest(candidate / 'include', DERIVED)
    for name, expected in METADATA.items():
        pinned(candidate / name, expected)
    paths = list(candidate.rglob('*'))
    require(not candidate.is_symlink() and not any(p.is_symlink() for p in paths), 'linked input')
    require({p.relative_to(candidate).as_posix() for p in paths if not p.is_dir()} ==
            METADATA.keys() | {'include/' + name for name in headers}, 'unexpected file')
    return headers


def abi(system, cpu, target):
    require((system, cpu, target) == ('Linux', 'x86_64', 'x86_64-linux-gnu'), 'unsupported ABI')


def consumption(include, deps, expected):
    # Native builds record paths with internal/../ prefixes. Resolve them against
    # the same independently verified root, never by matching a basename alone.
    headers = manifest(include, DERIVED)
    used = set()
    for item in deps:
        path = Path(item)
        if 'rapidjson' in path.parts:
            require(path.is_absolute() and path.resolve(strict=True).is_relative_to(include / 'rapidjson'),
                    'alternate RapidJSON input')
            name = path.resolve().relative_to(include / 'rapidjson').as_posix()
            pinned(path, headers['rapidjson/' + name])
            used.add(name)
    require(used == expected, 'incomplete or changed compiler inputs')
    return sorted(used)


def smoke(work, candidate):
    compiler = os.environ.get('CXX', 'g++')
    target = run(compiler, '-dumpmachine').decode().strip()
    abi(platform.system(), platform.machine(), target)
    source = HERE / 'check.cpp'
    pinned(source, '03a5b9f8ee5ceceb1ec8fc4fb2a6b27391b38ead1b55aa2e5436f15ff0bca57e')
    output = work / 'smoke'
    depfile = work / 'smoke.d'
    require(not os.path.lexists(output) and not os.path.lexists(depfile), 'pre-existing output')
    include = candidate / 'include'
    run(compiler, '-std=c++20', '-O2', '-Wall', '-Wextra', '-Werror', '-DNDEBUG', '-isystem', include,
        '-MD', '-MF', depfile, source, '-o', output)
    deps = consumption(include, regular(depfile).decode().split(), PROBE)
    digest = sha(regular(output))
    run(output)
    pinned(output, digest)
    return {'target': target, 'compiler': run(compiler, '-dumpfullversion').decode().strip(),
            'sourceSha256': sha(regular(source)), 'binarySha256': digest, 'includes': deps}


def sbom(headers):
    original = headers | {SCHEMA: OLD}

    def component(ref, name, version, tree, files):
        return {'type': 'library', 'name': name, 'version': version, 'bom-ref': ref,
                'licenses': [{'expression': 'MIT AND BSD-3-Clause'}],
                'properties': [{'name': 'craftos:' + key, 'value': value} for key, value in
                               [('headerManifestSha256', tree), ('copyrightSha256', NOTICE),
                                ('licenseTextSha256', METADATA['license.txt'])]],
                'components': [{'type': 'file', 'name': path, 'hashes': [{'alg': 'SHA-256', 'content': value}]}
                               for path, value in sorted(files.items())]}

    base = component('input', 'rapidjson-dev', VERSION, ORIGINAL, original)
    base['hashes'] = [{'alg': 'SHA-256', 'content': FILES[DEB][1]}]
    patched = component('derived', 'craftos-rapidjson-headers', 'backport.1', DERIVED, headers)
    patched['properties'].append({'name': 'craftos:patchSha256', 'value': PATCH})
    return {'bomFormat': 'CycloneDX', 'specVersion': '1.6', 'version': 1, 'components': [base, patched],
            'dependencies': [{'ref': 'derived', 'dependsOn': ['input']}, {'ref': 'input', 'dependsOn': []}]}


def evidence(headers, series):
    require(series.keys() == FIXES.keys(), 'unexpected quilt coverage')
    proofs = {}
    for key, (_, paths) in FIXES.items():
        require(series[key]['headers'] == paths, 'unexpected files in quilt fix')
        proofs[key] = {'debianPatchSha256': series[key]['debianPatchSha256'],
                       'unchangedHeaders': {name: headers['rapidjson/' + name] for name in paths}}
    require(headers[SCHEMA] == NEW, 'unpatched schema')
    proofs[BACKPORT] = {'before': OLD, 'after': NEW, 'patchSha256': PATCH,
                        'downstreamPatchSha256': FILES[NIX_PATCH][1]}
    return proofs


def encode(data):
    return (json.dumps(data, sort_keys=True, indent=2) + '\n').encode()


def check_outputs(folder, reports):
    for name, data in reports.items():
        pinned(folder / name, sha(encode(data)))
    functional = reports['source.json']['smoke']
    pinned(folder / 'smoke', functional['binarySha256'])
    pinned(folder / 'inputs/sid.debsecan', reports['vendor.json']['sha256'])
    require(sbom(inventory(folder / 'candidate')) == reports['headers.cdx.json'], 'inconsistent SBOM')


def main(folder):
    require(folder.is_absolute() and not any(c.isspace() for c in str(folder)), 'need absolute scratch path')
    folder.mkdir(mode=0o700)  # Each run starts empty. No input report, cache or local override.
    inputs, candidate = folder / 'inputs', folder / 'candidate'
    acquire(inputs)
    series = derive(inputs, candidate)
    headers = inventory(candidate)
    proofs = evidence(headers, series)
    functional = smoke(folder, candidate)
    vendor = current(inputs)
    require(proofs.keys() == vendor['records'].keys(), 'uncovered advisory')
    for name, (_, digest) in FILES.items():
        pinned(inputs / name, digest)
    pinned(inputs / 'sid.debsecan', vendor['sha256'])
    require(inventory(candidate) == headers, 'candidate drift')
    reports = {
        'vendor.json': vendor,
        'headers.cdx.json': sbom(headers),
        'source.json': {'scope': 'isolated Linux/amd64 source QA only', 'releaseApproved': False,
                        'inputs': {name: {'url': url, 'sha256': digest} for name, (url, digest) in FILES.items()},
                        'metadata': METADATA, 'lineage': proofs, 'smoke': functional},
    }
    for name, data in reports.items():
        with (folder / name).open('xb') as file:
            file.write(encode(data))
    check_outputs(folder, reports)
    print('Source QA only: 35 headers, 34 unchanged, two reviewed edits, 25 smoke dependencies.')
    print('Debian unchanged: 5 fixed, 1 UNFIXED. No release decision.')
    return reports


if __name__ == '__main__':
    main(Path(sys.argv[1]).resolve())
