# Kompatibilitätsproben P00-03

Diese isolierten Proben sind keine ERP-Implementierung und werden nicht ausgeliefert. Sie belegen die Auflösung und Zusammenarbeit der in [P00-03](../../../docs/project/TECHNOLOGY-BASELINE.md) dokumentierten Versionen. Die Lockfiles fixieren nur die Probe-Graphen; spätere Produktprojekte brauchen eigene Lockfiles.

## Voraussetzungen

.NET SDK 10.0.405, Node.js 24.24.0 mit npm 11.21.3 und Internetzugang zu den angegebenen Paketquellen. Auf Linux x64 geprüft. Keine Datenbank, kein Containerdienst, kein Browserdownload und keine Zugangsdaten erforderlich. Die .NET-Probe nutzt ausschließlich Loopback mit dynamischem Port und übergibt keine echten Zugangsdaten. Die Web-Probe führt bei `npm ci` keine Lifecycle-Skripte aus.

Ausgehend von diesem Verzeichnis:

```sh
cd dotnet
dotnet restore --locked-mode --source https://api.nuget.org/v3/index.json
dotnet test --project ToolchainProbe.csproj --no-restore
dotnet list package --vulnerable --include-transitive --no-restore

cd ../web
npm ci --registry=https://registry.npmjs.org --ignore-scripts --no-audit --no-fund --engine-strict
./node_modules/.bin/tsc --noEmit
./node_modules/.bin/vite build
./node_modules/.bin/vitest run
./node_modules/.bin/playwright --version
./node_modules/.bin/shadcn --version
npm audit --registry=https://registry.npmjs.org
npm audit --registry=https://registry.npmjs.org --omit=dev
```

Die MTP-Auswahl in `dotnet/global.json` ist für den verwendeten xUnit-Runner erforderlich. Bei der .NET-Probe werden SQL ohne Datenbankverbindung erzeugt, OpenAPI auf der Loopback-Schnittstelle gelesen und eine SignalR-Aushandlung geprüft. Bei der Web-Probe werden TypeScript, Vite/Tailwind, Vitest sowie das Starten der beiden CLIs überprüft. Browser-E2E, WebGL, SQLCipher auf Geräten, PostgreSQL-Containerintegration und OTLP-Export sind nicht Gegenstand dieser Proben.
