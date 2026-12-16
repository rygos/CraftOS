# Technologiebaseline P00-03

Stand: 2026-12-15 · Gilt für die initialen CraftOS-Entwicklungsstände, nicht als Produktionsfreigabe. Auswahlkriterien: stabil veröffentlichte Version, aktiver Support beziehungsweise erkennbare Upstream-Wartung, kompatible Abhängigkeiten, kommerzieller Einsatz ohne ungeplante Beschaffung und nachprüfbare Sicherheitsdaten. Quellen dokumentieren den Abrufstand; vor Übernahme in eine Folgephase Patchstand erneut prüfen.

## Referenzversionen

| Bereich | Versionen und Entscheidung | Primärquellen |
| --- | --- | --- |
| Backend | C# mit .NET SDK `10.0.405`, Ziel `net10.0`; .NET- und ASP.NET-Core-Runtime `10.0.16`. .NET 10 ist LTS bis 2028-11-14; .NET 11 ist STS. | [1][2] |
| Postgres | PostgreSQL `18.7`; Major 18 unterstützt bis 2030-11-14. Bewusst nicht direkt auf Major 19 wechseln. EF Core `10.0.16`, Npgsql EF Provider `10.0.4`. | [5][94], [81][83] |
| API und Echtzeit | `Microsoft.AspNetCore.OpenApi` `10.0.16`, OpenAPI 3.1; Spezifikationsreferenz 3.1.1, kein Versprechen eines exakten Generator-Patchstrings. SignalR-Server aus ASP.NET Core, JavaScript-Client `10.0.11`. REST, Webhooks und interne API-Versionen sind Architekturverträge, keine weiteren Pakete. | [82][14][91] |
| Node und Paketmanager | Node.js `24.24.0` LTS, gebündeltes npm `11.21.3`. Node 24 ist in Maintenance LTS mit Enddatum 2028-04-30. | [3][4][57] |
| Web-Core | React/ReactDOM `19.3.1`, TypeScript `7.0.2`. Vite `8.4.4`, `@vitejs/plugin-react` `6.3.1`. Keine React Server Components. | [117][118][119], [120][121] |
| Styling und UI | Tailwind CSS und Vite-Integration `4.3.5`, shadcn-CLI `4.24.1` als Entwicklungswerkzeug. Übernommene Komponenten werden versioniert und eine Lizenz-/Barrierefreiheitsprüfung je Komponente folgt in P00-12. | [122][123][124] |
| 2D | Konva `10.14.0`, React-Konva `19.3.2`. | [125][126] |
| 3D | Three.js und `@types/three` `0.187.0`, React Three Fiber `9.8.2`. React-Stubs `@types/react` `19.3.4` und `@types/react-dom` `19.3.0`. | [127][129][128], [130][131] |
| Mobile | Flutter Stable `3.50.3` mit Dart `3.14.3`. Flutter-Testframework aus dem SDK. Dart-Paket `sqlite3` `3.9.3`; SQLCipher Community `4.21.0` ist der Zielstand der nativen Verschlüsselungsengine. Upstream SQLite `3.55.0` ist eine separate Referenz; keine Behauptung, dass SQLCipher dieselbe SQLite-Core-Version enthält. | [7][45][36], [8][142] |
| Cache und Dateien | Valkey `9.2.2` als Cache; SeaweedFS `4.58` als erste S3-kompatible Self-Hosting-Option. S3-Vertragstests bleiben erforderlich. | [37][38][140] |
| Jobs/Ereignisse | PostgreSQL-Persistenz, transaktionale Outbox und ASP.NET-Hintergrundworker. Kein separater Jobdienst und keine alleinige Persistenz in Valkey. Konkrete Zustands- und Idempotenzregeln in P00-04/P00-05. | [ADR-0002](../adr/0002-stabile-technologiebasis.md) |
| Container | Docker Engine `29.10.2` und Compose `5.8.1` als Referenz. Lokal erkannt: Podman `6.2.1` mit podman-compose `1.6.0`; keine Gleichsetzung mit Docker Engine. | [12][39][43] |
| Enterprise | Kubernetes `1.36.8` (Upstream-Enddatum für 1.36: 2027-06-28), Helm `4.3.3`. Erneute Auswahl vor Enterprise-Rollout. Kein Cluster für Kleinstbetriebe vorausgesetzt. | [59][11][40] |
| Observability | OpenTelemetry .NET Hosting/OTLP `1.22.0`, ASP.NET-Instrumentierung `1.21.0`; Prometheus `3.17.0`; Grafana OSS `13.4.0` nur als separater Dienst unter den Sicherheitsauflagen unten. | [88][89][90], [41][42][141] |
| Tests | `xunit.v3` `4.0.4` (Paket mit xUnit-v3-Engine), Microsoft.Testing.Platform über `global.json`; Testcontainers PostgreSQL `4.17.0`; Vitest `5.1.2`; Playwright Test `1.66.0`. | [84][87][112], [132][133] |
| Versionsverwaltung und CI | Git `2.56.1`; gh `2.107.0` als Referenz für CLI, lokal war `2.106.1` lauffähig. GitHub und GitHub Actions sind Dienste ohne projektseitige fixe Plattformversion. Drittanbieter-Actions werden in P00-10 separat geprüft und auf vollständige Commit-SHAs gepinnt. | [46][44][138] |

