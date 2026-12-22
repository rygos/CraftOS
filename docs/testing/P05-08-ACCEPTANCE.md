# P05-08 · Abwesenheiten in der Disposition

[Abnahme #227](https://github.com/rygos/CraftOS/issues/227) · [Umsetzung #220](https://github.com/rygos/CraftOS/issues/220) · [Backlog](../project/BACKLOG.md#p05-08) · [REQ-M10-L596](../requirements/MASTER-PROMPT.md#L596) · [Prüfkriterien M10](../project/feature-backlog/M10.json)

**TECHNICALLY_COMPLETE** am 22.12.2026. Integrierter Stand [`64a4fb7a`](https://github.com/rygos/CraftOS/commit/64a4fb7af34f7e2b744e59d2a76b4dfbd6b19ae4). Die drei Abwesenheitsarten wirken auf Kapazität, Vorschläge und Buchungen. Die Disposition erhält nur neutrale Angaben. Alle Prüfungen verwendeten synthetische Daten.

## Prüfergebnisse für REQ-M10-L596

| Prüfung | Beobachtung |
| --- | --- |
| Arten und Zeitgrenzen | Urlaub, Krankheit und Berufsschule entzogen jeweils nur die betroffene Kapazität. Am 30.03. und 26.10.2031 reichte der ganze Berliner Tag bis zur jeweils nächsten lokalen Mitternacht (23 bzw. 25 Stunden). Die Zeit von 01:30 bis 03:30 Uhr dauerte eine bzw. drei Stunden. Nicht vorhandene und doppelte Ortszeiten als Grenzen führten zu HTTP 400. |
| Getrennte Sicht | Lesen und Pflegen verlangten die jeweiligen zusätzlichen HR-Rechte. Die Disposition sah keine Art, HR-Kennung, Historie oder Bearbeitungsdaten. Der lokale Planer sah nur seinen Standort. Die Vergleichspersonen in einer anderen Gesellschaft und einem zweiten Mandanten blieben verfügbar. |
| Vorschläge und Buchungen | Berufsschule einer Hilfskraft von 09 bis 10 Uhr schloss genau dieses Fenster aus. Die Vorschau bot 08 und 10 Uhr an. Einzel- und Teamarbeit, Bereitschaft und Notdienst scheiterten im gesperrten Fenster auch bei zuvor gültiger Vorschau mit HTTP 409 ohne Belegung. Dasselbe galt für betriebliche Mitarbeitertermine und die gesamte betroffene Wochenserie. Ein reiner Betriebseintrag blieb möglich. |
| Konflikte und Wiedervorlage | Eine nachträgliche Meldung markierte den betroffenen Dienst und ließ die Übergabe und den anderen Dienst unverändert. Die Abdeckung war im betroffenen Fenster ungeklärt. Verschieben und Ändern scheiterten ohne Terminänderung. Die Absage blieb möglich. Bei zwei gleichzeitigen Korrekturen wurden HTTP 200 und 409 beobachtet. Nach dem Widerruf blieben alle vier Fassungen mit Zeit und Akteur erhalten. |
| Unabhängige Ursachen | Bei überlappenden HR-Meldungen blieb die Sperre bis zur letzten wirksamen Ursache erhalten. Auch die Kombination aus privatem Termin und HR-Meldung wurde in beiden Auflösungsreihenfolgen geprüft. In Einzelabruf, Kalenderliste und Ressourcenansicht derselben Buchung erschienen bei fehlender Pflichtqualifikation und späterer Nichtverfügbarkeit beide Prüfhinweise. Bei Behebung nur einer Ursache blieb jeweils der andere Hinweis erhalten. Nach Behebung beider stimmten die Antworten wieder mit dem Ausgangsstand überein. Termin und Revision blieben durchgehend gleich. |
| Bedienung im Browser | HR erfasste am 26.10.2031 eine ganztägige Meldung. Die Disposition sah den Konflikt beim Teamdienst und beim betrieblichen Mitarbeitertermin. Nach Korrektur auf 09:15 bis 10 Uhr blieb nur der betroffene Einsatz markiert. Widerruf und Absage gaben die Kapazität frei. Geprüft wurden auch schmale Ansicht, Tastatur und automatisierte Barrierefreiheitsprüfung. |
| Wiederanlauf | Die Migration auf einem Stand von [48aa1e5](https://github.com/rygos/CraftOS/commit/48aa1e586148110ae76eab42b0fd42f0162232c1) erhielt die Buchung. Nach erneutem Migratorlauf, Sicherung und Wiederherstellung in eine leere Datenbank sowie Rolleninitialisierung waren der Host bereit und die gespeicherten Fassungen und der Prüfhinweis unverändert lesbar. |

## Integrierte Nachweise

Die verlinkten Reviews und CI-Läufe betreffen jeweils denselben PR-Commit. Die vier Jobs `source`, `backend`, `web` und `flutter` waren für alle drei grün. Die letzte Spalte zählt die gesamte xUnit-Suite und die Chromium-Fälle nach der Migration im jeweiligen Backend-Lauf.

| Beitrag | PR-Commit | Belege | xUnit / Chromium |
| --- | --- | --- | --- |
| [#175](https://github.com/rygos/CraftOS/pull/175) · Zeitfenster | [`63fe151c`](https://github.com/rygos/CraftOS/commit/63fe151c6e08d16ede37891e311c1e70f08ae402) | [Review](https://github.com/rygos/CraftOS/pull/175#pullrequestreview-6449679894) · [CI 50913973323](https://github.com/rygos/CraftOS/actions/runs/50913973323) | [637 / 65](https://github.com/rygos/CraftOS/actions/runs/50913973323/job/157165738909) |
| [#198](https://github.com/rygos/CraftOS/pull/198) · Private Kalendersperren | [`c4006df4`](https://github.com/rygos/CraftOS/commit/c4006df45ac4dcc72370472f284161dcc7d3ec10) | [Review](https://github.com/rygos/CraftOS/pull/198#pullrequestreview-6453504819) · [CI 50975694731](https://github.com/rygos/CraftOS/actions/runs/50975694731) | [666 / 68](https://github.com/rygos/CraftOS/actions/runs/50975694731/job/157371733702) |
| [#224](https://github.com/rygos/CraftOS/pull/224) · HR und Disposition | [`e5fa7865`](https://github.com/rygos/CraftOS/commit/e5fa7865ab461c8d6cf07a1b7d2cdd80fb13b3db) | [Review](https://github.com/rygos/CraftOS/pull/224#pullrequestreview-6459990617) · [CI 51057700074](https://github.com/rygos/CraftOS/actions/runs/51057700074) | [717 / 74](https://github.com/rygos/CraftOS/actions/runs/51057700074/job/157646064743) |

- Die [Intervalltests](../../tests/unit/CraftOS.Host.Tests/UnavailabilityProjectionTests.cs) belegen Auswahl, Zuschnitt und Zusammenführung einschließlich einer Lücke von einem Tick. Erst #224 bindet diese Projektion an die HR-Datenquelle an. Der [private Kalenderfall](../../tests/e2e/private-capacity.spec.ts) prüft die eigenständige zweite Sperre.
- Für #224 dokumentiert der Review-Vermerk zwei unabhängige Prüfungen von Backend, Datenbank und Oberfläche. Alle 54 geänderten Dateien stimmen mit dem integrierten Stand überein. Die sechs weiteren Unterschiede zum PR-Commit stammen aus dem separaten [Testlabor-PR #223](https://github.com/rygos/CraftOS/pull/223).
- Beim [ersten Kontrolllauf auf `64a4fb7a`](https://github.com/rygos/CraftOS/actions/runs/51062533094) bestanden `source`, `web` und `flutter`. Das [Backend](https://github.com/rygos/CraftOS/actions/runs/51062533094/job/157662775883) bestätigte beide unabhängigen Prüfhinweise. Der neuere Lauf auf `main` löste diesen Lauf während der Host-Prüfung ab. Der Status `cancelled` zählt nicht als vollständiger Nachweis.
- [#226](https://github.com/rygos/CraftOS/pull/226) ergänzte anschließend drei Dateien für die Zeitprüfung. Die P05-08-Dateien blieben unverändert. Auf [`fc17380c`](https://github.com/rygos/CraftOS/commit/fc17380c66d6253fbee772aa85e89f79a85c67f6) bestand der [Kontrolllauf auf `main`](https://github.com/rygos/CraftOS/actions/runs/51065715771) alle vier Jobs. Das [Backend-Protokoll](https://github.com/rygos/CraftOS/actions/runs/51065715771/job/157673651874) bestätigt 727 xUnit-Tests und 74 Chromium-Fälle nach der Migration, die getrennte Behandlung beider Prüfhinweise und den Wiederanlauf.

## Lokale Prüfungen zu #224

- Release-Build mit .NET SDK 10.0.405 und Prüfung des HR-Migrationsmodells ohne ausstehende Änderung. Die xUnit-Testassembly bestand alle 717 Tests, darunter die sieben [HR-Fälle](../../tests/unit/CraftOS.Host.Tests/AbsenceDirectoryTests.cs). Typprüfung von Web und E2E, Web-Build und 124 Web-Tests bestanden.
- [API-Abläufe](../../tests/integration/absence_smoke.py) mit echtem Host, Migrator und isoliertem PostgreSQL 18.7. Die kombinierte Prüfung von Pflichtqualifikation und Verfügbarkeit lief zusätzlich über denselben Host-Lesepfad. Der lokale Wiederanlauf nutzte `pg_dump` und `pg_restore`.
- Neun Playwright-Fälle nach Migration in Chromium 156, darunter [Abwesenheiten](../../tests/e2e/absences.spec.ts), privater Kalender, Ressourcen, Qualifikationen, Plantafel, Kalender und Personalstamm. Lokal liefen die betroffenen Host- und Browserabläufe ohne Container. Die CI prüfte zusätzlich den vollständigen Host mit dem Projektbrowser und Wiederanlauf über `python3 tests/integration/host_smoke.py --browser --providers --recovery`.

## Umfang und offene Freigaben

Die beiden zusätzlichen [HR-Rechte](../api/MITARBEITENDE-V1.md#abwesenheiten) ergänzen die Stammrechte. Keine Standardrolle erhielt sie automatisch. Die [Dispositions-API](../api/RESSOURCEN-V1.md#verfügbarkeit) liefert weder Art noch Historie. Medizinische Angaben, Nachweise und externe Nachrichten liegen außerhalb des Umfangs.

Anträge, Urlaubssalden und Zeitkonten bleiben separate Aufgaben. Den Abgleich mit dem Zeitmodell führt [P12-03](../project/BACKLOG.md#p12-03). Die technische Abnahme nach [§ 13](../requirements/MASTER-PROMPT.md#L2309) erteilt keine Fach- oder Produktivfreigabe. Manuelle Screenreader- und Geräteprüfungen bleiben eigene [Freigabekriterien](../project/RELEASE-CRITERIA.md). P05 bleibt in Arbeit.

[HR-Bedienung](../user/MITARBEITENDE.md#abwesenheiten-pflegen) · [Disposition](../user/RESSOURCEN.md#verfügbarkeit-erneut-prüfen) · [Rechte](../user/RECHTE.md#abwesenheiten) · [Wiederanlauf](../operations/RECOVERY.md#p05-08--abwesenheiten)
