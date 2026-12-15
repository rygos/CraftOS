# Technische und externe Abhängigkeiten

Stand: 2026-12-15. Versionen, Lizenzgrundlagen und bekannte Befunde: [Technologiebaseline P00-03](TECHNOLOGY-BASELINE.md) und [Drittanbieter-Lizenzen](../compliance/THIRD-PARTY-LICENSES.md).

| Referenz | Abhängigkeit | Nachweis in diesem Stand | Folgepaket und offene Abnahme |
| --- | --- | --- | --- |
| DEP-01 | .NET 10 LTS, ASP.NET, EF Core, Npgsql, xUnit, OTel | Gepinntes Linux-x64-SDK, Restore im Locked Mode und Kompatibilitätsproben erfolgreich | P00-07/P00-11: Produktprojekte, echte Schema-Migration und PostgreSQL-Testcontainer; P00-13: OTLP-Export |
| DEP-02 | Node 24, React, TypeScript, Vite, Tailwind, shadcn, Vitest, Playwright | Gepinnte Web-Probe aus Lockfile typgeprüft, gebaut und getestet; CLIs gestartet | P00-08/P00-11: reale UI und Browser-Tests; P00-12: Komponentenlizenz und Barrierefreiheit; P10: WebGL und aufgeteilte Bundles |
| DEP-03 | Flutter 3.50.3 / Dart 3.14.3, verschlüsselte SQLite-Datenbank | Upstream-Version und SDK-Archiv belegt; Flutter fehlt lokal im PATH; SQLCipher-Zielstand gewählt | P00-09/P06: Android/iOS-Builds, konkrete native Versionen und Notices; Negativtests für unverschlüsselten Fallback und falsche Schlüssel |
| DEP-04 | Docker Engine/Compose, PostgreSQL, Valkey, S3-Adapter | Referenzversionen und Registry-Digests geprüft; Host meldet Podman/podman-compose | P00-06: Docker-basierter Dienststart, PostgreSQL-/S3-/Cache-Integration, Layerprüfung; Podman optional getrennt nachweisen |
| DEP-05 | GitHub Actions, Branchregeln und Releaseversorgung | Privates Repository gegenwärtig ohne serverseitigen Branchschutz und ohne Actions-Workflow | BL-002 und P00-10: Regeln/Tarif klären, Actions und Runner prüfen, Kontingent begrenzen, unveränderliche Action-Referenzen und SBOM |
| DEP-06 | Kubernetes, Helm, Prometheus, Grafana OSS | Stabile Upstream-Versionen und verfügbare Images geprüft; kein Cluster gestartet | P00-13/P19: Infrastrukturvalidierung, Aktualisierung vor Rollout, Grafana-Plugin-/Netzwerkgrenzen und offene Lizenzfreigabe für eine Distribution |
| DEP-07 | Produktive Branchen- und Behördenzugänge sowie geschützte Norm-/Herstellerdaten | Nicht Teil der P00-03-Toolchain; keine Verträge oder Freigaben vorausgesetzt | Betroffene Fachpakete: Testkonten, Spezifikationen, Nutzungsrechte und externe Abnahmen vor produktiver Kennzeichnung ermitteln |

Aktualisierungen: Betroffene Pakete, Gründe, Quellen, Lizenzänderung, Sicherheitsbefunde und neuen Testnachweis dokumentieren. Unbekannte oder nicht freigegebene Bestandteile bleiben außer Betrieb; es wird kein kostenpflichtiger Dienst ohne ausdrückliche Zustimmung hinzugefügt.
