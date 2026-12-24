import importlib.util
import os
from datetime import timedelta
from pathlib import Path
import tempfile
import ssl
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location(
    "mobile_lab_tls", Path(__file__).resolve().parents[2] /
    "infrastructure/mobile-lab/tls_identity.py")
tls = importlib.util.module_from_spec(spec)
spec.loader.exec_module(tls)

RUN = "1" * 32
OTHER = "2" * 32


class IdentityTests(unittest.TestCase):
    def test_exact_run_and_pins(self):
        one = tls.generate(RUN)
        two = tls.generate(RUN)
        tls.verify(RUN, one, tls.ca_digest(one[0]))
        self.assertNotEqual(tls.ca_digest(one[0]), tls.ca_digest(two[0]))
        self.assertEqual(tls.origin(RUN), "https://craftos-" + RUN + ".test:5443")
        for run, bundle, pin in (
                (OTHER, one, tls.ca_digest(one[0])),
                (RUN, one, tls.ca_digest(two[0])),
                (RUN, (one[0], two[1], two[2]), tls.ca_digest(one[0])),
                (RUN, (one[0], one[1], two[2]), tls.ca_digest(one[0])),
                (RUN, (one[0], one[1] + one[1], one[2]), tls.ca_digest(one[0])),
                (RUN, (one[0], one[1], b"x" * 8193), tls.ca_digest(one[0]))):
            with self.subTest(run=run):
                with self.assertRaises(tls.FixtureError):
                    tls.verify(run, bundle, pin)

    def test_expired_and_future(self):
        now = tls._now()
        for when in (now - timedelta(hours=1), now + timedelta(seconds=1)):
            with patch.object(tls, "_now", return_value=when):
                bundle = tls.generate(RUN)
            with patch.object(tls, "_now", return_value=now):
                with self.assertRaises(tls.FixtureError):
                    tls.verify(RUN, bundle, tls.ca_digest(bundle[0]))

    def test_actual_tls_handshake_without_network(self):
        def handshake(parent, trusted, host):
            server = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
            server.load_cert_chain(str(parent / RUN / "server.pem"),
                                   str(parent / RUN / "server-key.pem"))
            client = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
            client.load_verify_locations(cadata=trusted.decode("ascii"))
            incoming, outgoing = ssl.MemoryBIO(), ssl.MemoryBIO()
            server_in, server_out = ssl.MemoryBIO(), ssl.MemoryBIO()
            left = client.wrap_bio(incoming, outgoing, server_hostname=host)
            right = server.wrap_bio(server_in, server_out, server_side=True)
            complete = [False, False]
            for _ in range(20):
                for i, peer in enumerate((left, right)):
                    if not complete[i]:
                        try:
                            peer.do_handshake()
                            complete[i] = True
                        except ssl.SSLWantReadError:
                            pass
                server_in.write(outgoing.read())
                incoming.write(server_out.read())
                if all(complete):
                    return
            self.fail("TLS handshake did not finish")

        with tempfile.TemporaryDirectory() as parent:
            parent = Path(parent)
            pin = tls.write_fixture(parent, RUN)
            tls.verify_fixture(parent, RUN, pin)
            ca = (parent / RUN / "ca.pem").read_bytes()
            handshake(parent, ca, tls.hostname(RUN))
            for trusted, host in ((ca, tls.hostname(OTHER)),
                                  (tls.generate(OTHER)[0], tls.hostname(RUN))):
                with self.assertRaises(ssl.SSLCertVerificationError):
                    handshake(parent, trusted, host)

    def test_bad_identity(self):
        for run in ("../escape", "A" * 32, "a" * 31, "a" * 33,
                    "x" * 32, RUN + "\n"):
            with self.assertRaises(tls.FixtureError):
                tls.hostname(run)

    def test_fixture_files_and_reuse(self):
        with tempfile.TemporaryDirectory() as parent:
            pin = tls.write_fixture(parent, RUN)
            tls.verify_fixture(parent, RUN, pin)
            folder = Path(parent) / RUN
            self.assertEqual(folder.stat().st_mode & 0o777, 0o700)
            for name in tls.FILES:
                self.assertEqual((folder / name).stat().st_mode & 0o777, 0o600)
            with self.assertRaises(tls.FixtureError):
                tls.write_fixture(parent, RUN)
            tls.verify_fixture(parent, RUN, pin)
            (folder / "server-key.pem").chmod(0o644)
            with self.assertRaises(tls.FixtureError):
                tls.verify_fixture(parent, RUN, pin)
        self.assertFalse(Path(parent).exists())

    def test_link_or_foreign_layout_refused(self):
        with tempfile.TemporaryDirectory() as parent:
            directory = Path(parent)
            pin = tls.write_fixture(parent, RUN)
            folder = directory / RUN
            with self.assertRaises(tls.FixtureError):
                tls.write_fixture(parent, "../other")
            file = folder / "server.pem"
            alternate = directory / "other.pem"
            file.rename(alternate)
            file.symlink_to(alternate)
            with self.assertRaises(tls.FixtureError):
                tls.verify_fixture(parent, RUN, pin)
            self.assertTrue(alternate.is_file())
            alias = directory / "alias"
            alias.symlink_to(directory, target_is_directory=True)
            with self.assertRaises(tls.FixtureError):
                tls.write_fixture(alias, OTHER)
            self.assertFalse((directory / OTHER).exists())


if __name__ == "__main__":
    unittest.main()
