"""One-use QA only. Check full records locally, publish a closed projection, never a release."""
from collections import Counter
from datetime import datetime, timezone
from email.utils import format_datetime, parsedate_to_datetime
import os
from pathlib import Path
import re
import sys
import tempfile

# The workflow places only this reviewed helper outside the pinned candidate checkout.
sys.path.insert(0, str(Path.cwd() / 'tools/probes/p05-11'))
from advisories import BACKPORT, FEED, FIXES, TEXT
from lineage import DERIVED, FILES, VERSION, derive, manifest, pinned, regular, require, sha
from preflight import METADATA, encode, evidence, inventory, sbom
from receipt import IMAGES, SCANS, clock, instant, measurement
from reconcile import PROFILE, TRACKER, decode
from stage import BUILDER, COMPILER, PROGRAMS, REFERENCE, identity, readback, tree, verify_programs
from verify_image import CHECK, COMMON, PROBE, USED
from tests.integration.regional_graph_proof import verify_proof
from tools.ci_routing import UBUNTU, inventory as packages

CANDIDATE = '4e0345fdced371bc0c7ebb851d67d92d129efc88'
TREE = '0c21d7b27eca9c11e0b1cf73bc651b5d14fae6aa'
BLOCK = b'ValueError: review Debian security status before updating the routing image'
LIMIT = 256 * 1024
INCLUDES = dict(compilerTarget='x86_64-linux-gnu', checkSourceSha256=CHECK,
                linkedBuildInputs=sorted(USED), checkIncludes=sorted(PROBE), regionIncludes=sorted(COMMON))
RECORDS = ('job', 'tested', 'stage', 'reference-observation', 'native', 'rapidjson', 'inventory', 'build.cdx',
           'uapi', 'header-licenses', 'vendor', 'rapidjson.cdx')


def hex64(value):
    require(re.fullmatch('[a-f0-9]{64}', value), 'invalid SHA-256')
    return value


def layers(values):
    require(isinstance(values, list) and 0 < len(values) <= 64
            and all(re.fullmatch('sha256:[a-f0-9]{64}', v) for v in values), 'invalid layers')
    return values


def job_id(workflow, run, attempt):
    require(re.fullmatch('[0-9a-f]{40}', workflow) and re.fullmatch('[1-9][0-9]{0,19}', run)
            and attempt == '1', 'wrong run')
    return dict(workflow=workflow, run=run, attempt='1', commit=CANDIDATE, tree=TREE)


def vendor_view(raw):
    # Rebuild only the six known tuples. Never include arbitrary descriptions or aliases.
    result = {'source': 'rapidjson', 'version': VERSION, 'officialFixAvailable': False}
    for key, url in [('debsecan', FEED), ('tracker', TRACKER)]:
        record = raw[key]
        date = format_datetime(parsedate_to_datetime(record['lastModified']), usegmt=True)
        result[key] = dict(url=url, lastModified=date, sha256=hex64(record['sha256']))
    rows, sid = {}, {}
    for key in TEXT:
        fixed = None if key == BACKPORT else FIXES[key][0]
        index = raw['debsecan']['records'][key]['vendorRow'].split(',')[1]
        require(re.fullmatch('0|[1-9][0-9]{0,8}', index), 'invalid advisory index')
        suffix = 'S  F,' + fixed + ',' if fixed else 'S   ,,'
        rows[key] = dict(entrySha256=TEXT[key], vendorFixedVersion=fixed,
                         vendorRow='rapidjson,' + index + ',' + suffix)
        sid[key] = dict(status='resolved' if fixed else 'open', repositories={'sid': VERSION},
                        urgency='not yet assigned')
        if fixed:
            sid[key]['fixed_version'] = fixed
    result['debsecan']['records'] = rows
    result['tracker'].update(sid=sid, sourceRecordSha256=PROFILE)
    require(encode(raw) == encode(result), 'different advisory evidence')
    return result


def source_view(headers, proofs):
    # Header names and their values must match the pinned full manifest, including for offline comparison.
    index = ''.join(f'{hex64(value)}  {path}\n' for path, value in sorted(headers.items()))
    require(len(headers) == 35 and sha(index.encode()) == DERIVED, 'different tree')
    series = {key: dict(headers=paths, debianPatchSha256=hex64(proofs[key]['debianPatchSha256']))
              for key, (_, paths) in FIXES.items()}
    verified = evidence(headers, series)
    require(verified == proofs, 'inconsistent source evidence')
    return {'sbom': sbom(headers), 'lineage': verified, 'metadata': METADATA,
            'inputs': {k: {'url': u, 'sha256': h} for k, (u, h) in FILES.items()}}


