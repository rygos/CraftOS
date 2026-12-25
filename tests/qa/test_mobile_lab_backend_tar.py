"""Synthetic in-memory physical OCI outer-tar grammar fixtures only."""
import io
from pathlib import Path
import sys
import tarfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parent))
import mobile_lab_backend_build as validator


BLOB = "blobs/sha256/" + "a" * 64


def archive(items, form=tarfile.USTAR_FORMAT):
    buffer = io.BytesIO()
    with tarfile.open(fileobj=buffer, mode="w", format=form) as tar:
        for name, kind, value in items:
            info = tarfile.TarInfo(name)
            info.type = kind
            info.mode = 0o755 if kind == tarfile.DIRTYPE else 0o644
            if kind == tarfile.REGTYPE:
                info.size = len(value)
                tar.addfile(info, io.BytesIO(value))
            elif kind in (tarfile.SYMTYPE, tarfile.LNKTYPE):
                info.linkname = value
                tar.addfile(info)
            else:
                tar.addfile(info)
    return buffer.getvalue()


def standard():
    return archive([("blobs", tarfile.DIRTYPE, b""),
                    ("blobs/sha256", tarfile.DIRTYPE, b""),
                    ("index.json", tarfile.REGTYPE, b"{}"),
                    ("oci-layout", tarfile.REGTYPE, b"{}"),
                    (BLOB, tarfile.REGTYPE, b"synthetic")])


def parse(data):
    return validator.physical_tar(io.BytesIO(data), len(data))


class PhysicalTarTests(unittest.TestCase):
    def test_exact_ustar_oci_outer_members_and_logical_offsets(self):
        data = standard()
        actual = parse(data)
        with tarfile.open(fileobj=io.BytesIO(data), mode="r:") as tar:
            expected = {item.name: (item.isdir(), item.mode, item.size, item.offset, item.offset_data)
                        for item in tar}
        self.assertEqual(actual, expected)
        self.assertEqual(set(actual), {"blobs", "blobs/sha256", "index.json", "oci-layout", BLOB})

    def test_reject_longname_extension(self):
        with self.assertRaises(ValueError):
            parse(archive([("x" * 150, tarfile.REGTYPE, b"a")], tarfile.GNU_FORMAT))

    def test_reject_longlink_extension_and_physical_link(self):
        for kind, form, value in ((tarfile.SYMTYPE, tarfile.GNU_FORMAT, "x" * 150),
                                  (tarfile.LNKTYPE, tarfile.GNU_FORMAT, "x" * 150),
                                  (tarfile.SYMTYPE, tarfile.USTAR_FORMAT, "oci-layout"),
                                  (tarfile.LNKTYPE, tarfile.USTAR_FORMAT, "oci-layout")):
            with self.subTest(kind=kind, form=form), self.assertRaises(ValueError):
                parse(archive([("index.json", kind, value)], form))

    def test_reject_pax_extension(self):
        buffer = io.BytesIO()
        with tarfile.open(fileobj=buffer, mode="w", format=tarfile.PAX_FORMAT) as tar:
            entry = tarfile.TarInfo("index.json")
            entry.pax_headers = {"comment": "extension"}
            entry.size = 2
            tar.addfile(entry, io.BytesIO(b"{}"))
        with self.assertRaises(ValueError):
            parse(buffer.getvalue())

    def test_reject_trailing_nonzero_and_hidden_archive(self):
        data = bytearray(standard())
        data[-1] = 1
        for value in (bytes(data), standard() + standard(), standard() + b"x"):
            with self.subTest(size=len(value)), self.assertRaises(ValueError):
                parse(value)

    def test_reject_duplicate_alias_or_traversal(self):
        for items in (
                [("index.json", tarfile.REGTYPE, b"a"), ("index.json", tarfile.REGTYPE, b"b")],
                [("blobs", tarfile.DIRTYPE, b""), ("blobs/", tarfile.DIRTYPE, b"")],
                [("../index.json", tarfile.REGTYPE, b"a")],
                [("./index.json", tarfile.REGTYPE, b"a")],
                [("/index.json", tarfile.REGTYPE, b"a")],
                [("blobs/sha256/../index.json", tarfile.REGTYPE, b"a")]):
            with self.subTest(items=items), self.assertRaises(ValueError):
                parse(archive(items))

    def test_reject_bad_checksum(self):
        data = bytearray(standard())
        data[148] = ord("9")
        with self.assertRaises(ValueError):
            parse(bytes(data))

    def test_reject_nonzero_data_padding(self):
        data = bytearray(archive([("index.json", tarfile.REGTYPE, b"a")]))
        data[513] = 1
        with self.assertRaises(ValueError):
            parse(bytes(data))

    def test_reject_missing_second_zero_block_or_excess_padding(self):
        data = archive([("index.json", tarfile.REGTYPE, b"a")])
        for value in (data[:1536], data + b"\0" * 10240):
            with self.subTest(size=len(value)), self.assertRaises(ValueError):
                parse(value)


if __name__ == "__main__":
    unittest.main()
