# ASP.NET-Core-Host lokal starten

P00-07 · .NET SDK 10.0.405 und die [Podman-Entwicklungsumgebung](INSTALLATION.md). Es ist kein Docker erforderlich. Im Repository-Root ausführen; `dotnet --version` muss den im `global.json` gepinnten Stand melden. Wenn die Systeminstallation abweicht, die freigegebene .NET-10-Version separat installieren und ihr `dotnet` im `PATH` wählen; der vorhandene Systemstand muss nicht ersetzt werden.

```sh
python3 tools/dev.py up
python3 tools/bootstrap_host_db.py
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx -c Release --no-restore

CRAFTOS_DB_MIGRATION_FILE="$PWD/.craftos-dev/host-migration.conn" \
  dotnet src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll

ASPNETCORE_ENVIRONMENT=Development \
CRAFTOS_DB_RUNTIME_FILE="$PWD/.craftos-dev/host-runtime.conn" \
  dotnet src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll --urls http://127.0.0.1:5180
```

In einem zweiten Terminal:

```sh
curl -fsS http://127.0.0.1:5180/api/v1/system/info
curl -fsS http://127.0.0.1:5180/health/ready
curl -fsS http://127.0.0.1:5180/openapi/v1.json
```

Zum Stoppen `Ctrl+C` im Host-Terminal, danach `python3 tools/dev.py down`. `down` erhält die Datenvolumes. Einen neuen Podman-Hostport nach Einrichtung nicht mit bestehenden Verbindungsdateien vermischen: Der Bootstrap meldet bewusst einen Konflikt, statt bestehende Credentials still zu ersetzen. Für einen zweiten Stack einen separaten Checkout und separate Ports verwenden.

## Datenbankrollen und Konfiguration

`bootstrap_host_db.py` ist ausschließlich für diesen lokalen Rootless-Podman-Checkout vorgesehen. Es ermittelt den PostgreSQL-Container anhand der projektspezifischen Compose-Labels und stellt die Rollen vom Container aus bereit. Die beiden zufälligen Passwörter werden in separaten, Git-ignorierten Dateien mit Modus `0600` gespeichert. Die Rollenprovisionierung sendet nur gesalzene SCRAM-Verifier an PostgreSQL, keine Klartextpasswörter. Verifier bleiben vertraulich und dürfen auch durch externe SQL- oder Audit-Logger nicht aufgezeichnet werden. `CRAFTOS_DB_RUNTIME_FILE` und `CRAFTOS_DB_MIGRATION_FILE` enthalten nur Dateipfade. Keine Dateiwerte in Logs, Tickets oder Shell-Argumente kopieren. Der Host bekommt nur den Pfad zur Runtime-Datei; derselbe lokale Unix-Benutzer kann technisch beide Dateien lesen. Für echte Betriebssystem-Isolation sind getrennte Dienstidentitäten oder getrennte Secret-Mounts nötig.

- `postgres`: lokaler Entwicklungs-Bootstrap; nicht als ERP-Verbindung verwendbar.
- `craftos_host_owner`: `NOLOGIN`, Eigentümer des Schemas und der Objekte. `craftos_host_migrator` kann die Rolle gezielt annehmen; er erbt ihre Rechte nicht.
- `craftos_host_runtime`: liest nur das für Readiness nötige Host-Artefakt. Kein Zugriff auf das Migrationsjournal, kein DDL und keine Mitgliedschaft in anderen Rollen, auch nicht ohne Rechtevererbung. Bootstrap und Readiness lehnen unerwartete Laufzeitrechte auf Capability und Journal auch auf Spaltenebene ab. Der Host migriert beim Start nicht.[1]

Lokal wird eine numerische Loopback-Adresse verwendet. Verbindungen außerhalb des numerischen Loopbacks verlangen `SSL Mode=VerifyFull` in der Connection-Datei; optional `Root Certificate`. Npgsql prüft bei `VerifyFull` Zertifikat und Hostnamen.[3] Ein externes TLS-Deployment wurde in diesem Paket nicht abgenommen.

Der Migrator setzt die Sperre und die Owner-Rolle auf genau einer offenen, nicht gepoolten PostgreSQL-Verbindung. Eine konkurrierende Instanz beendet sich mit Exitcode `2`; Fehler beenden sich mit `1`. Die Session-Sperre endet automatisch mit der Verbindung.[2] EF führt das Journal unter `craftos_host.__ef_migrations_history`; weder `EnsureCreated` noch ein Auto-Apply im Webprozess sind erlaubt. Zur Generierung einer neuen Migration `dotnet tool restore` und `dotnet ef migrations add <Name> --project src/Host/Persistence --startup-project src/Host/Migrator` verwenden. Anwenden nur über den CraftOS-Migrator mit eigenen Rechten.

## Abnahme reproduzieren

Nach dem Release-Build:

```sh
dotnet test --solution CraftOS.slnx --configuration Release --no-build
python3 tests/integration/host_smoke.py
```

Für den Integrationstest `dotnet` aus dem gepinnten SDK und `psql` im `PATH` halten. Der Test erzeugt einen separaten Stack mit temporären Daten und prüft die tatsächliche Kommunikation über HTTP und PostgreSQL. [Abnahmeprotokoll](../testing/P00-07-ACCEPTANCE.md).

## Sources

[1] https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying
[2] https://www.postgresql.org/docs/18/explicit-locking.html
[3] https://www.npgsql.org/doc/security.html
