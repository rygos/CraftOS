# P05-09 · Tatsächliche Monatszeiten im Vier-Augen-Prinzip

[Issue #241](https://github.com/rygos/CraftOS/issues/241) · [Zeitfreigaben](../project/BACKLOG.md#p05-09) · [REQ-M12-L679](../project/feature-backlog/M12.json) · [Anleitung](../user/MONATSZEITEN.md) · [HTTP-Vertrag](../api/MONATSZEITEN-V1.md)

**Teilnachweis für die interne Monatsfreigabe.** Die Bewertung nach einem Arbeitszeitprofil, Rundung in Empfängerformaten und die tatsächliche, wiederholsichere Übergabe an Lohn und Projektkalkulation bleiben offen. Diese Prüfung schließt weder REQ-M12-L679 noch P05-09 ab und ersetzt keine Fach- oder Produktivfreigabe.

## Geschlossene Berliner Monate

Der [PostgreSQL-Test](../../tests/integration/CraftOS.PostgreSql.Tests/PeriodChecks.cs) setzt die Uhr auf einen Tick vor dem 1. März 2027 um 00:00 Uhr in Berlin. Februar ist gesperrt. Genau ab Mitternacht ist er einreichbar. Eine zusätzliche Minute Fahrt im Februar bleibt in allen Fällen getrennt erhalten. Die Arbeit startet am 31. Januar um 23:30 Uhr. Solange die Korrektur offen ist, sperren sowohl die wirksame als auch die vorgeschlagene Fassung die betroffenen Monate.

| Ursprüngliches Ende | Vorgeschlagenes Ende | Entscheidung | Arbeit Januar | Arbeit Februar |
| --- | --- | --- | ---: | ---: |
| 31.01. 23:55 | 01.02. 00:15 | Genehmigt | 30 Min. | 15 Min. |
| 31.01. 23:55 | 01.02. 00:15 | Abgelehnt | 25 Min. | 0 Min. |
| 01.02. 00:15 | 31.01. 23:55 | Genehmigt | 25 Min. | 0 Min. |
| 01.02. 00:15 | 31.01. 23:55 | Abgelehnt | 30 Min. | 15 Min. |

Die [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/PeriodTests.cs) prüfen zusätzlich März und Oktober 2027 mit 743 bzw. 745 Stunden, getrennte Zeitarten, Lücken innerhalb von Schichten und die Teilung einer Zuordnung genau einen Tick vor und nach der Grenze. Der Schnitt erhält dieselbe Quellreferenz. Ein Ende genau auf der Grenze zählt nur im früheren Monat.

## Beobachtungen mit synthetischen Konten am migrierten Host

| Prüfung | Ergebnis |
| --- | --- |
| [Zugang](../../tests/integration/time_periods_smoke.py) | Ohne Einzelrechte, bei entzogenem Gesellschaftszugriff, anderem Mandanten, fehlender oder inaktiver Zuordnung sowie anderer Niederlassung scheitert der jeweilige Zugriff. Auch der Eigentümer kann die eigene Einreichung weder genehmigen noch ablehnen. |
| Wiederholung und Konflikte | Vier identische Anfragen erzeugen je einmal `201` und dreimal `200`. Zwei verschiedene Einreichungen ergeben genau einen offenen Antrag. Änderungen der Zuordnung vor dem Zugriff und Rechteentzug vor einer Wiederholung werden berücksichtigt. |
| Änderungen während der Prüfung | Erfassung, Auftragszuordnung und Korrekturantrag standen jeweils vor einer Entscheidung an derselben Personensperre. Die nachfolgende Genehmigung ergab `409`, die Ablehnung blieb möglich. Die alte genehmigte Version blieb unverändert. Entfällt die letzte Viertelstunde eines genehmigten April, kann ein leerer Folgestand mit Vorgängerreferenz genehmigt werden. |
| [Ausgeblendete Zuordnung](../../tests/integration/own_allocations_smoke.py) | Nach Entzug der Baustellensicht und der Projektrechte enthält der gespeicherte Quellenstand weiterhin die Zuordnung über 15 Minuten und einen Tick, exakt auf zwei Monate verteilt. Beide Ansichten zeigen ausschließlich tatsächliche Zeiten. Eine weitere Zuordnung allein ermöglicht einen neuen Stand ohne Änderung der Arbeit oder der Projektwerte. |
| Reine Zuordnungsänderung | 08:00–10:00 Uhr Arbeit mit 75 Minuten Zuordnung, davon 45 abrechenbar, einreichen. Die weitere abrechenbare Zuordnung 09:15–09:30 Uhr ergibt 90/60 bei weiterhin 120 Minuten Arbeit und Korrekturversion 0. Der frühere Antrag ist überholt, die Genehmigung liefert `409`. Erst nach Ablehnung und erneuter Einreichung wird die neue Menge bestätigt. Beide Quellenstände bleiben getrennt erhalten. |
| [Chromium](../../tests/e2e/time-periods.spec.ts) | Lokale Anmeldung, **Personal & Planung → Eigene Zeiten**, Oktober 2025 laden. Vom ersten 02:30 Uhr bis zum zweiten 02:30 Uhr plus ein Tick am 26. Oktober ergeben sich 1 Std. und 100 ns Arbeit. Dazu kommen 10 Min. Fahrt, 15 Min. Pause und 5 Min. Lücke. Eine zweite Person genehmigt. Nach erneuter Anmeldung und zusätzlicher Arbeitsminute wird der Folgestand abgelehnt. Der Verlauf enthält beide Entscheidungen. Gerätezeitzone New York, Tastatur, Fokus, 390 Pixel Breite und automatisierte axe-Prüfung sind abgedeckt. |
| [Migration](../operations/LOCAL-BACKEND.md#p05-09--monatszeiten) und [Wiederanlauf](../operations/RECOVERY.md#p05-09--monatszeiten) | Mit dem [bisherigen Host](https://github.com/rygos/CraftOS/commit/91f8e80a7586795f5e0059c6c069728f6e5156d6) eine Verlängerung über Mitternacht genehmigt. Nach dem Upgrade bleiben Original-, Korrektur-ID und Version erhalten. Zweiter Migrationslauf und erneuter Bootstrap gelingen. Nach `pg_dump` und `pg_restore` in eine leere Datenbank sind Zeitstände, Entscheidungen, Konflikte und Rechteprüfung identisch. Der neu gestartete Host bestätigt die ursprünglichen Quittungen. |

## Ausführung und Grenzen

- Release-Build und EF-Modellvergleich waren erfolgreich. Die fünf gezielten Fälle und alle 749 .NET-Unit-Tests bestanden. Der PostgreSQL-Test wurde separat gebaut. Die lokale Ausführung von `TimeTrackingChecks.VerifyAsync` verwendete dieselben Prüfroutinen mit PostgreSQL 18.7 und getrennten Laufzeit- und Migrationsrollen. Für die vier Varianten entstanden acht Monatsstände und acht Entscheidungen.
- Die lokale Hostprüfung verwendete eine flüchtige, ausschließlich lokale PostgreSQL-18.7-Instanz. Wegen des verfügbaren Platzes für den lokalen Containerbau liefen die Prüfungen direkt gegen die Datenbank. `verify_own_times`, `verify_own_allocations`, `verify_corrections`, `verify_periods` und alle sechs zugehörigen Chromium-Fälle bestanden. Die lokale Kaltabfrage des OpenAPI-Dokuments nutzte eine längere Wartezeit.
- Ergänzend lieferte die Liste 21 weitere offene Anträge in Seiten zu 20 und einem Eintrag ohne Dopplung. Im Wiederherstellungstest stimmten unter anderem alle 37 Einreichungen, 37 Quellenstände, 37 Entscheidungen und vier Konfliktvermerke überein.
- Web-Build, Typprüfungen und 135 Webtests einschließlich [Formularzuständen](../../apps/web/src/TimePeriodPanels.test.tsx) waren erfolgreich. Die vier regulären CI-Jobs einschließlich des vollständigen Podman-Laufs sind am jeweiligen Pull-Request-Commit zu prüfen. Manuelle Screenreader-Tests und produktive Daten waren kein Teil der Prüfung.
