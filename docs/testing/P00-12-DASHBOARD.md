# Dashboard und Navigation für P00-12

Stand 17.12.2026 · [Issue #91](https://github.com/rygos/CraftOS/issues/91) · Ausgangspunkt [P03-03](P03-03-ACCEPTANCE.md), integriert über [PR #90](https://github.com/rygos/CraftOS/pull/90) auf `7eb18a3`. Der ursprüngliche Nachweis für P00-12 bleibt [separat](P00-12-ACCEPTANCE.md). Diese Erweiterung umfasst die Grundlage des Themes, die Navigation, den Einstieg in die Fachbereiche und die vorhandene native Statusansicht.

## Lokale Ergebnisse

| Prüfweg | Beobachtung |
| --- | --- |
| Vorher | In 40 bestehenden Ansichten wurden Bildschirmaufnahmen bei zwei Breiten und zwei Systemeinstellungen erfasst. Auf dem bisherigen Stand antworteten alle fünf neuen Lesewege mit 404. Die beiden neuen Flutter-Fälle fanden keinen Umschalter. |
| Rechte und Daten | Der reale Host prüft Mandantennamen, Zugriff auf Ziele, Auswahl und Entzug, ausschließlich aktive Kunden, eigene Wiedervorlagen und die jeweils letzte Angebotsfassung. Fremde Kontexte, fehlende Rechte und ungültige Daten bleiben abgewiesen. Keine neue Migration. |
| Web | 15 Vitest-Fälle, beide TypeScript-Prüfungen, Vite-Produktbuild, beide Proxy-Prüfungen und 8 Designfälle in Chromium erfolgreich. Blockierter Browserspeicher beeinträchtigt den Schalter nicht. Die Anwendung liefert Schrift und Lizenztexte lokal aus. Die Produktdateien enthalten weder die React-Entwicklungswerkzeuge noch die Testdatensätze. |
| Dashboard | Von der Auswahl zur Übersicht und über Strg+K ins Suchfeld, mit Escape aus dem Menü zurück. Auch ein Wechsel von geöffnetem Mobilmenü auf Desktop wurde geprüft. Nach einer Teilstörung lädt „Erneut versuchen“ die Werte nach. Ein abgelehnter Profilwechsel stellt die bestätigte Farbe wieder her. Nach erneutem Anmelden erscheint die gespeicherte Wahl. |
| Fachdaten | Ein isolierter Testmandant enthielt 34 aktive Einträge, 105 Angebotsreihen und fünf Wiedervorlagen. Die Wahl der fünf Interessenten öffnete die richtige Filterung. „Kupferleitung im Werkraum“ führte von der Übersicht in den Vergleich von 501,20 zu 709,40 EUR. Ein weiterer automatisierter Test öffnete die aktuelle zweite Fassung nach dem Wechsel von Tabelle, Zeitraum und Aktualisierung. |
| Anpassung | Sichtprüfung in Chromium bei 320, 390, 820, 1024, 1440 und 1920 CSS-px. Die Übersicht blieb ohne seitliches Scrollen. Zusätzliche Läufe mit doppelter Schriftgröße, vergrößerten Textabständen, erzwungenen Farben und reduzierter Bewegung. Bei 320 px und 200 % Schrift wechseln Kopfzeile und Balken die Anordnung. |
| Farben | Je 15 sRGB-Paare in Hell und Dunkel. Kleinster geprüfter Textkontrast 5,62 bzw. 8,28 zu 1. Fokus zu Fläche oder Hintergrund mindestens 6,18 bzw. 9,21 zu 1. Feldkontur mindestens 3,50 bzw. 4,90 zu 1. [Reproduzierbarer Test](../../tests/project/test_design_tokens.py) einschließlich des Farbabgleichs in Flutter. |
| Barrierearme Bedienung | Die automatisierten A/AA-Prüfungen mit axe-core fanden in den geprüften Zuständen keine Verstöße. Nach Befunden wurden die Namen der Mandanten-, Such- und Profilschaltflächen an die sichtbaren Beschriftungen angeglichen. Zusätzliche Stichproben mit 7 Tagen, 30 Tagen, 6 Monaten, Datentabelle, Dunkelmodus, Kundenfilter und Versionsvergleich. |
| Laufzeit | Lighthouse 13.9.0, drei lokale Durchläufe je Einstieg und Gerätegröße. Die Mediane für Leistung, automatisierte Barrierefreiheitsprüfung, Best Practices und SEO lagen für `/` und `/mandanten` vor der Anmeldung auf Desktop und Mobil jeweils bei 100. Die separate Bewertung für maschinelles Browsen lag bei 50. Keine Aussage über die Leistung unter Produktivlast. |
| React | Mit React Scan Lite lokal vor dem Laden von React instrumentiert. In der Stichprobe der Dashboard-Interaktionen keine gemeldeten Komponentenfehler. Nach Trennung des Diagrammzustands und Entfernung der zweiten Navigationskopie sank die Zahl der erfassten Komponenteneinträge beim Zeitraumwechsel von 178 auf 70. Entwicklungswerte sind keine Zeitgarantie. React Doctor meldet weiterhin statische Hinweise, vor allem zu expliziten Schaltflächentypen, Formularzuständen und umfangreichen bestehenden Komponenten. |
| Flutter | Lockfile, Analyse, 12 reguläre Tests und Linux-Release erfolgreich. Getrennte Sichtprüfung des Linux-Builds in einem virtuellen Display bei 1280 × 720, 390 × 844 und 320 × 480. Verbindungszustände „Bereit“ und „Nicht erreichbar“ geprüft. Wechsel mit Tastatur und Maus, 48 logische Pixel Mindestziel und 200 % Textskalierung im Widgettest. |
| Backend | 215 .NET-Tests, 31 Projekte mit 80 Abhängigkeitskanten, vier Regressionstests der kompilierten Architektur und alle elf EF-Modellvergleiche bestanden. |
| Integration | Reale Browserfälle vor und nach den Migrationen sowie mit Testanbietern (1 / 34 / 1). Im Wiederherstellungstest wurden 104 Tabellen, 53 Mandanten und 25 Objekte geprüft. Der getrennte PostgreSQL-Zeitpunkttest ist erfolgreich. |
| Lieferumfang | npm-Audit für Web, Web ohne Entwicklungsabhängigkeiten und Browserprojekt ohne Befund. Trivy prüfte die Web- und Flutter-Inventare lokal ohne hohe oder kritische Befunde. Die [Paket- und Lizenzhinweise](../compliance/THIRD-PARTY-LICENSES.md#designsystem-p00-12) gehören zum Nachweis. |

## Nachvollziehen

Mit den Versionen und Installationsschritten der [Entwicklungsumgebung](../operations/INSTALLATION.md), der [Web-App](../operations/LOCAL-WEB.md), des [Flutter-Clients](../operations/LOCAL-MOBILE.md) und der [Testinfrastruktur](TEST-INFRASTRUCTURE.md) aus dem Projektstamm ausführen. Für Anbietertests werden die lokalen Testdienste benötigt.

```sh
python3 -B -m unittest discover -s tests/project
npm --prefix apps/web test
npm --prefix apps/web run typecheck
VITE_API_BASE= npm --prefix apps/web run build
npm --prefix tests/e2e run typecheck
npm --prefix tests/e2e run test:design
python3 -B tests/integration/web_dev_proxy.py
(cd apps/mobile && flutter --suppress-analytics pub get --enforce-lockfile && flutter --suppress-analytics analyze --no-pub && flutter --suppress-analytics test --no-pub && flutter --suppress-analytics build linux --release --no-pub)
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx -c Release --no-restore
dotnet test --solution CraftOS.slnx -c Release --no-build
python3 -B tests/architecture/check_dotnet_boundaries.py
python3 -B tests/architecture/compiled_dotnet_boundaries.py
python3 -B tests/integration/host_smoke.py --browser --providers --recovery --flutter
bash tests/integration/pitr_smoke.sh
```

## Offener Umfang

Die [Gestaltungsregeln](../../DESIGN.md) gelten auch für Folgepakete. Die [Umstellung der übrigen Arbeitsbereiche](P00-12-WORKSPACES.md) und die Abnahme durch den Auftraggeber sind P03-04 vorgeschaltet. Die manuelle Screenreader-Prüfung sowie reale Android- und iOS-Geräte stehen separat aus. Kein Nachweis einer vollständigen WCAG-Konformität oder Produktionsfreigabe.
