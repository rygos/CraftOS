"""Materialize native package inventories and verify the actual OSRM build evidence."""

from email.parser import Parser
import gzip
import hashlib
import json
from pathlib import Path
import re
import shutil
import sys

if __package__:
    from .ci_debian import download, verify_debian
else:
    from ci_debian import download, verify_debian


# Locked Linux/amd64 reference build. A change to sources or toolchain requires a fresh review.
PROGRAMS = {
    'osrm-routed': '2c8f3cf3a6f48f6b07cf9b39d3a93e76a6c5721e0e5d61048b2a46eb149e6d6c',
    'osrm-extract': 'a4502d9a4d845ad1de4727f8d6a64b3976fdcbceaeb815f6e253149c2c4bb4a6',
    'osrm-partition': '3a83552f62710126877c30d690ede4c35a542675d04f25d46031013bdf76805d',
    'osrm-customize': '559c085d6874f1cac33bf6bc2f980d6c5d1650833f0d8e4e3359454e82dac7e3',
}
REFERENCE = {
    'notices.sha256': '436ebe42b29fbb3954a09b914a724a656ea3c7449be47aaa3cb741c015fb159a',
    'osrm-routed.link': '133730c46e8cc0f133d44cc00344a56997d9ef81647285a6680a4df5decd40f9',
    'osrm-customize.link': '4f683c690cb637fa16e1899d549f2c946c03e5f9ba638f55cd6a516e10c51f96',
    'osrm-extract.link': 'a6c0315c03ee91917c4f4c6003c0ac3bf3c0c2a72e2407dbba110efefc167f76',
    'osrm-partition.link': '3b1d6f5062481cd5dde8ef7975125135fac68d3f50c5d4767e0192ef5326e124',
    'libraries.tsv': '068865d184f2026ef0eb696ae8a6825265f3913c93928b4466d0898bd5aca644',
    'inputs.sha256.gz': 'ce1e0a566c3ac818133808877477356d46ea71de35834a7963aba8583bbe9568',
    'headers.tsv': '218095338516e6475f8585e3b050ba64623b5ebadd4df5a7da6ac89f69eaf64a',
    'tools.sha256': '4d82922512dd9be8516f5c9839820a9237b35a59c036fce2734dde21b8566765',
    'installed.tsv': '696b180af020b27b64399f094ea53089a38e568656ec5d9a4f67a800ff568a0d',
}
ROUTING = Path('infrastructure/routing')
VERSION = '26.5.0+dfsg1-3'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2, sort_keys=True) + '\n')


def sums(text):
    result = {}
    for line in text.splitlines():
        checksum, name = line.split('  ', 1)
        if name in result or not re.fullmatch('[a-f0-9]{64}', checksum):
            raise ValueError('invalid native checksum list')
        result[name] = checksum
    return result


def libraries(text, record):
    catalog = {tool: {} for tool in PROGRAMS}
    for line in text.splitlines():
        tool, name, package, checksum = line.split('\t')
        if name in catalog[tool] or not re.fullmatch('[a-f0-9]{64}', checksum):
            raise ValueError('invalid library inventory')
        catalog[tool][name] = {'owner': package.partition(':')[0], 'sha256': checksum}
    recorded = {name: item['sha256'] for name, item in record['libraries'].items()}
    daemon = catalog['osrm-routed']
    if not recorded or recorded != {name: item['sha256'] for name, item in daemon.items()}:
        raise ValueError('ELF inventory differs from the running router')
    return catalog


def verify_link(meta, program, loaded):
    dynamic = (meta / f'{program}.dynamic').read_text()
    needed = re.findall(r'\(NEEDED\).+?\[([^]]+)]', dynamic)
    if (re.search(r'\((?:RPATH|RUNPATH)\)', dynamic) or not needed or not set(needed) <= loaded.keys()
            or any('libexpat' in name for name in loaded)):
        raise ValueError('unexpected build-time ELF dependencies')
    with gzip.open(meta / f'{program}.map.gz', 'rt') as linker_map:
        lines = [line.rstrip() for line in linker_map if line.startswith('LOAD ')]
    if not lines or lines != (meta / f'{program}.link').read_text().splitlines():
        raise ValueError('linker map and input inventory differ')
    archives = {Path(line[5:]).name for line in lines if line.endswith('.a')}
    if not any(lib.startswith('libosrm') for lib in archives) or any(
            not re.fullmatch(r'lib(?:osrm(?:_[a-z]+)?|gcc(?:_eh)?|rt|c_nonshared|mvec_nonshared)\.a', lib)
            for lib in archives):
        raise ValueError('unreviewed static archive')
    return {'needed': needed, 'archives': sorted(archives), 'mapSha256': digest(meta / f'{program}.map.gz')}


