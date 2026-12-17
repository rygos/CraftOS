# Prüfprotokoll P00-12 – Designsystem

Die ursprüngliche Prüfung betrifft die Systemansicht. Die [Dashboard-Prüfung](P00-12-DASHBOARD.md) dokumentiert den neuen Stand nach P03-03.

Stand: 2026-12-16 · Linux/amd64, lokal auf `feat/p00-12-designsystem`. Basis: geprüfter P00-11-Dateistand im [Sammel-PR #21](https://github.com/rygos/CraftOS/pull/21). Status `TESTING`: lokale Prüfung abgeschlossen, gehosteter Lauf für P00-12 steht aus.

| Prüfpfad | Lokaler Nachweis |
| --- | --- |
| Web-Client | 8 Vitest-Tests, TypeScript, Vite-Produktionsbuild und beide Proxy-Smoke-Tests bestanden. |
| Bedienung im Browser | Tastatur: Sprunglink → Hauptinhalt → erneut prüfen. Während des Ladens bleibt der Fokus erhalten; eine erneute Aktivierung löst keinen zusätzlichen Request aus. Bei 320 CSS-px kein horizontaler Überlauf, Aktion mindestens 44 CSS-px hoch. |
| Automatisierte Barrierefreiheitsprüfung | Chromium mit axe-core: vier Fälle ohne Befund (Laden, bereit, nicht bereit, nicht erreichbar), einschließlich automatisierter Kontrastregel. Insgesamt 6 Browserfälle mit `design.xml`. Die Design-Suite verwendet kontrollierte Antworten, keine produktiven Daten. |
| Kontrast und Sichtprüfung | Berechnete sRGB-Kontraste: Statusbeschriftungen ≥ 7,26:1; Fokus auf Fläche 8,19:1 und auf Seitenhintergrund 7,52:1. Chromium-Sichtprüfung bei 1200 und 320 CSS-px sowie mit erzwungenen Systemfarben und fokussiertem Sprunglink. |
| Flutter | Analyse und Linux-Release-Build erfolgreich. 10 reguläre Widget-/Clienttests bestanden; Live-Fall im Standardlauf erwartungsgemäß übersprungen. Neue Tests für semantische Live-Region, erhaltenen Tastaturfokus, gesperrte Doppelaktivierung und Scrollbarkeit bei 320 logischen Pixeln mit 200 % Textskalierung. Aktionshöhe mindestens 48 logische Pixel. |
| Echte Runtime | Beide bestehenden Chromium-Tests liefen gegen denselben ASP.NET-/PostgreSQL-Host vor und nach der Migration (HTTP 503/200). Beide JUnit-Berichte und der optionale Flutter-Live-Test geprüft. |
| Workflow und Abhängigkeiten | `actionlint`, ShellCheck, Workflow-Policy, Projektbaseline, 40 Projekt- und 25 Architekturtests bestanden. npm-Audit in `apps/web` und `tests/e2e` ohne Befund. |

## Reproduzieren

Mit den gepinnten Versionen in Node/npm und Flutter (siehe [lokale Web-App](../operations/LOCAL-WEB.md) und [lokale Flutter-App](../operations/LOCAL-MOBILE.md)), aus dem Repository-Root:

```sh
npm --prefix apps/web ci --ignore-scripts --engine-strict --registry=https://registry.npmjs.org
VITE_API_BASE= npm --prefix apps/web run build
cd tests/e2e
npm ci --ignore-scripts --engine-strict --registry=https://registry.npmjs.org
npm exec --no -- playwright install --only-shell chromium
npm run typecheck
npm run test:design
```

Der Design-Test startet Vite Preview nur auf Loopback. Falls Port `4174` belegt ist, einen freien Port über `CRAFTOS_DESIGN_PORT` setzen. Der lokale JUnit-Bericht liegt in `tests/e2e/test-results/design.xml`; die CI-Konfiguration sammelt ihn in `backend-reports`, getrennt von `browser-before.xml` und `browser-after.xml`.

Im Verzeichnis `apps/mobile` nach `flutter --suppress-analytics pub get --enforce-lockfile`: `flutter --suppress-analytics test --no-pub test/design_system_test.dart`. Den [P00-11-Host-Smoke](TEST-INFRASTRUCTURE.md) mit `--browser --flutter` ausführen, um zusätzlich die reale Verbindung zu prüfen.

Nicht abgenommen: manuelle Screenreader-Nutzung, Android/iOS und reale Geräte, weitere Browser-Engines, vollständige WCAG-Konformität, Fachkomponenten oder Produktionsfreigabe.
