# Aktueller Projektstatus

Stand: 2026-12-15 · Phase P00 · Arbeitsbranch `docs/p00-05-datenmodell`

| Paket | Status | Nachweis bzw. Voraussetzung |
| --- | --- | --- |
| P00-01 | TECHNICALLY_COMPLETE | Anforderungsbaseline, Projektauftrag, Masterplan, initiale Matrix und Backlog; [lokales Abnahmeprotokoll](../testing/P00-01-ACCEPTANCE.md). Keine Remote-CI und keine Produktivfreigabe. |
| P00-02 | TECHNICALLY_COMPLETE | Monorepo und Git-Konventionen lokal umgesetzt; [Abnahmeprotokoll](../testing/P00-02-ACCEPTANCE.md). Privates GitHub-Ziel und [Issue #1](https://github.com/rygos/CraftOS/issues/1) verifiziert. Serverseitiger Branchschutz bleibt offen (BL-002). |
| P00-03 | TECHNICALLY_COMPLETE | [Technologiebaseline](TECHNOLOGY-BASELINE.md), Paket- und Lizenzprüfung, gepinnte Backend-/Web-Proben und [Abnahmeprotokoll](../testing/P00-03-ACCEPTANCE.md). Native Mobile-, Container- und Produktivnachweise bleiben Folgepaketen zugeordnet. |
| P00-04 | TECHNICALLY_COMPLETE | [Modularchitektur](../architecture/OVERVIEW.md), [Modulregister](../architecture/module-registry.json), [Ereignisverträge](../api/events/README.md) und [Abnahmeprotokoll](../testing/P00-04-ACCEPTANCE.md). Geprüfte Entwurfsartefakte, keine Zustellungsruntime. |
| P00-05 | TECHNICALLY_COMPLETE | [Datenmodell](../architecture/DATA-MODEL.md), Entitätenkatalog und Migrationskonventionen; PostgreSQL-Referenz lokal ausgeführt. [Abnahmeprotokoll](../testing/P00-05-ACCEPTANCE.md). Keine Produktionsmigrationen. |
| P00-06 | READY | Docker-Entwicklungsumgebung auf Basis der freigegebenen Referenzen und Rollen-/Migrationskonventionen aufbauen. |
| P00-07–P00-18 | PLANNED | Fortsetzung gemäß [Backlog](BACKLOG.md); insbesondere ersetzt dieser Stand nicht das detaillierte Feature-Backlog aus P00-16 oder die Architekturabnahme aus P00-18. |
| P01–P19 | PLANNED | P00-Abnahme und jeweilige Vorgängerphasen erforderlich. |

## Nächste freigegebene Arbeiten

1. P00-06: Docker-Entwicklungsumgebung mit gepinntem PostgreSQL, lokalem Start-/Stopp-Verfahren und secretreier Repository-Konfiguration aufbauen.
2. P00-07: Nach startbarer Entwicklungsumgebung die ASP.NET-Core-Grundanwendung samt PostgreSQL-/EF-Anbindung umsetzen.

P00-05 baut auf dem noch nicht in `main` integrierten Stand aus P00-02 bis P00-04 auf. Pull Requests und serverseitiger Branchschutz bleiben getrennt von der technischen Abnahme. GitHub Actions wird in P00-10 eingerichtet.

Siehe [Blocker und externe Voraussetzungen](BLOCKERS.md).
