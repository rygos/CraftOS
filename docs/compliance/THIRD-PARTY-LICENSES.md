# Drittanbieter-Lizenzen – Initialprüfung P00-03

Stand: 2026-12-15 · Technische und quellengestützte Vorprüfung. Die Einstufung betrifft die hier benannten Direktkomponenten und Verwendungsarten, nicht sämtliche transitiven Lizenzen eines künftigen Produktartefakts, keine Rechtsprüfung und keine Produktfreigabe. Die konkreten Versionen und Liefergegenstände stehen in der [Technologiebaseline](../project/TECHNOLOGY-BASELINE.md).

| Komponente / Verwendungsart | Lizenz beziehungsweise Vertragslage | Entscheidung und Auflagen |
| --- | --- | --- |
| .NET Runtime, ASP.NET Core einschließlich SignalR-Server, EF Core, Microsoft.AspNetCore.OpenApi | MIT laut Upstream bzw. NuGet.[66][67], [81][82] | Direkte Aufnahme möglich; Copyright- und Lizenztexte beibehalten, Runtime-Distribution und enthaltene Drittteile vor Auslieferung separat prüfen. |
| [Net.Codecrete.QrCodeGenerator 3.2.1](https://www.nuget.org/packages/Net.Codecrete.QrCodeGenerator/3.2.1) | [MIT](https://github.com/manuelbl/QrCodeGenerator/blob/6d9546ee4c8fd514e9aa4a5a65ea7133ab9c19e4/LICENSE), Copyright 2018 Manuel Bleichenbacher. | Zahlungs-QR im Host. Die [Lizenzdatei](../../src/Host/Web/Notices/Net.Codecrete.QrCodeGenerator.txt) wird bei Build und Veröffentlichung mitgegeben. Das unabhängige Lesewerkzeug zbarimg gehört nur zur Prüfung. |
| Npgsql EF Provider, PostgreSQL | PostgreSQL License.[83][65] | Betrieb möglich; Hinweise und Texte bei Distribution erhalten. PostgreSQL-Containerlayer sind nicht pauschal PostgreSQL-lizenziert. |
| Node.js, npm | Node.js MIT für Projektcode mit weiteren Bestandteilen; npm Artistic-2.0.[68][57] | Build-Werkzeuge; nicht automatisch in Produkt liefern. Native und beigepackte Teile gemäß jeweiligen Notices berücksichtigen. |
| React / ReactDOM, Vite / Plugin, Tailwind / Plugin, SignalR-Client | MIT laut den exakten Paketmanifesten.[117][118], [120][121], [122][123][91] | Kommerzieller Einsatz im Web vorgesehen. Lizenzhinweise der ausgelieferten Pakete erhalten, zusätzlich Bundler-Artefakt prüfen. |
| TypeScript und Playwright Test | Apache-2.0.[119][133] | Entwicklungswerkzeuge; Playwright-Browser und deren Komponenten sind separat zu prüfen, falls sie je mit ausgeliefert werden. |
| Vitest, React-Typdefinitionen, Three-Typdefinitionen | MIT.[132][130][131], [129] | Entwicklungsabhängigkeiten; in die SBOM der Entwicklungs-/Buildkette aufnehmen. |
| shadcn-CLI und übernommene UI-Bausteine | CLI MIT; der Generator übernimmt Code in das Projekt.[124][135] | Je eingefügter Komponente Registry-Quelle, Lizenz, Abhängigkeiten und zu erhaltende Notices dokumentieren; keine Aussage über beliebige Drittregistries. |
| Konva, React-Konva, Three.js und React Three Fiber | MIT.[125][126][127], [128] | Bibliothekslizenz erfasst keine Hersteller-3D-Modelle, Texturen, Bilder oder Schriften. Diese Rechte separat vor P10 prüfen. |
| Flutter, Dart, SQLite und Dart-Bindings | Flutter/Dart BSD-3-Clause, SQLite Public-Domain-Quellcode laut Hersteller, Dart-Paket `sqlite3` MIT.[47][92][9], [93][45] | Mobile Notices und Betriebssystempakete zum tatsächlich ausgelieferten Binärstand erstellen. |
| SQLCipher Community | BSD-3-Clause-artige Lizenz; Zetetic nennt kommerzielle Nutzung unter Einhaltung der Lizenz-/Copyright-Hinweise ausdrücklich.[70][116] | Schriftliche Notices in App und Dokumentation. Native Abhängigkeiten wie OpenSSL gemäß Plattform separat erfassen. Keine Commercial-, Enterprise- oder FIPS-Edition beauftragt. |
| Valkey; SeaweedFS | Valkey BSD-3-Clause; SeaweedFS Apache-2.0.[71][72] | Separat betriebene Dienste. Apache-2.0-Lizenz/NOTICE soweit vorhanden und bei Änderungen entsprechende Hinweise im tatsächlichen Distributionsumfang aufnehmen. |
| Docker Engine/Moby, Compose, Podman, Kubernetes, Helm | Projektquellen Apache-2.0.[74][73][80], [76][75] | Docker Desktop wird nicht gleichgesetzt: dafür gelten separate Vertragsbedingungen und je nach Einsatz kostenpflichtige Tarife.[13] Kein Desktop-Abonnement und keine Desktop-Abhängigkeit. |
| OpenTelemetry-Pakete, Prometheus | Apache-2.0.[88][89][90], [77] | Lizenztexte und vorhandene NOTICE-Dateien berücksichtigen; zusätzliche Exporter und Dashboards separat prüfen. |
| Grafana OSS | GNU AGPL v3.[78] | Separater, unveränderter Dienst. Keine Einbindung in proprietären ERP-Code, kein modifiziertes oder mitgeliefertes Image ohne formale Distributions-/Netzwerknutzungsprüfung (einschließlich Quellcode-Angebot, wenn anwendbar). Enterprise-Erweiterungen und Fremdplugins nicht freigegeben. |
| xUnit v3, Testcontainers PostgreSQL | xUnit Apache-2.0; Testcontainers MIT.[84][87] | Entwicklungsabhängigkeiten. Die vom Testframework gezogenen Containerimages fallen nicht unter diese Paketlizenzen. |
| Git, GitHub CLI, GitHub/GitHub Actions | Git GPL-2.0 gemäß Upstream-COPYING, gh MIT; GitHub ist ein Dienst mit eigenen Vertrags- und Abrechnungsbedingungen.[69][79][15] | Tools nur intern; keine Weitergabe von Git geplant. Kontingente für private Actions prüfen, Abrechnung nicht erhöhen und keine kostenpflichtige Option ohne Freigabe buchen. Actions und Runner separat inventarisieren. |

## Transitive Lizenzmetadaten der Kompatibilitätsproben

- npm: Für alle 377 Lockfile-Einträge ist eine Lizenz angegeben. Die nicht nur MIT/Apache/BSD/ISC-lizenzierten Einträge sind in [TECHNOLOGY-EVIDENCE.json](../project/TECHNOLOGY-EVIDENCE.json) einzeln identifiziert. Lightning CSS (`MPL-2.0`) und seine Plattformpakete sind als Entwicklungs-/Buildabhängigkeiten aufgelöst. Die Entscheidung setzt voraus, dass diese Werkzeuge nicht stillschweigend mit ausgeliefert werden; eine Weitergabe der Werkzeuge beziehungsweise nativen Binärpakete erfordert eine gesonderte Prüfung. `caniuse-lite` (`CC-BY-4.0`) benötigt bei Weitergabe passende Attribution. `fetch-cookie` (`Unlicense`) ist transitiv im nicht als Entwicklung markierten Graphen; für eine spätere Auslieferung den tatsächlichen Zugriffspfad und die Verteilung prüfen.
- NuGet: Für alle 44 aufgelösten Pakete wurde der Lizenz-Ausdruck aus dem `.nuspec` gelesen: MIT, Apache-2.0 oder PostgreSQL. Die Zählung und Herkunft der Metadaten sind in der Evidenzdatei dokumentiert. Sie ersetzen nicht den Abgleich von Lizenztext, NOTICE und ausgegebenen Artefakten.

## Designsystem P00-12

- Weboberfläche und Diagramme sind projektspezifisch. Der bestehende Lizenznachweis für React und Tailwind gilt weiter. Es wurde kein Quellcode aus einer Komponenten-Registry übernommen.
- [Lucide React 1.94.0](https://registry.npmjs.org/lucide-react/1.94.0) liefert die Liniensymbole. [Lucide](https://lucide.dev/license) enthält ISC- und MIT-Hinweise. Der [Pakettext](../../apps/web/public/licenses/lucide.txt) wird unverändert als `/licenses/lucide.txt` ausgeliefert.
- [DM Sans Variable 5.3.1](https://fontsource.org/fonts/dm-sans) ist eine lokale Webschrift. [SIL Open Font License 1.1](https://openfontlicense.org/open-font-license-official-text/) und der Copyright-Hinweis stehen im [Pakettext](../../apps/web/public/licenses/dm-sans.txt) und unter `/licenses/dm-sans.txt`. Die Anwendung kontaktiert keinen Schriftdienst.
- Nur zur lokalen Entwicklung sind [React Grab 0.2.0](https://registry.npmjs.org/react-grab/0.2.0) und [React Scan 0.5.7](https://registry.npmjs.org/react-scan/0.5.7) mit MIT sowie [React Doctor 0.9.23](https://registry.npmjs.org/react-doctor/0.9.23) mit modifizierter MIT-Lizenz gepinnt. Die Zusatzbedingungen von React Doctor zu Modellentwicklung und kommerziellen Diensten sind separat zu beachten. Die Prüfung hier beschränkt sich auf die lokale statische Analyse ohne Telemetrie. Keine Auslieferung der Entwicklungswerkzeuge im Produkt.
- Flutter: `CraftPanel` und `CraftStatusNotice` sind projektspezifisch. `CraftActionButton` nutzt das unveränderte `OutlinedButton` des bereits gepinnten [`material_ui` 1.14.0](https://pub.dev/packages/material_ui/versions/1.14.0). Das Paketarchiv enthält BSD-3-Clause und `Copyright 2013 The Flutter Authors`; die zugehörigen Lizenz-/Copyright-Texte bleiben bei der Distribution zu erhalten.
- [axe-core 4.14.1](https://registry.npmjs.org/axe-core/4.14.1): Paketmanifest, Lockfile und `LICENSE` bestätigen MPL-2.0. Nur Testabhängigkeit in `tests/e2e`, unverändert und nicht Teil des Web- oder Flutter-Produktbundles. Bei separater Verteilung der Testumgebung gelten MPL-Hinweise und Quellcodepflichten für die betroffenen Dateien.

## Anmeldefaktoren P01-08

Die .NET-Lockfiles des Hosts, Migrators und von Identity enthalten [Fido2](https://www.nuget.org/packages/Fido2/4.3.3) und Fido2.Models 4.3.3 (MIT laut Paketmetadaten) sowie [Otp.NET 1.4.1](https://www.nuget.org/packages/Otp.NET/1.4.1) (MIT, Copyright 2017 Kyle Spearrin laut enthaltenem LICENSE.txt). Die neu aufgelösten Pakete von Microsoft einschließlich IdentityModel und System.Formats.Cbor weisen MIT aus. Enthaltene THIRD-PARTY-NOTICES.TXT bei Weitergabe prüfen.

NSec.Cryptography 25.4.0 (MIT, Klaus Hartke) enthält eine NOTICE für libsodium. Das native Paket libsodium 1.0.20.1 (ISC, Frank Denis) führt eine LICENSE-Datei mit. Bei Auslieferung Lizenztexte, Urhebervermerke und NOTICE aus dem tatsächlich gebauten Paket für jede Zielplattform berücksichtigen. Keine neue npm- oder Flutter-Abhängigkeit.

## Externe Anmeldung P01-09

Direkte .NET-Abhängigkeiten laut NuGet-Metadaten und den Lockfiles der betroffenen Projekte sind [ITfoxtec.Identity.Saml2 4.21.0](https://www.nuget.org/packages/ITfoxtec.Identity.Saml2/4.21.0) (BSD-3-Clause), [Microsoft.IdentityModel.JsonWebTokens 8.25.0](https://www.nuget.org/packages/Microsoft.IdentityModel.JsonWebTokens/8.25.0) und [Novell.Directory.Ldap.NETStandard 4.1.0](https://www.nuget.org/packages/Novell.Directory.Ldap.NETStandard/4.1.0) (jeweils MIT). Microsoft.Bcl.Cryptography und im Migrator System.Security.Cryptography.Xml sind auf 10.0.16 festgelegt. Die geänderten transitiven Microsoft- und System-Pakete weisen MIT aus. Für Distributionen die BSD- und MIT-Texte mit Urheberhinweisen und alle enthaltenen Drittanbieterhinweise übernehmen.

OpenLDAP, Python mit cryptography und lxml sowie Samba für die ergänzende lokale Domänenprobe sind Testwerkzeuge. Sie werden nicht in den Anwendungsprojekten eingebettet. Die Freigabe und etwaige Kosten konkreter Identitätsdienste liegen beim Betreiber. Die Testanbieter sind lokal und benötigen keine Fremdkonten.

## Prüftore vor Verteilung

1. [P00-10](../operations/CI.md) erzeugt eine SBOM aus dem tatsächlichen Backend-OCI-Image und seinen OS-Layern, eigene SBOMs für die Entwicklungsimages sowie Eingabe-SBOMs für die Clients. Der vollständige Abgleich der Web-/Flutter-Auslieferungsdateien, nativen Zielpakete, Codegeneratoren, transitiven Hinweise und fremden Assets bleibt Prüftor vor Verteilung. Lockfiles der [Proben](../../tools/probes/p00-03/README.md) sind keine Produkt-SBOM.
2. Für MIT/BSD/PostgreSQL erforderliche Notices mitführen; für Apache-2.0 zusätzlich mitgelieferte NOTICE-Dateien und Änderungsvermerke prüfen. Unbekannte, widersprüchliche, nur nichtkommerziell nutzbare oder reziproke Lizenzen nicht stillschweigend freigeben. Grafana-Verteilung vor einer produktiven Paketierung klären.
3. Das [Compliance-Register](REGISTER.md) verknüpft einschlägige Prüfungen mit den Modulen. Für Windows-/Mac-Betrieb, App-Stores, Pay-APIs, Hersteller-Assets, technische Normen und Anbieter-Support gelten eigene Rechte und Kostenfreigaben. Es wurden keine Verträge, Abonnements oder proprietären Produktlizenzen erworben.

## Sources

[9] https://sqlite.org/copyright.html — sqlite-license
[13] https://docs.docker.com/subscription/desktop-license — docker-desktop
[15] https://docs.github.com/en/billing/concepts/product-billing/github-actions — github-actions-billing
[45] https://pub.dev/api/packages/sqlite3 — pub-sqlite3
[47] https://raw.githubusercontent.com/flutter/flutter/3.50.3/LICENSE — flutter-license
[57] https://registry.npmjs.org/npm/11.21.3 — npm-npm
[65] https://www.postgresql.org/about/licence — postgres-license
[66] https://raw.githubusercontent.com/dotnet/runtime/v10.0.16/LICENSE.TXT — dotnet-license
[67] https://raw.githubusercontent.com/dotnet/aspnetcore/v10.0.16/LICENSE.txt — aspnet-license
[68] https://raw.githubusercontent.com/nodejs/node/v24.24.0/LICENSE — node24-license
[69] https://raw.githubusercontent.com/git/git/v2.56.1/COPYING — git-license
[70] https://raw.githubusercontent.com/sqlcipher/sqlcipher/v4.21.0/LICENSE.md — sqlcipher-license
[71] https://raw.githubusercontent.com/valkey-io/valkey/9.2.2/COPYING — valkey-license
[72] https://raw.githubusercontent.com/seaweedfs/seaweedfs/4.58/LICENSE — seaweedfs-license
[73] https://raw.githubusercontent.com/docker/compose/v5.8.1/LICENSE — compose-license
[74] https://raw.githubusercontent.com/moby/moby/docker-v29.10.2/LICENSE — moby-license
[75] https://raw.githubusercontent.com/helm/helm/v4.3.3/LICENSE — helm-license
[76] https://raw.githubusercontent.com/kubernetes/kubernetes/v1.36.8/LICENSE — kubernetes-license
[77] https://raw.githubusercontent.com/prometheus/prometheus/v3.17.0/LICENSE — prometheus-license
[78] https://raw.githubusercontent.com/grafana/grafana/v13.4.0/LICENSE — grafana-license
[79] https://raw.githubusercontent.com/cli/cli/v2.107.0/LICENSE — gh-license
[80] https://raw.githubusercontent.com/containers/podman/v6.2.1/LICENSE — podman-license
[81] https://api.nuget.org/v3-flatcontainer/microsoft.entityframeworkcore/10.0.16/microsoft.entityframeworkcore.nuspec — nuspec-Microsoft.EntityFrameworkCore
[82] https://api.nuget.org/v3-flatcontainer/microsoft.aspnetcore.openapi/10.0.16/microsoft.aspnetcore.openapi.nuspec — nuspec-Microsoft.AspNetCore.OpenApi
[83] https://api.nuget.org/v3-flatcontainer/npgsql.entityframeworkcore.postgresql/10.0.4/npgsql.entityframeworkcore.postgresql.nuspec — nuspec-Npgsql.EntityFrameworkCore.PostgreSQL
[84] https://api.nuget.org/v3-flatcontainer/xunit.v3/4.0.4/xunit.v3.nuspec — nuspec-xunit.v3
[87] https://api.nuget.org/v3-flatcontainer/testcontainers.postgresql/4.17.0/testcontainers.postgresql.nuspec — nuspec-Testcontainers.PostgreSql
[88] https://api.nuget.org/v3-flatcontainer/opentelemetry.extensions.hosting/1.22.0/opentelemetry.extensions.hosting.nuspec — nuspec-OpenTelemetry.Extensions.Hosting
[89] https://api.nuget.org/v3-flatcontainer/opentelemetry.exporter.opentelemetryprotocol/1.22.0/opentelemetry.exporter.opentelemetryprotocol.nuspec — nuspec-OpenTelemetry.Exporter.OpenTelemetryProtocol
[90] https://api.nuget.org/v3-flatcontainer/opentelemetry.instrumentation.aspnetcore/1.21.0/opentelemetry.instrumentation.aspnetcore.nuspec — nuspec-OpenTelemetry.Instrumentation.AspNetCore
[91] https://registry.npmjs.org/@microsoft%2fsignalr/10.0.11 — npm-signalr10
[92] https://raw.githubusercontent.com/dart-lang/sdk/3.14.3/LICENSE — dart-license
[93] https://raw.githubusercontent.com/simolus3/sqlite3.dart/main/sqlite3/LICENSE — sqlite3-dart-license
[116] https://www.zetetic.net/sqlcipher/community — sqlcipher-community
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
[135] https://ui.shadcn.com/docs — shadcn-license

## Barcode-Erfassung in der Inventur

Die Webanwendung lädt den Decoder erst beim Öffnen der Kamera. Die Versions- und Integritätsangaben stehen in der [Paketauflösung](../../apps/web/package-lock.json). Die ausgelieferten Lizenztexte stammen aus den jeweiligen npm-Paketen.

| Paket | Lizenz laut Paket | Datei im Web-Build |
| --- | --- | --- |
| @zxing/browser 0.2.1 | MIT | [zxing-browser.txt](../../apps/web/public/licenses/zxing-browser.txt) |
| @zxing/library 0.23.0 | Apache-2.0 mit Hinweisen zu Drittteilen | [zxing-library.txt](../../apps/web/public/licenses/zxing-library.txt) |
| @zxing/text-encoding 0.9.0 | Unlicense oder Apache-2.0 | [zxing-text-encoding.txt](../../apps/web/public/licenses/zxing-text-encoding.txt) |
| ts-custom-error 3.3.1 | MIT | [ts-custom-error.txt](../../apps/web/public/licenses/ts-custom-error.txt) |
