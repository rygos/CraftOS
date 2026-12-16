# Prüfprotokoll P00-11 – Testinfrastruktur

Prüfdatum: 2026-12-16 · Linux/amd64, lokal auf dem grünen P00-10-Stand `5f11be3`. Arbeitsbranch `feat/p00-11-test-infrastructure`, [Issue #19](https://github.com/rygos/CraftOS/issues/19). Stand `TESTING`: lokal geprüft; der Nachweis auf GitHub steht aus.

| Prüfpfad | Lokaler Nachweis |
| --- | --- |
| Projekt- und Architekturregression | 40 Projekttests und 25 Architekturtests (einschließlich Ereignisverträgen) im getrennten Snapshot. Projektbaseline unverändert. Unzulässige oder fehlende Referenzen, API-Datenbankzugriffe, falsch zugeordnete Migrationen und fehlende Build-Evidenz werden abgelehnt. Ein Timeout-Test prüft den Abbruch von Testprozess und Kindprozess. |
| Reale .NET-Architektur | Clean-Release-Build und Prüfung mit MSBuild und PE-Metadaten: 4 Produktionsprojekte, 3 Projekt-/Assembly-Kanten; EF-Typen in Persistence, geprüfte EF-Migrationsaufrufe nur im Migrator. 16 separate xUnit-Unit-Tests erfolgreich. Vier kompilierte Gate-Regressionen: Positivfall, indirekte EF-Migration und Schemaaufrufe über EF- und Npgsql-Typen. |
| Testcontainers | 2 xUnit-Integrationstests mit PostgreSQL 18.7 unter rootlosem Podman. RLS-Verhalten der P00-05-Referenz und DDL-Rollback nach `C0005`, vorab migriertes Schema bleibt erhalten. Eigene Container je Test, zufällige Ports nur auf Loopback, eigener Unix-Socket und privater Podman-Speicher, Ressourcen anschließend entfernt. Vier Runner-Regressionen prüfen Registry-Isolation, Ablehnung fremder Speicher, Startfehler und Bereinigung bei SIGTERM. Locked Restore, Release-Build und NuGet-Audit ohne Treffer. |
| Browser | Playwright 1.66.0 und Chromium Headless: 2 echte Browserfälle über Vite Preview und Kestrel. Readiness liefert vor der Migration `503` und nach der Migration `200`; die Oberfläche zeigt die beiden Zustände korrekt. JUnit-Berichte `browser-before.xml` und `browser-after.xml` geprüft. TypeScript und npm-Audit der Playwright-Abhängigkeiten erfolgreich. |
| Web und Flutter | 8 Vitest-Tests, Typprüfung und bestehende Vite-Proxy-Tests erfolgreich. Flutter: Analyse, 8 reguläre Tests und 1 erwarteter Live-Skip im normalen Lauf; der Live-Test gegen den temporären migrierten ASP.NET-/PostgreSQL-Stack separat erfolgreich. |
| Workflow | `actionlint`, ShellCheck, Workflow-Policy, `git diff --check` und Trivy-Secret-Scan im lokalen Snapshot erfolgreich. Der Workflow ist aktualisiert, aber der GitHub-Runner-Betrieb für diesen Stand noch nicht nachgewiesen. |

Befehle und Abnahmegrenzen: [Testinfrastruktur](TEST-INFRASTRUCTURE.md). Die Browser- und Flutter-Tests verwenden ausschließlich synthetische Daten und keine realen Entwicklungszugänge. Kein Nachweis für Fach-E2E, Produkt-Mandantentrennung, Geräte, Lastprofile oder produktiven Einsatz.
