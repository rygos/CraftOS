# Technische und externe Abhängigkeiten

Stand: 2026-12-15. Versionen, Lizenzgrundlagen und bekannte Befunde: [Technologiebaseline P00-03](TECHNOLOGY-BASELINE.md) und [Drittanbieter-Lizenzen](../compliance/THIRD-PARTY-LICENSES.md).

| Referenz | Abhängigkeit | Nachweis in diesem Stand | Folgepaket und offene Abnahme |
| --- | --- | --- | --- |
| DEP-01 | .NET 10 LTS, ASP.NET, EF Core, Npgsql, xUnit, OTel | Gepinntes Linux-x64-SDK, Restore im Locked Mode und Kompatibilitätsproben erfolgreich | P00-07/P00-11: Produktprojekte, echte Schema-Migration und PostgreSQL-Testcontainer; P00-13: OTLP-Export |
| DEP-02 | Node 24, React, TypeScript, Vite, Tailwind, shadcn, Vitest, Playwright | Web-Probe und P00-08-App typgeprüft, gebaut und mit Vitest geprüft; npm Audit der App ohne Treffer. shadcn-CLI nur in der Probe, keine übernommenen Komponenten. | P00-11: Browser-Tests; P00-12: Komponentenlizenz und Barrierefreiheit; P10: WebGL und aufgeteilte Bundles |
| DEP-03 | Flutter 3.50.3 / Dart 3.14.3, verschlüsselte SQLite-Datenbank | P00-09: geprüftes Linux-SDK, Analyse, Tests und Linux-Release. Kein System-PATH-Eintrag. | P06: Android/iOS, SQLCipher und Negativtests. Native Docker Engine bleibt separat. |
| DEP-04 | Compose, Rootless Podman, PostgreSQL, Valkey, S3 | P00-06: [Stand unter Podman](../testing/P00-06-ACCEPTANCE.md) einschließlich Dienststart und Plattform-Layer-Scan belegt. | Native Docker Engine separat nachweisen; P00-07: App-/Migrationsrollen. P00-10/P19: Sicherheitsbefunde und Produktionsartefakte prüfen. |
| DEP-05 | GitHub Actions, Branchregeln und Releaseversorgung | Actions im privaten Repository aktiviert; [Workflow, Scans und Kandidaten](../operations/CI.md) lokal geprüft. Gehostete Prüfergebnisse im [Draft-PR #18](https://github.com/rygos/CraftOS/pull/18/checks). | BL-002 für Pflichtchecks; Restkontingent im Billing nicht per vorhandenem CLI-Zugriff lesbar. Keine produktive Distribution freigegeben. |
| DEP-06 | Kubernetes, Helm, Prometheus, Grafana OSS | Stabile Upstream-Versionen und verfügbare Images geprüft; kein Cluster gestartet | P00-13/P19: Infrastrukturvalidierung, Aktualisierung vor Rollout, Grafana-Plugin-/Netzwerkgrenzen und offene Lizenzfreigabe für eine Distribution |
| DEP-07 | Produktive Branchen- und Behördenzugänge sowie geschützte Norm-/Herstellerdaten | Nicht Teil der P00-03-Toolchain; keine Verträge oder Freigaben vorausgesetzt | Betroffene Fachpakete: Testkonten, Spezifikationen, Nutzungsrechte und externe Abnahmen vor produktiver Kennzeichnung ermitteln |

Aktualisierungen: Betroffene Pakete, Gründe, Quellen, Lizenzänderung, Sicherheitsbefunde und neuen Testnachweis dokumentieren. Unbekannte oder nicht freigegebene Bestandteile bleiben außer Betrieb; es wird kein kostenpflichtiger Dienst ohne ausdrückliche Zustimmung hinzugefügt.
