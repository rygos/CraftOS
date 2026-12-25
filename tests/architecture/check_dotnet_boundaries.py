#!/usr/bin/env python3
"""Check production architecture against evaluated MSBuild and PE metadata from a fresh .NET build."""

import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


API = "src/Api/CraftOS.Api.csproj"
PERSISTENCE = "src/Host/Persistence/CraftOS.Host.Persistence.csproj"
MIGRATOR = "src/Host/Migrator/CraftOS.Host.Migrator.csproj"
WEB = "src/Host/Web/CraftOS.Host.csproj"
CONTRACTS = "src/Modules/Tenancy/Contracts/CraftOS.Tenancy.Contracts.csproj"
TENANCY = "src/Modules/Tenancy/Infrastructure/CraftOS.Tenancy.csproj"
IDENTITY_CONTRACTS = "src/Modules/Identity/Contracts/CraftOS.Identity.Contracts.csproj"
IDENTITY = "src/Modules/Identity/Infrastructure/CraftOS.Identity.csproj"
CRM_CONTRACTS = "src/Modules/CRM/Contracts/CraftOS.CRM.Contracts.csproj"
CRM = "src/Modules/CRM/Infrastructure/CraftOS.CRM.csproj"
CONTEXT = "src/BuildingBlocks/Contracts/CraftOS.Context.csproj"
POSTGRES = "src/BuildingBlocks/Persistence/CraftOS.Postgres.csproj"
CATALOG_CONTRACTS = "src/Modules/Catalog/Contracts/CraftOS.Catalog.Contracts.csproj"
CATALOG = "src/Modules/Catalog/Infrastructure/CraftOS.Catalog.csproj"
DOCUMENTS_CONTRACTS = "src/Modules/Documents/Contracts/CraftOS.Documents.Contracts.csproj"
DOCUMENTS = "src/Modules/Documents/Infrastructure/CraftOS.Documents.csproj"
ASSETS_CONTRACTS = "src/Modules/AssetManagement/Contracts/CraftOS.AssetManagement.Contracts.csproj"
ASSETS = "src/Modules/AssetManagement/Infrastructure/CraftOS.AssetManagement.csproj"
PAYROLL_CONTRACTS = "src/Modules/Payroll/Contracts/CraftOS.Payroll.Contracts.csproj"
PAYROLL = "src/Modules/Payroll/Infrastructure/CraftOS.Payroll.csproj"
PROJECTS_CONTRACTS = "src/Modules/Projects/Contracts/CraftOS.Projects.Contracts.csproj"
PROJECTS = "src/Modules/Projects/Infrastructure/CraftOS.Projects.csproj"
COMMUNICATION_CONTRACTS = "src/Modules/Communication/Contracts/CraftOS.Communication.Contracts.csproj"
COMMUNICATION = "src/Modules/Communication/Infrastructure/CraftOS.Communication.csproj"
PORTAL_CONTRACTS = "src/Modules/CustomerPortal/Contracts/CraftOS.CustomerPortal.Contracts.csproj"
PORTAL = "src/Modules/CustomerPortal/Infrastructure/CraftOS.CustomerPortal.csproj"
BILLING_CONTRACTS = "src/Modules/Billing/Contracts/CraftOS.Billing.Contracts.csproj"
HUMAN_RESOURCES_CONTRACTS = "src/Modules/HumanResources/Contracts/CraftOS.HumanResources.Contracts.csproj"
HUMAN_RESOURCES = "src/Modules/HumanResources/Infrastructure/CraftOS.HumanResources.csproj"
SCHEDULING_CONTRACTS = "src/Modules/Scheduling/Contracts/CraftOS.Scheduling.Contracts.csproj"
SCHEDULING = "src/Modules/Scheduling/Infrastructure/CraftOS.Scheduling.csproj"
INVENTORY_CONTRACTS = "src/Modules/Inventory/Contracts/CraftOS.Inventory.Contracts.csproj"
PURCHASING_CONTRACTS = "src/Modules/Purchasing/Contracts/CraftOS.Purchasing.Contracts.csproj"
BILLING_STORE = "src/Modules/Billing/Infrastructure/CraftOS.Billing.Infrastructure.csproj"
INVENTORY_STORE = "src/Modules/Inventory/Infrastructure/CraftOS.Inventory.Infrastructure.csproj"
PURCHASING_STORE = "src/Modules/Purchasing/Infrastructure/CraftOS.Purchasing.Infrastructure.csproj"
BILLING = "src/Modules/Billing/Application/CraftOS.Billing.csproj"
INVENTORY = "src/Modules/Inventory/Application/CraftOS.Inventory.csproj"
PURCHASING = "src/Modules/Purchasing/Application/CraftOS.Purchasing.csproj"
SALES_CONTRACTS = "src/Modules/Sales/Contracts/CraftOS.Sales.Contracts.csproj"
SALES_STORE = "src/Modules/Sales/Infrastructure/CraftOS.Sales.Infrastructure.csproj"
SALES = "src/Modules/Sales/Application/CraftOS.Sales.csproj"
FIELD_SERVICE = "src/Modules/FieldService/Application/CraftOS.FieldService.csproj"
INTEGRATIONS = "src/Integrations/Tabular/CraftOS.Integrations.csproj"
AUTOMATION = "src/Modules/Automation/Domain/CraftOS.Automation.csproj"
LICENSING = "src/Modules/Licensing/Domain/CraftOS.Licensing.csproj"
QUALITY = "src/Modules/Quality/Domain/CraftOS.Quality.csproj"
REPORTING = "src/Modules/Reporting/Domain/CraftOS.Reporting.csproj"
TIME_TRACKING_CONTRACTS = "src/Modules/TimeTracking/Contracts/CraftOS.TimeTracking.Contracts.csproj"
TIME_TRACKING = "src/Modules/TimeTracking/Domain/CraftOS.TimeTracking.csproj"
TIME_TRACKING_STORE = "src/Modules/TimeTracking/Infrastructure/CraftOS.TimeTracking.Infrastructure.csproj"

