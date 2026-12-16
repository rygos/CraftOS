# P00-05: ausführbare PostgreSQL-Referenz

Aus dem Repository-Root:

```sh
bash tools/probes/p00-05/run.sh podman
# Alternative mit gleicher OCI-Referenz (hier nicht ausgeführt):
bash tools/probes/p00-05/run.sh docker
```

Die Probe nutzt den Digest der [Technologiebaseline](../../../docs/project/TECHNOLOGY-BASELINE.md) und prüft beim Start PostgreSQL 18.7. Das Image muss beim ersten Lauf ggf. aus der Registry geholt werden. Die Datenbank selbst läuft als unprivilegierter Benutzer in einem kurzlebigen Container ohne Netzwerk, Host-Mount, veröffentlichte Ports oder Zugangsdaten. Clusterdateien und Socket liegen im Container-Tmpfs, der lokale Client nutzt Peer-Authentifizierung. Der Runner lädt nur die SQL-Probe, niemals lokale Einstellungen. Weder produktive noch lokale Bestandsdatenbanken werden angesprochen.

- `001_roles.sql`, `002_organization.sql`: zwei geordnete Transaktionen für Rollen und Organisationsschema. Eigentümer und Laufzeitrolle sind getrennt. Die Probe enthält sechs Tabellen, davon fünf mit erzwungener RLS. Keine Produktionsmigrationen.
- `verify.sql`: zwei fiktive Mandanten und drei Gesellschaften, positive wie negative Lese-/Änderungsfälle, Scopes nach `COMMIT` und `ROLLBACK` auf derselben Verbindung, Fremdschlüssel- und Eindeutigkeitsregeln. Prüfungen liefern `NOTICE: ok - …`; bei unerwartetem Ergebnis bricht der Lauf ab.
- `failing_migration.sql`: markierter Fehler nach Anlegen einer Tabelle. Der Runner verlangt den Skript-Exitcode `3` und den SQLSTATE `C0005` mit dem erwarteten Fehlertext in der eigentlichen `psql`-Diagnose. Eine neue Verbindung prüft, dass die Transaktion die Tabelle nicht hinterließ.

Keine Zusage zur sicheren Ausführung beliebigen SQLs: HTTP-Identitätsprüfung, Npgsql-Pool, Thread-/Queue-Handling, produktiver Migrationszugang und reale Deployment-Verfahren werden hier nicht geprüft. Die für den Runtime-Adapter verbindlichen Regeln stehen in [ADR-0005](../../../docs/adr/0005-postgres-isolation.md).
