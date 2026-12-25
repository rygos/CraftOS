# CraftOS

CraftOS ist ein modulares ERP-System für Handwerksbetriebe.

## Lokales Testlabor

Als normaler Linux-Benutzer (nicht als root oder mit `sudo`) mit Bash, üblichen GNU/Linux-Systemwerkzeugen sowie entweder lokalem rootlosem Podman oder lokaler Docker Engine ab 28 mit BuildKit im Projektverzeichnis `./test.sh` starten. Das Skript baut den lokalen Checkout und startet mit einer frischen synthetischen Testdatenbank. **Strg+C** verwirft die Labordaten. Python, .NET, Node und Compose sind dafür auf dem Host nicht erforderlich.

[Anmelden](docs/operations/TESTLABOR.md) · [Wochenmodell und Tagesauswertung vergleichen](docs/operations/TESTLABOR.md#wochenwerk--wochenmodell) · [Monatszeiten mit zwei Testkonten einreichen und genehmigen](docs/operations/TESTLABOR.md#monatswerk--monatsfreigabe) · [Dienstplan, Projektzeiten und Routenvorschau ausprobieren](docs/operations/TESTLABOR.md#drei-beispiele)

[Echte Web- und Android-Bildschirmaufnahmen](docs/screenshots/README.md) zeigen Beispiele aus dem Testlabor. Für die Android-App im Browser im Projektverzeichnis `./test-mobile.sh --engine docker` oder `./test-mobile.sh --engine podman` ausführen. Kein Android-SDK, Java oder Flutter auf dem Host nötig; Linux x86_64, KVM und die unterstützte Container-Engine gemäß [Android-Testlabor-Anleitung](docs/operations/LOCAL-MOBILE.md#container-android-testlabor-linux-x86_64) sind Voraussetzung.

## Projektstart

- [Dashboard und Dark Mode ausprobieren](docs/user/DASHBOARD.md) · [Web-App starten](docs/operations/LOCAL-WEB.md) · [API für Navigation und Übersicht](docs/api/DASHBOARD-V1.md) · [Gestaltungsregeln für neue Bereiche](DESIGN.md)
- [Mandanten verwalten](docs/user/MANDANTEN.md) · [Lokale Testkonten](docs/operations/LOCAL-BACKEND.md#lokale-testkonten) · [API v1](docs/api/TENANCY-V1.md) · [Grenzen der Mandantentrennung](docs/security/TENANT-ISOLATION.md)
- [Unternehmensstruktur mit Niederlassungen, Abteilungen und Teams](docs/user/ORGANISATION.md) · [Organisations-API](docs/api/ORGANIZATION-V1.md)
- [Profile und Benutzerverwaltung](docs/user/BENUTZER.md) · [API v1](docs/api/USERS-V1.md) · [Identitätsmodell](docs/architecture/IDENTITY.md)
- [Anmelden und Geräte verwalten](docs/user/ANMELDUNG.md) · [Sitzungen und API-Zugänge](docs/api/ACCESS-V1.md)
- [Rollen und persönliche Rechte](docs/user/RECHTE.md) · [API v1](docs/api/PERMISSIONS-V1.md) · [Netzregeln](docs/operations/NETWORK-POLICY.md)
- [Feldrechte, Gesellschaftssuche und Export](docs/user/ORGANISATION.md#feldrechte) · [API v1](docs/api/ORGANIZATION-V1.md#feldrechte-suche-und-export)
- [Sicherung, Wiederanlauf und Mandantenexport](docs/operations/RECOVERY.md) · [Prüfprotokoll](docs/testing/P01-14-ACCEPTANCE.md)
- [Kunden und Ansprechpartner](docs/user/KUNDEN.md) · [CRM-API](docs/api/CRM-V1.md)

- [Verbindliche Originalanforderungen](docs/requirements/MASTER-PROMPT.md)
- [Projektauftrag](docs/project/PROJECT-SCOPE.md) und [Masterplan](docs/project/MASTER-PLAN.md)
- [Backlog](docs/project/BACKLOG.md), [Feature-Matrix](docs/project/FEATURE-MATRIX.md) und [detaillierte Feature-Zuordnung](docs/project/FEATURE-BACKLOG.md)
- [Aktueller Stand](docs/project/CURRENT-STATUS.md), [Blocker](docs/project/BLOCKERS.md) und [Abnahmekriterien für 1.0](docs/project/RELEASE-CRITERIA.md)
- [Abnahmematrix](docs/testing/ACCEPTANCE-MATRIX.md) und [technische Architekturabnahme P00](docs/testing/P00-18-ACCEPTANCE.md)
- [Technologiebaseline](docs/project/TECHNOLOGY-BASELINE.md), [Drittanbieter-Lizenzen](docs/compliance/THIRD-PARTY-LICENSES.md) und [Kompatibilitätsproben](tools/probes/p00-03/README.md)
- [Architekturüberblick](docs/architecture/OVERVIEW.md), [Modulgrenzen](docs/architecture/MODULES.md) und [Ereignisverträge](docs/api/events/README.md)
- [Datenmodell](docs/architecture/DATA-MODEL.md), [Migrationskonventionen](docs/operations/DATABASE-MIGRATIONS.md) und [lokale PostgreSQL-Referenzprobe](tools/probes/p00-05/README.md)
- [CraftOS-Designsystem für Web und Flutter](docs/architecture/DESIGN-SYSTEM.md)
- [Monitoring und strukturierte Logs lokal](docs/operations/MONITORING.md)
- [Sicherheits- und Bedrohungsmodell](docs/security/THREAT-MODEL.md) und [Risiko- und Kontrollregister](docs/security/risk-register.json)
- [Compliance-Register](docs/compliance/REGISTER.md) mit Quellen, Modulbezug, Prüfnachweisen und offenen Fachfragen
- [Mitwirken](CONTRIBUTING.md), [Sicherheitsmeldungen](SECURITY.md) und [Änderungsverlauf](CHANGELOG.md)

## Monorepo

- `src/`: Backend-Hosts, gemeinsame Bausteine, Module und Integrationsgrenzen.
- `apps/`: Web, Mobile, Kundenportal und Betreiberportal.
- `packages/`: wiederverwendbare UI, API-Client und Planungsengine.
- `tests/`: Produktprüfungen, synthetische Fixtures und lokale Repository-Prüfungen.
- `infrastructure/`: Installations-, Betriebs-, Monitoring- und Sicherungsartefakte.
- `docs/`, `tools/`, `.github/`: Dokumentation, Entwicklungswerkzeuge und GitHub-Konfiguration.

Leere Bereiche sind mit `.gitkeep` gekennzeichnet. Backend, Web und die Linux-Flutter-Grundanwendung sind lokal startbar; ERP-Fachfunktionen sowie Android und iOS folgen. Details: [ADR-0001](docs/adr/0001-monorepo-struktur.md).

## Lokale Entwicklungsumgebung

Dieser getrennte, dauerhafte Entwicklungsweg benötigt zusätzlich Python 3 ab 3.10 und Compose. Er ist für das einfache Testlabor oben nicht erforderlich und nicht für Kunden- oder Feldtestbetrieb bestimmt.

Mit rootlosem Podman und `podman-compose`: `python3 tools/dev.py up`. Status: `python3 tools/dev.py ps`. Stoppen ohne Datenverlust in PostgreSQL und S3: `python3 tools/dev.py down`. Docker ist nicht nötig. [Voraussetzungen, Ports und Docker-Alternative](docs/operations/INSTALLATION.md).

Eine Kundeninstallation ist noch nicht freigegeben. Bisher ist nur die [Installations-Vorprüfung](docs/operations/SELF-HOSTING-PREFLIGHT.md) mit `./install.sh check` für bereits vorliegende zusammengehörige CI-Build-Kandidaten und ein leeres Datenverzeichnis umgesetzt. Sie installiert oder startet CraftOS nicht und ist keine Feldtestfreigabe. Verwenden Sie weder die Entwicklungsumgebung noch das Testlabor für Kundendaten.

[ASP.NET-Core-Host und PostgreSQL-Migration lokal starten](docs/operations/LOCAL-BACKEND.md) · [System-API v1](docs/api/SYSTEM-V1.md) · [React-Grundanwendung](docs/operations/LOCAL-WEB.md) · [Flutter-Grundanwendung](docs/operations/LOCAL-MOBILE.md)

## Projektbasis lokal prüfen

Für den GitHub-Workflow, Sicherheitsberichte und Build-Kandidaten siehe [CI und Build-Kandidaten](docs/operations/CI.md). Die [Testinfrastruktur](docs/testing/TEST-INFRASTRUCTURE.md) beschreibt die lokalen Integrations- und Browserprüfungen.

[Referenzdaten und Lasttestprofile](docs/testing/REFERENCE-DATA.md): `python3 -B tests/performance/reference.py demo solo` erzeugt synthetische Beispieldaten als JSON. `bash tests/performance/run.sh solo smoke` prüft die SQL-Lesepfade in einer isolierten PostgreSQL-Instanz mit rootlosem Podman.

Benötigt Python 3.10+ ohne externe Python-Pakete und Ruby mit Psych für die Prüfung der Workflow-Regeln. Im Repository-Root ausführen:

```sh
python3 tools/project_baseline.py --check
python3 -m unittest discover -s tests/project -v
```

Backlog und Feature-Matrix werden aus der eingefrorenen Auftragsbaseline und den versionierten Planungsabhängigkeiten erzeugt. Nach bewusst geänderten Planungsdaten: `python3 tools/project_baseline.py --generate`, Diff prüfen und danach erneut `--check` ausführen. Die Originalanforderungen werden dabei nie überschrieben.
