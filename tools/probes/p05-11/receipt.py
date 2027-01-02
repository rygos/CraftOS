"""Collect reproducible OCI measurements, then enforce the existing distribution gate."""

from datetime import datetime, timedelta, timezone
from email.utils import parsedate_to_datetime
from pathlib import Path
import re
import sys

from lineage import DERIVED, ROOT, VERSION, manifest, pinned, regular, require, sha
from preflight import sbom
from reconcile import decode

sys.path.insert(0, str(ROOT))
from tools.ci_native import PROGRAMS, REFERENCE, require_distribution_fix, write_json
from tools.ci_scan_gate import blocking_findings


IMAGES = ('builder', 'base', 'runtime')
SCANS = (*IMAGES, 'native', 'sources')
ENTRY = ['/usr/local/bin/osrm-routed', '--ip', '127.0.0.1', '--port', '5318', '--threads', '1',
         '--algorithm', 'mld', '--max-table-size', '6', '--verbosity', 'NONE', '/routing/monaco.osrm']


def instant(value):
    require(isinstance(value, str) and re.fullmatch(
        r'\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,9})?Z', value), 'invalid UTC timestamp')
    return datetime.fromisoformat(value)


def clock(report, scanner, start, now, database=None):
    db = scanner['VulnerabilityDB']
    require(scanner['Version'] == report['Trivy']['Version'] == '0.77.0' and db['Version'] == 2,
            'unreviewed scanner version')
    updated, downloaded, due = map(instant, (db['UpdatedAt'], db['DownloadedAt'], db['NextUpdate']))
    created = instant(report['CreatedAt'])
    if database is not None:
        database.validate(report, scanner, start.isoformat().replace('+00:00', 'Z'),
                          now.isoformat().replace('+00:00', 'Z'))
    require(updated <= downloaded <= created <= now and start <= created
            and now - downloaded <= timedelta(hours=6)
            and (database is not None or (now < due and now - updated <= timedelta(days=1))),
            'stale or inconsistent Trivy timestamps')


def config(name, metadata, live):
    image = metadata['ImageConfig']
    require((image['os'], image['architecture']) == ('linux', 'amd64') and
            image['rootfs'] == {'type': 'layers', 'diff_ids': metadata['DiffIDs']},
            'wrong architecture or layer identity')
    if name == 'runtime':
        settings = image['config']
        require(settings['Entrypoint'] == ENTRY and settings['User'] == '65532:65532'
                and not settings.get('Cmd') and metadata['DiffIDs'] == live['layers']
                and metadata['ImageID'].removeprefix('sha256:') == live['image'].removeprefix('sha256:'),
                'unverified runtime or invocation')


def components(combined, expected):
    derived = 'craftos-rapidjson-headers'
    catalog = {c['bom-ref']: c for c in combined['components']}
    require(len(catalog) == len(combined['components']), 'duplicate component')
    for name, item in zip(('rapidjson-dev', derived), expected['components'], strict=True):
        actual = catalog[name]
        require(actual['components'] == item['components'] and actual['version'] == item['version']
                and all(p in actual['properties'] for p in item['properties']), 'incomplete component')
    require(catalog[derived] == expected['components'][1] | {'bom-ref': derived}
            and catalog['rapidjson-dev']['name'] == 'rapidjson-dev'
            and catalog['rapidjson-dev']['licenses'] == [{'license': {'name': s}} for s in ('MIT', 'BSD-3-Clause')]
            and {'name': 'craftos:input:sha256', 'value': expected['components'][0]['hashes'][0]['content']}
            in catalog['rapidjson-dev']['properties'], 'different component identity or license')
    deps = {dep['ref']: dep['dependsOn'] for dep in combined['dependencies']}
    require(len(deps) == len(combined['dependencies']) and deps[derived] == ['rapidjson-dev']
            and derived in deps['osrm-backend'] and 'rapidjson-dev' not in deps['osrm-backend'],
            'ambiguous build source')