def elf_view(programs, table):
    # Names and owners come solely from the reviewed, byte-pinned link inventory.
    require(sha(table) == REFERENCE['libraries.tsv'], 'unexpected library inventory')
    catalog = {name: {} for name in PROGRAMS}
    for row in table.decode().splitlines():
        name, link, owner, digest = row.split('\t')
        catalog[name][link] = {'owner': owner, 'sha256': digest}

    def needed(item, allowed):
        names = item['needed']
        require(names == sorted(set(names)) and set(names) <= allowed.keys(), 'foreign dependency')
        return names

    result = {}
    for name, libs in catalog.items():
        program = programs[name]
        closure = program['closure']
        require(program['sha256'] == PROGRAMS[name] and closure.keys() == libs.keys(),
                'unverified ELF graph')
        for link, metadata in libs.items():
            require(metadata['sha256'] == closure[link]['sha256'], 'wrong library')
            metadata['needed'] = needed(closure[link], libs)
        result[name] = dict(sha256=PROGRAMS[name], needed=needed(program, libs), libraries=libs)
    return result


def scan_view(name, row, report):
    # All five checks have already run. Keep real digests and counts, no scanner excerpts.
    db = row['database']
    dates = {key: db[key] for key in ('DownloadedAt', 'UpdatedAt', 'NextUpdate')}
    for stamp in (*dates.values(), row['created']):
        instant(stamp)
    counts = Counter(hit['Severity'] for group in report['Results'] for hit in group.get('Vulnerabilities', []))
    require(counts.keys() <= {'MEDIUM', 'LOW', 'UNKNOWN'}, 'unexpected severity')
    pkgs = sorted(packages(report, '26.10' if name == 'sources' else '26.04'))
    result = dict(database=dates, created=row['created'], sha256=hex64(row['sha256']),
                  sbomSha256=hex64(row['sbomSha256']), inventorySha256=sha(encode(pkgs)),
                  packages=len(pkgs), findings=dict(counts),
                  licenses=sum(len(r.get('Licenses', [])) for r in report['Results']))
    if name in IMAGES:
        result.update(archiveSha256=hex64(row['archiveSha256']), image=identity(row['image']),
                      layers=layers(row['layers']))
    return result


def project(reports, engine, job):
    def load(name):
        return decode(regular(reports / ('routing-' + name + '.json')))

    require(engine in ('docker', 'podman') and job == load('job'), 'job mismatch')
    stage, live, proof = load('stage'), load('tested'), load('measurement')
    when = instant(proof['measuredAt'])
    require(stage['commit'] == CANDIDATE and stage['engine'] == engine and stage['releaseApproved'] is False
            and stage['compilerSha256'] == COMPILER and stage['layers'][:len(BUILDER)] == BUILDER
            and identity(stage['image']) != identity(live['image']), 'wrong stage')
    require(when <= datetime.now(timezone.utc) and measurement(reports, engine, when) == proof,
            'changed private evidence')
    meta = reports / 'routing-build'
    native = tree(meta)
    require(native == stage['native'] and all(native[k] == v for k, v in REFERENCE.items()),
            'build and runtime differ')
    readback(reports, live)
    verify_programs(stage['programs'], load('native')['tools'], live)
    source = load('rapidjson')
    headers = manifest(meta / 'rapidjson/include', DERIVED)
    origin = source_view(headers, source['lineage'])
    require(origin['metadata'] == source['metadata'] and origin['inputs'] == source['distribution']
            and origin['sbom'] == load('rapidjson.cdx'), 'unverified source')
    require(all(source['imageBuild'][k] == v for k, v in INCLUDES.items()), 'wrong compiler inputs')
    graph = source['imageBuild']['region']
    matrices = verify_proof(graph['region-proof.txt'].encode('ascii'))
    scans = {n: scan_view(n, proof['scans'][n], load(n + '.scan')) for n in SCANS}
    require(scans['builder']['layers'] == BUILDER and scans['base']['layers'] == UBUNTU
            and scans['runtime']['image'] == identity(live['image'])
            and scans['runtime']['layers'] == live['layers'], 'wrong scan identity')
    # The complete private records are committed by hash, never copied or filtered in place.
    common = dict(source=origin, compiler=COMPILER, includes=INCLUDES, references=REFERENCE,
                  nativeTreeSha256=sha(encode(native)), schemaCheck=hex64(source['imageBuild']['checkSha256']),
                  programs=elf_view(stage['programs'], regular(meta / 'libraries.tsv')),
                  graphSeconds=[[str(v) for v in pair] for pair in matrices],
                  graphSha256=sha(encode(graph)), buildEvidenceSha256=hex64(live['buildEvidenceSha256']))
    records = {name: hex64(proof['records']['routing-' + name + '.json'])
               for name in RECORDS}
    return dict(job=job, engine=engine, releaseApproved=False, debianGate='blocked',
                measuredAt=proof['measuredAt'], startedAt=proof['startedAt'], trivy='0.77.0', common=common, scans=scans,
                runtimeId=identity(live['image']), runtimeLayers=layers(live['layers']),
                stageId=identity(stage['image']), stageLayers=layers(stage['layers']),
                vendor=vendor_view(load('vendor')), records=records,
                measurementSha256=sha(regular(reports / 'routing-measurement.json')))


