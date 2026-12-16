# Architekturüberblick

P00-04 · Entscheidungsstand 2026-12-15 · Zielarchitektur, kein Nachweis eines laufenden ERP.

CraftOS startet als modularer Monolith: ein integriertes Backend mit getrennten Fachkontexten und lokalem Prozesszugriff auf publizierte Verträge. Web, Kundenportal, Betreiberportal und Flutter-App nutzen die Server-API. Ein Betrieb kann Host, Worker und PostgreSQL ohne Kubernetes betreiben. Ein Worker kann zunächst am selben Standort, später separat laufen; er verwendet dieselben versionierten Verträge. Kubernetes/Helm bleiben Betriebsoption, keine fachliche Abhängigkeit. Siehe [Systembild](topology.html) und [Technologiebaseline](../project/TECHNOLOGY-BASELINE.md).

## Verantwortlichkeiten

| Baustein | Verantwortung | Darf nicht |
| --- | --- | --- |
| `src/Host`, `src/Api` | Registrierung der Moduladapter, Authentifizierung, verifizierter Mandantenkontext, API-Versionierung, Validierung und Fehler-/Trace-Mapping | Fachzustände in API-Definitionen oder Portalansichten halten |
| `src/Workers` | Ausführung benannter, mandantengebundener Handler und Verwaltung der Zustellung | Domänenregeln umgehen oder als beliebiger Tenant ausführen |
| `src/Modules/*` | Eigentum am fachlichen Modell, Schreiboperationen und eigenen Daten. Domain, Application, Infrastructure und öffentliche Contracts werden logisch getrennt. | Fremde Aggregates, Repositorys oder internen Tabellenschemata verwenden |
| `SharedKernel` | Kleine fachneutrale Werte und Schnittstellen, z. B. Zeit- und Korrelationskonventionen | CRM-, Billing- oder andere Entities zum globalen Datenmodell machen |
| `BuildingBlocks` | Technische Ports für Kontext, Transaktion, Ereignis, Uhr, Fehler und Evidenz | Eigenes fachliches Modul werden oder auf Module verweisen |
| `Integrations`, `PluginSdk` | Protokolladapter, versionierte Fähigkeiten und explizite Beschränkungen | Fachlogik verdoppeln oder fremde Plugins mit Prozess- und Datenbankrechten ausführen |
| PostgreSQL / S3 / Valkey | PostgreSQL persistiert Geschäftsdaten und Outbox; S3 speichert Objekte; Valkey ist optionaler Cache | Aus Cache oder Dateifreigabe Autorisierung ableiten; Jobwahrheit auf Valkey verschieben |

## Kommunikationsregeln

1. Ein Command hat genau einen fachlichen Schreib-Eigentümer. Objekt-/Feld-/Mandantenrechte werden im Anwendungsfall erneut geprüft; Controller-Authentifizierung allein reicht nicht. Fachinvarianten und Audit der erfolgreichen Änderung verbleiben in der Transaktion des Eigentümers.
2. Synchrone Reads nutzen ausschließlich veröffentlichte Query-Ports des Providers und unveränderliche DTOs. Erlaubte Kanten stehen im [Modulregister](module-registry.json), Beispiele in den [Vertragsentwürfen](CONTRACTS.md). Keine zyklischen synchronen Kanten, kein Durchgreifen auf Provider-Domain/Infrastructure, keine SQL-Joins über fremde interne Tabellen. Kein implizites Überschreiben des Contracts durch zusätzliche DTO-Eigenschaften.
3. Ein übergreifender Ablauf sendet Commands nacheinander an ihre Eigentümer oder reagiert auf [versionierte Ereignisse](EVENTS.md). Keine normale modulübergreifende ACID-Transaktion und keine synchrone Fachmodul-zu-Fachmodul-Schreibkaskade. Prozesszustände zeigen Teilfehler. Fachlich zulässige Korrektur/Neuversuch statt „Rollback“ fremder bereits verbindlicher Belege.
4. Jede Modultransaktion bleibt lokal. Im selben PostgreSQL-Cluster sollen Daten, Zugriffe und Migrationen je Kontext getrennt bleiben. Physische Schemas, RLS-Konventionen, Rollen, Schlüssel und Constraints sind P00-05. Externes S3/I/O ist nie Teil einer PostgreSQL-Transaktion.
5. Push, Webhook und Portalprojektion sind eigenständige veröffentlichte Verträge. Interne Ereignisse gehen nicht roh an Browser oder externe Dienste. Netzgrenzen bieten keinen Ersatz für [Mandanten- und Gesellschaftsprüfungen](TENANCY.md).

## Prüfpfad

P00-05 konkretisiert persistenten Zustand und Constraints. P00-07 registriert die erste Host-Komposition und setzt Modulzugriffe nicht standardmäßig voraus. P00-11 prüft tatsächliche Projekt-/Assembly-Referenzen und Datenbankgrenzen; P01 prüft Mandantentrennung mit realen Negativfällen. Die hier versionierten Register- und Vertragsprüfungen sind Designprüfungen, keine laufenden Broker-, RLS- oder Produktintegrationstests.