def provenance(reports, live):
    source = decode(regular(reports / 'routing-rapidjson.json'))
    require(source['releaseApproved'] is False, 'unexpected release claim')
    build = source['imageBuild']
    require(all(build[key] == live[key] for key in ('image', 'layers', 'buildEvidenceSha256')),
            'different live evidence')
    reference = decode(regular(reports / 'routing-reference-observation.json'))
    require(reference == {'measured': REFERENCE, 'programs': PROGRAMS, 'releaseApproved': False}
            and live['osrm'] == PROGRAMS['osrm-routed'], 'unverified programs')
    tree = manifest(reports / 'routing-build/rapidjson/include', DERIVED)
    expected = sbom(tree)
    require(decode(regular(reports / 'routing-rapidjson.cdx.json')) == expected, 'different header SBOM')
    combined = decode(regular(reports / 'routing-build.cdx.json'))
    components(combined, expected)
    report = decode(regular(reports / 'routing-header-licenses.json'))
    terms = {(hit['FilePath'], hit['Name']) for result in report['Results'] for hit in result.get('Licenses', [])}
    require({('copyright', 'MIT'), ('copyright', 'BSD-3-Clause'), ('license.txt', 'MIT'),
             ('include/rapidjson/msinttypes/stdint.h', 'BSD-3-Clause')} <= terms, 'missing license evidence')
    return reference


def measurement(reports, engine, now, database=None):
    require(engine in ('docker', 'podman'), 'unknown engine')
    start = instant(regular(reports / 'routing-started.utc').decode().strip())
    live = decode(regular(reports / 'routing-tested.json'))
    reference = provenance(reports, live)
    scans = {}
    for name in SCANS:
        path = reports / ('routing-' + name)
        raw = regular(path.with_suffix('.scan.json'))
        report = decode(raw)
        version = decode(regular(path.with_suffix('.version.json')))
        clock(report, version, start, now, database)
        require(not blocking_findings(report, ['ubuntu']), 'unmet image scan gate')
        scans[name] = {'sha256': sha(raw), 'database': version['VulnerabilityDB'],
                       'created': report['CreatedAt'], 'sbomSha256': sha(regular(path.with_suffix('.cdx.json')))}
        if name in IMAGES:
            meta = report['Metadata']
            config(name, meta, live)
            checksum = regular(path.with_suffix('.archive.sha256')).decode().strip()
            require(re.fullmatch('[0-9a-f]{64}', checksum), 'missing archive identity')
            scans[name].update(image=meta['ImageID'], layers=meta['DiffIDs'], archiveSha256=checksum)
    vendor = decode(regular(reports / 'routing-vendor.json'))
    require(vendor['officialFixAvailable'] is False and vendor['version'] == VERSION,
            'inconsistent vendor status')
    for name in ('debsecan', 'tracker'):
        require(timedelta() <= now - parsedate_to_datetime(vendor[name]['lastModified']) <= timedelta(hours=6),
                'stale advice at measurement time')
    proof = {f.name: sha(regular(f)) for f in sorted(reports.glob('routing-*.json'))
             if f.name != 'routing-measurement.json'}
    return {
        'measuredAt': now.isoformat().replace('+00:00', 'Z'), 'startedAt': start.isoformat(),
        'scope': 'PRELIMINARY measurement only, no release or pin approval', 'releaseApproved': False,
        'engine': engine, 'image': live['image'], 'scans': scans, 'references': reference, 'records': proof,
    }


def finish(reports, temporary, engine):
    vendor = decode(regular(reports / 'routing-vendor.json'))
    raw = pinned(temporary / 'distribution/sid.debsecan', vendor['debsecan']['sha256'])
    pinned(temporary / 'distribution/tracker.json', vendor['tracker']['sha256'])
    path = reports / 'routing-measurement.json'
    require(not path.exists(), 'pre-existing measurement')
    write_json(path, measurement(reports, engine, datetime.now(timezone.utc)))
    # The standalone diagnostic always enforces the original Debian package gate.
    require_distribution_fix(reports, raw, VERSION)


if __name__ == '__main__':
    finish(Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3])