def check_summary(record):
    """Recheck public inventory and binding to the exact program/OS/library pins."""
    require(record['trivy'] == '0.77.0' and record['records'].keys() == set(RECORDS)
            and record['scans'].keys() == set(SCANS), 'incomplete scan summary')
    for value in (*record['records'].values(), record['measurementSha256']):
        hex64(value)
    start = datetime.fromisoformat(record['startedAt'])
    end = instant(record['measuredAt'])
    require(start <= end <= datetime.now(timezone.utc), 'invalid measurement time')
    for name, scan in record['scans'].items():
        clock({'Trivy': {'Version': record['trivy']}, 'CreatedAt': scan['created']},
              {'Version': record['trivy'], 'VulnerabilityDB': scan['database'] | {'Version': 2}}, start, end)
        for key in ('sha256', 'sbomSha256', 'inventorySha256'):
            hex64(scan[key])
        require(scan['packages'] > 0 and scan['licenses'] > 0
                and scan['findings'].keys() <= {'MEDIUM', 'LOW', 'UNKNOWN'}, 'failed scan')
        if name in IMAGES:
            hex64(scan['archiveSha256'])
            hex64(scan['image'])
            layers(scan['layers'])
    runtime = record['scans']['runtime']
    require(record['scans']['builder']['layers'] == BUILDER and record['scans']['base']['layers'] == UBUNTU
            and layers(record['stageLayers'])[:len(BUILDER)] == BUILDER
            and hex64(record['stageId']) != runtime['image'] == record['runtimeId']
            and runtime['layers'] == record['runtimeLayers'] and runtime['layers'][:len(UBUNTU)] == UBUNTU
            and len(runtime['layers']) > len(UBUNTU), 'wrong runtime or base')
    data = record['common']
    require(data['includes'] == INCLUDES, 'wrong compiler inputs')
    for key in ('nativeTreeSha256', 'schemaCheck', 'graphSha256', 'buildEvidenceSha256'):
        hex64(data[key])
    # Reproduce package.sh's exact tool sequence and LC_ALL=C dependency order.
    programs = data['programs']
    require(programs.keys() == PROGRAMS.keys(), 'incomplete program set')
    rows = []
    for tool in ('osrm-routed', 'osrm-extract', 'osrm-partition', 'osrm-customize'):
        program = programs[tool]
        libs = program['libraries']
        require(program['sha256'] == PROGRAMS[tool], 'different program')
        pending = set(program['needed']) | {'ld-linux-x86-64.so.2'}
        seen = set()
        while pending:
            item = pending.pop()
            seen.add(item)
            pending.update(set(libs[item]['needed']) - seen)
        require(seen == libs.keys(), 'different library closure')
        for name, lib in sorted(libs.items()):
            rows.append(f"{tool}\t{name}\t{lib['owner']}\t{lib['sha256']}\n")
    require(sha(''.join(rows).encode()) == REFERENCE['libraries.tsv'], 'different library bindings')


def collect(work, engine, job):
    reports = work / 'reports'
    require(regular(work / 'private-scan.log').splitlines()[-1] == BLOCK
            and not (reports / 'routing-debian.json').exists(), 'unexpected outcome')
    record = project(reports, engine, job)
    check_summary(record)
    payload = encode(record)
    require(0 < len(payload) <= LIMIT, 'oversized evidence')
    public = work / 'public'
    public.mkdir(mode=0o700)
    with (public / 'measurement.json').open('xb') as out:
        out.write(payload)
    print('Preliminary measurements only. Original Debian package check failed. No release.')


def compare(inputs, workflow, run, first, first_sha, second, second_sha):
    # Obtain the hashes from the two independently authenticated job logs.
    job = job_id(workflow, run, '1')
    with tempfile.TemporaryDirectory() as scratch:
        dst = Path(scratch) / 'headers'
        series = derive(Path(inputs).resolve(strict=True), dst)
        headers = inventory(dst)
        expected = source_view(headers, evidence(headers, series))
    pair = []
    for engine, file, digest in [('docker', first, first_sha), ('podman', second, second_sha)]:
        require(Path(file).stat().st_size <= LIMIT, 'oversized evidence')
        record = decode(pinned(Path(file), hex64(digest)))
        require(record['job'] == job and record['engine'] == engine and record['releaseApproved'] is False
                and record['debianGate'] == 'blocked' and record['scans'].keys() == set(SCANS)
                and record['common']['source'] == expected and record['common']['references'] == REFERENCE
                and record['common']['compiler'] == COMPILER, 'unexpected job or source')
        check_summary(record)
        vendor_view(record['vendor'])
        pair.append(record['common'])
    require(pair[0] == pair[1], 'independent build results differ')
    print('Matching measurements of the candidate only. The raw Debian gate remains blocked.')


if __name__ == '__main__':
    env = os.environ
    if sys.argv[1:] == ['collect']:
        try:
            collect(Path(env['RUNNER_TEMP']), env['ENGINE'],
                    job_id(env['GITHUB_SHA'], env['GITHUB_RUN_ID'], env['GITHUB_RUN_ATTEMPT']))
        except Exception:
            raise SystemExit('Incomplete or invalid private evidence. No upload.') from None
    elif len(sys.argv) == 9 and sys.argv[1] == 'compare':
        compare(*sys.argv[2:])
    else:
        raise SystemExit('compare SIGNED_INPUTS WORKFLOW_SHA RUN_ID DOCKER_FILE SHA256 PODMAN_FILE SHA256')
