"""Run from the repository root with the pinned SDK on PATH:

    python3 tests/architecture/compiled_dotnet_boundaries.py -v

The tests build temporary copies of the production projects using locked restore,
then invoke the real architecture gate without running the compiled product code.
Set CRAFTOS_ARCHITECTURE_OFFLINE_FEED to a local NuGet source to disable network
restore and NuGet audit for these temporary builds only. NUGET_PACKAGES is honored.
"""

import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

from check_dotnet_boundaries import MIGRATOR, PERSISTENCE, TIME_TRACKING_STORE, WEB


ROOT = Path(__file__).resolve().parents[2]
GATE = Path(__file__).with_name("check_dotnet_boundaries.py").resolve()


class CompiledBoundaryTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory(prefix="craftos-architecture-regression-")
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        for path in ("global.json", "Directory.Build.props"):
            shutil.copyfile(ROOT / path, self.root / path)
        shutil.copytree(ROOT / "src", self.root / "src", ignore=shutil.ignore_patterns("bin", "obj"))
        self.environment = {**os.environ, "DOTNET_NOLOGO": "1", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}

    def write_source(self, project, source):
        (self.root / Path(project).parent / "ArchitectureProbe.cs").write_text(source, encoding="utf-8")

    def run_command(self, *command):
        return subprocess.run(command, cwd=self.root, env=self.environment,
                              capture_output=True, text=True, encoding="utf-8", timeout=120)

    def build_and_check(self):
        restore = ["-p:RestoreLockedMode=true"]
        if feed := self.environment.get("CRAFTOS_ARCHITECTURE_OFFLINE_FEED"):
            restore += [f"-p:RestoreSources={Path(feed).resolve()}", "-p:NuGetAudit=false"]
        # TimeTracking (including its domain) is deliberately not a dependency of either host.
        for project in (WEB, MIGRATOR, TIME_TRACKING_STORE):
            build = self.run_command("dotnet", "build", project, "--configuration", "Release", *restore)
            self.assertEqual(build.returncode, 0, build.stdout + build.stderr)
        return self.run_command(sys.executable, str(GATE), "--root", str(self.root))

    def assert_rejected(self, reason):
        check = self.build_and_check()
        self.assertEqual(check.returncode, 1, check.stdout + check.stderr)
        self.assertIn(f"{WEB}: {reason}", check.stderr)

    def test_accepts_unmodified_production_assemblies(self):
        check = self.build_and_check()
        self.assertEqual(check.returncode, 0, check.stdout + check.stderr)
        self.assertIn(".NET architecture OK", check.stdout)

    def test_rejects_migration_inherited_from_allowed_persistence_assembly(self):
        self.write_source(PERSISTENCE, """
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace CraftOS.ArchitectureProbes;
            public static class MigrationFamily
            {
                public abstract class Base<T> : Migration
                {
                    protected override void Up(MigrationBuilder builder) { }
                }
            }
        """)
        self.write_source(WEB, """
            using CraftOS.ArchitectureProbes;

            internal abstract class WebMigrationBase : MigrationFamily.Base<int> { }
            internal sealed class WebMigration : WebMigrationBase { }
        """)
        self.assert_rejected("must not own EF database types: Migration")

    def test_rejects_schema_operations_on_relational_database_creator(self):
        self.write_source(WEB, """
            using Microsoft.EntityFrameworkCore.Storage;

            internal static class SchemaProbe
            {
                public static async Task ChangeSchema(RelationalDatabaseCreator creator)
                {
                    creator.CreateTables();
                    await creator.CreateTablesAsync();
                    creator.EnsureDeleted();
                    await creator.EnsureCreatedAsync();
                }
            }
        """)
        self.assert_rejected("forbidden EF schema operations: CreateTables, CreateTablesAsync, "
                             "EnsureCreatedAsync, EnsureDeleted")

    def test_rejects_schema_operations_on_npgsql_database_creator(self):
        self.write_source(WEB, """
            #pragma warning disable EF1001 // Exercise the concrete provider creator deliberately.
            using Npgsql.EntityFrameworkCore.PostgreSQL.Storage.Internal;

            internal static class SchemaProbe
            {
                public static void ChangeSchema(NpgsqlDatabaseCreator creator) => creator.CreateTables();
            }
        """)
        self.assert_rejected("forbidden EF schema operations: CreateTables")


if __name__ == "__main__":
    unittest.main()
