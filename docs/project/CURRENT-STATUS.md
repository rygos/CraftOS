# Aktueller Projektstatus

Stand: 2026-12-15 · Phase P00 · Arbeitsbranch `docs/p00-03-technologie-lizenzen`

| Paket | Status | Nachweis bzw. Voraussetzung |
| --- | --- | --- |
| P00-01 | TECHNICALLY_COMPLETE | Anforderungsbaseline, Projektauftrag, Masterplan, initiale Matrix und Backlog; [lokales Abnahmeprotokoll](../testing/P00-01-ACCEPTANCE.md). Keine Remote-CI und keine Produktivfreigabe. |
| P00-02 | TECHNICALLY_COMPLETE | Monorepo und Git-Konventionen lokal umgesetzt; [Abnahmeprotokoll](../testing/P00-02-ACCEPTANCE.md). Privates GitHub-Ziel und [Issue #1](https://github.com/rygos/CraftOS/issues/1) verifiziert. Serverseitiger Branchschutz bleibt offen (BL-002). |
| P00-03 | TECHNICALLY_COMPLETE | [Technologiebaseline](TECHNOLOGY-BASELINE.md), Paket- und Lizenzprüfung, gepinnte Backend-/Web-Proben und [Abnahmeprotokoll](../testing/P00-03-ACCEPTANCE.md). Native Mobile-, Container- und Produktivnachweise bleiben Folgepaketen zugeordnet. |
| P00-04 | READY | Modulgrenzen, fachliche Verträge, Ereignisse und Architekturentscheidungen auf dieser Basis ausarbeiten. |
| P00-05–P00-18 | PLANNED | Fortsetzung gemäß [Backlog](BACKLOG.md); insbesondere ersetzt dieser Stand nicht das detaillierte Feature-Backlog aus P00-16 oder die Architekturabnahme aus P00-18. |
| P01–P19 | PLANNED | P00-Abnahme und jeweilige Vorgängerphasen erforderlich. |

## Nächste freigegebene Arbeiten

1. P00-04: Modulgrenzen und versionierte fachliche Verträge, Ereignisse und Outbox-Konventionen festlegen.
2. P00-05: Tenant-/Gesellschaftszuordnung, PostgreSQL-Datenmodell, Constraint- und Migrationskonventionen festlegen.

P00-03 ist auf dem noch nicht in `main` integrierten P00-02-Stand aufgebaut. Pull Requests und serverseitiger Branchschutz bleiben getrennt von der technischen Abnahme. GitHub Actions wird in P00-10 eingerichtet.

Siehe [Blocker und externe Voraussetzungen](BLOCKERS.md). Es bestehen keine laufenden Hintergrundarbeiten.
