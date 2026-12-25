"""SDK-free tests for the .NET architecture gate's policies and input validation."""

from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from check_dotnet_boundaries import (
    API,
    MIGRATOR,
    PERSISTENCE,
    WEB,
    BoundaryError,
    parse_evaluation,
    verify_assemblies,
    verify_project_graph,
)

CONTRACTS = 'src/Modules/Tenancy/Contracts/CraftOS.Tenancy.Contracts.csproj'
TENANCY = 'src/Modules/Tenancy/Infrastructure/CraftOS.Tenancy.csproj'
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


class ProjectGraphTests(unittest.TestCase):
    def setUp(self):
        self.graph = {API: {TIME_TRACKING_CONTRACTS, SCHEDULING_CONTRACTS, HUMAN_RESOURCES_CONTRACTS, INVENTORY_CONTRACTS, PURCHASING_CONTRACTS, BILLING_CONTRACTS, SALES_CONTRACTS, CONTRACTS, IDENTITY_CONTRACTS, CRM_CONTRACTS, PROJECTS_CONTRACTS, COMMUNICATION_CONTRACTS, PORTAL_CONTRACTS, CATALOG_CONTRACTS, DOCUMENTS_CONTRACTS, ASSETS_CONTRACTS}, PERSISTENCE: set(),
                      WEB: {API, PAYROLL, PAYROLL_CONTRACTS, TIME_TRACKING_STORE, TIME_TRACKING_CONTRACTS, SCHEDULING, SCHEDULING_CONTRACTS, HUMAN_RESOURCES, HUMAN_RESOURCES_CONTRACTS, INVENTORY, INVENTORY_CONTRACTS, INVENTORY_STORE, PURCHASING, PURCHASING_CONTRACTS, PURCHASING_STORE, BILLING, BILLING_CONTRACTS, BILLING_STORE, SALES_CONTRACTS, SALES_STORE, INTEGRATIONS, PERSISTENCE, TENANCY, CONTRACTS, IDENTITY, IDENTITY_CONTRACTS, AUTOMATION, LICENSING, CRM, CRM_CONTRACTS, SALES, FIELD_SERVICE, PROJECTS, COMMUNICATION, PORTAL, PROJECTS_CONTRACTS, COMMUNICATION_CONTRACTS, PORTAL_CONTRACTS, CONTEXT, CATALOG, DOCUMENTS, ASSETS, CATALOG_CONTRACTS, DOCUMENTS_CONTRACTS, ASSETS_CONTRACTS},
                      CRM: {CRM_CONTRACTS}, CRM_CONTRACTS: set(),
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
                      SALES: {DOCUMENTS_CONTRACTS, CRM_CONTRACTS, SALES_CONTRACTS, CATALOG_CONTRACTS, CONTEXT},
                      SALES_STORE: {SALES, SALES_CONTRACTS, CONTEXT, POSTGRES}, SALES_CONTRACTS: set(),
                      FIELD_SERVICE: {CRM_CONTRACTS},
                      INTEGRATIONS: set(), AUTOMATION: set(), LICENSING: set(),
                      QUALITY: set(), REPORTING: set(),
                      TIME_TRACKING_CONTRACTS: set(),
                      TIME_TRACKING: set(),
                      TIME_TRACKING_STORE: {TIME_TRACKING, TIME_TRACKING_CONTRACTS, HUMAN_RESOURCES_CONTRACTS, CONTEXT, POSTGRES},
                      MIGRATOR: {PAYROLL, TIME_TRACKING_STORE, SCHEDULING, HUMAN_RESOURCES, INVENTORY_STORE, PURCHASING_STORE, BILLING_STORE, SALES_STORE, PERSISTENCE, TENANCY, IDENTITY, CRM, PROJECTS, COMMUNICATION, PORTAL, CATALOG, DOCUMENTS, ASSETS}, TENANCY: {CONTRACTS}, CONTRACTS: set(),
                      IDENTITY: {IDENTITY_CONTRACTS}, IDENTITY_CONTRACTS: set()}

    def test_period_recipients_do_not_depend_on_time_tracking_or_each_other(self):
        for recipient, peer in ((PAYROLL, PROJECTS), (PROJECTS, PAYROLL)):
            for foreign in (TIME_TRACKING_STORE, TIME_TRACKING_CONTRACTS, peer):
                self.graph[recipient].add(foreign)
                with self.assertRaisesRegex(BoundaryError, r"forbidden ProjectReference"):
                    verify_project_graph(self.graph)
                self.graph[recipient].remove(foreign)

    def test_inventory_reads_only_catalog_through_contracts(self):
        for provider in (CATALOG, PURCHASING_CONTRACTS, PURCHASING_STORE, PROJECTS_CONTRACTS):
            self.graph[INVENTORY].add(provider)
            with self.assertRaisesRegex(BoundaryError, r"Inventory.*forbidden ProjectReference"):
                verify_project_graph(self.graph)
            self.graph[INVENTORY].remove(provider)

    def test_purchasing_reads_catalog_projects_and_inventory_through_contracts(self):
        for provider in (CATALOG, INVENTORY_STORE, CRM_CONTRACTS, BILLING_STORE, BILLING_CONTRACTS):
            self.graph[PURCHASING].add(provider)
            with self.assertRaisesRegex(BoundaryError, r"Purchasing.*forbidden ProjectReference"):
                verify_project_graph(self.graph)
            self.graph[PURCHASING].remove(provider)

    def test_billing_reads_only_the_public_customer_and_order_contracts(self):
        for provider in (CRM, PROJECTS, SALES, SALES_STORE):
            self.graph[BILLING].add(provider)
            with self.assertRaisesRegex(BoundaryError, r"Billing.*forbidden ProjectReference"):
                verify_project_graph(self.graph)
            self.graph[BILLING].remove(provider)

    def test_property_consumers_require_public_crm_contracts(self):
        for consumer in (SALES, FIELD_SERVICE):
            self.graph[consumer].add(CRM)
            with self.assertRaisesRegex(BoundaryError, r"forbidden ProjectReference.*CRM"):
                verify_project_graph(self.graph)
            self.graph[consumer].remove(CRM)

    def test_catalog_sources_and_shared_context_cannot_reference_sibling_storage(self):
        for consumer, owner in ((CATALOG, DOCUMENTS), (CATALOG, ASSETS), (ASSETS, CATALOG), (POSTGRES, CRM)):
            with self.subTest(consumer=consumer):
                self.graph[consumer].add(owner)
                with self.assertRaisesRegex(BoundaryError, r"forbidden ProjectReference"):
                    verify_project_graph(self.graph)
                self.graph[consumer].remove(owner)

    def test_activity_sources_only_use_contracts(self):
        for consumer, owner in ((PORTAL, PROJECTS), (PROJECTS, CRM), (PROJECTS, SALES),
                                (PROJECTS, SALES_STORE), (COMMUNICATION, CRM), (TIME_TRACKING_STORE, HUMAN_RESOURCES)):
            with self.subTest(consumer=consumer):
                self.graph[consumer].add(owner)
                with self.assertRaisesRegex(BoundaryError, r"forbidden ProjectReference"):
                    verify_project_graph(self.graph)
                self.graph[consumer].remove(owner)

    def test_crm_cannot_directly_read_other_modules(self):
        self.graph[CRM].add(TENANCY)
        with self.assertRaisesRegex(BoundaryError, r"CRM.*forbidden ProjectReference"):
            verify_project_graph(self.graph)

    def test_tenancy_cannot_bypass_host_to_read_users(self):
        self.graph[TENANCY].add(IDENTITY)
        with self.assertRaisesRegex(BoundaryError, r"Tenancy.*forbidden ProjectReference.*Identity"):
            verify_project_graph(self.graph)

    def test_domain_rules_have_no_module_dependencies(self):
        for module in (AUTOMATION, LICENSING, QUALITY, REPORTING, TIME_TRACKING, TIME_TRACKING_CONTRACTS):
            self.graph[module].add(TENANCY)
            with self.assertRaisesRegex(BoundaryError, r"forbidden ProjectReference.*Tenancy"):
                verify_project_graph(self.graph)
            self.graph[module].clear()

    def test_quality_and_reporting_have_no_production_consumers(self):
        for domain in (QUALITY, REPORTING):
            for consumer in (WEB, API, MIGRATOR, QUALITY, REPORTING):
                if consumer == domain:
                    continue
                with self.subTest(consumer=consumer, domain=domain):
                    self.graph[consumer].add(domain)
                    with self.assertRaisesRegex(BoundaryError, r"forbidden ProjectReference"):
                        verify_project_graph(self.graph)
                    self.graph[consumer].remove(domain)

    def test_api_cannot_use_tenancy_infrastructure(self):
        self.graph[API].add(TENANCY)
        with self.assertRaisesRegex(BoundaryError, r"Api.*forbidden ProjectReference.*Tenancy"):
            verify_project_graph(self.graph)

    def test_allows_only_declared_production_edges(self):
        verify_project_graph(self.graph)

    def test_rejects_api_to_persistence_edge(self):
        self.graph[API].add(PERSISTENCE)
        with self.assertRaisesRegex(BoundaryError, r"Api.*forbidden ProjectReference.*Persistence"):
            verify_project_graph(self.graph)

    def test_rejects_persistence_to_api_edge(self):
        self.graph[PERSISTENCE].add(API)
        with self.assertRaisesRegex(BoundaryError, r"Persistence.*forbidden ProjectReference.*Api"):
            verify_project_graph(self.graph)

    def test_rejects_missing_migrator_to_persistence_edge(self):
        self.graph[MIGRATOR].clear()
        with self.assertRaisesRegex(BoundaryError, r"Migrator.*missing ProjectReference.*Persistence"):
            verify_project_graph(self.graph)

    def test_rejects_new_project_without_policy_even_without_references(self):
        self.graph["src/Modules/Example/CraftOS.Example.csproj"] = set()
        with self.assertRaisesRegex(BoundaryError, r"unclassified production project: .*Example"):
            verify_project_graph(self.graph)