# A new production project needs an explicit policy, not just a solution entry.
PROJECT_EDGES = {
    API: {TIME_TRACKING_CONTRACTS, SCHEDULING_CONTRACTS, HUMAN_RESOURCES_CONTRACTS, INVENTORY_CONTRACTS, PURCHASING_CONTRACTS, BILLING_CONTRACTS, SALES_CONTRACTS, CONTRACTS, IDENTITY_CONTRACTS, CRM_CONTRACTS, PROJECTS_CONTRACTS, COMMUNICATION_CONTRACTS, PORTAL_CONTRACTS, CATALOG_CONTRACTS, DOCUMENTS_CONTRACTS, ASSETS_CONTRACTS},
    CONTRACTS: set(),
    TENANCY: {CONTRACTS},
    IDENTITY_CONTRACTS: set(),
    IDENTITY: {IDENTITY_CONTRACTS},
    CRM_CONTRACTS: set(),
    CRM: {CRM_CONTRACTS},
    CONTEXT: set(), POSTGRES: {CONTEXT},
    CATALOG: {CATALOG_CONTRACTS, CONTEXT, POSTGRES}, CATALOG_CONTRACTS: set(),
    DOCUMENTS: {DOCUMENTS_CONTRACTS, CONTEXT, POSTGRES}, DOCUMENTS_CONTRACTS: set(),
    ASSETS: {ASSETS_CONTRACTS, CONTEXT, POSTGRES, CRM_CONTRACTS}, ASSETS_CONTRACTS: set(),
    PAYROLL: {PAYROLL_CONTRACTS, CONTEXT, POSTGRES}, PAYROLL_CONTRACTS: set(),
    PROJECTS: {PROJECTS_CONTRACTS, CRM_CONTRACTS, SALES_CONTRACTS, CONTEXT, POSTGRES}, PROJECTS_CONTRACTS: set(),
    COMMUNICATION: {COMMUNICATION_CONTRACTS, CRM_CONTRACTS}, COMMUNICATION_CONTRACTS: set(),
    PORTAL: {PORTAL_CONTRACTS, CRM_CONTRACTS, PROJECTS_CONTRACTS}, PORTAL_CONTRACTS: set(),
    HUMAN_RESOURCES_CONTRACTS: set(),
    HUMAN_RESOURCES: {HUMAN_RESOURCES_CONTRACTS, CONTEXT, POSTGRES},
    SCHEDULING_CONTRACTS: set(),
    SCHEDULING: {SCHEDULING_CONTRACTS, CONTEXT, POSTGRES, HUMAN_RESOURCES_CONTRACTS, CRM_CONTRACTS},
    INVENTORY_CONTRACTS: set(),
    INVENTORY: {INVENTORY_CONTRACTS, CATALOG_CONTRACTS, CONTEXT},
    INVENTORY_STORE: {INVENTORY_CONTRACTS, INVENTORY, CONTEXT, POSTGRES},
    PURCHASING_CONTRACTS: set(),
    PURCHASING: {PURCHASING_CONTRACTS, INVENTORY_CONTRACTS, CATALOG_CONTRACTS, PROJECTS_CONTRACTS, CONTEXT},
    PURCHASING_STORE: {PURCHASING_CONTRACTS, PURCHASING, CONTEXT, POSTGRES},
    BILLING_CONTRACTS: set(),
    BILLING: {BILLING_CONTRACTS, CRM_CONTRACTS, PROJECTS_CONTRACTS, CONTEXT},
    BILLING_STORE: {BILLING_CONTRACTS, BILLING, CONTEXT, POSTGRES},
    SALES: {DOCUMENTS_CONTRACTS, CRM_CONTRACTS, CATALOG_CONTRACTS, SALES_CONTRACTS, CONTEXT},
    SALES_CONTRACTS: set(),
    SALES_STORE: {SALES_CONTRACTS, SALES, CONTEXT, POSTGRES},
    FIELD_SERVICE: {CRM_CONTRACTS},
    INTEGRATIONS: set(),
    AUTOMATION: set(),
    LICENSING: set(),
    QUALITY: set(),
    REPORTING: set(),
    TIME_TRACKING_CONTRACTS: set(),
    TIME_TRACKING: set(),
    TIME_TRACKING_STORE: {TIME_TRACKING, TIME_TRACKING_CONTRACTS, HUMAN_RESOURCES_CONTRACTS, CONTEXT, POSTGRES},
    PERSISTENCE: set(),
    MIGRATOR: {PAYROLL, TIME_TRACKING_STORE, SCHEDULING, HUMAN_RESOURCES, INVENTORY_STORE, PURCHASING_STORE, BILLING_STORE, SALES_STORE, PERSISTENCE, TENANCY, IDENTITY, CRM, PROJECTS, COMMUNICATION, PORTAL, CATALOG, DOCUMENTS, ASSETS},
    WEB: {API, PAYROLL, PAYROLL_CONTRACTS, TIME_TRACKING_STORE, TIME_TRACKING_CONTRACTS, SCHEDULING, SCHEDULING_CONTRACTS, HUMAN_RESOURCES, HUMAN_RESOURCES_CONTRACTS, INVENTORY, INVENTORY_CONTRACTS, INVENTORY_STORE, PURCHASING, PURCHASING_CONTRACTS, PURCHASING_STORE, BILLING, BILLING_CONTRACTS, BILLING_STORE, SALES_CONTRACTS, SALES_STORE, INTEGRATIONS, PERSISTENCE, CONTRACTS, TENANCY, IDENTITY_CONTRACTS, IDENTITY, AUTOMATION, LICENSING, CRM, CRM_CONTRACTS, SALES, FIELD_SERVICE, PROJECTS, COMMUNICATION, PORTAL, PROJECTS_CONTRACTS, COMMUNICATION_CONTRACTS, PORTAL_CONTRACTS, CONTEXT, CATALOG, DOCUMENTS, ASSETS, CATALOG_CONTRACTS, DOCUMENTS_CONTRACTS, ASSETS_CONTRACTS},
}
ASSEMBLY_NAMES = {project: Path(project).stem for project in PROJECT_EDGES}
DATABASE_TYPES = {"DbContext", "Migration", "ModelSnapshot"}
MIGRATION_OPERATIONS = {"Migrate", "MigrateAsync"}
DB_DEPENDENCIES = (
    "microsoft.entityframeworkcore", "npgsql", "system.data", "microsoft.data.sqlclient", "microsoft.data.sqlite",
    "dapper",
)


