"""Generate two tiny, entirely synthetic PBF fixtures from one road model.

No real map input, network, OS data, timestamps or native dependency. The
encoding uses the public OSM PBF schema (non-dense nodes, uncompressed blobs):
https://github.com/openstreetmap/OSM-binary/tree/master/osmpbf
"""

import argparse
import hashlib
import json
from pathlib import Path
import struct

SCALE = 10_000_000  # 100 nanodegrees (default PBF granularity).
SEARCH = (0, 0, 200_000, 100_000)  # west, south, east, north; tighter than graph.
# Imaginary geometry at the equator, not a real map. Integers in SCALE units.
NODES = {
    1: (10_000, 20_000),
    2: (30_000, 20_000),
    3: (170_000, 20_000),
    4: (190_000, 20_000),
    5: (30_000, 80_000),
    6: (170_000, 80_000),
    7: (30_000, -20_000),
    8: (170_000, -20_000),
    9: (5_000, 20_000),
    10: (195_000, 20_000),
    11: (95_000, 10_000),
    12: (100_000, 10_000),
    13: (105_000, 10_000),
}
ADDRESSES = {
    1: ("00000", "Synthetikort", "Innenweg", "1"),
    4: ("00000", "Synthetikort", "Innenweg", "2"),
    7: ("00000", "Synthetikort", "Aussenweg", "1"),
}
INSIDE = (
    (101, (9, 1, 2), {"highway": "residential", "maxspeed": "30", "name": "QA approach A"}),
    (102, (3, 4, 10), {"highway": "residential", "maxspeed": "30", "name": "QA approach B"}),
    (103, (2, 5, 6, 3), {"highway": "residential", "maxspeed": "20"}),
    # An isolated mapped road to verify that two snaps alone do not prove reachability.
    (104, (11, 12, 13), {"highway": "residential", "maxspeed": "20", "name": "QA island"}),
)
OUTSIDE = (105, (2, 7, 8, 3), {"highway": "primary", "maxspeed": "90", "oneway": "yes"})


def inside(point):
    lon, lat = point
    west, south, east, north = SEARCH
    return west <= lon <= east and south <= lat <= north


def roads(covered):
    return (*INSIDE, OUTSIDE) if covered else INSIDE


def nodes_for(ways):
    return sorted({node for _, refs, _ in ways for node in refs})


def node_tags(node):
    address = ADDRESSES.get(node)
    if address is None:
        return {}
    return dict(zip(("addr:postcode", "addr:city", "addr:street", "addr:housenumber"), address))


def varint(number):
    if number < 0:
        raise ValueError("unsigned varint")
    result = bytearray()
    while number >= 128:
        result.append((number & 127) | 128)
        number >>= 7
    result.append(number)
    return bytes(result)


def zigzag(number):
    return 2 * number if number >= 0 else -2 * number - 1


def integer(field, number):
    return varint(field << 3) + varint(number)


def binary(field, data):
    return varint((field << 3) | 2) + varint(len(data)) + data


def packed(field, values):
    return binary(field, b"".join(varint(value) for value in values))


def frame(kind, value):
    blob = binary(1, value)
    header = binary(1, kind.encode("ascii")) + integer(3, len(blob))
    return struct.pack(">I", len(header)) + header + blob


def pbf(ways):
    nodes = nodes_for(ways)
    strings = sorted({text for tags in [*(node_tags(node) for node in nodes),
                                      *(tags for _, _, tags in ways)]
                      for item in tags.items() for text in item})
    strings = ["", *strings]
    ids = {text: i for i, text in enumerate(strings)}

    def tags_bytes(tags):
        if not tags:
            return b""
        pairs = sorted(tags.items())
        return packed(2, (ids[key] for key, _ in pairs)) + packed(3, (ids[value] for _, value in pairs))

    def node_bytes(node):
        lon, lat = NODES[node]
        return (integer(1, zigzag(node)) + tags_bytes(node_tags(node)) +
                integer(8, zigzag(lat)) + integer(9, zigzag(lon)))

    def way_bytes(way, refs, tags):
        return (integer(1, way) + tags_bytes(tags) +
                packed(8, (zigzag(ref - previous) for previous, ref in zip((0, *refs), refs))))

    table = b"".join(binary(1, value.encode("utf-8")) for value in strings)
    node_group = b"".join(binary(1, node_bytes(node)) for node in nodes)
    way_group = b"".join(binary(3, way_bytes(*way)) for way in ways)
    block = binary(1, table) + binary(2, node_group) + binary(2, way_group)
    header = binary(4, b"OsmSchema-V0.6") + binary(16, b"CraftOS synthetic proof")
    return frame("OSMHeader", header) + frame("OSMData", block)


def address_index(ways, pbf_digest):
    # The *same* node model supplies graph and lookup. A graph may contain roads
    # and even tagged addresses beyond the authorized address-search bounds.
    rows = []
    for node in nodes_for(ways):
        if node not in ADDRESSES or not inside(NODES[node]):
            continue
        postcode, city, street, house_number = ADDRESSES[node]
        lon, lat = NODES[node]
        rows.append({"postcode": postcode, "city": city, "street": street,
                     "house_number": house_number, "longitude": lon / SCALE, "latitude": lat / SCALE})
    return {"filtered_pbf_sha256": pbf_digest, "addresses": rows}


def fixture_files():
    files = {}
    for name, covered in (("covered", True), ("clipped", False)):
        ways = roads(covered)
        data = pbf(ways)
        files[f"{name}.osm.pbf"] = data
        index = address_index(ways, hashlib.sha256(data).hexdigest())
        files[f"{name}.addresses.json"] = (json.dumps(index, indent=2, sort_keys=True) + "\n").encode()
    checksums = "".join(f"{hashlib.sha256(data).hexdigest()}  {name}\n"
                        for name, data in sorted(files.items()))
    return files | {"SHA256SUMS": checksums.encode("ascii")}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    args.directory.mkdir(exist_ok=True)
    for name, data in fixture_files().items():
        # Never overwrite previously built evidence or another package.
        with (args.directory / name).open("xb") as output:
            output.write(data)


if __name__ == "__main__":
    main()
