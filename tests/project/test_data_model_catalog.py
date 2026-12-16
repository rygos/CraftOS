"""Trace every named data entity back to the approved model baseline."""

import re
import unittest
from pathlib import Path

from test_architecture_registry import load_json


ROOT = Path(__file__).resolve().parents[2]
ARCH = ROOT / "docs/architecture"


class DataModelCatalogTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.entities = load_json(ARCH / "data-entities.v1.json")["entities"]
        cls.contexts = load_json(ARCH / "module-registry.json")["contexts"]

    def test_catalog_matches_the_complete_approved_entity_list(self):
        text = (ROOT / "docs/requirements/MASTER-PROMPT.md").read_text(encoding="utf-8")
        section = text.split("### 5.2 Zentrale Entitäten\n", 1)[1].split("### 5.3 ", 1)[0]
        expected = [name.strip() for line in re.findall(r"^- (.+)$", section, re.M) for name in line.split(",")]
        self.assertEqual(len(expected), len(set(expected)))
        self.assertEqual(list(self.entities), expected)

    def test_every_entity_has_a_registered_owner_and_explicit_scope(self):
        allowed = {"platform", "tenant", "company", "explicit_tenant_or_company", "separate_audit_scopes"}
        for name, entity in self.entities.items():
            with self.subTest(entity=name):
                self.assertIn(entity["owner"], self.contexts)
                self.assertIn(entity["scope"], allowed)

    def test_ownership_of_organization_and_financial_boundaries(self):
        for name, owner, scope in (
            ("Tenant", "Tenancy", "platform"),
            ("CompanyGroup", "Tenancy", "tenant"),
            ("Company", "Tenancy", "tenant"),
            ("Branch", "Tenancy", "company"),
            ("User", "Identity", "platform"),
            ("Invoice", "Billing", "company"),
            ("JournalEntry", "Accounting", "company"),
            ("PayrollRun", "Payroll", "company"),
            ("StockMovement", "Inventory", "company"),
        ):
            with self.subTest(entity=name):
                self.assertEqual(self.entities[name], {"owner": owner, "scope": scope})
