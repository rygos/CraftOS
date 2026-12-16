# P01-02 – Gesellschaften und Niederlassungen

[Issue #32](https://github.com/rygos/CraftOS/issues/32) · Basis [P01-01](https://github.com/rygos/CraftOS/pull/31) auf `fbcf893`. Synthetische Betriebe und lokale Entwicklungskonten in isolierten Rootless-Podman-Stacks.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Gruppenverwaltung | Bestanden. Gruppe angelegt und umbenannt, zwei Gesellschaften zugeordnet, eine Zuordnung gelöst. Beide Profile und Niederlassungen blieben erhalten. Fremde Gruppe und fremde Gesellschaft wurden abgewiesen. |
| Rechtsdaten | Bestanden. Beide Gesellschaften behalten ihren jeweiligen Sitz und ihre Rechtsform. Leerer Sitz, fremde ID und veraltete Revision scheitern. |
| Niederlassungen | Bestanden. Gleiches Kürzel in zwei Gesellschaften möglich, doppeltes Kürzel innerhalb einer Firma abgewiesen. Bearbeitung über eine andere Firma scheitert. |
| Lesefreigaben | Bestanden. Der Gruppenname vermittelt keine Gesellschaftsrechte. Nur die freigegebene Firma wird sichtbar. Nach dem Entzug und nach einem Austritt mit Wiedereintritt bleiben die früheren Rechte unwirksam. |
| Datenbank und Audit | Bestanden. Ohne Gesellschaft keine Niederlassungen. Mit der ersten Gesellschaft nur deren Rechtsdaten und Standort. Einfügen im anderen Bereich abgewiesen. Je bestätigter Revision genau ein Audit-Eintrag. Zusätzliche Änderungsrechte und fehlende erzwungene RLS werden erkannt. |
| Upgrade | Bestanden. P01-01-Host und Migrator mit synthetischem Mandanten verwendet. Der neue Migrator spielte nur `20261216224144_Organization` ein. Name, Revision 1, eine Mitgliedschaft und ein Audit-Eintrag blieben erhalten, der alte Host meldete weiterhin „Healthy“. Frische Migration und Wiederanlauf zusätzlich im Hostlauf. |
| Browser | Bestanden. Chromium prüfte Anlegen und Wechseln, Gruppenzuordnung, Korrektur eines belegten Kürzels sowie Freigabe und Entzug mit zwei Profilen. Bei 320 CSS-Pixeln kein horizontaler Überlauf. Keine automatisierten axe-Verstöße in der geprüften Ansicht. |

## Reproduktion und Grenzen

[Backend](../operations/LOCAL-BACKEND.md) und [Webtests](TEST-INFRASTRUCTURE.md) bauen. Der Befehl `python3 -B tests/integration/host_smoke.py --browser` startet [HTTP- und Datenbankfälle](../../tests/integration/organization_smoke.py) und [Browserabläufe](../../tests/e2e/organization.spec.ts). Zum gesonderten Upgrade die P01-01-Binaries in einem eigenen Wegwerfstack betreiben, einen Mandanten anlegen, den P01-02-Migrator mit der Migrationsverbindung ausführen und Stamm, Mitgliedschaft, Audit und Readiness vor und nach dem Schritt vergleichen.

Lokaler Nachweis für REQ-M32-L1275 und REQ-M32-L1281 sowie den Niederlassungsteil von REQ-M32-L1276. Abteilungen und Teams folgen in P01-03. Keine produktive Identität, vollständige Rollenprüfung, Geräte-, Restore- oder externe Fachabnahme.
