#!/usr/bin/env python3
"""Bind Trivy's routing reports to the tested image, its pinned bases and the native build."""

import json
from pathlib import Path
import sys

if __package__:
    from .ci_native import PROGRAMS, ROUTING, VERSION, digest, write_json
else:
    from ci_native import PROGRAMS, ROUTING, VERSION, digest, write_json


OSRM = PROGRAMS['osrm-routed']
UBUNTU = ['sha256:3665373a3e59a7c4e99dc727105671dc0b085f0498e79f5ad82a4f2838cce8f7',
          'sha256:878684894af2df83f364ba73f53650e13e7725ac98a5e2be2bbeba2e0442147f']
BUILDER = ['sha256:9a8689569ebc2b8804ea2a487b91d3719842628c20f24399dfda7e2454008d75',
           'sha256:e4821c9806d6eaa882e9e7f0421cb0f0e6c211747394b6275e1ddb09baa4ba87',
           'sha256:69e80bea0f54a767a704d03fbf8b2446d5f722ab07ec6a8502355a6800875fcc',
           'sha256:12f73b3b0576e1dc24e3c7b48bdf8ce41702941deda6c578b855b4c98d5fac1d']


def version(package):
    epoch = str(package['Epoch']) + ':' if package.get('Epoch') else ''
    release = '-' + package['Release'] if package.get('Release') else ''
    return epoch + package['Version'] + release


def inventory(report, distribution='26.04'):
    os = report['Metadata']['OS']
    if os['Family'] != 'ubuntu' or os['Name'] != distribution:
        raise ValueError('unexpected routing OS')
    packages = {(p['Name'], version(p), p['Arch']) for result in report['Results']
                if result.get('Type') == 'ubuntu' for p in result.get('Packages', [])}
    if not packages or not any(r.get('Licenses') for r in report['Results']):
        raise ValueError('missing routing package or license evidence')
    return packages


def verify(record, base, runtime, linked=frozenset()):
    layers = runtime['Metadata']['DiffIDs']
    if (base['Metadata']['DiffIDs'] != UBUNTU or layers[:len(UBUNTU)] != UBUNTU
            or len(layers) <= len(UBUNTU) or layers != record['layers']):
        raise ValueError('scan does not match the live routing image and its pinned base')
    if runtime['Metadata']['ImageID'].removeprefix('sha256:') != record['image'].removeprefix('sha256:'):
        raise ValueError('image ID differs from the live routing image')
    if record['osrm'] != OSRM:
        raise ValueError('OSRM binary differs from the pinned linux/amd64 build')
    config = runtime['Metadata']['ImageConfig']['config']
    if config.get('User') != '65532:65532' or config.get('Entrypoint', [])[:1] != ['/usr/local/bin/osrm-routed']:
        raise ValueError('unexpected routing user or daemon')
    packages = inventory(runtime)
    if inventory(base) | linked != packages:
        raise ValueError('unexpected package change in the routing image')
    return len(packages)


