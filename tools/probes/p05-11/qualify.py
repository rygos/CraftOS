"""Qualify only the exact rebuilt Linux/amd64 header derivative for the tested routing image."""

from collections import Counter
from datetime import datetime, timezone
from pathlib import Path
import re
import sys

from advisories import BACKPORT, FIXES, observation
from lineage import DERIVED, FILES, ROOT, VERSION, manifest, pinned, regular, require, run, sha
from preflight import METADATA, encode, evidence, inventory, sbom
from receipt import IMAGES, SCANS, instant, measurement
from reconcile import decode, tracker
from stage import BUILDER, COMPILER, PROGRAMS, REFERENCE, identity, readback, tree, verify_programs
from verify_image import CHECK, COMMON, PROBE, USED
from tests.integration.regional_graph_proof import verify_proof
from tools.ci_debian import OpenDebianSource, verify_debian
from tools.ci_routing import UBUNTU, inventory as packages


# Additional reproducibility bounds from both engines in run 52198928597.
# Recompute each from this job's inputs. No archived measurement is an input.
SOURCE = '16d7929bccc19465c1711f1256282d82eeae2152c80cc2b47a0d572d341b014e'
BUILD = '95b384ab9e261ded265afdc5e0ea4a01028328e0fe09f11ca3c242d1693869f8'
INVENTORIES = '946221c311440aef21f64014c6137842fb91af69308f91d2b31906cdc16363ed'
BOM = '169ec866db6bf0642a52bbccfe79213b327e1ee3e7531454fd40c8dc4868c58c'
INCLUDES = dict(compilerTarget='x86_64-linux-gnu', checkSourceSha256=CHECK,
                linkedBuildInputs=sorted(USED), checkIncludes=sorted(PROBE), regionIncludes=sorted(COMMON))
RECORDS = ('tested', 'stage', 'reference-observation', 'native', 'rapidjson', 'inventory',
           'build.cdx', 'uapi', 'header-licenses', 'vendor', 'rapidjson.cdx')


def original_rejection(raw, records):
    # Never turn a general verifier failure into source evidence. The unchanged
    # package is ineligible. A successful vendor check also retires this profile.
    try:
        verify_debian(raw, VERSION)
    except OpenDebianSource as error:
        require(error.identifier == BACKPORT and error.row == records[BACKPORT]['vendorRow'],
                'unexpected open Debian source')
        return {'result': 'blocked', 'identifier': error.identifier, 'row': error.row}
    raise ValueError('retire the derivative and review the official Debian fix')


def verify_vendor(folder, observed):
    # Reparse both complete, original payloads and check freshness at decision time.
    raw = pinned(folder / 'sid.debsecan', observed['debsecan']['sha256'])
    index = pinned(folder / 'tracker.json', observed['tracker']['sha256'])
    rejection = original_rejection(raw, observed['debsecan']['records'])
    deb = observation(raw, observed['debsecan']['lastModified'])
    states = tracker(index, observed['tracker']['lastModified'], deb)
    result = dict(source='rapidjson', version=VERSION, officialFixAvailable=False, debsecan=deb, tracker=states)
    require(encode(result) == encode(observed), 'changed vendor evidence')
    return result, rejection


def verified_source(headers, proofs):
    # Build the complete source projection from the signed-package reconstruction
    # and live readback. Include each quilt patch digest and its unchanged headers.
    require(proofs.keys() == FIXES.keys() | {BACKPORT}, 'incomplete patch evidence')
    series = {key: dict(headers=paths, debianPatchSha256=proofs[key]['debianPatchSha256'])
              for key, (_, paths) in FIXES.items()}
    verified = evidence(headers, series)
    require(verified == proofs, 'inconsistent patch evidence')
    source = {'sbom': sbom(headers), 'lineage': verified, 'metadata': METADATA,
              'inputs': {k: {'url': u, 'sha256': h} for k, (u, h) in FILES.items()}}
    require(sha(encode(source)) == SOURCE, 'unreviewed source or advisory mapping')
    return source


def hex64(value):
    require(re.fullmatch('[a-f0-9]{64}', value), 'invalid SHA-256')
    return value


def layers(values):
    require(isinstance(values, list) and 0 < len(values) <= 64
            and all(re.fullmatch('sha256:[a-f0-9]{64}', v) for v in values), 'invalid layers')
    return values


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


def scan_view(name, row, report, bom):
    # All five checks have already run. Keep real digests and counts, no scanner excerpts.
    db = row['database']
    dates = {key: db[key] for key in ('DownloadedAt', 'UpdatedAt', 'NextUpdate')}
    for stamp in (*dates.values(), row['created']):
        instant(stamp)
    counts, identifiers, purls = Counter(), set(), set()
    for group in report['Results']:
        if group.get('Type') == 'ubuntu':
            purls.update(pkg['Identifier']['PURL'] for pkg in group.get('Packages', []))
        for hit in group.get('Vulnerabilities', []):
            require(isinstance(hit['VulnerabilityID'], str) and hit['VulnerabilityID'].strip(), 'missing advisory ID')
            identifiers.add(hit['VulnerabilityID'])
            counts[hit['Severity']] += 1
    require(counts.keys() <= {'MEDIUM', 'LOW'}, 'unexpected severity')
    pkgs = sorted(packages(report, '26.10' if name == 'sources' else '26.04'))
    listed = {item['purl'] for item in bom['components'] if item.get('purl', '').startswith('pkg:deb/')}
    require(bom['bomFormat'] == 'CycloneDX' and len(purls) == len(pkgs) and purls == listed
            and identifiers == {v['id'] for v in bom.get('vulnerabilities', [])}, 'inconsistent scan SBOM')
    result = dict(database=dates, created=row['created'], sha256=hex64(row['sha256']),
                  sbomSha256=hex64(row['sbomSha256']), inventorySha256=sha(encode(pkgs)),
                  packages=len(pkgs), findings=dict(counts),
                  licenses=sum(len(r.get('Licenses', [])) for r in report['Results']))
    if name in IMAGES:
        result.update(archiveSha256=hex64(row['archiveSha256']), image=identity(row['image']),
                      layers=layers(row['layers']))
    return result


