#!/usr/bin/env python3
"""Bind Trivy's routing reports to the tested image, its Ubuntu base and the official OSRM binary."""

import hashlib
import json
from pathlib import Path
import sys


# These amd64 facts come from the digest-pinned upstream manifests and the selected daemon.
OSRM = '2eaa6bcd5a8014790b671c573d109ea7d678a3ac6460251afb948998126a857f'
UBUNTU = ['sha256:6a8e3a9d9389f0069ae6114e90f56b661a3470d6277b2e661c88cccadbae66a6',
          'sha256:f42ea477cc7da31d95b9ae8fcf4d5d75c63c42077cde31169336f2090d16e725']


def inventory(report):
    if report['Metadata']['OS']['Family'] != 'ubuntu':
        raise ValueError('unexpected routing OS')
    packages = {(p['Name'], p['Version'], p['Arch']) for result in report['Results']
                for p in result.get('Packages', [])}
    if not packages or not any(r.get('Licenses') for r in report['Results']):
        raise ValueError('missing routing package or license evidence')
    return packages


def verify(record, base, runtime):
    layers = runtime['Metadata']['DiffIDs']
    if (base['Metadata']['DiffIDs'] != UBUNTU or layers[:len(UBUNTU)] != UBUNTU
            or len(layers) <= len(UBUNTU) or layers != record['layers']):
        raise ValueError('scan does not match the live routing image and its pinned base')
    if record['osrm'] != OSRM:
        raise ValueError('OSRM binary differs from the verified linux/amd64 release')
    config = runtime['Metadata']['ImageConfig']['config']
    if config.get('User') != '65532:65532' or config.get('Entrypoint', [])[:1] != ['/usr/local/bin/osrm-routed']:
        raise ValueError('unexpected routing user or daemon')
    packages = inventory(runtime)
    if inventory(base) != packages:
        raise ValueError('unexpected package change in the routing image')
    return len(packages)


if __name__ == '__main__':
    reports = Path(sys.argv[1])
    record = json.loads((reports / 'routing-tested.json').read_text())
    base, runtime = [json.loads((reports / f'routing-{name}.scan.json').read_text()) for name in ('base', 'runtime')]
    count = verify(record, base, runtime)
    evidence = {'components': [
        {'name': 'osrm-routed', 'version': '26.11.0', 'sha256': OSRM, 'license': 'BSD-2-Clause'},
        {'name': 'monaco.osm.gz', 'date': '2026-01-01', 'license': 'ODbL-1.0',
         'sha256': hashlib.sha256(Path('src/Modules/Scheduling/Infrastructure/Routing/monaco.osm.gz').read_bytes()).hexdigest()}],
        'references': [line.split()[1] for line in Path('infrastructure/routing/Containerfile').read_text().splitlines()
                       if line.startswith('FROM ') and '@sha256:' in line],
        'base': base['Metadata']['ImageID'], 'scanned': runtime['Metadata']['ImageID'], 'tested': record['image']}
    (reports / 'routing-inventory.json').write_text(json.dumps(evidence, indent=2) + '\n')
    print(f'ok - routing image, OSRM binary, license evidence and {count} Ubuntu packages verified')
    print(json.dumps(evidence))
