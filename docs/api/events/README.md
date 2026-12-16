# Referenzverträge für interne Ereignisse

P00-04: Die [Hülle](envelope.v1.schema.json) und der [Katalog](catalog.v1.json) definieren die erste interne Drahtform. Die vier Vertragstypen sind Entwürfe mit synthetischen Testnachrichten in [tests/fixtures/events](../../../tests/fixtures/events). Es existiert noch kein Publisher- oder Dispatcher-Endpunkt. Diese Dateien sind keine öffentliche Webhook-API und kein SDK.

Die Schemas verwenden JSON Schema Draft 2020-12. `$id`-URNs werden lokal registriert; die Vertragsprüfung lädt keine externen `$ref`-Ressourcen. Neben JSON-Schema prüft die Test-Harness Katalogzuordnung, Scope-Art und Aggregatidentität. Eine gültige Nachricht autorisiert weder einen Zugriff noch beweist sie die Zuordnung eines Datensatzes in PostgreSQL. Die Versionierungs- und Zustellregeln sind [in der Architektur](../../architecture/EVENTS.md) festgelegt.

Prüfkommandos aus dem Repository-Root:

```sh
python3 tools/project_baseline.py --check
python3 -B -m unittest discover -s tests/project -v
python3.12 -m venv .venv
.venv/bin/python -m pip --isolated --disable-pip-version-check install --index-url https://pypi.org/simple \
  --require-hashes --only-binary=:all: -r tests/architecture/requirements.txt
.venv/bin/python -B -m unittest discover -s tests/architecture -v
```

Die [Testabhängigkeiten](../../../tests/architecture/requirements.txt) sind für CPython 3.12 auf Linux-amd64 als Wheels mit Prüfsummen gesperrt. `jsonschema` und `referencing` sind keine ERP-Runtime-Pakete. Die Prüfung erwartet einen UUID-Checker und validiert UTC-Zeit und Datum über Python `datetime`; zusätzliche Format-Plugins werden nicht vorausgesetzt. Nach dem Download der Testabhängigkeiten benötigen die Tests weder externe Datenbank noch Netzwerk.
