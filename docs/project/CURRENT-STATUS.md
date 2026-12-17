# Aktueller Projektstatus

Stand: 2026-12-17 · P00 technisch abgenommen auf `4abb335`, integriert über `cd88938` · P01 in Arbeit · [Abnahmematrix](../testing/ACCEPTANCE-MATRIX.md)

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
| P00-16 | TECHNICALLY_COMPLETE | [Feature-Backlog M01–M37](FEATURE-BACKLOG.md): 779 Zeilen zugeordnet. [Lokale Prüfung](../testing/P00-16-ACCEPTANCE.md), [PR-CI grün](https://github.com/rygos/CraftOS/actions/runs/49893212339), [PR #26](https://github.com/rygos/CraftOS/pull/26) in `main` (`72ee726`). [Bestehende IDs verbindlich](PROJECT-SCOPE.md), BL-001 geschlossen. |
| P00-17 | TECHNICALLY_COMPLETE | [Referenzdaten und fünf Lastprofile](../testing/REFERENCE-DATA.md), [Prüfprotokoll](../testing/P00-17-ACCEPTANCE.md). [PR #27](https://github.com/rygos/CraftOS/pull/27) mit CI-Korrektur in `main` (`4abb335`); keine ERP-Leistungsabnahme. |
| P00-18 | TECHNICALLY_COMPLETE | [Architekturabnahme](../testing/P00-18-ACCEPTANCE.md): alle sieben Kriterien belegt. [PR #29](https://github.com/rygos/CraftOS/pull/29) in `main` (`cd88938`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49910944413). Keine Produktionsfreigabe. |
| P01-01 | TECHNICALLY_COMPLETE | [Mandantenverwaltung](../testing/P01-01-ACCEPTANCE.md) über [PR #31](https://github.com/rygos/CraftOS/pull/31) in `main` (`fbcf893`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49923231951). |
| P01-02 | TECHNICALLY_COMPLETE | [Gesellschaften und Niederlassungen](../testing/P01-02-ACCEPTANCE.md) über [PR #33](https://github.com/rygos/CraftOS/pull/33) in `main` (`f5bf103`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49927255372). |
| P01-03 | TECHNICALLY_COMPLETE | [Abteilungen und Teams](../testing/P01-03-ACCEPTANCE.md) über [PR #36](https://github.com/rygos/CraftOS/pull/36) in `main` (`dd3dd48`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49929713485). |
| P01-04 | TECHNICALLY_COMPLETE | [Benutzerverwaltung](../testing/P01-04-ACCEPTANCE.md) über [PR #38](https://github.com/rygos/CraftOS/pull/38) in `main` (`578dadf`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49932490104). |
| P01-05 | TECHNICALLY_COMPLETE | [Authentifizierung](../testing/P01-05-ACCEPTANCE.md) über [PR #39](https://github.com/rygos/CraftOS/pull/39) in `main` (`1972a5e`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49935351026). |
| P01-06 | TECHNICALLY_COMPLETE | [Rollen und Rechte](../testing/P01-06-ACCEPTANCE.md) über [PR #41](https://github.com/rygos/CraftOS/pull/41) in `main` (`3192ddc`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49938420767). |
| P01-07 | TECHNICALLY_COMPLETE | [Datensatz- und Feldberechtigungen](../testing/P01-07-ACCEPTANCE.md) über [PR #44](https://github.com/rygos/CraftOS/pull/44) in `main` (`ed4c056`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49940886244). |
| P01-08 | TECHNICALLY_COMPLETE | [MFA und Passkeys](../testing/P01-08-ACCEPTANCE.md) über [PR #46](https://github.com/rygos/CraftOS/pull/46) in `main` (`124c973`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49943729327). |
| P01-09 | TECHNICALLY_COMPLETE | [SSO und externe Identitätsanbieter](../testing/P01-09-ACCEPTANCE.md) über [PR #48](https://github.com/rygos/CraftOS/pull/48) in `main` (`15b1662`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49949172586). |
| P01-10 | TECHNICALLY_COMPLETE | [Audit-Protokollierung](../testing/P01-10-ACCEPTANCE.md) über [PR #50](https://github.com/rygos/CraftOS/pull/50) in `main` (`2a1693e`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49951750369). |
| P01-11 | TECHNICALLY_COMPLETE | [Mandantenspezifische Konfiguration](../testing/P01-11-ACCEPTANCE.md) über [PR #52](https://github.com/rygos/CraftOS/pull/52) in `main` (`92e1ef7`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49954569333). Die deutsche Fachfreigabe [REQ-M32-L1288](BLOCKERS.md#deutsche-fachabnahme-ab-p01-11) ist offen. |
| P01-12 | TECHNICALLY_COMPLETE | [Einrichtungsassistent](../testing/P01-12-ACCEPTANCE.md) über [PR #54](https://github.com/rygos/CraftOS/pull/54) in `main` (`e42388b`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49957046256). |
| P01-13 | TECHNICALLY_COMPLETE | [Datenschutzfunktionen](../testing/P01-13-ACCEPTANCE.md) über [PR #56](https://github.com/rygos/CraftOS/pull/56) in `main` (`e842478`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49962191422). |
| P01-14 | TECHNICALLY_COMPLETE | [Backup und Restore](../testing/P01-14-ACCEPTANCE.md) über [PR #58](https://github.com/rygos/CraftOS/pull/58) in `main` (`3e13d5f`), [alle vier CI-Jobs erfolgreich](https://github.com/rygos/CraftOS/actions/runs/49965132140). |
| P01-15 | TESTING | [Mandantentrennungs- und Sicherheitstests #57](https://github.com/rygos/CraftOS/issues/57) mit [lokalem Nachweis](../testing/P01-15-ACCEPTANCE.md). |
| Übrige Pakete P02–P19 | PLANNED | Jeweilige Vorgänger und Freigaben gemäß [Backlog](BACKLOG.md). |

## Nächste freigegebene Arbeiten

1. Nach der Integration von P01-15 folgt das Paket [Kundenstamm](BACKLOG.md#p02-01).
2. Prüfrollen je Compliance-Bereich besetzen; fachliche Nachweise bei den Folgepaketen führen. Monitoring-Image-Befunde vor jeder Produktionsfreigabe abarbeiten.
3. Podman bleibt Standard; native Docker-Kompatibilität ist optional. Android- und iOS-Geräteabnahme in [P06-17](BACKLOG.md#p06-17) durchführen (BL-003). Die betroffenen Container-Images bleiben für Produktion gesperrt (BL-004).

Der bisherige [PR-Prozess](../../CONTRIBUTING.md#review-und-branchschutz) bleibt ohne Tarifwechsel verbindlich. Review und alle vier CI-Jobs vor dem Merge manuell prüfen; serverseitiger Branchschutz fehlt weiterhin (BL-002). Die manuelle Screenreader-Abnahme bleibt separat.

Siehe [Blocker und externe Voraussetzungen](BLOCKERS.md).
