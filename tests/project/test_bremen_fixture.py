"""Pure source-policy tests; verified actual public PBF and OSRM run are separate QA."""
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from infrastructure.routing.bremen_fixture import (PUBLIC, SOURCE_SIZE, SOURCE_SHA, BOUNDS,
    ADDRESS_TAGS, is_road, transport_tags, address_row, derive)


class BremenFixtureTests(unittest.TestCase):
    def test_exact_five_public_points_three_unique_and_one_real_duplicate(self):
        self.assertEqual(len(PUBLIC),5)
        keys=list(PUBLIC.values())
        self.assertEqual(len(set(keys)),4)
        self.assertEqual(keys.count(('28195','Bremen','Am Wall','201')),2)
        self.assertEqual(SOURCE_SIZE,20804576)
        self.assertEqual(len(SOURCE_SHA),64)
        self.assertEqual({key[1] for key in keys},{'Bremen'})

    def test_transport_scope_preserves_route_tags_not_other_address_contact_metadata(self):
        tags={'highway':'residential','name':'Public Road','access:conditional':'no @ (22:00-06:00)',
              'maxspeed:forward':'30','oneway':'yes','restriction:conditional':'no_left_turn @ (07:00-10:00)',
              'addr:housenumber':'private','contact:phone':'not retained','note':'not retained','source':'not retained'}
        way=transport_tags(tags.items(),way=True)
        self.assertEqual(set(way),{'highway','name','access:conditional','maxspeed:forward','oneway','restriction:conditional'})
        self.assertNotIn('name',transport_tags(tags.items()))
        self.assertTrue(is_road({'highway':'service'}))
        self.assertTrue(is_road({'route':'ferry'}))
        self.assertFalse(is_road({'building':'yes'}))

    def test_exact_index_row_rejects_changed_public_address_and_outside_point(self):
        expected=PUBLIC[416473077]
        point=SimpleNamespace(tags=dict(zip(ADDRESS_TAGS,expected)),location=SimpleNamespace(
            valid=lambda:True,lon=8.7712718,lat=53.0966555))
        row=address_row(point,expected)
        self.assertEqual(row['street'],'Am Speicher XI')
        point.location.lon=BOUNDS['east']+1
        with self.assertRaises(ValueError):
            address_row(point,expected)
        point.location.lon=8.7712718
        point.tags['addr:city']='Other'
        with self.assertRaises(ValueError):
            address_row(point,expected)

    def test_wrong_source_rejected_without_reader_or_output_creation(self):
        with TemporaryDirectory() as root:
            path=Path(root)/'wrong.pbf'
            path.write_bytes(b'wrong source')
            result=Path(root)/'new'
            with self.assertRaisesRegex(ValueError,'source digest mismatch'):
                derive(path,result)
            self.assertFalse(result.exists())
