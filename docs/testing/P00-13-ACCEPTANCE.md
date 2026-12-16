# Prüfprotokoll P00-13 – Monitoring und strukturierte Logs

Stand: 2026-12-16 · Linux/amd64, lokal auf `feat/p00-13-monitoring`. `TESTING`: lokale Prüfung abgeschlossen, gehosteter Lauf und Integration stehen aus.

| Prüfpfad | Lokaler Nachweis |
| --- | --- |
| Host-Logging | JSON-Ereignis 1301 mit Route, HTTP-Status, Dauer und Trace-ID; beobachtete 200, 503 und 404. Unbekannte Pfade werden `other`. Synthetische Kennungen aus DB-Passwort, Header, Query, Tracestate/Baggage und Pfad fehlen in Logs und Export. |
| OTLP | Lokaler HTTP-/Protobuf-Empfänger sieht Request-Zähler, Histogramm und korrelierende Span-Trace-IDs. Abgelehnt wurden Nicht-Loopback, Query, Userinfo, Pfad, privilegierter Port und HTTPS für dieses lokale Profil. |
| Monitoring-Pod | Collector 0.167.0, Prometheus 3.17.0, Grafana OSS 13.4.0 mit gepinnten Digests. Synthetischer 503-Readiness-Request erscheint als Zähler im echten Prometheus über die Grafana-Datenquelle; Histogramm, Scrape-Status und drei provisionierte Panels geprüft. Collector empfängt Spans. Gastzugriff HTTP 401, kein registriertes Jaeger-Plugin, nur OTLP und Grafana auf Loopback. Pod und Secret entfernt. |
| Regression | Locked Restore und Release-Build, 16 xUnit-Tests und reale MSBuild-/PE-Architekturprüfung erfolgreich. Der Browser-Smoke zeigte weiterhin 503/200, der separate Flutter-Live-Test war grün. NuGet-Audit meldete keine anfälligen Pakete. |

## Image-Evidenz (Entwicklungsprofil)

Trivy 0.77.0, Vulnerability DB vom `2026-12-16T07:07:06Z`, von Podman exportierte Linux/amd64-OCI-Layer, Scanner `vuln,license` mit vollständiger Lizenzsuche. Pro Image wurde ein CycloneDX-Inventar erzeugt. Befunde sind Scanner-Treffer pro Inhalt/Paket, nicht jeweils eindeutige CVEs oder eine Exploitierbarkeitsbewertung.

| Image | Inventory | Scanner-Treffer |
| --- | --- | --- |
| Collector Contrib 0.167.0 | Go-Binary und Lizenzdateien, 1107 SBOM-Komponenten; kein erkanntes Betriebssystem-Inventar | kein Treffer im gescannten Umfang |
| Prometheus 3.17.0 | Go-Binaries und Lizenzdateien, 447 Komponenten; kein erkanntes Betriebssystem-Inventar | 14 HIGH, 2 UNKNOWN |
| Grafana OSS 13.4.0 | Alpine 3.24.4, Go-Binaries und Lizenzdateien, 2000 Komponenten | 121 HIGH, 27 MEDIUM, 10 LOW, 17 UNKNOWN |

Die offenen Befunde verbieten eine Produktionsfreigabe. Die Images werden nicht in CraftOS eingebettet oder verteilt. Grafana-/Collector-/Prometheus-Betrieb, Plattformen außerhalb Linux/amd64, TLS/Fernzugriff, Aufbewahrung, Alerting und Review der produktiven Lizenzauflagen werden nicht durch diesen Lauf abgenommen.

Betrieb, Befehle und Grenzen: [Monitoring](../operations/MONITORING.md).
