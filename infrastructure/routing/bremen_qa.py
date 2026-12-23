"""Actual public-address Bremen package using existing pinned OSRM source build."""
from decimal import Decimal
from hashlib import sha256
import json
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory

from activation_qa import package as synthetic_package, EXPECTED as SYNTHETIC_PINS, FIXTURE, PAIR as SYNTHETIC_PAIR
from tools.routing_activation import RegionalRuntime, _listening
from tools.routing_region import Address, GRAPH_FILES, ROUTER, RegionError

SOURCE_SHA = 'f53e7d31150ddb34a6464282ec58422c1dd8f16a7f69f7dee060d44a8fac9b51'
FILTERED_SHA = 'ee960f8c1682fd6b04a349646a93195880a86b54e0c5937b2dd8b65bed47803e'
INDEX_SHA = '4d563c67fe5e14f406655f66b3c963da48182dea2eb1ab47d4b5ea674ed3b51c'
TOOLS = Path('/build')
INPUT = Path('/activation/bremen')
CAR = '/src/osrm-backend-26.5.0/profiles/car.lua'
PROFILE = 'bremen-public-2026-01'
ADDRESSES = (Address('28217','Bremen','Am Speicher XI','1'),
             Address('28195','Bremen','Faulenstraße','69'),
             Address('28215','Bremen','Findorffstraße','22-24'))
DUPLICATE = Address('28195','Bremen','Am Wall','201')
OUTSIDE = Address('00000','Außerhalb','Testweg','1')


def require(condition, label):
    if not condition:
        raise RuntimeError(label)


def digest(path):
    value = sha256()
    with path.open('rb') as stream:
        while chunk := stream.read(1024*1024):
            value.update(chunk)
    return value.hexdigest()


def package(root):
    folder = root/'bremen'
    folder.mkdir()
    pbf,index = folder/'region.osm.pbf',folder/'addresses.json'
    for target,pin in ((pbf,FILTERED_SHA),(index,INDEX_SHA)):
        shutil.copyfile(INPUT/target.name,target)
        require(digest(target)==pin,'filtered public PBF or index pin mismatch')
    for binary,args in [('osrm-extract',['-t','2','-p',CAR,str(pbf)]),
                        ('osrm-partition',['-t','2',str(folder/'region.osrm')]),
                        ('osrm-customize',['-t','2',str(folder/'region.osrm')])]:
        subprocess.run([str(TOOLS/binary),*args],check=True,timeout=120,
                       stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
    require({p.name for p in folder.iterdir()}==GRAPH_FILES|{'region.osm.pbf','addresses.json'},
            'actual Bremen graph file set mismatch')
    graph = {name:digest(folder/name) for name in sorted(GRAPH_FILES)}
    manifest={'schema':1,'profile':PROFILE,
        'source':{'name':'Geofabrik Bremen public OSM archive', 'version':'2026-01-01',
                  'original_sha256':SOURCE_SHA,'filtered_pbf_sha256':FILTERED_SHA,'license':'ODbL-1.0'},
        'bounds':{'west':8.70,'south':53.00,'east':8.98,'north':53.18},
        'index_sha256':INDEX_SHA,
        'graph':{'router':ROUTER,'algorithm':'mld','profile':'car','filtered_pbf_sha256':FILTERED_SHA,'files':graph}}
    target=folder/'manifest.json'
    target.write_text(json.dumps(manifest,sort_keys=True,separators=(',',':')),encoding='utf-8')
    # Trusted build independently records its manifest/graph pin; activation
    # receives this pin, not a value accepted from an arbitrary input folder.
    pin=digest(target)
    graph_pin=sha256(json.dumps(graph,sort_keys=True,separators=(',',':')).encode()).hexdigest()
    print(f'bremen_manifest_sha256={pin} bremen_graph_inventory_sha256={graph_pin} graph_files={len(graph)}')
    return folder,PROFILE,pin


def main():
    for name,pin in SYNTHETIC_PINS.items():
        if name.startswith('covered.'):
            require(digest(FIXTURE/name)==pin,'synthetic source pin mismatch')
    require(not _listening(),'reserved listener occupied')
    with TemporaryDirectory(prefix='craftos-bremen-qa-') as scratch:
        root=Path(scratch)
        synthetic=synthetic_package(root,'covered')
        public=package(root)
        with RegionalRuntime(TOOLS/'osrm-routed') as runtime:
            prior=runtime.activate(*synthetic)
            result=runtime.matrix(prior,SYNTHETIC_PAIR)
            require(result.state=='complete' and result.durations[0][1]==Decimal('193.1') and
                    result.durations[1][0]==Decimal('720.3'),'prior synthetic graph changed')
            germany=runtime.activate(*public)
            require(runtime.matrix(prior,SYNTHETIC_PAIR).state=='unavailable','old synthetic activation leaked')
            result=runtime.matrix(germany,ADDRESSES)
            require(result.state=='complete','actual Bremen public address matrix failed')
            rows=result.durations
            require(len(rows)==3 and all(rows[i][i]==0 for i in range(3)) and
                    all(rows[i][j] is not None and 0<rows[i][j]<=86400
                        for i in range(3) for j in range(3) if i!=j),
                    'Bremen directed matrix contains an unreachable or invalid leg')
            require(any(rows[i][j]!=rows[j][i] for i in range(3) for j in range(i)),
                    'reference Bremen roads did not produce any directed asymmetry')
            require(runtime.matrix(germany,(ADDRESSES[0],DUPLICATE)).state=='ambiguous',
                    'real duplicate public address unexpectedly resolved')
            require(runtime.matrix(germany,(ADDRESSES[0],OUTSIDE)).state=='missing' and
                    runtime.matrix(germany,SYNTHETIC_PAIR).state=='missing','outside or foreign region address admitted')
            replacement=runtime.activate(*synthetic)
            require(runtime.matrix(germany,ADDRESSES).state=='unavailable' and
                    runtime.matrix(prior,SYNTHETIC_PAIR).state=='unavailable' and
                    runtime.matrix(replacement,SYNTHETIC_PAIR).state=='complete','regional swap resurrected old handle')
            runtime.close()
            require(runtime.matrix(replacement,SYNTHETIC_PAIR).state=='unavailable' and not _listening(),
                    'stopped regional router yielded result')
        require(not _listening(),'owned process leaked')
    print('bremen_matrix='+ ';'.join(','.join(str(v) for v in row) for row in rows))
    print('bremen_checks=three_unique_ambiguity_outside_stale_swap_outage_cleanup_verified')


if __name__=='__main__':
    main()