## OCI-Referenzen für Folgepakete

Die Registry hat für die folgenden Tags die angegebenen Index-/Listen-Digests geliefert. Das ist eine Identitätsprüfung, kein Image-Scan und kein laufender Container. Vor Einsatz Binär-/OS-Layer, Architekturen und Registry-Integrität erneut prüfen.

| Referenz | Registry-Digest | Nachweis |
| --- | --- | --- |
| `docker.io/library/postgres:18.7-bookworm` | `sha256:e742a2668255221388004f3a42b6150a2103f5054ab3a4a93ae9e4f01e551c35` | [148] |
| `docker.io/valkey/valkey:9.2.2` | `sha256:1789cb9924bde095461d6d1f4543deefa5929aaff7808a86f4b8f0f275a60b91` | [149] |
| `docker.io/chrislusf/seaweedfs:4.58` | `sha256:f26673b1a6c7545d8b68f70513ebe07b71d2c5d1173357039e5b679bcb5ea168` | [150] |
| `docker.io/prom/prometheus:v3.17.0` | `sha256:a6f2ddb4d32d78318cb4b13444db5bc15121785be19b74599ae1067a9a20761c` | [151] |
| `docker.io/grafana/grafana:13.4.0` | `sha256:0dcf4655bb133fe9f477dadc16c89b28d3da234b4598221ea693c391ac0d68b2` | [152] |

P00-06: Podman mit `podman-compose` ist der getestete lokale Standard ohne Docker Engine. Die Entwicklungs-Compose-Datei verwendet PostgreSQL 18.7 auf Debian Trixie statt Bookworm; Version, neuer Digest und verbleibende Befunde sind in der [Image-Scan-Evidenz](../testing/P00-06-IMAGE-SCAN.md) dokumentiert. Die P00-05-Referenzprobe behält ihren Bookworm-Pin.

## Sicherheitsbefunde und Freigabegrenzen

- .NET `10.0.16` ist ein nachgewiesenes Security-Release; es wurde statt der älteren lokal vorhandenen Runtime verwendet. PostgreSQL `18.7` enthält laut Upstream Sicherheitskorrekturen. React Server Components und deren `react-server-dom-*`-Pakete sind nicht Teil des Probe-Lockfiles; späterer Einsatz erfordert eine neue Security-Prüfung.[1][94][61]
- npm Audit meldete für den Probe-Graphen sowohl vollständig als auch mit `--omit=dev` jeweils 0 Advisory-Treffer. Das Lockfile umfasst 377 Paket-Einträge ohne Root. NuGet meldete 0 Treffer über 44 aufgelöste Pakete einschließlich transitiver Pakete. Beide Ergebnisse sind ein Datenbankabgleich, keine Aussage über Fehlerfreiheit oder späteren Anwendungscode.[136][137]
- Eine OSV-Abfrage der 13 ausgewählten Infrastruktur-/Werkzeug-Quellcommits sowie des exakten Pub-Pakets `sqlite3` meldete keine Treffer. Die [Abfrageevidenz](TECHNOLOGY-EVIDENCE.json) nennt die geprüften Koordinaten. Dieser Befund wird **nicht** auf CVE-Abdeckung aller Upstreams, native Bibliotheken, Betriebssystem-Layer oder Container übertragen.[62]
- Grafana: CVE-2026-89048 bleibt laut Hersteller für neuere Linien mit dem betroffenen Jaeger-Plugin offen; Jaeger darf nicht installiert oder aktiviert sein. CVE-2026-88965 nennt `13.4.0` als korrigierte Linie; offene Registrierung bleibt trotzdem deaktiviert. Für CVE-2026-111006 wird aus der Herstellerliste keine pauschale Entwarnung für `13.4.0` abgeleitet: keine Zugangsdaten in Plugin-URLs, keine automatische Fremdplugin-Installation. Grafana nur separat, nicht öffentlich exponieren. P00-13 muss diese Grenzen am tatsächlichen Deployment nachweisen.[145][146][147]
- P00-06/10: gepinnte Image-Digests und echte Scans der verwendeten Plattform-Layer, Paket- und Secret-Scanning, Lizenzprüfung und SBOM. P00-09/P06: tatsächliche mobile Binärabhängigkeiten und verschlüsseltes Dateiformat prüfen; kein stiller SQLite-Fallback. Ohne diese Nachweise keine Produktivfreigabe.

