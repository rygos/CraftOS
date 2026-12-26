"""Check Docker QA role-file handoff before a lifecycle. No engine or credentials."""
import base64
from pathlib import Path
import sys
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import installer_docker_db_lifecycle_qa as qa


class CreateObserved(Exception):
    """Stop at construction of the PostgreSQL command, before any start."""


class RoleFiles(unittest.TestCase):
    def setUp(self):
        # Keep DockerSite.prepare(), volume(), mount() and postgres() intact.
        # Replace certificate generation and every engine operation with inert data.
        guard = patch.object(qa.subprocess, "run", side_effect=AssertionError("unexpected process"))
        guard.start()
        self.addCleanup(guard.stop)
        diagnostic = patch.object(qa, "DIAG", qa.Diagnostic())
        diagnostic.start()
        self.addCleanup(diagnostic.stop)

        def fixture(site, path, backend, pg, uid, gid):
            site.prefix, site.net, site.token = "fixture", "private", "synthetic"
            site.label = "org.craftos.db-lifecycle-qa=" + site.token
            site.data, site.keys, site.volumes = "data", "keys", {}
            site.uid, site.gid, site.backend, site.pg = uid, gid, backend, pg
            for key in ("db_cert", "db_key", "hba", "admin", "runtime", "web_cert",
                        "web_key", "migration", "web_ca", "db_ca"):
                stream = Mock(spec=Path)
                stream.read_bytes.return_value = key.encode("ascii")
                setattr(site, key, stream)

        def inspect(kind, name):
            labels = {"org.craftos.db-lifecycle-qa": "synthetic"}
            if kind == "network":
                return dict(Name="private", Id="a" * 64, Internal=True, EnableIPv6=False,
                            Driver="bridge", Labels=labels)
            self.assertEqual(kind, "volume")
            return dict(Name=name, Driver="local", Scope="local", Labels=labels,
                        CreatedAt="fixture", Mountpoint="fixture")

        with patch.object(qa.q.Site, "__init__", fixture):
            self.site = qa.DockerSite(None, "backend", "postgres", 999, 999, Mock(spec=qa.Docker), "SOURCE")
        self.site.docker.inspect.side_effect = inspect
        self.site.e = lambda args, stage: b"a" * 64 if args[0] == "network" else args[-1].encode("ascii")
        self.site.create, self.site.remove, self.site.one_shot = Mock(), Mock(), Mock()

    def test_sealed_files_match_first_start_and_restart(self):
        self.site.prepare()
        seals = {call.args[0]: call for call in self.site.one_shot.call_args_list}
        self.assertEqual(set(seals), {"seal-data", "seal-keys", "seal-pg-secrets", "seal-pg-init",
                                      "seal-host-secrets", "seal-migrator-secrets", "seal-wrong-ca-secrets"})
        sealed = seals["seal-pg-secrets"]
        self.assertEqual([base64.b64decode(line, validate=True) for line in sealed.kwargs["data"].splitlines()],
                         [b"db_cert", b"db_key", b"hba"])
        self.site.create.side_effect = CreateObserved
        for fresh in (True, False):
            with self.subTest(fresh=fresh), self.assertRaises(CreateObserved):
                self.site.postgres(fresh)
            _, options, _, argv = self.site.create.call_args.args
            self.assertIn("type=volume,source=fixture-pg-secrets,target=/run/craftos/postgres,volume-nocopy,readonly",
                          options)
            self.assertEqual(any("fixture-pg-init" in arg for arg in options), fresh)
            for setting, name in (("ssl_cert_file", "server.crt"), ("ssl_key_file", "server.key"),
                                  ("hba_file", "pg-hba.conf")):
                self.assertIn(f"base64 --decode > /qa/{name};", sealed.args[3][-1])
                self.assertIn(f"{setting}=/run/craftos/postgres/{name}", argv)

    def test_original_filename_limit_is_unchanged(self):
        with self.assertRaisesRegex(qa.QaError, "fixed secret stream file"):
            self.site.volume("sample", "sample", (999, 999), "3777", "postgres",
                             "/run/postgresql", {"pg_hba.conf": b"fixture"})
        self.site.one_shot.assert_not_called()


if __name__ == "__main__":
    unittest.main()