class AssemblyMetadataTests(unittest.TestCase):
    def setUp(self):
        self.reports = {
            API: self.report("CraftOS.Api", ["CraftOS.TimeTracking.Contracts", "CraftOS.Scheduling.Contracts", "CraftOS.HumanResources.Contracts", "CraftOS.Inventory.Contracts", "CraftOS.Purchasing.Contracts", "CraftOS.Billing.Contracts", "CraftOS.Sales.Contracts", "System.Runtime", "CraftOS.Tenancy.Contracts", "CraftOS.Identity.Contracts", "CraftOS.CRM.Contracts",
                "CraftOS.Projects.Contracts", "CraftOS.Communication.Contracts", "CraftOS.CustomerPortal.Contracts",
                "CraftOS.Catalog.Contracts", "CraftOS.Documents.Contracts", "CraftOS.AssetManagement.Contracts"]),
            CRM_CONTRACTS: self.report("CraftOS.CRM.Contracts"),
            CONTEXT: self.report("CraftOS.Context"),
            POSTGRES: self.report("CraftOS.Postgres", ["CraftOS.Context", "Microsoft.EntityFrameworkCore"]),
            HUMAN_RESOURCES_CONTRACTS: self.report("CraftOS.HumanResources.Contracts"),
            HUMAN_RESOURCES: self.report("CraftOS.HumanResources", ["CraftOS.HumanResources.Contracts", "CraftOS.Context", "CraftOS.Postgres",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            SCHEDULING_CONTRACTS: self.report("CraftOS.Scheduling.Contracts"),
            SCHEDULING: self.report("CraftOS.Scheduling", ["CraftOS.Scheduling.Contracts", "CraftOS.Context", "CraftOS.Postgres", "CraftOS.HumanResources.Contracts", "CraftOS.CRM.Contracts",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            CATALOG_CONTRACTS: self.report("CraftOS.Catalog.Contracts"),
            CATALOG: self.report("CraftOS.Catalog", ["CraftOS.Catalog.Contracts", "CraftOS.Context", "CraftOS.Postgres",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            DOCUMENTS_CONTRACTS: self.report("CraftOS.Documents.Contracts"),
            DOCUMENTS: self.report("CraftOS.Documents", ["CraftOS.Documents.Contracts", "CraftOS.Context", "CraftOS.Postgres",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            ASSETS_CONTRACTS: self.report("CraftOS.AssetManagement.Contracts"),
            ASSETS: self.report("CraftOS.AssetManagement", ["CraftOS.AssetManagement.Contracts", "CraftOS.Context", "CraftOS.Postgres", "CraftOS.CRM.Contracts",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            PAYROLL_CONTRACTS: self.report("CraftOS.Payroll.Contracts"),
            PAYROLL: self.report("CraftOS.Payroll", ["CraftOS.Payroll.Contracts", "CraftOS.Context", "CraftOS.Postgres",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            PROJECTS_CONTRACTS: self.report("CraftOS.Projects.Contracts"),
            PROJECTS: self.report("CraftOS.Projects", ["CraftOS.Context", "CraftOS.Postgres", "CraftOS.Projects.Contracts", "CraftOS.CRM.Contracts", "CraftOS.Sales.Contracts",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            COMMUNICATION_CONTRACTS: self.report("CraftOS.Communication.Contracts"),
            COMMUNICATION: self.report("CraftOS.Communication", ["CraftOS.Communication.Contracts", "CraftOS.CRM.Contracts",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            PORTAL_CONTRACTS: self.report("CraftOS.CustomerPortal.Contracts"),
            PORTAL: self.report("CraftOS.CustomerPortal", ["CraftOS.CustomerPortal.Contracts", "CraftOS.CRM.Contracts", "CraftOS.Projects.Contracts",
                                    "Microsoft.EntityFrameworkCore"], ["DbContext", "Migration", "ModelSnapshot"]),
            INVENTORY_CONTRACTS: self.report("CraftOS.Inventory.Contracts"),
            INVENTORY: self.report("CraftOS.Inventory", ["CraftOS.Inventory.Contracts", "CraftOS.Catalog.Contracts",
                                                         "CraftOS.Context"]),
            INVENTORY_STORE: self.report("CraftOS.Inventory.Infrastructure", ["CraftOS.Inventory",
                "CraftOS.Inventory.Contracts", "CraftOS.Context", "CraftOS.Postgres", "Microsoft.EntityFrameworkCore"],
                ["DbContext", "Migration", "ModelSnapshot"]),
            PURCHASING_CONTRACTS: self.report("CraftOS.Purchasing.Contracts"),
            PURCHASING: self.report("CraftOS.Purchasing", ["CraftOS.Purchasing.Contracts", "CraftOS.Inventory.Contracts", "CraftOS.Catalog.Contracts", "CraftOS.Projects.Contracts",
                                                         "CraftOS.Context"]),
            PURCHASING_STORE: self.report("CraftOS.Purchasing.Infrastructure", ["CraftOS.Purchasing",
                "CraftOS.Purchasing.Contracts", "CraftOS.Context", "CraftOS.Postgres", "Microsoft.EntityFrameworkCore"],
                ["DbContext", "Migration", "ModelSnapshot"]),
            BILLING_CONTRACTS: self.report("CraftOS.Billing.Contracts"),
            BILLING: self.report("CraftOS.Billing", ["CraftOS.Billing.Contracts", "CraftOS.CRM.Contracts",
                                                     "CraftOS.Projects.Contracts", "CraftOS.Context"]),
            BILLING_STORE: self.report("CraftOS.Billing.Infrastructure", ["CraftOS.Billing", "CraftOS.Billing.Contracts",
                                        "CraftOS.Context", "CraftOS.Postgres", "Microsoft.EntityFrameworkCore"],
                                       ["DbContext", "Migration", "ModelSnapshot"]),
            SALES: self.report("CraftOS.Sales", ["CraftOS.Documents.Contracts", "CraftOS.CRM.Contracts", "CraftOS.Sales.Contracts",
                                               "CraftOS.Catalog.Contracts", "CraftOS.Context"]),
            SALES_CONTRACTS: self.report("CraftOS.Sales.Contracts"),
            SALES_STORE: self.report("CraftOS.Sales.Infrastructure", ["CraftOS.Sales", "CraftOS.Sales.Contracts",
                                     "CraftOS.Context", "CraftOS.Postgres", "Microsoft.EntityFrameworkCore"],
                                     ["DbContext", "Migration", "ModelSnapshot"]),
            FIELD_SERVICE: self.report("CraftOS.FieldService", ["CraftOS.CRM.Contracts"]),
            CRM: self.report("CraftOS.CRM", ["CraftOS.CRM.Contracts", "Microsoft.EntityFrameworkCore"],
                             ["DbContext", "Migration", "ModelSnapshot"]),
            CONTRACTS: self.report("CraftOS.Tenancy.Contracts"),
            IDENTITY_CONTRACTS: self.report("CraftOS.Identity.Contracts"),
            INTEGRATIONS: self.report("CraftOS.Integrations"),
            AUTOMATION: self.report("CraftOS.Automation"), LICENSING: self.report("CraftOS.Licensing"),
            QUALITY: self.report("CraftOS.Quality"), REPORTING: self.report("CraftOS.Reporting"),
            TIME_TRACKING_CONTRACTS: self.report("CraftOS.TimeTracking.Contracts"),
            TIME_TRACKING: self.report("CraftOS.TimeTracking"),
            TIME_TRACKING_STORE: self.report("CraftOS.TimeTracking.Infrastructure",
                                             ["CraftOS.TimeTracking", "CraftOS.TimeTracking.Contracts", "CraftOS.HumanResources.Contracts",
                                              "CraftOS.Context", "CraftOS.Postgres", "Microsoft.EntityFrameworkCore"],
                                             ["DbContext", "Migration", "ModelSnapshot"]),
            IDENTITY: self.report("CraftOS.Identity", ["CraftOS.Identity.Contracts", "Microsoft.EntityFrameworkCore"],
                                  ["DbContext", "Migration", "ModelSnapshot"]),
            TENANCY: self.report("CraftOS.Tenancy", ["CraftOS.Tenancy.Contracts", "Microsoft.EntityFrameworkCore"],
                                 ["DbContext", "Migration", "ModelSnapshot"]),
            PERSISTENCE: self.report("CraftOS.Host.Persistence", ["Microsoft.EntityFrameworkCore"],
                                     ["DbContext", "Migration", "ModelSnapshot"]),
            WEB: self.report("CraftOS.Host", ["CraftOS.Payroll", "CraftOS.Payroll.Contracts", "CraftOS.TimeTracking.Infrastructure", "CraftOS.TimeTracking.Contracts", "CraftOS.Scheduling", "CraftOS.Scheduling.Contracts", "CraftOS.HumanResources", "CraftOS.HumanResources.Contracts", "CraftOS.Inventory", "CraftOS.Inventory.Contracts", "CraftOS.Inventory.Infrastructure",
                                              "CraftOS.Purchasing", "CraftOS.Purchasing.Contracts", "CraftOS.Purchasing.Infrastructure",
                                              "CraftOS.Billing", "CraftOS.Billing.Contracts", "CraftOS.Billing.Infrastructure",
                                             "CraftOS.Sales.Infrastructure", "CraftOS.Sales.Contracts", "CraftOS.Api", "CraftOS.Host.Persistence", "Npgsql",
                                             "CraftOS.Automation", "CraftOS.Licensing", "CraftOS.Integrations",
                                             "CraftOS.Tenancy.Contracts", "CraftOS.Tenancy",
                                             "CraftOS.Identity.Contracts", "CraftOS.Identity",
                                             "CraftOS.CRM.Contracts", "CraftOS.CRM", "CraftOS.Sales", "CraftOS.FieldService",
                                             "CraftOS.Projects", "CraftOS.Projects.Contracts",
                                             "CraftOS.Communication", "CraftOS.Communication.Contracts",
                                             "CraftOS.CustomerPortal", "CraftOS.CustomerPortal.Contracts", "CraftOS.Context",
                                             "CraftOS.Catalog", "CraftOS.Catalog.Contracts",
                                             "CraftOS.Documents", "CraftOS.Documents.Contracts",
                                             "CraftOS.AssetManagement", "CraftOS.AssetManagement.Contracts"]),
            MIGRATOR: self.report("CraftOS.Host.Migrator", ["CraftOS.Payroll", "CraftOS.TimeTracking.Infrastructure", "CraftOS.Scheduling", "CraftOS.HumanResources", "CraftOS.Inventory.Infrastructure", "CraftOS.Purchasing.Infrastructure", "CraftOS.Billing.Infrastructure", "CraftOS.Sales.Infrastructure", "CraftOS.Host.Persistence", "CraftOS.Tenancy", "CraftOS.Identity", "CraftOS.CRM",
                                             "CraftOS.Projects", "CraftOS.Communication", "CraftOS.CustomerPortal",
                                             "CraftOS.Catalog", "CraftOS.Documents", "CraftOS.AssetManagement"],
                                  operations=["MigrateAsync"]),
        }

    @staticmethod
    def report(name, references=(), types=(), operations=()):
        return {"name": name, "references": list(references), "databaseTypes": list(types),
                "schemaOperations": list(operations)}

    def verify(self):
        verify_assemblies(self.reports)

    def test_accepts_current_assembly_and_database_boundaries(self):
        self.verify()

    def test_orders_can_only_read_sales_through_the_contract(self):
        for name in ("CraftOS.Sales", "CraftOS.Sales.Infrastructure"):
            with self.subTest(reference=name):
                self.reports[PROJECTS]["references"].append(name)
                with self.assertRaisesRegex(BoundaryError, r"Projects.*forbidden AssemblyRef.*sales"):
                    self.verify()
                self.reports[PROJECTS]["references"].pop()

    def test_sales_billing_and_purchasing_applications_and_contracts_have_no_persistence_dependencies(self):
        for project in (SALES, SALES_CONTRACTS, BILLING, BILLING_CONTRACTS, PURCHASING, PURCHASING_CONTRACTS, INVENTORY, INVENTORY_CONTRACTS):
            with self.subTest(project=project):
                self.reports[project]['references'].append("Npgsql")
                module = project.split('/')[2]
                with self.assertRaisesRegex(BoundaryError, module + r".*database AssemblyRef.*Npgsql"):
                    self.verify()
                self.reports[project]['references'].pop()

    def test_quality_and_reporting_assemblies_have_no_production_consumers(self):
        for domain, name in ((QUALITY, "CraftOS.Quality"), (REPORTING, "CraftOS.Reporting")):
            for consumer in (WEB, API, MIGRATOR, QUALITY, REPORTING):
                if consumer == domain:
                    continue
                with self.subTest(consumer=consumer, domain=domain):
                    self.reports[consumer]["references"].append(name)
                    with self.assertRaisesRegex(BoundaryError, r"forbidden AssemblyRef"):
                        self.verify()
                    self.reports[consumer]["references"].pop()

    def test_quality_and_reporting_assemblies_are_database_free(self):
        for domain in (QUALITY, REPORTING):
            for reference in ("Npgsql", "Microsoft.EntityFrameworkCore"):
                with self.subTest(domain=domain, reference=reference):
                    self.reports[domain]["references"].append(reference)
                    with self.assertRaisesRegex(BoundaryError, r"database AssemblyRef"):
                        self.verify()
                    self.reports[domain]["references"].pop()

    def test_quality_and_reporting_cannot_own_database_types_or_schema_operations(self):
        for domain in (QUALITY, REPORTING):
            with self.subTest(domain=domain):
                self.reports[domain]["databaseTypes"].append("Migration")
                with self.assertRaisesRegex(BoundaryError, r"must not own EF database types: Migration"):
                    self.verify()
                self.reports[domain]["databaseTypes"].pop()
                self.reports[domain]["schemaOperations"].append("MigrateAsync")
                with self.assertRaisesRegex(BoundaryError, r"forbidden EF schema operations: MigrateAsync"):
                    self.verify()
                self.reports[domain]["schemaOperations"].pop()

    def test_tabular_integration_cannot_reference_the_database(self):
        self.reports[INTEGRATIONS]['references'].append('Npgsql')
        with self.assertRaisesRegex(BoundaryError, r"Integrations.*database AssemblyRef.*Npgsql"):
            self.verify()

    def test_time_tracking_domain_cannot_reference_the_database(self):
        self.reports[TIME_TRACKING]['references'].append('Npgsql')
        with self.assertRaisesRegex(BoundaryError, r"TimeTracking.*database AssemblyRef.*Npgsql"):
            self.verify()

    def test_contract_assembly_must_not_depend_on_database(self):
        self.reports[CONTRACTS]['references'].append('Npgsql')
        with self.assertRaisesRegex(BoundaryError, r"Contracts.*database AssemblyRef.*Npgsql"):
            self.verify()

    def test_user_contract_cannot_use_ef(self):
        self.reports[IDENTITY_CONTRACTS]["references"].append("Microsoft.EntityFrameworkCore")
        with self.assertRaisesRegex(BoundaryError, r"Identity.*Contracts.*database AssemblyRef"):
            self.verify()

    def test_identity_cannot_migrate_at_runtime(self):
        self.reports[IDENTITY]["schemaOperations"].append("MigrateAsync")
        with self.assertRaisesRegex(BoundaryError, r"Identity.*forbidden EF schema operations.*MigrateAsync"):
            self.verify()

    def test_tenancy_cannot_migrate_at_runtime(self):
        self.reports[TENANCY]['schemaOperations'].append('Migrate')
        with self.assertRaisesRegex(BoundaryError, r"Tenancy.*forbidden EF schema operations.*Migrate"):
            self.verify()

    def test_rejects_forbidden_binary_reference_without_project_edge(self):
        self.reports[API]["references"].append("craftos.host.persistence")
        with self.assertRaisesRegex(BoundaryError, r"Api.*forbidden AssemblyRef.*persistence"):
            self.verify()

    def test_rejects_unknown_internal_assembly(self):
        self.reports[WEB]["references"].append("CraftOS.Unclassified")
        with self.assertRaisesRegex(BoundaryError, r"forbidden AssemblyRef.*unclassified"):
            self.verify()

    def test_rejects_missing_binary_dependency(self):
        self.reports[MIGRATOR]["references"].remove("CraftOS.Host.Persistence")
        with self.assertRaisesRegex(BoundaryError, r"Migrator.*missing AssemblyRef.*persistence"):
            self.verify()

    def test_rejects_database_driver_in_api(self):
        self.reports[API]["references"].append("Npgsql")
        with self.assertRaisesRegex(BoundaryError, r"Api.*database AssemblyRef.*Npgsql"):
            self.verify()

    def test_rejects_ef_migration_outside_persistence(self):
        self.reports[WEB]["databaseTypes"].append("Migration")
        with self.assertRaisesRegex(BoundaryError, r"Web.*must not own EF database types.*Migration"):
            self.verify()

    def test_rejects_persistence_without_its_migrations(self):
        self.reports[PERSISTENCE]["databaseTypes"].remove("Migration")
        with self.assertRaisesRegex(BoundaryError, r"Persistence.*missing EF database types.*Migration"):
            self.verify()

    def test_rejects_web_app_migrating_its_database(self):
        self.reports[WEB]["schemaOperations"].append("MigrateAsync")
        with self.assertRaisesRegex(BoundaryError, r"Web.*forbidden EF schema operations.*MigrateAsync"):
            self.verify()

    def test_rejects_migrator_without_migration_operation(self):
        self.reports[MIGRATOR]["schemaOperations"].clear()
        with self.assertRaisesRegex(BoundaryError, r"Migrator.*missing EF migration operation"):
            self.verify()

    def test_rejects_assembly_with_wrong_identity(self):
        self.reports[API]["name"] = "Unrelated"
        with self.assertRaisesRegex(BoundaryError, r"Api.*assembly identity.*Unrelated"):
            self.verify()

    def test_rejects_incomplete_assembly_evidence(self):
        del self.reports[API]["references"]
        with self.assertRaisesRegex(BoundaryError, r"Api.*invalid .*references"):
            self.verify()


class EvaluationTests(unittest.TestCase):
    def test_extracts_reference_paths_from_evaluated_msbuild_items(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory).resolve()
            output = root / "bin/Custom/CraftOS.Host.dll"
            evidence = {
                "Properties": {"AssemblyName": "CraftOS.Host", "TargetPath": str(output),
                               "TargetFramework": "net10.0", "TargetFrameworks": ""},
                "Items": {"ProjectReference": [{"Identity": "not-the-path", "FullPath": str(root / API)}],
                          "PackageReference": []},
            }
            self.assertEqual(parse_evaluation(root, WEB, evidence), ({API}, output))

            evidence["Items"]["ProjectReference"][0].pop("FullPath")
            with self.assertRaisesRegex(BoundaryError, r"Web.*invalid.*ProjectReference"):
                parse_evaluation(root, WEB, evidence)

    def test_rejects_database_package_in_evaluated_api_project(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory).resolve()
            evidence = {
                "Properties": {"AssemblyName": "CraftOS.Api", "TargetPath": str(root / "CraftOS.Api.dll"),
                               "TargetFramework": "net10.0", "TargetFrameworks": ""},
                "Items": {"ProjectReference": [], "PackageReference": [{"Identity": "Microsoft.EntityFrameworkCore"}]},
            }
            with self.assertRaisesRegex(BoundaryError, r"Api.*database PackageReference.*Microsoft.EntityFrameworkCore"):
                parse_evaluation(root, API, evidence)

    def test_quality_and_reporting_reject_any_evaluated_package_reference(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory).resolve()
            for project, name in ((QUALITY, "CraftOS.Quality"), (REPORTING, "CraftOS.Reporting")):
                output = root / (name + ".dll")
                evidence = {
                    "Properties": {"AssemblyName": name, "TargetPath": str(output),
                                   "TargetFramework": "net10.0", "TargetFrameworks": ""},
                    "Items": {"ProjectReference": [], "PackageReference": []},
                }
                self.assertEqual(parse_evaluation(root, project, evidence), (set(), output))
                for package in ("Synthetic.Package", "Npgsql"):
                    with self.subTest(project=project, package=package):
                        evidence["Items"]["PackageReference"] = [{"Identity": package}]
                        with self.assertRaisesRegex(BoundaryError, r"forbidden PackageReference"):
                            parse_evaluation(root, project, evidence)
                        evidence["Items"]["PackageReference"] = []

    def test_cli_fails_closed_when_production_projects_are_missing(self):
        with tempfile.TemporaryDirectory() as directory:
            script = Path(__file__).with_name("check_dotnet_boundaries.py")
            process = subprocess.run([sys.executable, str(script), "--root", directory],
                                     capture_output=True, text=True, timeout=30)
        self.assertEqual(process.returncode, 1, (process.stdout, process.stderr))
        self.assertIn("missing production project", process.stderr)


if __name__ == "__main__":
    unittest.main()
