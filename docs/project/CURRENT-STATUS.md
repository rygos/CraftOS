# Aktueller Projektstatus

Stand: 2026-12-16 · Phase P00 · Arbeitsbranch `feature/p00-17-referenzdaten`

| Paket | Status | Nachweis bzw. Voraussetzung |
| --- | --- | --- |
| P00-01 | TECHNICALLY_COMPLETE | Anforderungsbaseline, Projektauftrag, Masterplan, initiale Matrix und Backlog; [lokales Abnahmeprotokoll](../testing/P00-01-ACCEPTANCE.md). Keine Remote-CI und keine Produktivfreigabe. |
| P00-02 | TECHNICALLY_COMPLETE | Monorepo und Git-Konventionen lokal umgesetzt; [Abnahmeprotokoll](../testing/P00-02-ACCEPTANCE.md). Privates GitHub-Ziel und [Issue #1](https://github.com/rygos/CraftOS/issues/1) verifiziert. Serverseitiger Branchschutz bleibt offen (BL-002). |
| P00-03 | TECHNICALLY_COMPLETE | [Technologiebaseline](TECHNOLOGY-BASELINE.md), Paket- und Lizenzprüfung, gepinnte Backend-/Web-Proben und [Abnahmeprotokoll](../testing/P00-03-ACCEPTANCE.md). Native Mobile-, Container- und Produktivnachweise bleiben Folgepaketen zugeordnet. |
| P00-04 | TECHNICALLY_COMPLETE | [Modularchitektur](../architecture/OVERVIEW.md), [Modulregister](../architecture/module-registry.json), [Ereignisverträge](../api/events/README.md) und [Abnahmeprotokoll](../testing/P00-04-ACCEPTANCE.md). Geprüfte Entwurfsartefakte, keine Zustellungsruntime. |
| P00-05 | TECHNICALLY_COMPLETE | [Datenmodell](../architecture/DATA-MODEL.md), Entitätenkatalog und Migrationskonventionen; PostgreSQL-Referenz lokal ausgeführt. [Abnahmeprotokoll](../testing/P00-05-ACCEPTANCE.md). Keine Produktionsmigrationen. |
| P00-06 | TECHNICALLY_COMPLETE | [Entwicklungsumgebung](../operations/INSTALLATION.md) mit Rootless Podman, drei gepinnten Diensten und [lokaler Abnahme](../testing/P00-06-ACCEPTANCE.md). Native Docker Engine nicht geprüft; keine Produktivfreigabe. |
| P00-07 | TECHNICALLY_COMPLETE | [Startbarer ASP.NET-Core-Host](../operations/LOCAL-BACKEND.md), System-API und erster EF-Migrator mit getrennten DB-Rollen. [Lokale Abnahme](../testing/P00-07-ACCEPTANCE.md), keine Fachanwendung. |
| P00-08 | TECHNICALLY_COMPLETE | [Startbare React-Grundanwendung](../operations/LOCAL-WEB.md) mit Typprüfung, Vitest und geprüftem System-API-Check. [Lokale Abnahme](../testing/P00-08-ACCEPTANCE.md). Kein Designsystem und kein Browser-E2E. |
| P00-09 | TECHNICALLY_COMPLETE | [Flutter-Grundanwendung](../operations/LOCAL-MOBILE.md) für Linux: Analyse, 9 Tests und Release-Build. [Lokale Abnahme](../testing/P00-09-ACCEPTANCE.md). Keine Android-/iOS-Geräte und keine Offline-Datenbank. |
| P00-10 | TECHNICALLY_COMPLETE | [Gehosteter CI-Lauf grün](https://github.com/rygos/CraftOS/actions/runs/49668504876); [Prüfprotokoll](../testing/P00-10-ACCEPTANCE.md). Serverseitige Pflichtchecks bleiben durch BL-002 blockiert. |
| P00-11 | TECHNICALLY_COMPLETE | [Testinfrastruktur](../testing/TEST-INFRASTRUCTURE.md) lokal und gehostet geprüft; über [Sammel-PR #21](https://github.com/rygos/CraftOS/pull/21) in `main` integriert. |
| P00-12 | TECHNICALLY_COMPLETE | [Designsystem für React und Flutter](../architecture/DESIGN-SYSTEM.md), [lokale Prüfung](../testing/P00-12-ACCEPTANCE.md) und [grüne GitHub-CI](https://github.com/rygos/CraftOS/actions/runs/49772752067). [PR #22](https://github.com/rygos/CraftOS/pull/22) ist in `main` integriert. |
| P00-13 | TECHNICALLY_COMPLETE | [PR #23](https://github.com/rygos/CraftOS/pull/23) in `main`; [CI grün](https://github.com/rygos/CraftOS/actions/runs/49790375607). [Monitoring-Prüfprotokoll](../testing/P00-13-ACCEPTANCE.md); keine Produktionsfreigabe. |
| P00-14 | TECHNICALLY_COMPLETE | [PR #24](https://github.com/rygos/CraftOS/pull/24) in `main` (`cd13c04`), [CI grün](https://github.com/rygos/CraftOS/actions/runs/49798751819). [Prüfprotokoll](../testing/P00-14-ACCEPTANCE.md); keine fachliche oder produktive Sicherheitsabnahme. |
| P00-15 | TECHNICALLY_COMPLETE | [Compliance-Register](../compliance/REGISTER.md) über [PR #25](https://github.com/rygos/CraftOS/pull/25) in `main` (`0104bd6`). [Prüfprotokoll](../testing/P00-15-ACCEPTANCE.md); Fachprüfungen offen. |
| P00-16 | TECHNICALLY_COMPLETE | [Feature-Backlog M01–M37](FEATURE-BACKLOG.md): 779 Zeilen zugeordnet. [Lokale Prüfung](../testing/P00-16-ACCEPTANCE.md), [PR-CI grün](https://github.com/rygos/CraftOS/actions/runs/49893212339), [PR #26](https://github.com/rygos/CraftOS/pull/26) in `main` (`72ee726`). Original-IDs offen (BL-001). |
| P00-17 | TESTING | [Synthetische Referenzdaten und fünf Lastprofile](../testing/REFERENCE-DATA.md). [Lokale Prüfung](../testing/P00-17-ACCEPTANCE.md) einschließlich PostgreSQL-Kurztests und längerem SQL-Lauf für `medium`; keine ERP-Leistungsabnahme. |
| P00-18 | PLANNED | Architekturabnahme nach P00-01 bis P00-17. |
| P01–P19 | PLANNED | P00-Abnahme und jeweilige Vorgängerphasen erforderlich. |

## Nächste freigegebene Arbeiten

1. Nach den [fehlgeschlagenen Compose-Starts auf `main`](https://github.com/rygos/CraftOS/actions/runs/49894374642) die leere Registry-Konfiguration im PR und auf `main` prüfen. Für P00-18 die Abnahmen und verbleibenden Grenzen der Grundlagenpakete zusammenführen.
2. Prüfrollen je Compliance-Bereich besetzen; fachliche Nachweise bei den Folgepaketen führen. Monitoring-Image-Befunde vor jeder Produktionsfreigabe abarbeiten.
3. Nach Übergabe des Katalogs Original-IDs zusätzlich zu den lokalen Referenzen übernehmen (BL-001). P00-18 setzt die Abnahme sämtlicher vorheriger P00-Pakete voraus.

Ein grüner GitHub-Lauf ersetzt weder Review noch serverseitigen Branchschutz (BL-002). Manuelle Screenreader- und Geräteabnahmen sind separat durchzuführen.

Siehe [Blocker und externe Voraussetzungen](BLOCKERS.md).