class BoundaryError(Exception):
    """A violation or unavailable/inconsistent architecture evidence."""


def verify_project_inventory(projects):
    actual = set(projects)
    unknown = actual - PROJECT_EDGES.keys()
    missing = PROJECT_EDGES.keys() - actual
    if unknown:
        raise BoundaryError(f"unclassified production project: {', '.join(sorted(unknown))}")
    if missing:
        raise BoundaryError(f"missing production project: {', '.join(sorted(missing))}")


def verify_edges(owner, actual, expected, kind):
    forbidden = actual - expected
    missing = expected - actual
    if forbidden:
        raise BoundaryError(f"{owner}: forbidden {kind}: {', '.join(sorted(forbidden))}")
    if missing:
        raise BoundaryError(f"{owner}: missing {kind}: {', '.join(sorted(missing))}")


def verify_project_graph(graph):
    verify_project_inventory(graph)
    for project, expected in PROJECT_EDGES.items():
        verify_edges(project, graph[project], expected, "ProjectReference")


def verify_db_free(project, references, kind):
    forbidden = {
        name for name in references
        if any(name.casefold() == prefix or name.casefold().startswith(prefix + ".") for prefix in DB_DEPENDENCIES)
    }
    if forbidden:
        raise BoundaryError(f"{project}: database {kind} is forbidden: {', '.join(sorted(forbidden))}")


