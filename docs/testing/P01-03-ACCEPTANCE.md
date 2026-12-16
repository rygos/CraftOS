# P01-03 – Abteilungen und Teams

[Issue #34](https://github.com/rygos/CraftOS/issues/34) · REQ-M32-L1276 · Basis [P01-02](https://github.com/rygos/CraftOS/pull/33) auf `f5bf103`. Prüfung mit synthetischen Testbetrieben und kurzlebigen lokalen Identitäten.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Upgrade | Bestanden. Im laufenden P01-02-Testbetrieb ergänzte der neue Migrator nur `20261216230257_OrganizationUnits`. Mandant, Gesellschaft, Standort mit Kürzel HQ, Revision 4, vier Audit-Einträge und eine Freigabe blieben gleich. Neue Tabellen leer, Rechteprüfung wahr und alter Host weiter bereit. |
| Abteilungen und Teams | Bestanden. In zwei Niederlassungen jeweils „Service“ und ein eigenes Team angelegt. Nach erneutem Lesen stimmten die IDs beider Zuordnungsketten. Der Wechsel der Niederlassung nahm das Team mit. Teamwechsel und Auflösen beider Zuordnungen ebenfalls geprüft. |
| Unzulässige Zuordnung | Bestanden. Fremde Abteilung, fremde Niederlassung und fremdes Änderungsziel mit 404 abgewiesen. Abweichende Gesellschaft im Body, leerer Name, veraltete Revision und Schreibversuch mit Lesefreigabe verworfen. Datenstand und Revision nach den abgelehnten Änderungen unverändert. |
| Datenbank und Audit | Bestanden. PostgreSQL verbarg beide Tabellen im fremden Gesellschaftskontext. Der zusammengesetzte Fremdschlüssel verhinderte das Zuordnen einer fremden Abteilung. Acht bestätigte Änderungen an Abteilungen und Teams ergaben acht Einträge im richtigen Kontext. Readiness und Bootstrap lehnten überzählige Rechte ab. |
| Browser | Bestanden. In Chromium zwei verschiedene Standorte mit gleichnamigen Abteilungen unterschieden, Zuordnung gelöst, Abteilung umbenannt und Teamansicht kontrolliert. Tastaturfokus und Abbrechen im Teamformular, Lesemodus und Breite von 320 CSS-Pixeln geprüft. |

## Reproduktion

[Backend](../operations/LOCAL-BACKEND.md) und [Webtests](TEST-INFRASTRUCTURE.md) vorbereiten. `python3 -B tests/integration/host_smoke.py --browser` prüft die [HTTP- und Datenbankfälle](../../tests/integration/units_smoke.py), den [Lesemodus](../../tests/integration/organization_smoke.py) und die [Weboberfläche](../../tests/e2e/organization.spec.ts) in einem isolierten Stack. Für das getrennte Upgrade mit den P01-02-Binaries einen Mandanten, Gruppe, Gesellschaft und Standort anlegen. Vor und nach dem neuen Migrator mit den Berechtigungen der Testumgebung die genannten Stammdaten, Anzahl der Freigaben, Revision, Audit und Readiness vergleichen.

Die Prüfung gilt für die Organisationsstruktur im Web. Personalstamm, tatsächliche Zuständigkeitsvergabe über Rollen und die externe Fachabnahme liegen außerhalb dieses Pakets.