def sbom(reports, proof, catalogs):
    licenses = {p['Name']: p.get('Licenses', []) for report in catalogs for result in report['Results']
                if result.get('Type') == 'ubuntu' for p in result.get('Packages', [])}
    components = []
    uapi = json.loads((reports / 'routing-uapi.json').read_text())
    provenance = json.loads((reports / 'routing-rapidjson.cdx.json').read_text())
    original, derivative = provenance['components']
    licenses['rapidjson-dev'] = ['MIT', 'BSD-3-Clause']
    licenses['linux-libc-dev'] = ['See /usr/share/doc/linux-libc-dev/copyright and per-header syscall notes']
    for name, metadata in proof['packages'].items():
        notice = metadata['noticeSha256']
        file = 'osrm/native-build/osrm-packaging.txt' if name == 'osrm-backend' else name + '/copyright'
        terms = licenses.get(name) or ['See /usr/share/doc/' + file]
        components.append({'type': 'library', 'name': name, 'bom-ref': name, 'version': metadata['version'],
                           'licenses': [{'license': {'name': term}} for term in terms],
                           'properties': [{'name': 'craftos:copyright:file', 'value': '/usr/share/doc/' + file},
                                          {'name': 'craftos:copyright:sha256', 'value': notice},
                                          {'name': 'craftos:package:source', 'value': metadata['source']}]})
        if 'sourceSha256' in metadata:
            components[-1]['properties'].append({'name': 'craftos:input:sha256', 'value': metadata['sourceSha256']})
        if name == 'rapidjson-dev':
            if original['name'] != name or original['version'] != metadata['version'] or (
                    original['hashes'] != [{'alg': 'SHA-256', 'content': metadata['sourceSha256']}]):
                raise ValueError('wrong RapidJSON package input')
            components[-1]['components'] = original['components']
            components[-1]['properties'].extend(original['properties'])
        if name == 'linux-libc-dev':
            components[-1]['components'] = [
                {'name': path, 'type': 'file', 'hashes': [{'alg': 'SHA-256', 'content': checksum}]}
                for path, checksum in sorted(uapi['headers'].items())]
    derived = 'craftos-rapidjson-headers'
    if derivative['name'] != derived or derivative['version'] != 'backport.1':
        raise ValueError('wrong RapidJSON derivative')
    components.append(derivative | {'bom-ref': derived})
    dependencies = [{'ref': derived, 'dependsOn': ['rapidjson-dev']}]
    for name, program in proof['tools'].items():
        components.append({'type': 'application', 'name': name, 'bom-ref': name, 'version': VERSION,
                           'hashes': [{'alg': 'SHA-256', 'content': program['sha256']}],
                           'licenses': [{'license': {'id': 'BSD-2-Clause'}}]})
        owners = {v['owner'] for v in program['libraries'].values()}
        dependencies.append({'ref': name, 'dependsOn': sorted(owners | {'osrm-backend'})})
    # Compiler depfiles span all targets, so describe them at the shared build level.
    # The original package owns the unchanged bytes. The build consumes the
    # separately identified complete tree, including the patched schema header
    # used by the compatibility check, not by the OSRM translation units.
    owners = (set(proof['headers']) - {'rapidjson-dev'}) | {derived, 'libc6-dev', 'libgcc-15-dev'}
    dependencies.append({'ref': 'osrm-backend', 'dependsOn': sorted(owners)})
    write_json(reports / 'routing-build.cdx.json', {'bomFormat': 'CycloneDX', 'specVersion': '1.6',
                                                   'version': 1, 'components': components,
                                                   'dependencies': dependencies})


def main(reports):
    record = json.loads((reports / 'routing-tested.json').read_text())
    proof = json.loads((reports / 'routing-native.json').read_text())
    builder, base, runtime, native, sources = [
        json.loads((reports / f'routing-{name}.scan.json').read_text())
        for name in ('builder', 'base', 'runtime', 'native', 'sources')]
    if builder['Metadata']['DiffIDs'] != BUILDER or not inventory(builder):
        raise ValueError('unverified routing build base')

    def expected(names):
        packages = proof['packages']
        return {(name, packages[name]['version'], packages[name]['arch']) for name in names}

    if inventory(native) != expected(proof['ubuntu']) or inventory(sources, '26.10') != expected(proof['sources']):
        raise ValueError('native Trivy package inventory differs from the compiler inputs')
    linked = {v['owner'] for v in proof['tools']['osrm-routed']['libraries'].values()}
    count = verify(record, base, runtime, expected(linked))
    sbom(reports, proof, (native, sources))
    evidence = {'components': [
        {'name': 'osrm-routed', 'version': VERSION, 'sha256': OSRM, 'license': 'BSD-2-Clause'},
        {'name': 'monaco.osm.gz', 'date': '2026-01-01', 'license': 'ODbL-1.0',
         'sha256': digest(Path('src/Modules/Scheduling/Infrastructure/Routing/monaco.osm.gz'))},
        {'name': 'monaco.osm.pbf', 'date': '2026-01-01', 'license': 'ODbL-1.0',
         'sha256': digest(ROUTING / 'monaco.osm.pbf')}],
        'references': [line.split()[1] for line in (ROUTING / 'Containerfile').read_text().splitlines()
                       if line.startswith('FROM ') and '@sha256:' in line],
        'builder': builder['Metadata']['ImageID'], 'base': base['Metadata']['ImageID'],
        'scanned': runtime['Metadata']['ImageID'], 'tested': record['image']}
    write_json(reports / 'routing-inventory.json', evidence)
    print(f'ok - routing image, native build, ELF closure, license evidence and {count} Ubuntu packages verified')
    print(json.dumps(evidence))


if __name__ == '__main__':
    main(Path(sys.argv[1]))
