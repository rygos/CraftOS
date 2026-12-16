# Abnahmeprotokoll P00-03 – Technologie- und Lizenzprüfung

Prüfdatum: 2026-12-15 · Linux x64 · Arbeitsbasis: geprüfter P00-02-Branch. Nur Technologieauswahl, Kompatibilitätsproben und vorläufige Lizenz-/Security-Baseline, keine Produktivfreigabe.

| Kriterium | Nachweis | Ergebnis |
| --- | --- | --- |
| Vollständige Auswahl der initialen Toolchain | [Technologiebaseline](../project/TECHNOLOGY-BASELINE.md), einschließlich Module für Betrieb, Planung, Mobile und Qualität; Versionen und Upstream-Support verlinkt | Bestanden für P00-03 |
| Verifizierte Bezugspfade | Linux-x64-Downloads von .NET SDK und Node.js gegen Herstellerwerte geprüft. Öffentliche OCI-Index-Digests für fünf Images gelesen, nicht ausgeführt | Bestanden, keine Containerabnahme |
| Backend-Kompatibilität | Gepinnter NuGet-Restore im Locked Mode, zwei xUnit-Tests: EF/Npgsql-SQL ohne Datenbank, OpenAPI/SignalR über Loopback | Bestanden, 2/2 |
| Web-Kompatibilität | Gepinnter npm-Graph, TypeScript-Check, Vite/Tailwind-Build und zwei Vitest-Tests. Playwright- und shadcn-CLI gestartet. Große Planungsbibliotheken lösten die erwartete Bundle-Größenwarnung aus | Bestanden, 2/2; kein Browser-E2E oder WebGL-Nachweis |
| Advisory-Prüfung | Vollständiger und produktionsgefilterter npm-Audit, NuGet-Audit einschließlich transitiver Pakete, selektive OSV- und Herstellerprüfung; Tool-Auszüge in [TECHNOLOGY-EVIDENCE.json](../project/TECHNOLOGY-EVIDENCE.json) | Keine Treffer in den geprüften Paket-Graphen; Grafana-Auflagen und Abdeckungsgrenzen dokumentiert |
| Lizenzprüfung | [Drittanbieter-Lizenzen](../compliance/THIRD-PARTY-LICENSES.md): direkte Komponenten, transitive Lizenzmetadaten der Proben und Auflagen für spätere Distribution | Vorprüfung bestanden; keine Rechtsfreigabe |
| Projektdokumentation | [ADR-0002](../adr/0002-stabile-technologiebasis.md), [Abhängigkeiten](../project/DEPENDENCIES.md) und [Probe-Anleitung](../../tools/probes/p00-03/README.md) | Bestanden |

Prüfgrenzen: keine Container-Layer- oder Produkt-SBOM, keine Live-PostgreSQL-Verbindung, keine Geräte-Builds, kein OTLP-Export, keine Cluster-/Restore-Tests. GitHub Actions ist noch nicht eingerichtet. Erfolgreiche Proben ersetzen keine P00-18-Abnahme. Kein Kauf und keine globale Änderung der Entwickler-Toolchain.
