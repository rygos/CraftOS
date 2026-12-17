# Änderungsverlauf

## Unveröffentlicht

- Der Auftraggeber hat CraftOS als Produktnamen festgelegt. Die ursprüngliche Auftragsbaseline bleibt unverändert.
- P00-01: Master-Prompt bytegenau übernommen; Projektauftrag, Masterplan, Feature-Matrix, Backlog und dokumentierte Baseline-Prüfungen hinzugefügt.
- P00-02: Monorepo-Verzeichnisse gemäß § 4.3, lokale Git- und Review-Konventionen, GitHub-Vorlagen und Strukturprüfungen ergänzt.
- P00-03: Stabile Referenzversionen, Lizenz- und Sicherheitsprüfung, Registry-Digests sowie reproduzierbare Kompatibilitätsproben mit Lockfiles dokumentiert.
- P00-04: Fach- und Mandantengrenzen, Vertragsentwürfe, versionierte Ereignisschemas und Outbox-Semantik als prüfbare Architekturgrundlage festgelegt.
- P00-05: Führende Kontexte und Geltungsbereiche der Kernentitäten, PostgreSQL- und Migrationskonventionen sowie eine ausführbare RLS- und Rollback-Referenz ergänzt.
- P00-06: PostgreSQL, Valkey und S3 mit einer gemeinsamen Compose-Datei eingerichtet. Rootloses Podman ist Standard; Start, Zugriff und Persistenz wurden lokal geprüft.
- P00-07: ASP.NET-Core-Host mit versionierter System-API, OpenAPI und getrennten Healthchecks hinzugefügt. Erste EF-Migration, lokaler Rollen-Bootstrap und separater Migrator mit PostgreSQL-Sperre.
- P00-08: React-Grundanwendung mit TypeScript, Tailwind und lokalem Vite-Proxy. Die Seite prüft die System-API und zeigt nur den erlaubten Vertrag an.
- P00-09: Flutter-Grundanwendung für Linux. Sie prüft die System-API und wurde lokal analysiert, getestet und als Release gebaut. Android und iOS sind nicht enthalten.
- P00-10: GitHub-Workflow für Projekt-, Backend-, Web- und Flutter-Linux-Prüfungen, PostgreSQL-Integration und versionierte Build-Kandidaten mit Prüfsummen. Scannerberichte und SBOMs; gehosteter CI-Lauf verifiziert.
- P00-11: Testinfrastruktur für reale .NET-Architekturgrenzen, isolierte PostgreSQL-Regressionen mit Testcontainers und Chromium-Prüfungen des Clients vor und nach der Migration. Flutter-Live-Test nutzt denselben temporären Host; kein Geräte-Build.
- P00-12: Gemeinsame Designregeln und wiederverwendbare Statusbausteine in React und Flutter eingeführt. Tastaturbedienung, schmale Ansicht, Statussemantik und automatisierte Kontrastprüfung abgesichert.
- P00-13: Strukturierte Host-Logs, optionaler lokaler OpenTelemetry-Export und separater Monitoring-Pod mit Prometheus und Grafana-Dashboard. Keine Produktionsfreigabe für die Monitoring-Images.
- P00-14: Initiales Bedrohungsmodell mit Vertrauensgrenzen, priorisiertem Risikoregister sowie zugeordneten Kontrollen und Prüfkriterien ergänzt.
- P00-15: Quellenbasiertes Compliance-Register mit Modulzuordnung, Stichtagen, Pflegeverfahren und Prüfpflichten gemäß § 9.4 ergänzt. Keine fachliche oder produktive Freigabe.
- P00-16: Alle 779 Anforderungszeilen in M01–M37 mit Arbeitspaketen, Prüffällen und technischen Zuständigkeiten verknüpft. Schreibgeschützter JSON-Export und Projekttests prüfen Abdeckung und Nachweisreferenzen.
- P00-17: Reproduzierbare synthetische Demoexporte und fünf Lastprofile ergänzt. Isolierter PostgreSQL-Runner misst Auftragsdetail und SKU-Bereichssuche getrennt, ohne eine bestehende Datenbank zu verwenden.
- P00-10: Die Backend-CI verwendet für öffentliche Images eine eigene leere Registry-Konfiguration, damit eine fehlerhafte Runner-Anmeldung den Compose-Start nicht blockiert.
- P00-18: Architektur am Stand `4abb335` technisch abgenommen. Abnahmematrix und Tests verknüpfen die P00-Pakete und die sieben Phasenkriterien mit ihren Nachweisen.
- P01-01: Mandanten und Mitgliedschaften mit lokalen Testkonten per Web und API verwalten. Eigene Tenancy-Migration, PostgreSQL-RLS, Revisionsprüfung und transaktionale Änderungsnachweise. Keine produktive Anmeldung.
- P01-02: Gruppen, Gesellschaften und Niederlassungen verwalten. Rechtsdaten und Niederlassungen benötigen eine eigene Gesellschaftsfreigabe.
- P01-03: Abteilungen und Teams anlegen, bearbeiten und einer Niederlassung bzw. Abteilung zuordnen.
- P01-04: Plattformkonten mit eigenem Profil, Benutzerverwaltung, Sperren und Reaktivierung. Farbschema und Abstände werden pro Konto gespeichert.
- P01-05: Persönlicher Erstzugang, Anmeldung und einzeln widerrufbare Gerätesitzungen. Zeitlich begrenzte API-Lesezugänge lassen sich pro Mitgliedschaft ausstellen, rotieren und zurücknehmen.
- P01-06: Mandantenweite Rollen und persönliche Freigaben oder Sperren für Mandantennamen und Gruppen. Die Plattformverwaltung kann direkte Netze für Anmeldungen und geschützte API-Aufrufe zulassen oder sperren.
- P01-07: Rechtsform und Sitz je Gesellschaft und Mitglied verbergen, zum Lesen oder zur Bearbeitung freigeben. Die Gesellschaftssuche und der JSON-Export prüfen die aktuellen Feldrechte.

Noch keine öffentliche oder produktive Version.
