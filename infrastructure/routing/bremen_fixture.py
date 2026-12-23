"""Derive a small-address QA index and whole-state road graph input from public Bremen OSM.

Developer-only offline tool using the independently pinned PyOsmium 4.4.0
wheel. No data downloads, customer records, or external geocoding in this tool.
"""
from hashlib import sha256
import json
from pathlib import Path
import sys

# Source: https://download.geofabrik.de/europe/germany/bremen/bremen-260101.osm.pbf
SOURCE_SHA = 'f53e7d31150ddb34a6464282ec58422c1dd8f16a7f69f7dee060d44a8fac9b51'
SOURCE_SIZE = 20804576
PROFILE = 'bremen-public-2026-01'
BOUNDS = {'west': 8.70, 'south': 53.00, 'east': 8.98, 'north': 53.18}
# Exact public institution nodes in the dated extract; no private/home address
# data and no names, phones, contact information or user metadata in the index.
PUBLIC = {
    416473077: ('28217','Bremen','Am Speicher XI','1'),           # Hafenmuseum
    2528100306: ('28195','Bremen','Faulenstraße','69'),           # VHS Bamberger-Haus
    2362568231: ('28215','Bremen','Findorffstraße','22-24'),      # Rundfunkmuseum
    250800951: ('28195','Bremen','Am Wall','201'),                # Zentralbibliothek
    1848675938: ('28195','Bremen','Am Wall','201'),               # Deutsches Tanzfilminstitut (ambiguous)
}
ADDRESS_TAGS = ('addr:postcode','addr:city','addr:street','addr:housenumber')
# Keep transport tags used by car routing, incl. access/conditional variants,
# without unrelated names, address/contact or freeform notes. Way name/ref
# are public road identifiers used by the router's waypoint response.
TRANSPORT = frozenset('''highway route service junction oneway access vehicle motor_vehicle motorcar
    motorroad motorbus maxspeed minspeed maxwidth maxheight maxlength maxweight maxaxleload width
    lanes turn change destination ref name network traffic_signals traffic_calming barrier crossing
    ford bridleway surface smoothness tracktype bridge tunnel layer area toll duration interval
    impassable construction proposed railway public_transport route_master cycleway busway
    bicycle foot hgv goods psv bus taxi hazmat hov shoulder priority_road direction passing_places
    incline embankment cutting lit winter_service location opening_hours fee parking parking:lane
    restriction except'''.split())
MAX_NODES = 2_000_000
MAX_WAYS = 250_000


def require(condition, label):
    if not condition:
        raise ValueError(label)


def digest(path):
    value = sha256()
    with path.open('rb') as stream:
        while data := stream.read(1024*1024):
            value.update(data)
    return value.hexdigest()


def is_road(tags):
    return bool(tags.get('highway')) or tags.get('route') == 'ferry'


def transport_tags(tags, *, way=False):
    result = {}
    for key, value in tags:
        # Suffixes retain direction/vehicle/conditional information, not an
        # arbitrary tag namespace. No names on ordinary road nodes.
        root = key.split(':',1)[0]
        if root in TRANSPORT and (way or root not in ('name','ref','destination')):
            result[key] = value
    return dict(sorted(result.items()))


def address_row(node, expected):
    values = tuple(node.tags.get(k) for k in ADDRESS_TAGS)
    require(values == expected and node.location.valid(), 'public fixture address changed')
    lon, lat = round(node.location.lon,7), round(node.location.lat,7)
    require(BOUNDS['west'] <= lon <= BOUNDS['east'] and BOUNDS['south'] <= lat <= BOUNDS['north'],
            'public fixture outside admitted index bounds')
    return dict(zip(('postcode','city','street','house_number'),values),longitude=lon,latitude=lat)


def derive(source, destination):
    require(source.stat().st_size == SOURCE_SIZE and digest(source) == SOURCE_SHA, 'public source digest mismatch')
    import osmium
    from osmium.osm import mutable
    destination.mkdir()  # Never overwrite an existing operator package.
    needed = set(PUBLIC)
    selected = set()
    # Use the whole state extract, not an artificial city clipping rectangle.
    for way in osmium.FileProcessor(source, osmium.osm.WAY):
        if is_road(way.tags):
            selected.add(way.id)
            needed.update(n.ref for n in way.nodes)
            require(len(needed) <= MAX_NODES and len(selected) <= MAX_WAYS, 'bounded source graph exceeded')
    require(bool(selected), 'no road ways')
    target = destination/'region.osm.pbf'
    header = osmium.io.Header()
    header.set('generator','CraftOS public Bremen road fixture')
    file = osmium.io.File(str(target), 'pbf,add_metadata=false,pbf_compression=none')
    present = set()
    relations = 0
    with osmium.SimpleWriter(file, header=header) as writer:
        for item in osmium.FileProcessor(source):
            # Never include unrelated standalone objects or any residential address tags.
            if item.is_node() and item.id in needed:
                require(item.location.valid(), 'invalid road node')
                tags = transport_tags(item.tags)
                if item.id in PUBLIC:
                    address_row(item,PUBLIC[item.id])
                    tags.update({k:v for k,v in zip(ADDRESS_TAGS,PUBLIC[item.id])})
                writer.add_node(mutable.Node(id=item.id, location=(item.location.lon,item.location.lat), tags=dict(sorted(tags.items()))))
                present.add(item.id)
            elif item.is_way() and item.id in selected:
                writer.add_way(mutable.Way(id=item.id, nodes=[n.ref for n in item.nodes], tags=transport_tags(item.tags,way=True)))
            elif item.is_relation() and item.tags.get('type') == 'restriction' and all(
                    (m.type == 'w' and m.ref in selected) or (m.type == 'n' and m.ref in needed) for m in item.members):
                tags = {k:v for k,v in item.tags if k in ('type','except') or k=='restriction' or k.startswith('restriction:')}
                writer.add_relation(mutable.Relation(id=item.id,members=[(m.type,m.ref,m.role) for m in item.members],tags=dict(sorted(tags.items()))))
                relations += 1
    require(present == needed, 'source has incomplete way-node references')
    # Build index strictly from the *same filtered bytes* passed to OSRM.
    rows = {}
    for node in osmium.FileProcessor(target,osmium.osm.NODE):
        tags = dict(node.tags)
        if any(k.startswith('addr:') for k in tags):
            require(node.id in PUBLIC and {k for k in tags if k.startswith('addr:')} == set(ADDRESS_TAGS),
                    'unadmitted address in filtered graph')
            rows[node.id] = address_row(node,PUBLIC[node.id])
    require(rows.keys() == PUBLIC.keys(), 'public index missing a fixture node')
    filtered = digest(target)
    index = destination/'addresses.json'
    index.write_text(json.dumps({'filtered_pbf_sha256':filtered,'addresses':[rows[k] for k in sorted(rows)]},
                                ensure_ascii=False,sort_keys=True,separators=(',',':'))+'\n',encoding='utf-8')
    print(f'bremen_fixture source_sha256={SOURCE_SHA} pbf_sha256={filtered} index_sha256={digest(index)}')
    print(f'bremen_fixture nodes={len(present)} ways={len(selected)} restrictions={relations} public_rows={len(rows)}')


if __name__ == '__main__':
    if len(sys.argv) != 3:
        raise SystemExit('Usage: bremen_fixture.py ARCHIVE.pbf NEW_OUTPUT_DIRECTORY')
    derive(Path(sys.argv[1]), Path(sys.argv[2]))
