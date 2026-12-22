# P05-08 · Abwesenheiten in der Disposition

[Issue #220](https://github.com/rygos/CraftOS/issues/220) · [Backlog](../project/BACKLOG.md#p05-08) · [REQ-M10-L596](../requirements/MASTER-PROMPT.md#L596) · [Prüfkriterien M10](../project/feature-backlog/M10.json)

**IN_PROGRESS** · Lokaler Funktionsnachweis vom 22.12.2026 mit synthetischen Konten. Die [Intervallprojektion](../../src/Modules/HumanResources/Infrastructure/UnavailabilityProjection.cs) aus [#175](https://github.com/rygos/CraftOS/pull/175) verarbeitet jetzt wirksame HR-Zeitfenster. Die [private Kalendersperre](../../tests/e2e/private-capacity.spec.ts) aus [#198](https://github.com/rygos/CraftOS/pull/198) wirkt unabhängig davon.

## Prüfergebnisse für REQ-M10-L596

| Prüfung | Beobachtung |
| --- | --- |
| Arten und Zeitgrenzen | Urlaub, Krankheit und Berufsschule entzogen jeweils nur die betroffene Kapazität. Am 30.03. und 26.10.2031 reichte der ganze Berliner Tag bis zur jeweils nächsten lokalen Mitternacht (23 bzw. 25 Stunden). Die Zeit von 01:30 bis 03:30 Uhr dauerte eine bzw. drei Stunden. Nicht vorhandene und doppelte Ortszeiten als Grenzen führten zu HTTP 400. |
| Getrennte Sicht | Lesen und Pflegen verlangten die jeweiligen zusätzlichen HR-Rechte. Die Disposition sah keine Art, HR-Kennung, Historie oder Bearbeitungsdaten. Der lokale Planer sah nur seinen Standort. Die Vergleichspersonen in einer anderen Gesellschaft und einem zweiten Mandanten blieben verfügbar. |
| Vorschläge und Buchungen | Berufsschule einer Hilfskraft von 09 bis 10 Uhr schloss genau dieses Fenster aus. Die Vorschau bot 08 und 10 Uhr an. Einzel- und Teamarbeit, Bereitschaft und Notdienst scheiterten im gesperrten Fenster auch bei zuvor gültiger Vorschau mit HTTP 409 ohne Belegung. Dasselbe galt für betriebliche Mitarbeitertermine und die gesamte betroffene Wochenserie. Ein reiner Betriebseintrag blieb möglich. |
| Konflikte und Wiedervorlage | Eine nachträgliche Meldung markierte den betroffenen Dienst und ließ die Übergabe und den anderen Dienst unverändert. Die Abdeckung war im betroffenen Fenster ungeklärt. Verschieben und Ändern scheiterten ohne Terminänderung, Absagen gelang. Bei zwei gleichzeitigen Korrekturen wurden HTTP 200 und 409 beobachtet. Nach dem Widerruf blieben alle vier Fassungen mit Zeit und Akteur erhalten. |
| Unabhängige Ursachen | Bei überlappenden HR-Meldungen blieb die Sperre bis zur letzten wirksamen Ursache erhalten. Auch die Kombination aus privatem Termin und HR-Meldung wurde in beiden Auflösungsreihenfolgen geprüft. In Einzelabruf, Kalenderliste und Ressourcenansicht derselben Buchung erschienen bei fehlender Pflichtqualifikation und späterer Nichtverfügbarkeit beide Prüfhinweise. Bei Behebung nur einer Ursache blieb jeweils der andere Hinweis erhalten. Nach Behebung beider stimmten die Antworten wieder mit dem Ausgangsstand überein. Termin und Revision blieben durchgehend gleich. |
| Bedienung im Browser | HR erfasste am 26.10.2031 eine ganztägige Meldung. Die Disposition sah den Konflikt beim Teamdienst und beim betrieblichen Mitarbeitertermin. Nach Korrektur auf 09:15 bis 10 Uhr blieb nur der betroffene Einsatz markiert. Widerruf und Absage gaben die Kapazität frei. Geprüft wurden auch schmale Ansicht, Tastatur und automatisierte Barrierefreiheitsprüfung. |
| Wiederanlauf | Die Migration auf einem Stand von [48aa1e5](https://github.com/rygos/CraftOS/commit/48aa1e586148110ae76eab42b0fd42f0162232c1) erhielt die Buchung. Nach erneutem Migratorlauf, Sicherung und Wiederherstellung in eine leere Datenbank sowie Rolleninitialisierung waren der Host bereit und die gespeicherten Fassungen und der Prüfhinweis unverändert lesbar. |

## Ausführung und Grenzen

- Release-Build mit .NET SDK 10.0.405 und Prüfung des HR-Migrationsmodells ohne ausstehende Änderung. Die xUnit-Testassembly bestand alle 717 Tests, darunter die sieben [HR-Fälle](../../tests/unit/CraftOS.Host.Tests/AbsenceDirectoryTests.cs). Typprüfung von Web und E2E, Web-Build und 124 Web-Tests bestanden.
- [API-Abläufe](../../tests/integration/absence_smoke.py) mit echtem Host, Migrator und isoliertem PostgreSQL 18.7. Die kombinierte Prüfung von Pflichtqualifikation und Verfügbarkeit lief zusätzlich über denselben Host-Lesepfad. Der lokale Wiederanlauf nutzte `pg_dump` und `pg_restore`.
- Neun Playwright-Fälle nach Migration in Chromium 156, darunter [Abwesenheiten](../../tests/e2e/absences.spec.ts), privater Kalender, Ressourcen, Qualifikationen, Plantafel, Kalender und Personalstamm. Lokal liefen die betroffenen Host- und Browserabläufe ohne Container. Die vollständige Prüfung einschließlich Wiederanlauf und Projektbrowser läuft in der regulären CI mit `python3 tests/integration/host_smoke.py --browser --providers --recovery`.
- Die Ergebnisse betreffen die freigegebene Planung. Anträge, Urlaubs- und Zeitkonten, medizinische Angaben, Nachweise und externe Nachrichten gehören nicht dazu. Kein Produktivbetrieb, keine Fach- oder Gerätefreigabe.

[HR-Bedienung](../user/MITARBEITENDE.md#abwesenheiten-pflegen) · [Disposition](../user/RESSOURCEN.md#verfügbarkeit-erneut-prüfen) · [Rechte](../user/RECHTE.md#abwesenheiten) · [Wiederanlauf](../operations/RECOVERY.md#p05-08--abwesenheiten)
