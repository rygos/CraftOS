"""Bind a fresh, independently reconstructed header tree to the live OSRM build records."""

import gzip
from pathlib import Path
import sys

from lineage import (CONTROL, DERIVED, FILES, HERE, NOTICE, ORIGINAL, PATCH, ROOT, VERSION,
                     acquire, derive, manifest, pinned, regular, require, sha)
from preflight import COMMON, METADATA, PROBE, evidence, inventory, sbom
from reconcile import decode, observe

sys.path.insert(0, str(ROOT))
from tests.integration.regional_graph_proof import verify_proof
from tests.integration.routing_binary import evidence_hash
from tools.ci_native import ROUTING, measure, sums, write_json


# Ubuntu snapshot 20261223T060000Z, resolute/main g++-15-x86-64-linux-gnu
# 15.2.0-16ubuntu1, .deb SHA-256 8673a23519f570b4a5b4a663a9ce3b0e2f0be50c7250ce7fdae19eb064c3d6aa
COMPILER = {
    '/usr/bin/x86_64-linux-gnu-g++-15': 'e6718f7e0c7d057c3ff77b550c603da9bc4030e3ede3c053705acce1293dbe4d',
    '/usr/libexec/gcc/x86_64-linux-gnu/15/cc1plus': '6f2b2c0e3fd32042eb2acace19a57fdb0b229d9c24cdd5e2cc100639c77e9ff0',
}
PREFIX = '/usr/include/rapidjson/'
USED = COMMON | {'istreamwrapper.h', 'error/en.h'}
CONSUMERS = {
    'CMakeFiles/EXTRACTOR.dir/src/extractor/location_dependent_data.cpp.o': USED,
    'CMakeFiles/UPDATER.dir/src/updater/updater.cpp.o': COMMON,
    'CMakeFiles/UTIL.dir/src/util/timezones.cpp.o': USED,
}
CHECK = '03a5b9f8ee5ceceb1ec8fc4fb2a6b27391b38ead1b55aa2e5436f15ff0bca57e'


def dependencies(data, target, source, expected):
    fields = data.decode().replace('\\\n', ' ').split()
    require(fields[:2] == [target + ':', source] and all(p.startswith('/usr/') for p in fields[2:]),
            'unexpected depfile target or source')
    used = [p for p in fields if 'rapidjson' in p.lower()]
    # GCC can list a header once per include spelling even after resolving
    # the same literal system path. Bind every occurrence to this exact tree.
    require(set(used) == {PREFIX + h for h in expected}, 'unexpected test header input')


def compilation(headers, inputs, owners, consumers, commands):
    expected = {PREFIX + h: headers['rapidjson/' + h] for h in USED}
    require({p: digest for p, digest in inputs.items() if 'rapidjson' in p.lower()} == expected and
            {p for p, owner in owners.items() if owner == 'rapidjson-dev'} == expected.keys(),
            'wrong compiler owner, source or digest')
    rows = sorted(obj + '\t' + PREFIX + h for obj, names in CONSUMERS.items() for h in names)
    require(consumers.decode().splitlines() == rows, 'missing or unexpected compiler consumer')
    require('RAPIDJSON_NO_SIZETYPEDEFINE' not in commands.upper(), 'unexpected SizeType override')
    for obj in CONSUMERS:
        matches = [line for line in commands.splitlines() if ' -o ' + obj + ' ' in line]
        require(len(matches) == 1 and matches[0].startswith('/usr/bin/c++ ')
                and not {'-mx32', '-m32'} & set(matches[0].split()), 'unexpected compilation')


def verify_copy(docs, record, headers, inputs, owners):
    require(record['buildEvidenceSha256'] == evidence_hash(docs), 'different live build evidence')
    meta = docs / 'osrm/native-build'
    root = meta / 'rapidjson'
    pinned(meta / 'rapidjson-dev.control', CONTROL)
    pinned(docs / 'rapidjson-dev/copyright', NOTICE)
    pinned(root / 'rapidjson.sh', sha(regular(ROOT / ROUTING / 'rapidjson.sh')))
    pinned(root / 'copyright', NOTICE)
    pinned(root / 'rapidjson.patch', PATCH)
    pinned(root / 'license.txt', METADATA['license.txt'])
    pinned(root / 'original.sha256', ORIGINAL)
    pinned(root / 'patched.sha256', DERIVED)
    require(manifest(root / 'include', DERIVED) == headers, 'builder differs from reconstructed source')
    require(regular(root / 'compiler.txt') == b'x86_64-linux-gnu\n15.2.0\n', 'wrong build target')
    require(sums(regular(root / 'compiler.sha256').decode()) == COMPILER, 'unreviewed compiler bytes')
    pinned(HERE / 'check.cpp', CHECK)
    binary = sums(regular(root / 'check.sha256').decode())
    require(binary.keys() == {'check'}, 'missing compatibility build hash')
    dependencies(regular(root / 'check.d'), 'check', '/src/check.cpp', PROBE)
    region = {name: regular(docs / 'osrm' / name) for name in ('region-proof.txt', 'verify_table.d')}
    dependencies(region['verify_table.d'], 'verify_table', 'verify_table.cpp', COMMON)
    verify_proof(region['region-proof.txt'])
    commands = gzip.decompress(regular(root / 'commands.gz')).decode()
    compilation(headers, inputs, owners, regular(root / 'consumers.tsv'), commands)
    return {'compilerTarget': 'x86_64-linux-gnu', 'compilerSha256': COMPILER,
            'checkSha256': binary['check'], 'checkSourceSha256': CHECK,
            'region': {name: data.decode('ascii') for name, data in region.items()},
            'linkedBuildInputs': sorted(USED), 'checkIncludes': sorted(PROBE), 'regionIncludes': sorted(COMMON),
            'buildEvidenceSha256': record['buildEvidenceSha256'], 'image': record['image'], 'layers': record['layers']}


def collect(reports, temporary, docs):
    record = decode(regular(reports / 'routing-tested.json'))
    rapid, inputs, owners = measure(reports, temporary, docs)
    require(rapid['version'] == VERSION, 'wrong original package version')
    archive = temporary / 'distribution'
    acquire(archive)
    source = temporary / 'headers'
    series = derive(archive, source)
    headers = inventory(source)
    comparison = verify_copy(docs, record, headers, inputs, owners)
    proof = evidence(headers, series)
    vendor = observe(archive)
    require(proof.keys() == vendor['tracker']['sid'].keys(), 'incomplete source correspondence')
    write_json(reports / 'routing-vendor.json', vendor)
    write_json(reports / 'routing-rapidjson.cdx.json', sbom(headers))
    write_json(reports / 'routing-rapidjson.json', {
        'scope': 'preliminary Linux/amd64 source correspondence', 'releaseApproved': False,
        'distribution': {name: {'url': url, 'sha256': digest} for name, (url, digest) in FILES.items()},
        'metadata': METADATA, 'lineage': proof, 'imageBuild': comparison,
    })
    print('Preliminary only: 35 headers, 34 unchanged. Debian input: 5 fixed, 1 UNFIXED.')


if __name__ == '__main__':
    collect(*map(Path, sys.argv[1:]))
