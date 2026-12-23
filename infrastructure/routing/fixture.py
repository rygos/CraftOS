"""Rebuild only the public OSM fixture. No network. See docs/testing/P05-11-OSRM.md."""

import gzip
import hashlib
from pathlib import Path
import sys
from xml.sax.saxutils import quoteattr

import osmium


SOURCE = "2c0debd7676c0d0d80ec534251cb004a6797441d14512cb83d01fe1ad81363bf"
# Post office, fire station, museum, theatre and cinema. Last two share an address.
PLACES = {1704462960, 1866523017, 10672624925, 1871995867, 8185688354}
ROAD = {"motorway", "trunk", "primary", "secondary", "tertiary", "unclassified",
        "residential", "living_street", "service", "road", "motorway_link", "trunk_link",
        "primary_link", "secondary_link", "tertiary_link"}
ROAD_TAGS = {"highway", "access", "motor_vehicle", "motorcar", "vehicle", "oneway",
             "oneway:motor_vehicle", "junction", "maxspeed", "maxspeed:forward", "maxspeed:backward",
             "surface", "service", "toll", "barrier", "bridge", "tunnel", "area", "lanes"}
ADDRESS = {"addr:street", "addr:housenumber", "addr:postcode"}


def tags(item, keep):
    return "".join(f'<tag k="{k}" v={quoteattr(v)}/>' for k, v in sorted(item.tags) if k in keep)


def extract(path):
    if hashlib.sha256(path.read_bytes()).hexdigest() != SOURCE:
        raise ValueError("Expected Geofabrik monaco-260101.osm.pbf")
    ways = {}
    needed = set(PLACES)
    for way in osmium.FileProcessor(path, osmium.osm.WAY):
        if way.tags.get("highway") not in ROAD:
            continue
        needed.update(n.ref for n in way.nodes)
        refs = "".join(f'<nd ref="{n.ref}"/>' for n in way.nodes)
        ways[way.id] = f'<way id="{way.id}">{refs}{tags(way, ROAD_TAGS)}</way>'

    yield '<?xml version="1.0" encoding="UTF-8"?>'
    yield '<osm version="0.6" generator="CraftOS" attribution="© OpenStreetMap contributors" ' \
          'license="https://opendatacommons.org/licenses/odbl/1-0/">'
    for node in osmium.FileProcessor(path, osmium.osm.NODE):
        if node.id not in needed:
            continue
        fields = tags(node, ROAD_TAGS | ADDRESS if node.id in PLACES else ROAD_TAGS)
        yield (f'<node id="{node.id}" lat="{node.location.lat:.7f}" lon="{node.location.lon:.7f}">'
               f'{fields}</node>')
    yield from ways.values()
    for rel in osmium.FileProcessor(path, osmium.osm.RELATION):
        if rel.tags.get("type") != "restriction" or not all(
                (m.type == "w" and m.ref in ways) or (m.type == "n" and m.ref in needed) for m in rel.members):
            continue
        members = "".join(f'<member type="{"way" if m.type == "w" else "node"}" ref="{m.ref}" '
                          f'role={quoteattr(m.role)}/>' for m in rel.members)
        fields = tags(rel, {"type", "restriction", "restriction:motorcar", "except"})
        yield f'<relation id="{rel.id}">{members}{fields}</relation>'
    yield '</osm>'


if __name__ == "__main__":
    xml = ("\n".join(extract(Path(sys.argv[1]))) + "\n").encode()
    with Path(sys.argv[2]).open("xb") as target, gzip.GzipFile(
            filename="", fileobj=target, mode="wb", mtime=0) as out:
        out.write(xml)
    print("uncompressed SHA-256", hashlib.sha256(xml).hexdigest())
    if len(sys.argv) == 4:
        # Encode the very same filtered objects. No metadata or compression-library variability.
        header = osmium.io.Header()
        header.set("generator", "CraftOS")
        destination = osmium.io.File(sys.argv[3], "pbf,add_metadata=false,pbf_compression=none")
        with osmium.SimpleWriter(destination, header=header) as writer:
            for item in osmium.FileProcessor(Path(sys.argv[2])):
                writer.add(item)
        print("PBF SHA-256", hashlib.sha256(Path(sys.argv[3]).read_bytes()).hexdigest())
