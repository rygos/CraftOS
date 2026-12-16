# Abnahmeprotokoll P00-08 – React-Grundanwendung

Prüfdatum: 2026-12-15 · Basis P00-07 · Linux/amd64, Node.js 24.24.0, npm 11.21.3, React 19.3.1, TypeScript 7.0.2, Vite 8.4.4, Tailwind CSS 4.3.5, Vitest 5.1.2. Node stammt aus dem in P00-03 gegen die veröffentlichte SHA-256 geprüften Archiv; die ältere Systeminstallation wurde nicht verändert.

| Prüfpunkt | Ergebnis |
| --- | --- |
| Installation und Typen | `npm ci --ignore-scripts --engine-strict` nach entferntem `node_modules`: 58 Pakete. Danach Typprüfung und Vitest ohne Fehler. Direkte Pakete sind exakt gepinnt. |
| Vitest | 8 Tests: Vertragserlaubnis, ungesunde Antwort ohne Body-Echo, fremder Produktname, Zugangsdaten und Nicht-HTTP-Basis, keine Weiterleitung, drei Oberflächenzustände, Loopback-Proxyziel. |
| Build | Produktionsbuild, 18 Module. Kein Konva, Three.js oder SignalR im Einstieg. |
| Dev-Proxy | `tests/integration/web_dev_proxy.py` startete nach dem Build sowohl den Dev-Server als auch `vite preview` gegen einen Wegwerf-HTTP-Dienst. Seite, Systeminfo und Readiness liefen über den Proxy; das Seiten-HTML enthielt das Prüfgeheimnis nicht. |
| Echte System-API | Nach Podman-Start, Bootstrap und Migration lieferte `readSystemConnection('http://127.0.0.1:5180')` den Zustand `ready` für CraftOS v1. Content-Type der Info-Antwort war `application/json; charset=utf-8`, Readiness-Body exakt `Healthy`. Stack danach gestoppt. |
| Pakete | `npm audit` mit und ohne Entwicklungsabhängigkeiten: 0 Treffer. Direkte Lizenzen: React, ReactDOM, Vite, Plugin, Tailwind, Plugin, Vitest und die Typpakete MIT; TypeScript Apache-2.0. Keine shadcn-Komponenten übernommen. Keine Produkt-SBOM. |

Kein Browser-End-to-End-Test, keine Barrierefreiheitsabnahme und keine Produktivfreigabe. GitHub-CI folgt in P00-10.
