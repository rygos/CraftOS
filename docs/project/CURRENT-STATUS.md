# Aktueller Projektstatus

Stand: 2026-12-15 · Phase P00 · Arbeitsbranch `feat/p00-06-dev-compose`

| Paket | Status | Nachweis bzw. Voraussetzung |
| --- | --- | --- |
| P00-01 | TECHNICALLY_COMPLETE | Anforderungsbaseline, Projektauftrag, Masterplan, initiale Matrix und Backlog; [lokales Abnahmeprotokoll](../testing/P00-01-ACCEPTANCE.md). Keine Remote-CI und keine Produktivfreigabe. |
| P00-02 | TECHNICALLY_COMPLETE | Monorepo und Git-Konventionen lokal umgesetzt; [Abnahmeprotokoll](../testing/P00-02-ACCEPTANCE.md). Privates GitHub-Ziel und [Issue #1](https://github.com/rygos/CraftOS/issues/1) verifiziert. Serverseitiger Branchschutz bleibt offen (BL-002). |
| P00-03 | TECHNICALLY_COMPLETE | [Technologiebaseline](TECHNOLOGY-BASELINE.md), Paket- und Lizenzprüfung, gepinnte Backend-/Web-Proben und [Abnahmeprotokoll](../testing/P00-03-ACCEPTANCE.md). Native Mobile-, Container- und Produktivnachweise bleiben Folgepaketen zugeordnet. |
| P00-04 | TECHNICALLY_COMPLETE | [Modularchitektur](../architecture/OVERVIEW.md), [Modulregister](../architecture/module-registry.json), [Ereignisverträge](../api/events/README.md) und [Abnahmeprotokoll](../testing/P00-04-ACCEPTANCE.md). Geprüfte Entwurfsartefakte, keine Zustellungsruntime. |
| P00-05 | TECHNICALLY_COMPLETE | [Datenmodell](../architecture/DATA-MODEL.md), Entitätenkatalog und Migrationskonventionen; PostgreSQL-Referenz lokal ausgeführt. [Abnahmeprotokoll](../testing/P00-05-ACCEPTANCE.md). Keine Produktionsmigrationen. |
| P00-06 | TECHNICALLY_COMPLETE | [Entwicklungsumgebung](../operations/INSTALLATION.md) mit Rootless Podman, drei gepinnten Diensten und [lokaler Abnahme](../testing/P00-06-ACCEPTANCE.md). Native Docker Engine nicht geprüft; keine Produktivfreigabe. |
| P00-07 | READY | ASP.NET-Core-Host, PostgreSQL-/EF-Anbindung und getrennte Laufzeit-/Migrationsrollen auf dieser Umgebung aufsetzen. |
| P00-08–P00-18 | PLANNED | Fortsetzung gemäß [Backlog](BACKLOG.md); insbesondere ersetzt dieser Stand nicht das detaillierte Feature-Backlog aus P00-16 oder die Architekturabnahme aus P00-18. |
| P01–P19 | PLANNED | P00-Abnahme und jeweilige Vorgängerphasen erforderlich. |

## Nächste freigegebene Arbeiten

1. P00-07: ASP.NET-Core-Grundanwendung mit PostgreSQL-/EF-Anbindung und getrennten Datenbankrollen umsetzen.
2. P00-08: React-Grundanwendung auf vorbereiteter API-Basis anbinden.

P00-06 baut auf dem noch nicht in `main` integrierten Stand aus P00-02 bis P00-05 auf. Pull Requests und serverseitiger Branchschutz bleiben getrennt von der technischen Abnahme. GitHub Actions wird in P00-10 eingerichtet.

Siehe [Blocker und externe Voraussetzungen](BLOCKERS.md).
