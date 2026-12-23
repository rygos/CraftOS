"""Actual two synthetic OSRM package activations; test-only source-built image."""
from decimal import Decimal
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory

from tools.routing_activation import RegionalRuntime, _listening
from tools.routing_region import Address, GRAPH_FILES, ROUTER, RegionError

FIXTURE = Path('/activation/fixture')
TOOLS = Path('/build')
CAR = '/src/osrm-backend-26.5.0/profiles/car.lua'
EXPECTED = {
    'covered.osm.pbf': '040868a22c3179fa7bb8e3d4eff2414d6d21738c40d025e37b0748581726a4ff',
    'covered.addresses.json': 'bdace2b3bbc5cfc3a4cbe85752e4996e99da5f7875e8a4f6b821b4474fcc6250',
    'clipped.osm.pbf': '1b461dde90638cb9f83d75ca8eb3ec31c871a4e9395a651697220af3f89f1b76',
    'clipped.addresses.json': 'd2093eed1b1d00c0ecf253ef52b27b5c70bb50d046ad622958d2af8ec4060c0b',
}
A = Address('00000', 'Synthetikort', 'Innenweg', '1')
B = Address('00000', 'Synthetikort', 'Innenweg', '2')
OUTSIDE = Address('00000', 'Synthetikort', 'Aussenweg', '1')
PAIR = (A, B)


def require(condition, label):
    if not condition:
        raise RuntimeError(label)


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def package(root, kind):
    folder = root / kind
    folder.mkdir()
    pbf, index = folder/'region.osm.pbf', folder/'addresses.json'
    shutil.copyfile(FIXTURE/f'{kind}.osm.pbf', pbf)
    shutil.copyfile(FIXTURE/f'{kind}.addresses.json', index)
    source = digest(pbf)
    # Same exact PBF used for the pinned OSRM source-built extract/partition/customize.
    for binary, args in [('osrm-extract', ['-t','2','-p',CAR,str(pbf)]),
                         ('osrm-partition', ['-t','2',str(folder/'region.osrm')]),
                         ('osrm-customize',['-t','2',str(folder/'region.osrm')])]:
        subprocess.run([str(TOOLS/binary), *args], check=True, timeout=30,
                       stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    require({p.name for p in folder.iterdir()} == GRAPH_FILES | {'region.osm.pbf','addresses.json'},
            'actual graph file set does not equal 26 expected files')
    manifest = {'schema':1,'profile':f'synthetic-{kind}',
        'source':{'name':f'CraftOS synthetic {kind}', 'version':'2026-01-01',
                  'original_sha256':source,'filtered_pbf_sha256':source,'license':'synthetic'},
        'bounds':{'west':0,'south':0,'east':0.02,'north':0.01},
        'index_sha256':digest(index),
        'graph':{'router':ROUTER,'algorithm':'mld','profile':'car','filtered_pbf_sha256':source,
                 'files':{name:digest(folder/name) for name in sorted(GRAPH_FILES)}}}
    target = folder/'manifest.json'
    target.write_text(json.dumps(manifest, sort_keys=True, separators=(',',':')), encoding='utf-8')
    # Trusted build records this independently from the later activation input.
    return folder, manifest['profile'], digest(target)


def denied(runtime, candidate, old):
    try:
        runtime.activate(*candidate)
    except RegionError:
        require(runtime.matrix(old, PAIR).state == 'unavailable' and not _listening(),
                'failed activation did not revoke previous handle/stop router')
        return
    raise RuntimeError('invalid package unexpectedly activated')


def main():
    for name, pin in EXPECTED.items():
        require(digest(FIXTURE/name) == pin, 'fixture digest mismatch')
    require(not _listening(), 'reserved local listener unexpectedly occupied')
    with TemporaryDirectory(prefix='craftos-regional-qa-') as scratch:
        root = Path(scratch)
        covered, clipped = package(root,'covered'), package(root,'clipped')
        with RegionalRuntime(TOOLS/'osrm-routed') as runtime:
            first = runtime.activate(*covered)
            result = runtime.matrix(first, PAIR)
            require(result.state == 'complete', 'covered matrix unavailable or invalid')
            ca, cb = result.durations[0][1], result.durations[1][0]
            require(runtime.matrix(first,(A,OUTSIDE)).state == 'missing', 'outside address unexpectedly admitted')
            second = runtime.activate(*clipped)
            require(runtime.matrix(first,PAIR).state == 'unavailable', 'old generation remained valid')
            result = runtime.matrix(second,PAIR)
            require(result.state == 'complete', 'clipped matrix unavailable or invalid')
            la, lb = result.durations[0][1], result.durations[1][0]
            require(all(v is not None and v > 0 for v in (ca,cb,la,lb)) and
                    ca < la * Decimal('0.8') and ca < cb * Decimal('0.8') and abs(cb-lb) <= 10,
                    'incorrect covered/clipped directed durations')
            denied(runtime,(clipped[0],clipped[1],covered[2]),second)
            fresh = runtime.activate(*covered)
            require(runtime.matrix(first,PAIR).state == 'unavailable' and fresh != first,
                    'switching back resurrected a previous activation')
            # Swap a real graph component while keeping the trusted manifest pin.
            target = clipped[0]/'region.osrm.cells'
            # Use a fixed byte change even if small graph partitions share cells.
            target.write_bytes(target.read_bytes() + b'X')
            denied(runtime,clipped,fresh)
            last = runtime.activate(*covered)
            runtime.close()
            require(runtime.matrix(last,PAIR).state == 'unavailable' and not _listening(),
                    'stopped router yielded a matrix')
        require(not _listening(), 'owned router leaked during cleanup')
    print(f'regional_activation actual_covered={ca}/{cb} actual_clipped={la}/{lb} graph_files={len(GRAPH_FILES)}')
    print('regional_activation stale_wrong_pin_wrong_graph_outside_stopped=denied cleanup=verified')


if __name__ == '__main__':
    main()
