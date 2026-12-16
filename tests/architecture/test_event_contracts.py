"""Acceptance tests for the design-time wire format, not a runtime broker test."""

import copy
import json
import unittest
from datetime import datetime
from pathlib import Path

from jsonschema import Draft202012Validator, FormatChecker
from referencing import Registry, Resource


ROOT = Path(__file__).resolve().parents[2]
CONTRACTS = ROOT / "docs/api/events"
FIXTURES = ROOT / "tests/fixtures/events"
FORMAT_CHECKER = FormatChecker(formats=["uuid"])


@FORMAT_CHECKER.checks("date-time", raises=ValueError)
def valid_utc_datetime(value):
    # The envelope regex checks canonical shape; datetime checks the calendar.
    if not isinstance(value, str):
        return True
    return value.endswith("Z") and datetime.fromisoformat(value[:-1] + "+00:00").utcoffset() is not None


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


class EventContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.envelope = read_json(CONTRACTS / "envelope.v1.schema.json")
        cls.catalog = read_json(CONTRACTS / "catalog.v1.json")["events"]
        cls.payloads = {kind: read_json(CONTRACTS / record["payloadSchema"]) for kind, record in cls.catalog.items()}
        cls.registry = Registry().with_resources(
            (schema["$id"], Resource.from_contents(schema)) for schema in [cls.envelope, *cls.payloads.values()]
        )

    def errors(self, record):
        def validate(schema, instance):
            return list(Draft202012Validator(schema, registry=self.registry,
                                           format_checker=FORMAT_CHECKER).iter_errors(instance))

        violations = validate(self.envelope, record)
        if violations:
            return violations
        kind = record["eventType"]
        contract = self.catalog.get(kind)
        if contract is None or record["scope"]["level"] != contract["scope"]:
            return ["Unregistered event contract or scope"]
        violations = validate(self.payloads[kind], record["payload"])
        if violations:
            return violations
        field = contract["aggregateIdPayloadField"]
        aggregate_id = record["payload"][field] if field else record["scope"]["tenantId"]
        if record["aggregate"]["type"] != contract["aggregateType"] or record["aggregate"]["id"] != aggregate_id:
            return ["Aggregate identity does not match the registered contract"]
        return []

    def test_schemas_and_reference_messages_for_every_registered_contract(self):
        self.assertEqual({path.stem for path in FIXTURES.glob("*.json")}, set(self.catalog))
        Draft202012Validator.check_schema(self.envelope)
        for kind, schema in self.payloads.items():
            with self.subTest(event=kind):
                Draft202012Validator.check_schema(schema)
                record = read_json(FIXTURES / f"{kind}.json")
                self.assertEqual(record["eventType"], kind)
                self.assertEqual(self.errors(record), [])

    def test_rejects_missing_scope_fields_and_nil_ids(self):
        good = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record = copy.deepcopy(good)
        del record["scope"]
        self.assertTrue(self.errors(record))
        for part in ("tenantId", "companyId"):
            with self.subTest(field=part):
                record = copy.deepcopy(good)
                del record["scope"][part]
                self.assertTrue(self.errors(record))
        record = copy.deepcopy(good)
        record["scope"]["tenantId"] = "00000000-0000-0000-0000-000000000000"
        self.assertTrue(self.errors(record))

    def test_rejects_wrong_scope_combination_and_unregistered_event_type(self):
        good = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record = copy.deepcopy(good)
        record["scope"]["level"] = "tenant"
        self.assertTrue(self.errors(record))
        del record["scope"]["companyId"]
        self.assertTrue(self.errors(record))  # This event must be company-scoped.
        tenant_event = read_json(FIXTURES / "tenancy.tenant-activated.v1.json")
        tenant_event["scope"] = copy.deepcopy(good["scope"])
        self.assertTrue(self.errors(tenant_event))  # A valid company scope is invalid for this event.
        record = copy.deepcopy(good)
        record["eventType"] = "sales.quotation-accepted.v2"
        self.assertTrue(self.errors(record))

    def test_rejects_non_utc_timestamp_missing_revision_and_extra_payload_data(self):
        good = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record = copy.deepcopy(good)
        record["occurredAt"] = "2026-12-15T10:00:00+01:00"
        self.assertTrue(self.errors(record))
        record["occurredAt"] = "2026-02-31T09:00:00Z"
        self.assertTrue(self.errors(record))
        record = copy.deepcopy(good)
        del record["payload"]["quotationRevisionId"]
        self.assertTrue(self.errors(record))
        record = copy.deepcopy(good)
        record["payload"]["displayName"] = "Synthetischer Beispielname"
        self.assertTrue(self.errors(record))

    def test_rejects_wrong_aggregate_or_unexpected_envelope_version(self):
        record = read_json(FIXTURES / "tenancy.tenant-activated.v1.json")
        record["aggregate"]["id"] = record["correlationId"]
        self.assertTrue(self.errors(record))
        record = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record["aggregate"]["type"] = "invoice"
        self.assertTrue(self.errors(record))
        record = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record["aggregate"]["id"] = record["payload"]["quotationRevisionId"]
        self.assertTrue(self.errors(record))
        record = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record["envelopeVersion"] = 2
        self.assertTrue(self.errors(record))

    def test_rejects_zero_aggregate_version_and_unknown_envelope_field(self):
        record = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record["aggregate"]["version"] = 0
        self.assertTrue(self.errors(record))
        record = read_json(FIXTURES / "sales.quotation-accepted.v1.json")
        record["unknownField"] = "not allowed"
        self.assertTrue(self.errors(record))