def read_names(project, report, field):
    values = report.get(field)
    if not isinstance(values, list) or not all(isinstance(value, str) and value.strip() for value in values):
        raise BoundaryError(f"{project}: invalid assembly evidence for {field}")
    return set(values)


def verify_assemblies(reports):
    verify_project_inventory(reports)
    for project, expected_name in ASSEMBLY_NAMES.items():
        report = reports[project]
        if not isinstance(report, dict):
            raise BoundaryError(f"{project}: invalid assembly evidence")
        if report.get("name") != expected_name:
            raise BoundaryError(f"{project}: expected assembly identity {expected_name}, got {report.get('name')!r}")

        references = read_names(project, report, "references")
        craftos = {name.casefold() for name in references if name.casefold().split(".")[0] == "craftos"}
        expected = {ASSEMBLY_NAMES[dependency].casefold() for dependency in PROJECT_EDGES[project]}
        verify_edges(project, craftos, expected, "AssemblyRef")
        if project in (API, PAYROLL_CONTRACTS, SCHEDULING_CONTRACTS, HUMAN_RESOURCES_CONTRACTS, INVENTORY_CONTRACTS, INVENTORY, PURCHASING_CONTRACTS, PURCHASING, BILLING_CONTRACTS, BILLING, CONTRACTS, IDENTITY_CONTRACTS, CRM_CONTRACTS, PROJECTS_CONTRACTS, COMMUNICATION_CONTRACTS, PORTAL_CONTRACTS, CONTEXT, CATALOG_CONTRACTS, DOCUMENTS_CONTRACTS, ASSETS_CONTRACTS, AUTOMATION, LICENSING, QUALITY, REPORTING, TIME_TRACKING, TIME_TRACKING_CONTRACTS, INTEGRATIONS, SALES_CONTRACTS, SALES, FIELD_SERVICE):
            verify_db_free(project, references, "AssemblyRef")

        types = read_names(project, report, "databaseTypes")
        if project in (PAYROLL, HUMAN_RESOURCES, SCHEDULING, TIME_TRACKING_STORE, INVENTORY_STORE, PURCHASING_STORE, BILLING_STORE, SALES_STORE, PERSISTENCE, TENANCY, IDENTITY, CRM, PROJECTS, COMMUNICATION, PORTAL, CATALOG, DOCUMENTS, ASSETS):
            verify_edges(project, types, DATABASE_TYPES, "EF database types")
        elif types:
            raise BoundaryError(f"{project}: must not own EF database types: {', '.join(sorted(types))}")

        operations = read_names(project, report, "schemaOperations")
        allowed = MIGRATION_OPERATIONS if project == MIGRATOR else set()
        forbidden = operations - allowed
        if forbidden:
            raise BoundaryError(f"{project}: forbidden EF schema operations: {', '.join(sorted(forbidden))}")
        if project == MIGRATOR and not operations:
            raise BoundaryError(f"{project}: missing EF migration operation")


