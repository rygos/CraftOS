"""Check P00-04 ownership and permitted dependencies against the baseline."""

import json
import re
import unittest
from graphlib import TopologicalSorter
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
DOCS = ROOT / "docs"


def load_json(path):
    def without_duplicates(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError(f"Duplicate JSON key: {key}")
            result[key] = value
        return result

    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=without_duplicates)


class ArchitectureRegistryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.registry = load_json(DOCS / "architecture/module-registry.json")
        cls.contexts = cls.registry["contexts"]
        cls.modules = cls.registry["modules"]

    def test_exact_module_ids_and_titles_from_the_baseline(self):
        text = (DOCS / "requirements/MASTER-PROMPT.md").read_text(encoding="utf-8")
        expected = dict(re.findall(r"^## Modul (M\d{2}) – (.+)$", text, re.MULTILINE))
        self.assertEqual(len(expected), 37)
        self.assertEqual({key: value["title"] for key, value in self.modules.items()}, expected)

    def test_ownership_contexts_have_a_real_unique_repository_home(self):
        expected = {p.name: p.relative_to(ROOT).as_posix() for p in (ROOT / "src/Modules").iterdir() if p.is_dir()}
        expected.update(Host="src/Host", Integrations="src/Integrations")
        self.assertEqual({key: value["path"] for key, value in self.contexts.items()}, expected)
        covered = set()
        for key, module in self.modules.items():
            with self.subTest(module=key):
                owner, contributors = module["owner"], module["contributors"]
                self.assertIn(owner, self.contexts)
                self.assertNotIn(owner, contributors)
                self.assertEqual(len(contributors), len(set(contributors)))
                self.assertLessEqual(set(contributors), self.contexts.keys())
                covered.update([owner, *contributors])
        self.assertEqual(covered, self.contexts.keys())

    def test_declared_synchronous_graph_is_acyclic_and_references_known_contexts(self):
        graph = {}
        for owner, context in self.contexts.items():
            graph[owner] = context["syncReads"]
            self.assertLessEqual(set(graph[owner]), self.contexts.keys())
            self.assertNotIn(owner, graph[owner])
            self.assertEqual(len(graph[owner]), len(set(graph[owner])))
        self.assertEqual(set(TopologicalSorter(graph).static_order()), self.contexts.keys())

    def test_module_guide_matches_registry(self):
        text = (DOCS / "architecture/MODULES.md").read_text(encoding="utf-8")
        rows = re.findall(r"^\| (M\d{2}) \| (.+?) \| `([^`]+)` \| (.+?) \|", text, re.MULTILINE)
        expected = [(key, m["title"], m["owner"], ", ".join(f"`{x}`" for x in m["contributors"]) or "–")
                    for key, m in self.modules.items()]
        self.assertEqual(rows, expected)

    def test_event_catalog_has_distinct_registered_producers_and_subscribers(self):
        catalog = load_json(DOCS / "api/events/catalog.v1.json")
        self.assertTrue(catalog["events"])
        subscription_ids = set()
        for name, contract in catalog["events"].items():
            producer = contract["producer"]
            self.assertIn(producer, self.contexts)
            self.assertTrue(name.startswith(self.contexts[producer]["eventNamespace"] + "."))
            self.assertIn(contract["scope"], {"tenant", "company"})
            for subscriber in contract["subscribers"]:
                self.assertIn(subscriber["context"], self.contexts)
                self.assertNotEqual(producer, subscriber["context"])
                self.assertNotIn(subscriber["id"], subscription_ids)
                subscription_ids.add(subscriber["id"])
