# P00-18 – Architekturabnahme

**Entscheidung vom 16.12.2026: P00 technisch bestanden.** Die Grundlage für P01-01 ist vorhanden. Diese Entscheidung betrifft die Entwicklungsumgebung und die initialen Anwendungen, nicht den produktiven Einsatz eines ERP.

Geprüfter Stand: [main nach PR #27](https://github.com/rygos/CraftOS/commit/4abb335cf64771a7c386bd9edcd19004b59f42d5), Git-Baum `a4c041417b650719d5473332102028b579b6acfa`. Der lokal gebaute PR-Stand `78c114e` und der Merge `4abb335` haben denselben Baum. Die [Abnahmematrix](ACCEPTANCE-MATRIX.md) verlinkt alle 17 Vorgänger und dieses Protokoll. Für den gemeinsamen Stand gelten die folgenden Ergebnisse, nicht der frühere CI-Status in den Einzelprotokollen.

## Entscheidung je Kriterium

| [§ 11, P00](../requirements/MASTER-PROMPT.md#L1740-L1748) | Ergebnis | Ausgeführte Prüfung und Beobachtung |
| --- | --- | --- |
| Reproduzierbar startbare Entwicklungsumgebung. | Bestanden | `python3 -B tests/integration/dev_compose_smoke.py --engine podman` mit rootlosem Podman 6.2.1 und podman-compose 1.6.0: alle drei Dienste nur über Loopback, positive und negative Zugriffe, Down/Up, persistente PostgreSQL- und S3-Daten, flüchtiger Valkey-Cache, Testvolumes entfernt. Standardpfad laut [ADR-0006](../adr/0006-podman-dev-compose.md). |
| Erfolgreiche Builds aller initialen Anwendungen. | Bestanden | Host und Migrator mit .NET SDK 10.0.405, Locked Restore und Release-Build ohne Warnungen oder Fehler. React mit Node 24.24.0, Typprüfung und Vite-Build. Flutter mit gesperrten Abhängigkeiten, Analyse ohne Befund und Linux-x64-Release. Alle drei Build-Pfade lokal und auf GitHub erfolgreich. |
| Funktionierende CI. | Bestanden | [PR #27](https://github.com/rygos/CraftOS/actions/runs/49898447528) und [Push auf main](https://github.com/rygos/CraftOS/actions/runs/49899623847): jeweils `source`, `backend`, `web`, `flutter` erfolgreich. Auf main kein übersprungener Jobschritt. Drei Kandidaten und drei Berichtspakete erzeugt. |
| Dokumentierte Architektur. | Bestanden | [Architektur](../architecture/OVERVIEW.md), [ADRs 0001–0006](../adr/), [Modulregister](../architecture/module-registry.json), [Verträge](../architecture/CONTRACTS.md) und [Datenmodell](../architecture/DATA-MODEL.md) geprüft. 37 Module, 34 technische Kontexte, 50 deklarierte synchrone Lesebeziehungen. Der tatsächliche Release-Build enthält vier Produktionsprojekte und drei erlaubte Kanten: Web → API, Web → Persistence, Migrator → Persistence. |
| Automatisierte Datenbankmigrationen. | Bestanden | `tests/integration/host_smoke.py` gegen PostgreSQL 18.7: Der Host ändert das Schema nicht. Der separate EF-Migrator erkennt Konkurrenz, protokolliert fehlgeschlagenes DDL nicht als Erfolg und hinterlässt auch bei Wiederholung genau einen Migrationseintrag. Readiness wechselt ohne Neustart von 503 auf 200. Unzulässige Runtime-Rechte führen zur Ablehnung. |
| Vollständige Zuordnung der 37 Module zum Backlog. | Bestanden | `tools/project_baseline.py --check` und `tools/feature_backlog.py --check` sowie Auszählung des JSON-Exports: 779 eindeutige Anforderungsreferenzen in 439 Gruppen, 287 verschiedene federführende Arbeitspakete. 771 Zeilen `PLANNED`, acht `IN_PROGRESS`. Kein fachliches Feature wurde mit der Zuordnung als fertig gewertet. |
| Keine fest eingebauten Zugangsdaten. | Bestanden | Markerprüfung und Trivy-Secret-Scan des versionierten Baums sowie CI-Scans der Build-Ausgaben ohne Fund. `tools/dev.py` und `tools/bootstrap_host_db.py` erzeugen Zufallswerte zur Laufzeit. Getrennte private Verbindungsdateien, Bootstrap ohne Klartext in SQL und keine DB-Zugangsdaten in den geprüften Logs. Das Ergebnis gilt für den geprüften Stand und die erfassten Pfade. |

## Regressionen und Nachweise

- **CI:** Beim [vorherigen Stand](https://github.com/rygos/CraftOS/actions/runs/49894374642) scheiterten beide Compose-Starts an der Docker-Hub-Anmeldung. Seit `3fe855d` nutzen die öffentlichen Pulls im Backend-Job eine eigene leere Registry-Konfiguration. Der neue Test schlug vor der Korrektur fehl. Danach gelangen alle drei Pulls lokal und der vollständige Browser- und Image-Pfad in beiden gehosteten Läufen. Keine Prüfung wurde abgeschaltet.
- **Architektur:** 74 Projekttests am abgenommenen Stand, 25 Architekturtests und vier kompilierte Grenztests bestanden. Für `tests/architecture/requirements.txt` wurde CPython 3.12.12 mit `--require-hashes --only-binary=:all:` verwendet. Die erste Installation unter 3.14 wurde wegen des abweichenden Wheels abgewiesen; keine Änderung an den Hashes. MSBuild und Assembly-Metadaten bestätigen die EF-Zuständigkeit in Persistence und die Migration im Migrator.
- **Daten und Betrieb:** 16 xUnit-Tests und zwei gehostete PostgreSQL-Testcontainers-Fälle bestanden. `bash tools/probes/p00-05/run.sh podman` prüfte zwei synthetische Mandanten, drei Gesellschaften, erzwungene RLS, Kontextwechsel und Rollback. `monitoring_smoke.py` bestätigte die Korrelation von Logs und Traces und die Ablehnung unzulässiger Exportziele. Der SQL-Kurzlauf `solo` wurde ohne Fehler wiederholt. Weitere Messwerte: [P00-17](P00-17-ACCEPTANCE.md).
- **Clients:** Acht Vitest-Fälle, Dev-/Preview-Proxy, zehn Flutter-Tests und der im Standardlauf ausgesparte Flutter-Live-Test separat am echten Host bestanden. Sechs Chromium-Designfälle sowie je ein Test vor und nach der Migration lokal erfolgreich. Die drei JUnit-Dateien aus `backend-reports` auf main bestätigen dieselben Fallzahlen ohne Fehler oder Auslassungen. Reproduktion: [Testinfrastruktur](TEST-INFRASTRUCTURE.md), [Backend](../operations/LOCAL-BACKEND.md), [Web](../operations/LOCAL-WEB.md), [Flutter](../operations/LOCAL-MOBILE.md).

## Build-Kandidaten auf main

SHA-256 der Nutzarchive, nicht der GitHub-Download-ZIPs. Nach dem Download aus dem [main-Lauf](https://github.com/rygos/CraftOS/actions/runs/49899623847) wurden alle drei Archive und `BUILD-INFO.txt` mit `sha256sum --check SHA256SUMS` erneut geprüft. Alle Versions- und Commitangaben entsprechen `4abb335` in voller Länge. Das Backend-Archiv stimmt auch mit `backend-reports/backend-image.sha256` aus dem Scan überein. Prüfsummen belegen keine Signatur oder Vertriebsfreigabe.

| Kandidat für `4abb335` | SHA-256 |
| --- | --- |
| Backend Linux/amd64, OCI-Tar | `ada4e11c13e09dcde31df2b61a00aedff6bb97516d8fc51118be1e80353dd40e` |
| Web, tar.gz | `8840bb1ab46f44e06dcc489ed975b56e0d635a957864de08e2a73f922643bd44` |
| Flutter Linux/amd64, tar.gz | `1a61526fa66d4e85adac8f4adccf13dc2104119481ccf54dff866293803814be` |

Die sieben CycloneDX-Inventare der drei Berichtspakete sind befüllt. Trivy 0.77.0, Backend-Datenbankstand 16.12.2026 19:08 UTC: Backend 40 MEDIUM und 5 LOW, keine HIGH oder CRITICAL; Web- und Flutter-Eingabeberichte ohne gemeldete Schwachstellen. Die Entwicklungsimages sind davon getrennt: PostgreSQL 2 CRITICAL und 115 HIGH, Valkey 53 HIGH, SeaweedFS 2 HIGH. Das sind Berichtseinträge, keine deduplizierten Schwachstellen. Die Produktionssperre bleibt bestehen.

## Übergang zu P01

Für die Abnahmedokumentation prüfen zwei zusätzliche [Projekttests](../../tests/project/test_phase_acceptance.py) die eindeutige Verknüpfung der Pakete mit ihren Protokollen und den Abgleich der Kriterien mit dem Original. Damit bestanden lokal 76 Projekttests. Die Tests prüfen die Vollständigkeit der Dokumentation, nicht die Entscheidung selbst.

[P01-01](../project/BACKLOG.md#p01-01) beginnt mit der Mandantenverwaltung (`REQ-M32-L1274`). Die SQL-Referenz belegt keine Isolation der künftigen Fach-API. P01 muss die Einrichtung und den unabhängigen Betrieb zweier Mandanten einschließlich abgewiesener Fremdzugriffe im Anwendungskontext zeigen.

[Entscheidungen des Auftraggebers vom 16.12.2026](../project/BLOCKERS.md): BL-001 ist geschlossen. Der Master-Prompt und die vorhandenen Anforderungs-IDs sind verbindlich. Für BL-002 bleibt der manuell geprüfte PR-Prozess ohne serverseitige Durchsetzung bestehen. Podman ist Standard, Docker optional; die Geräteabnahme folgt in P06-17 (BL-003). Die Produktionssperre für die betroffenen Images bleibt bestehen (BL-004).

Manuelle Barrierefreiheit, Zielhardware-Lasttests, externe Sicherheits-, Lizenz- und Fachprüfungen bleiben eigene Nachweise. Es gilt keine Freigabe nach [P19](../project/RELEASE-CRITERIA.md).