def discover_projects(root):
    def raise_error(error):
        raise error

    projects = set()
    if (root / "src").is_dir():
        for directory, children, files in os.walk(root / "src", onerror=raise_error):
            children[:] = [child for child in children if child not in {"bin", "obj"}]
            for filename in files:
                path = Path(directory) / filename
                if path.suffix.casefold() in {".csproj", ".fsproj", ".vbproj"}:
                    projects.add(path.relative_to(root).as_posix())
    verify_project_inventory(projects)
    return sorted(projects)


def run_json(root, description, *arguments):
    environment = {**os.environ, "DOTNET_NOLOGO": "1", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    result = subprocess.run(["dotnet", *arguments], cwd=root, env=environment,
                            capture_output=True, text=True, encoding="utf-8", timeout=120)
    if result.returncode:
        details = "\n".join(text.strip() for text in (result.stdout, result.stderr) if text.strip())
        raise BoundaryError(f"{description} failed (exit {result.returncode}):\n{details}")
    try:
        return json.loads(result.stdout)
    except ValueError as error:
        raise BoundaryError(f"{description}: invalid JSON evidence ({error})") from error


def evaluated_items(items, project, kind, field):
    records = items.get(kind)
    if not isinstance(records, list):
        raise BoundaryError(f"{project}: invalid MSBuild {kind} evidence")
    values = set()
    for record in records:
        value = record.get(field) if isinstance(record, dict) else None
        if not isinstance(value, str) or not value.strip():
            raise BoundaryError(f"{project}: invalid MSBuild {kind}.{field}")
        values.add(value)
    return values


def parse_evaluation(root, project, evaluation):
    properties = evaluation.get("Properties") if isinstance(evaluation, dict) else None
    items = evaluation.get("Items") if isinstance(evaluation, dict) else None
    if not isinstance(properties, dict) or not isinstance(items, dict):
        raise BoundaryError(f"{project}: missing evaluated MSBuild Properties or Items")
    if properties.get("AssemblyName") != ASSEMBLY_NAMES[project]:
        raise BoundaryError(f"{project}: unexpected MSBuild AssemblyName {properties.get('AssemblyName')!r}")
    if properties.get("TargetFramework") != "net10.0" or properties.get("TargetFrameworks") != "":
        raise BoundaryError(f"{project}: expected one target framework (net10.0)")

    references = set()
    for value in evaluated_items(items, project, "ProjectReference", "FullPath"):
        path = Path(value)
        if not path.is_absolute():
            raise BoundaryError(f"{project}: invalid MSBuild ProjectReference.FullPath {value!r}")
        path = path.resolve()
        references.add(path.relative_to(root).as_posix() if path.is_relative_to(root) else str(path))
    packages = evaluated_items(items, project, "PackageReference", "Identity")
    if project in (QUALITY, REPORTING) and packages:
        raise BoundaryError(f"{project}: forbidden PackageReference: {', '.join(sorted(packages))}")
    if project in (API, PAYROLL_CONTRACTS, SCHEDULING_CONTRACTS, HUMAN_RESOURCES_CONTRACTS, INVENTORY_CONTRACTS, INVENTORY, PURCHASING_CONTRACTS, PURCHASING, BILLING_CONTRACTS, BILLING, CONTRACTS, IDENTITY_CONTRACTS, CRM_CONTRACTS, PROJECTS_CONTRACTS, COMMUNICATION_CONTRACTS, PORTAL_CONTRACTS, CONTEXT, CATALOG_CONTRACTS, DOCUMENTS_CONTRACTS, ASSETS_CONTRACTS, AUTOMATION, LICENSING, QUALITY, REPORTING, TIME_TRACKING, TIME_TRACKING_CONTRACTS, INTEGRATIONS, SALES_CONTRACTS, SALES, FIELD_SERVICE):
        verify_db_free(project, packages, "PackageReference")

    value = properties.get("TargetPath")
    if not isinstance(value, str) or not Path(value).is_absolute() or Path(value).suffix != ".dll":
        raise BoundaryError(f"{project}: invalid MSBuild TargetPath {value!r}")
    return references, Path(value)


def check(root, configuration):
    graph, paths = {}, {}
    for project in discover_projects(root):
        evaluation = run_json(
            root, f"MSBuild evaluation of {project}", "msbuild", project, "-nologo",
            f"-property:Configuration={configuration}",
            "-getProperty:AssemblyName,TargetPath,TargetFramework,TargetFrameworks",
            "-getItem:ProjectReference,PackageReference",
        )
        graph[project], paths[project] = parse_evaluation(root, project, evaluation)
    verify_project_graph(graph)

    for project, path in paths.items():
        if not path.is_file():
            raise BoundaryError(f"{project}: missing built assembly {path}; build {configuration} first")

    reader = Path(__file__).resolve().with_name("ReadAssemblyMetadata.cs")
    with tempfile.TemporaryDirectory(prefix="craftos-architecture-") as directory:
        # Isolate the package-free reader from the repository's build imports/lock policy.
        program = Path(shutil.copyfile(reader, Path(directory) / reader.name))
        source = Path(directory) / "offline-feed"
        source.mkdir()
        reports = run_json(
            root, "PE metadata reader", "run", "--file", str(program), "--no-launch-profile",
            "-p:NuGetAudit=false", f"-p:RestoreSources={source}", "--", *(str(path) for path in paths.values()),
        )
    if not isinstance(reports, list) or len(reports) != len(paths):
        raise BoundaryError("PE metadata reader: missing or unexpected assembly reports")
    verify_assemblies(dict(zip(paths, reports, strict=True)))

    edges = sum(map(len, graph.values()))  # The verified internal AssemblyRef graph matches these edges.
    print(f".NET architecture OK ({configuration}): {len(graph)} projects, {edges} ProjectReference / AssemblyRef edges.")
    print("EF ownership: Host.Persistence, Scheduling, HumanResources, Payroll, TimeTracking, Tenancy, Identity, CRM, Billing, Inventory, Purchasing, Sales, Projects, Communication, CustomerPortal, Catalog, Documents and AssetManagement (DbContext, Migration, ModelSnapshot); schema migration: Migrator only.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2],
                        help="repository root (defaults to this checkout)")
    parser.add_argument("--configuration", choices=("Release", "Debug"), default="Release",
                        help="configuration of a fresh build (default: Release)")
    options = parser.parse_args()
    try:
        check(options.root.resolve(), options.configuration)
    except (BoundaryError, OSError, subprocess.SubprocessError) as error:
        print(f".NET architecture check failed: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
