# Abnahmeprotokoll P00-05 – Datenmodell und Datenbankkonventionen

Prüfdatum: 2026-12-15 · Basis: P00-04 · Abnahme von Datenmodell, Konventionen und ausführbarer Referenz, nicht einer ERP-Runtime.

| Prüfpunkt | Nachweis | Ergebnis |
| --- | --- | --- |
| Alle zentralen Entitäten | [Katalog v1](../architecture/data-entities.v1.json): 104 Namen aus § 5.2 in Originalreihenfolge, jeweils mit genau einem registrierten Kontext und explizitem Scope | Drei neue Katalogtests bestanden |
| Datenbankkonventionen | [Datenmodell](../architecture/DATA-MODEL.md), [ADR-0005](../adr/0005-postgres-isolation.md), [Migrationsregeln](../operations/DATABASE-MIGRATIONS.md): Schlüssel, Modulgrenzen, fachliche Revisionen, Finanz-/Zeitdaten, Scope und DDL-Trennung | Als Entwicklungsbaseline dokumentiert |
| PostgreSQL-Integration der Referenz | `bash tools/probes/p00-05/run.sh podman`: PostgreSQL 18.7 (linux/amd64), 29 Prüfmeldungen. Zwei Mandanten, drei Gesellschaften, Eindeutigkeit, zusammengesetzte FKs, Einschränkungen für Lese-/Schreibzugriffe, Rollen und Scope-Verlust nach Commit/Rollback. Absichtlich fehlgeschlagene DDL hinterließ keine Tabelle. | Bestanden |
| Falsch-positiver Rollback-Nachweis | In einer separaten Probenkopie die absichtliche Ausnahme durch einen Syntaxfehler ersetzt, der den erwarteten Text weiterhin enthält. Der alte Runner meldete Erfolg; der korrigierte Runner wies SQLSTATE `42601` ab. | Bestanden |
| Regression | `python3 tools/project_baseline.py --check`, `python3 -m unittest discover -s tests/project -v` und `python3 -m unittest discover -s tests/architecture -v` | Baseline unverändert, 22 Projekt- und 6 Vertragsprüfungen bestanden |

Die Referenz nutzt ausschließlich synthetische Daten und verbindet sich mit keiner bestehenden Datenbank. Die Docker-Variante des Runners, EF-Migrationen, Npgsql-Pooling, ERP-API-/Worker-Berechtigungen, Backups, End-to-End und Lasttests wurden nicht ausgeführt. GitHub Actions wird erst in P00-10 eingerichtet; dieses Protokoll dokumentiert lokale Ausführung und ist keine Produktivfreigabe.
