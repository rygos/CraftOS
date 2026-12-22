# PostgreSQL-Integrationstests (P00-11)

Dieses Projekt bleibt absichtlich außerhalb von `CraftOS.slnx`: Der normale .NET-Testlauf benötigt keinen Container-Socket. Die Integration benötigt Linux, rootless Podman, Bash, curl und das in `global.json` gepinnte .NET-SDK. `TMPDIR` muss auf ein privates temporäres Verzeichnis mit ausreichend kurzem Pfad für einen Unix-Socket zeigen.

Aus dem Repository-Root (mit `dotnet` im `PATH`):

```bash
p=tests/integration/CraftOS.PostgreSql.Tests
project="$p/CraftOS.PostgreSql.Tests.csproj"
dotnet restore "$project" --locked-mode
dotnet build "$project" --configuration Release --no-restore
bash "$p/run-podman.sh"

set -o pipefail
dotnet package list --project "$project" --include-transitive --vulnerable --format json --no-restore \
  | python3 -B tools/nuget_audit.py
```

Der Runner verwendet nur einen temporären Podman-API-Unix-Socket in einem Verzeichnis mit Modus `0700`. API-Dienst und Testclient verwenden getrennte temporäre Einstellungen statt der Registry-Anmeldedaten des Anwenders. Podman nutzt einen eigenen Image- und Container-Speicher pro Lauf. Bei einem Abbruch beendet der Runner zuerst die Testprozessgruppe und den API-Dienst. Ryuk bleibt aus: Es benötigt einen Socket-Mount und einen TCP-Rückkanal und wird standardmäßig privilegiert gestartet. Die Tests entsorgen ihre Container selbst; der Runner prüft das und entfernt bei Bedarf nur Container mit der Kennung dieses Laufs. Anschließend gibt er den zuvor als privat verifizierten Speicher frei. Die Runner-Regressionen (`python3 -B tests/integration/CraftOS.PostgreSql.Tests/test_run_podman.py`) prüfen Profilisolation, Ablehnung fremder Speicher, Startfehler und Bereinigung bei SIGTERM mit einem lokalen Unix-API-Ersatz.

Jeder Test startet eine eigene PostgreSQL-18.7-Instanz mit dem Image-Digest aus [`compose.dev.yaml`](../../../infrastructure/docker/compose.dev.yaml) (P00-06). Der zufällige PostgreSQL-Hostport wird ausschließlich an `127.0.0.1` gebunden; die Tests prüfen die effektive Belegung per Container-Inspect. `psql` verwendet im Container Peer-Authentifizierung und die Daten liegen im Tmpfs. Beim ersten Lauf kann Podman das öffentliche Image abrufen. Es werden weder Projektkonfiguration oder `.env` noch bestehende Datenbankzugänge verwendet.

- **Erfolgsfall:** Die unveränderten [`P00-05-Referenzskripte`](../../../tools/probes/p00-05/) werden geordnet in einzelnen Transaktionen angewendet. `verify.sql` prüft unter anderem RLS an zwei synthetischen Mandanten und drei Gesellschaften, abgewiesene Schreibzugriffe und den Verlust des Transaktionskontexts nach Commit und Rollback.
- **Fehlerfall:** `psql` muss die absichtlich fehlerhafte Migration mit Exitcode `3` und SQLSTATE `C0005` zurückweisen. Eine neue Verbindung prüft, dass die angelegte Tabelle nicht zurückblieb und das vorher erfolgreich migrierte Schema erhalten blieb.
- **P05-06** · [Zeitaufzeichnungen](../../../docs/testing/P05-06-INTERVALLE.md) werden in einer eigenen leeren Instanz mit der Modulmigration geprüft. Npgsql verbindet sich über den verifizierten Loopback-Port mit dem zufälligen Testkennwort und deaktiviertem Pooling. Der [Test der Eigenerfassung](OwnTimesheetChecks.cs) übernimmt eine vorhandene Aufzeichnung, migriert erneut und prüft Lesen, Anlegen, Wiederholungen und Konflikte mit einer getrennten Laufzeitrolle. Die Zuordnung ist hier synthetisch. Die [Hostprüfung](../own_times_smoke.py) verwendet die echte Personalzuordnung.
- **P05-09** · Die [Monatsprüfung](PeriodChecks.cs) verwendet dieselbe isolierte Datenbank und Laufzeitrolle. Eine Testuhr erreicht das Berliner Monatsende tickgenau. Verlängerung und Verkürzung einer Schicht über Mitternacht werden jeweils mit Genehmigung, Ablehnung und eigener Rücknahme nach dauerhaftem Niederlassungswechsel geprüft. Dabei bleiben Konfliktvermerke und frühere Genehmigungen erhalten. Die [Hostprüfung](../time_periods_smoke.py) deckt die echte Zuordnung und konkurrierende Anfragen ab.

Die Prüfungen des EF-Produktmigrators, des Npgsql-Poolings und der ERP-Autorisierung bleiben separat.