def checked_build(reports, stage, live, source, tools, engine, commit):
    require(stage['commit'] == commit and stage['engine'] == engine and stage['releaseApproved'] is False
            and stage['compilerSha256'] == COMPILER and stage['layers'][:len(BUILDER)] == BUILDER
            and identity(stage['image']) != identity(live['image']), 'wrong stage')
    meta = reports / 'routing-build'
    native = tree(meta)
    require(native == stage['native'] and all(native[k] == v for k, v in REFERENCE.items()),
            'build and runtime differ')
    readback(reports, live)
    verify_programs(stage['programs'], tools, live)
    require(all(source[k] == v for k, v in INCLUDES.items()), 'wrong compiler inputs')
    graph = source['region']
    matrices = verify_proof(graph['region-proof.txt'].encode('ascii'))
    build = dict(compiler=COMPILER, includes=INCLUDES, references=REFERENCE,
                 nativeTreeSha256=sha(encode(native)), schemaCheck=hex64(source['checkSha256']),
                 programs=elf_view(stage['programs'], regular(meta / 'libraries.tsv')),
                 graphSeconds=[[str(v) for v in pair] for pair in matrices],
                 graphSha256=sha(encode(graph)), buildEvidenceSha256=hex64(live['buildEvidenceSha256']))
    require(sha(encode(build)) == BUILD, 'unreviewed compiler, ELF, graph or runtime evidence')
    return build


def qualify(work, engine, database=None):
    reports = work / 'reports'

    def load(name):
        return decode(regular(reports / ('routing-' + name + '.json')))

    run('git', 'diff', '--quiet', 'HEAD', cwd=ROOT)
    commit = run('git', 'rev-parse', 'HEAD', cwd=ROOT).decode().strip()
    require(re.fullmatch('[0-9a-f]{40}', commit), 'invalid checkout')
    for name, (_, checksum) in FILES.items():
        pinned(work / 'distribution' / name, checksum)
    stage, live, source = load('stage'), load('tested'), load('rapidjson')
    headers = manifest(reports / 'routing-build/rapidjson/include', DERIVED)
    require(headers == inventory(work / 'headers'), 'different scanned headers')
    origin = verified_source(headers, source['lineage'])
    require(origin['metadata'] == source['metadata'] and origin['inputs'] == source['distribution']
            and origin['sbom'] == load('rapidjson.cdx'), 'unverified source')
    build = checked_build(reports, stage, live, source['imageBuild'], load('native')['tools'], engine, commit)
    vendor, rejection = verify_vendor(work / 'distribution', load('vendor'))
    require(vendor['debsecan']['records'].keys() == vendor['tracker']['sid'].keys() == origin['lineage'].keys(),
            'different advisory coverage')
    proof = measurement(reports, engine, datetime.now(timezone.utc), database)
    scans = {}
    for name in SCANS:
        item = proof['scans'][name]
        report = decode(pinned(reports / f'routing-{name}.scan.json', item['sha256']))
        bom = decode(pinned(reports / f'routing-{name}.cdx.json', item['sbomSha256']))
        scans[name] = scan_view(name, item, report, bom)
    require(sha(encode({k: v['inventorySha256'] for k, v in scans.items()})) == INVENTORIES,
            'unreviewed package inventory')
    require(scans['builder']['layers'] == BUILDER and scans['base']['layers'] == UBUNTU
            and scans['runtime']['image'] == identity(live['image'])
            and scans['runtime']['layers'] == live['layers'], 'wrong scan identity')

    # Never publish raw reports, compiler sources, licenses or scanner excerpts.
    records = {key: proof['records']['routing-' + key + '.json'] for key in RECORDS}
    require(records['build.cdx'] == BOM, 'unreviewed combined build inventory')
    result = dict(commit=commit, engine=engine, releaseApproved=False, measuredAt=proof['measuredAt'],
                  startedAt=proof['startedAt'], trivy='0.77.0', scans=scans, records=records,
                  stageId=identity(stage['image']), stageLayers=layers(stage['layers']),
                  runtimeId=identity(live['image']), runtimeLayers=layers(live['layers']),
                  vendor=vendor, originalDebianCheck=rejection, source=origin, build=build,
                  verifiedComponent='craftos-rapidjson-headers@backport.1', platform='linux/amd64')
    if database is not None:
        result['trivyDatabase'] = database.summary(proof['measuredAt'])
    payload = encode(result)
    require(len(payload) <= 256 * 1024, 'oversized measurement')
    public = work / 'public'
    public.mkdir(mode=0o700)
    (public / 'routing-build.cdx.json').write_bytes(pinned(reports / 'routing-build.cdx.json', BOM))
    (public / 'routing-proof.json').write_bytes(payload)
    print('Debian rapidjson-dev', VERSION, 'BLOCKED:', BACKPORT, 'open.')
    print('Verified craftos-rapidjson-headers@backport.1 for this Linux/amd64 routing image only.',
          'Proof SHA-256:', sha(payload))
    return result.get('trivyDatabase')


if __name__ == '__main__':
    qualify(Path(sys.argv[1]), sys.argv[2])
