# Monitoring und strukturierte Logs (P00-13)

## Host

Der ASP.NET-Host schreibt JSON nach stdout. Ereignis `1301` (`CraftOS.Host.Requests`) enthält `Route`, `StatusCode`, `DurationMs` und `TraceId`. Nur `/api/v1/system/info`, `/health/live` und `/health/ready` sind eigene Routenwerte; alles andere ergibt `other`. Keine Request-Header, Query-Strings, Bodies, beliebige Pfade, SQL, Provider-Exceptions oder Verbindungsparameter in diesem Ereignis. Framework-Request- und Provider-Kategorien sind im Standardprofil ausgeblendet. Diese Betriebslogs sind kein Audit-Journal.

Ohne `CRAFTOS_OTLP_ENDPOINT` startet der Host ohne Export. Für den lokalen Export vor dem [Hoststart](LOCAL-BACKEND.md) `export CRAFTOS_OTLP_ENDPOINT=http://127.0.0.1:14318` setzen. Erlaubt ist nur ein expliziter HTTP-Loopback-Ursprung auf einem unprivilegierten Port, ohne Pfad, Zugangsdaten, Query oder Fragment. Der Exporter nutzt HTTP/Protobuf, keine Weiterleitungen, keinen Proxy und eine kurze Zeitgrenze. Exportiert werden selbst instrumentierte Requests (Trace und Metriken), keine Logs. Die IDs erlauben eine lokale Korrelation; verteilte Traces über weitere Dienste sind nicht Gegenstand dieses Pakets. Telemetrie verändert den HTTP-Vertrag und die DB-Readiness nicht.

## Optionaler Entwicklungs-Pod

Nur für synthetische, lokale Entwicklung. Rootless Podman, Linux/amd64, Bash, Python 3.10+ und curl. Die drei Images separat beziehen; sie werden nicht mit CraftOS ausgeliefert. Prometheus und der Scrape-Port des Collectors bleiben im Pod. Ausschließlich der OTLP-Port `14318` (ohne Authentifizierung, nur auf Host-Loopback) und die Grafana-Oberfläche `13000` (lokaler Login) werden veröffentlicht. Loopback ist keine Benutzergrenze: nicht auf gemeinsam administrierten Rechnern oder mit produktiven Daten betreiben.

Vom Repository-Root:

```sh
podman pull docker.io/otel/opentelemetry-collector-contrib@sha256:cdae41ea60d3fda9039c190dfa63a520258087b16cfaef4aae5e4777ba739a5f
podman pull docker.io/prom/prometheus@sha256:a6f2ddb4d32d78318cb4b13444db5bc15121785be19b74599ae1067a9a20761c
podman pull docker.io/grafana/grafana@sha256:0dcf4655bb133fe9f477dadc16c89b28d3da234b4598221ea693c391ac0d68b2
```

Ein eigenes Grafana-Adminpasswort in einer privaten Datei außerhalb des Repositorys bereitstellen (24–256 Byte, Modus `0600`, eigener Benutzer als Eigentümer); `bash infrastructure/monitoring/monitoring.sh up /absoluter/pfad/zur/datei` liest es über ein Podman-Secret ein. Es steht weder in Podmans Argumenten noch in der Containerkonfiguration; der Grafana-Entrypoint lädt das Secret beim Start in die Umgebung des Grafana-Prozesses. Dieser Prozess und sein Speicher gehören zur lokalen Vertrauensgrenze. Dann den Host mit gesetztem Exportziel starten, `/api/v1/system/info` oder `/health/ready` aufrufen und nach zwei Scrape-Intervallen in `http://127.0.0.1:13000` als `admin` anmelden. Unter „CraftOS → CraftOS · Host“ stehen Anfragen nach HTTP-Status, p95-Latenz und 503-Readiness-Fehler. Für Raten und Quantile braucht Prometheus mehrere Messpunkte. Der Collector protokolliert nur die Anzahl empfangener Spans; es gibt keinen Trace-Speicher.

`bash infrastructure/monitoring/monitoring.sh down` entfernt den eigenen Pod und dessen Secret. Metriken und Grafana-Daten liegen auf begrenzten temporären Dateisystemen und gehen dabei verloren. Falls nötig Namen und Ports mit `CRAFTOS_MONITORING_NAME`, `CRAFTOS_MONITORING_OTLP_PORT` und `CRAFTOS_MONITORING_GRAFANA_PORT` vorgeben; beim Stoppen denselben Namen verwenden. Gastzugriff, Registrierung, Update-Telemetrie und automatische Plugin-Installation sind ausgeschaltet; Jaeger ist ausdrücklich deaktiviert. Keine Plugins mit Zugangsdaten in URLs einbinden.

## Prüfungen und Grenzen

Nach einem Release-Build der Solution: `python3 -B tests/integration/monitoring_smoke.py`; nach dem separaten Image-Pull zusätzlich `python3 -B tests/integration/monitoring_stack_smoke.py`. Die zweite Prüfung startet einen eigenen Pod, benutzt synthetische Daten und räumt Pod und Secret wieder auf.

Die [Abnahme](../testing/P00-13-ACCEPTANCE.md) dokumentiert die Sicherheitsbefunde der tatsächlich geprüften Linux/amd64-Images. Kein produktiver Rollout, keine öffentliche Exposition und keine Distribution der Sidecar-Images. Dafür sind unter anderem die Image-Befunde, Grafana-Lizenz-/Pluginauflagen, Authentifizierung/TLS, Zugriff, Aufbewahrung und Alarmierung gesondert zu klären.
