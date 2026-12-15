# Abnahmeprotokoll P00-04 – Architekturentscheidungen und Modulgrenzen

Prüfdatum: 2026-12-15 · Basis: P00-03 · Abnahme von Architekturentscheidungen und Designartefakten, nicht einer ERP-Runtime.

| Prüfpunkt | Nachweis | Ergebnis |
| --- | --- | --- |
| Monolith, Modulgrenzen und Eigentum | [Architekturüberblick](../architecture/OVERVIEW.md), [ADR-0003](../adr/0003-modulgrenzen-und-vertraege.md) und [Modulregister](../architecture/module-registry.json): 37 Fachmodule, 34 technische Kontexte und 50 deklarierte synchrone Lesekanten; Soll-IDs, Repository-Pfade und Zyklen geprüft | Bestanden |
| Fachverträge und Mandantenkontext | [Vertragsentwürfe](../architecture/CONTRACTS.md) und [Mandantengrenzen](../architecture/TENANCY.md): Eigentum, Mandant/Gesellschaft, Berechtigungsprüfung, Fehler- und Versionsregeln | Auf Entwurfsebene bestanden |
| Outbox und Zustellung | [ADR-0004](../adr/0004-transaktionale-outbox.md) und [Ereignisarchitektur](../architecture/EVENTS.md): atomarer Commit, mehrfache Zustellung, Inbox, Replay, getrennte Subscriptions und Regeln für externe Effekte | Auf Entwurfsebene bestanden |
| Referenzformat und Negativfälle | [Vier Eventverträge](../api/events/README.md) mit Beispielen; `python3 -B -m unittest discover -s tests/architecture -v`: sechs Tests zu Schemas, Scope, Identität, Datenminimierung, Version und UTC, einschließlich ungültiger Fälle | 6/6 bestanden |
| Regression und Systembild | `python3 tools/project_baseline.py --check` und `python3 -B -m unittest discover -s tests/project -v`: 19 Tests. [Systembild](../architecture/topology.html) im Browser geladen; keine HTTP(S)-Ressourcen angefordert | Bestanden |

Die Prüfung beweist weder laufende Zustellung oder Atomizität noch Mandantentrennung in der Anwendung oder der Datenbank. Keine Runtime-, Integrations-, Last- und Ausfalltests und keine CI-Ausführung in dieser Runde. Physisches Schema und RLS-Konventionen folgen in P00-05; Laufzeittests und Abnahme der Modulgrenzen in P00-11/P01.