## Tatsächlich ausgeführt

.NET SDK und Node-Runtime wurden für Linux x64 im Scratch-Verzeichnis geladen und gegen die veröffentlichten SHA-512-/SHA-256-Werte geprüft.[1][58] Die [reproduzierbaren Proben](../../tools/probes/p00-03/README.md) belegen ASP.NET-OpenAPI und SignalR-Aushandlung auf Loopback, EF/Npgsql-SQL-Erzeugung ohne laufende Datenbank, TypeScript und Vite/Tailwind-Build sowie je zwei xUnit- und Vitest-Tests. Der Web-Probe-Build mit 2D und 3D im Einstieg warnte vor einem großen Bundle; P00-08/P10 laden die Planungsansichten getrennt nach. Keine Produkt-Performance daraus ableiten.

Nicht ausgeführt: Container- und Cluster-Start, native Flutter-/iOS-/Android-Builds, Browser-E2E, Testcontainers gegen PostgreSQL, OTLP-Export, Audit von Produktivimages. Der vorhandene Systemstand wurde nicht verändert. Keine Dienste oder Lizenzen beschafft.

## Sources

[1] https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json — dotnet10
[2] https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json — dotnet-index
[3] https://nodejs.org/dist/index.json — node
[4] https://raw.githubusercontent.com/nodejs/Release/main/schedule.json — node-release-policy
[5] https://www.postgresql.org/support/versioning — postgres
[7] https://storage.googleapis.com/flutter_infra_release/releases/releases_linux.json — flutter
[8] https://sqlite.org/chronology.html — sqlite
[11] https://kubernetes.io/releases — k8s-support
[12] https://docs.docker.com/engine/release-notes/29 — docker-engine
[14] https://spec.openapis.org/oas/v3.1.1.html — openapi
[36] https://api.github.com/repos/sqlcipher/sqlcipher/releases/latest — sqlcipher
[37] https://api.github.com/repos/valkey-io/valkey/releases/latest — valkey
[38] https://api.github.com/repos/seaweedfs/seaweedfs/releases/latest — seaweedfs
[39] https://api.github.com/repos/docker/compose/releases/latest — compose
[40] https://api.github.com/repos/helm/helm/releases/latest — helm
[41] https://api.github.com/repos/prometheus/prometheus/releases/latest — prometheus
[42] https://api.github.com/repos/grafana/grafana/releases/latest — grafana
[43] https://api.github.com/repos/containers/podman/releases/latest — podman
[44] https://api.github.com/repos/cli/cli/releases/latest — gh
[45] https://pub.dev/api/packages/sqlite3 — pub-sqlite3
[46] https://api.github.com/repos/git/git/tags?per_page=8 — git-tags
[57] https://registry.npmjs.org/npm/11.21.3 — npm-npm
[58] https://nodejs.org/dist/v24.24.0/SHASUMS256.txt — node24-sha
[59] https://dl.k8s.io/release/stable-1.36.txt — kubernetes-36
[61] https://react.dev/blog/2025/12/03/critical-security-vulnerability-in-react-server-components — react-advisory
[62] https://google.github.io/osv.dev/api — osv-api
[81] https://api.nuget.org/v3-flatcontainer/microsoft.entityframeworkcore/10.0.16/microsoft.entityframeworkcore.nuspec — nuspec-Microsoft.EntityFrameworkCore
[82] https://api.nuget.org/v3-flatcontainer/microsoft.aspnetcore.openapi/10.0.16/microsoft.aspnetcore.openapi.nuspec — nuspec-Microsoft.AspNetCore.OpenApi
[83] https://api.nuget.org/v3-flatcontainer/npgsql.entityframeworkcore.postgresql/10.0.4/npgsql.entityframeworkcore.postgresql.nuspec — nuspec-Npgsql.EntityFrameworkCore.PostgreSQL
[84] https://api.nuget.org/v3-flatcontainer/xunit.v3/4.0.4/xunit.v3.nuspec — nuspec-xunit.v3
[87] https://api.nuget.org/v3-flatcontainer/testcontainers.postgresql/4.17.0/testcontainers.postgresql.nuspec — nuspec-Testcontainers.PostgreSql
[88] https://api.nuget.org/v3-flatcontainer/opentelemetry.extensions.hosting/1.22.0/opentelemetry.extensions.hosting.nuspec — nuspec-OpenTelemetry.Extensions.Hosting
[89] https://api.nuget.org/v3-flatcontainer/opentelemetry.exporter.opentelemetryprotocol/1.22.0/opentelemetry.exporter.opentelemetryprotocol.nuspec — nuspec-OpenTelemetry.Exporter.OpenTelemetryProtocol
[90] https://api.nuget.org/v3-flatcontainer/opentelemetry.instrumentation.aspnetcore/1.21.0/opentelemetry.instrumentation.aspnetcore.nuspec — nuspec-OpenTelemetry.Instrumentation.AspNetCore
[91] https://registry.npmjs.org/@microsoft%2fsignalr/10.0.11 — npm-signalr10
[94] https://www.postgresql.org/docs/18/release-18-7.html — pg18-release
[112] https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-with-dotnet-test — mtp
[117] https://registry.npmjs.org/react/19.3.1 — artifact-react
[118] https://registry.npmjs.org/react-dom/19.3.1 — artifact-react-dom
[119] https://registry.npmjs.org/typescript/7.0.2 — artifact-typescript
[120] https://registry.npmjs.org/vite/8.4.4 — artifact-vite
[121] https://registry.npmjs.org/@vitejs%2fplugin-react/6.3.1 — artifact-@vitejs--plugin-react
[122] https://registry.npmjs.org/tailwindcss/4.3.5 — artifact-tailwindcss
[123] https://registry.npmjs.org/@tailwindcss%2fvite/4.3.5 — artifact-@tailwindcss--vite
[124] https://registry.npmjs.org/shadcn/4.24.1 — artifact-shadcn
[125] https://registry.npmjs.org/konva/10.14.0 — artifact-konva
[126] https://registry.npmjs.org/react-konva/19.3.2 — artifact-react-konva
[127] https://registry.npmjs.org/three/0.187.0 — artifact-three
[128] https://registry.npmjs.org/@react-three%2ffiber/9.8.2 — artifact-@react-three--fiber
[129] https://registry.npmjs.org/@types%2fthree/0.187.0 — artifact-@types--three
[130] https://registry.npmjs.org/@types%2freact/19.3.4 — artifact-@types--react
[131] https://registry.npmjs.org/@types%2freact-dom/19.3.0 — artifact-@types--react-dom
[132] https://registry.npmjs.org/vitest/5.1.2 — artifact-vitest
[133] https://registry.npmjs.org/@playwright%2ftest/1.66.0 — artifact-@playwright--test
[136] https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages — nuget-audit
[137] https://docs.npmjs.com/cli/v11/commands/npm-audit — npm-audit-provider
[138] https://docs.github.com/en/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions — actions-sha
[140] https://github.com/seaweedfs/seaweedfs/wiki/Amazon-S3-API — github-s3-compatibility
[141] https://grafana.com/docs/grafana/latest/setup-grafana/installation/docker — grafana-docker
[142] https://pub.dev/documentation/sqlite3/3.9.3/topics/hook-topic.html — sqlite3-pinned
[145] https://grafana.com/security/security-advisories/cve-2026-89048 — grafana-cve-0
[146] https://grafana.com/security/security-advisories/cve-2026-88965 — grafana-cve-1
[147] https://grafana.com/security/security-advisories/cve-2026-111006 — grafana-cve-2
[148] https://registry-1.docker.io/v2/library/postgres/manifests/18.7-bookworm — OCI docker.io/library/postgres:18.7-bookworm
[149] https://registry-1.docker.io/v2/valkey/valkey/manifests/9.2.2 — OCI docker.io/valkey/valkey:9.2.2
[150] https://registry-1.docker.io/v2/chrislusf/seaweedfs/manifests/4.58 — OCI docker.io/chrislusf/seaweedfs:4.58
[151] https://registry-1.docker.io/v2/prom/prometheus/manifests/v3.17.0 — OCI docker.io/prom/prometheus:v3.17.0
[152] https://registry-1.docker.io/v2/grafana/grafana/manifests/13.4.0 — OCI docker.io/grafana/grafana:13.4.0