def status(text):
    catalog = {}
    for entry in text.strip().split('\n\n'):
        fields = Parser().parsestr(entry)
        name = fields['Package']
        if not name or not re.fullmatch('[a-z0-9+.-]+', name) or name in catalog:
            raise ValueError('invalid native package control file')
        catalog[name] = {'version': fields['Version'], 'arch': fields['Architecture'],
                         'source': fields.get('Source', name).split()[0]}
    return catalog


def materialize(directory, release, contents, packages, docs):
    """Provide Trivy with exact dpkg metadata and copyrights, grouped by source distribution."""
    (directory / 'etc').mkdir(parents=True)
    (directory / 'var/lib/dpkg/info').mkdir(parents=True)
    (directory / 'etc/os-release').write_text(release)
    (directory / 'var/lib/dpkg/status').write_text(contents)
    for name in packages:
        target = directory / 'usr/share/doc' / name
        target.mkdir(parents=True)
        shutil.copyfile(docs / name / 'copyright', target / 'copyright')


def measure(reports, temporary, docs):
    meta = docs / 'osrm/native-build'
    record = json.loads((reports / 'routing-tested.json').read_text())
    for name in ('sources.lock', 'prepare.sh', 'build.sh', 'package.sh'):
        if digest(meta / name) != digest(ROUTING / name):
            raise ValueError('native build recipe differs from checkout')
    measured = {name: digest(meta / name) for name in REFERENCE}
    programs = sums((meta / 'tools.sha256').read_text())
    write_json(reports / 'routing-reference-observation.json', {
        'releaseApproved': False, 'measured': measured, 'programs': programs})
    for name, checksum in REFERENCE.items():
        if measured[name] != checksum:
            raise ValueError(f'unreviewed native build input: {name}')
    if programs != PROGRAMS or record['osrm'] != programs['osrm-routed']:
        raise ValueError('native program hash mismatch')

    inputs = (meta / 'native.status').read_text()
    ubuntu = status(inputs)
    if not (meta / 'osrm-source.txt').read_text().startswith(f'osrm-backend ({VERSION}) '):
        raise ValueError('unexpected OSRM source version')
    controls = []
    for name in ('libosmium2-dev', 'libvtzero-dev'):
        control = (meta / f'{name}.control').read_text()
        controls.append(control.replace('\n', '\nStatus: install ok installed\n', 1).strip())
    # Advisory lookup for the source package of our locally built tools, not an installed binary.
    controls.append(f'Package: osrm-backend\nStatus: install ok installed\nArchitecture: amd64\nVersion: {VERSION}')
    source_inputs = '\n\n'.join(controls) + '\n\n'
    source = status(source_inputs)
    debian = status((meta / 'rapidjson-dev.control').read_text())
    rapid = debian['rapidjson-dev']
    abi_input = status((meta / 'linux-libc-dev.control').read_text())
    if set(abi_input) != {'linux-libc-dev'} or set(debian) != {'rapidjson-dev'}:
        raise ValueError('unexpected native package controls')
    if (rapid['source'] != 'rapidjson' or rapid['arch'] != 'all' or source['libosmium2-dev']['version'] != '2.23.1-1'
            or source['libvtzero-dev']['version'] != '1.2.0-2'):
        raise ValueError('unexpected header package')
    packages = ubuntu | source | debian | abi_input
    notices = sums((meta / 'notices.sha256').read_text())
    for name, entry in packages.items():
        if name == 'osrm-backend':
            continue
        path = f'{name}/copyright'
        if digest(docs / path) != notices[path]:
            raise ValueError('missing or changed package notice')
        entry['noticeSha256'] = notices[path]
    for name in ('OSRM-LICENSE.txt', 'NOTICE.txt'):
        if digest(docs / 'osrm' / name) != digest(ROUTING / name):
            raise ValueError('missing OSRM or OSM notice')
    materialize(temporary / 'native', (meta / 'os-release').read_text(), inputs, ubuntu, docs)
    # Retain this source distribution separately from the builder and deployed OS.
    release = 'NAME="Ubuntu"\nID=ubuntu\nID_LIKE=debian\nVERSION_ID="26.10"\nVERSION_CODENAME=stonking\n'
    (docs / 'osrm-backend').mkdir()
    shutil.copyfile(meta / 'osrm-packaging.txt', docs / 'osrm-backend/copyright')
    materialize(temporary / 'sources', release, source_inputs, source, docs)
    source['osrm-backend']['noticeSha256'] = digest(meta / 'osrm-packaging.txt')
    for name in ('osrm-backend', 'rapidjson-dev', 'libosmium2-dev', 'libvtzero-dev'):
        entry, = [line.split()[0] for line in (meta / 'sources.lock').read_text().splitlines()
                  if f'/{name}_' in line and ('.orig.tar.' in line or line.endswith('.deb'))]
        packages[name]['sourceSha256'] = entry

    catalog = libraries((meta / 'libraries.tsv').read_text(), record)
    with gzip.open(meta / 'inputs.sha256.gz', 'rt') as file:
        compiler = sums(file.read())
    headers = {}
    for line in (meta / 'headers.tsv').read_text().splitlines():
        file, owner = line.split('\t')
        headers[file] = owner.partition(':')[0]
    if (not headers or set(headers) != {p for p in compiler if p.startswith('/usr/')}
            or any(p.endswith(('/expat.h', '/xml_input.hpp')) for p in compiler)):
        raise ValueError('incomplete or unexpected compiler header set')
    owners = set(headers.values())
    if not {'libosmium2-dev', 'rapidjson-dev', 'libvtzero-dev', 'libboost1.90-dev', 'libprotozero-dev',
            'libflatbuffers-dev', 'sol2-dev', 'libtbb-dev'} <= owners:
        raise ValueError('missing native headers')
    if owners - packages.keys():
        raise ValueError('unidentified compiler dependency')
    # linux-libc-dev supplies userspace ABI declarations. It is not a Linux kernel binary.
    toolchain = dict(line.split('\t') for line in (meta / 'installed.tsv').read_text().splitlines())
    abi = {p: compiler[p] for p in headers if headers[p] == 'linux-libc-dev'}
    uapi = abi_input['linux-libc-dev']
    if (uapi['source'] != 'linux' or uapi['version'] != toolchain['linux-libc-dev:amd64'] or not abi
            or not all(p.startswith('/usr/include/') and p.endswith('.h') for p in abi)):
        raise ValueError('unexpected Linux userspace ABI files')
    # Independent reference from the signed linux-libc-dev package for the 35 consumed files.
    signature = hashlib.sha256(json.dumps(abi, sort_keys=True).encode()).hexdigest()
    if signature != '898783a07d0b3d616f0490319b377340b190f26d33aa73822fdda43a7234d6e3':
        raise ValueError('recheck Linux userspace header sources and advisory scope')
    write_json(reports / 'routing-uapi.json', uapi | {'headers': abi, 'manifestSha256': signature})
    proof = {}
    for tool, libs in catalog.items():
        if {v['owner'] for v in libs.values()} - ubuntu.keys():
            raise ValueError('untracked ELF package')
        proof[tool] = verify_link(meta, tool, libs) | {'libraries': libs, 'sha256': programs[tool]}
    shutil.copytree(meta, reports / 'routing-build')
    write_json(reports / 'routing-native.json', {
        'tools': proof, 'headers': sorted(owners), 'packages': packages,
        'ubuntu': sorted(ubuntu), 'sources': sorted(source), 'reference': measured,
    })
    print(f'ok - {len(compiler)} compiler inputs, {len(headers)} headers, {len(packages)} package records')
    return rapid, compiler, headers


def require_distribution_fix(reports, data, version):
    checked = verify_debian(data, version)
    write_json(reports / 'routing-debian.json', checked)
    print(f'ok - {len(checked["fixed"])} Debian advisory records checked')


def evidence(reports, temporary, docs):
    rapid, _, _ = measure(reports, temporary, docs)
    require_distribution_fix(reports, download(temporary / 'sid.debsecan'), rapid['version'])


if __name__ == '__main__':
    evidence(*map(Path, sys.argv[1:]))
