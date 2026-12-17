# P00-12 · Dashboard in den Arbeitsbereichen

Stand 17.12.2026 · [Issue #93](https://github.com/rygos/CraftOS/issues/93) · Grundlage [Dashboard und Navigation](P00-12-DASHBOARD.md) aus [PR #92](https://github.com/rygos/CraftOS/pull/92) auf `d797ef3`.

Alle vorhandenen Webbereiche verwenden den gemeinsamen Rahmen, die beiden Farbschemata und die [Gestaltungsregeln](../../DESIGN.md#umsetzung-für-alle-arbeitsbereiche). Die Zugriffsrechte, Datenverträge und Datenbankmodelle bleiben unverändert. Der native Client umfasst weiterhin die in der Grundlage geprüfte Statusansicht.

## Rundgang zur manuellen Abnahme

In der für die Abnahme bereitgestellten lokalen Vorschau gibt es ausschließlich synthetische Daten. Eine neue Entwicklungsdatenbank enthält diese Beispiele nicht automatisch. Der Auftraggeber bestätigte die Gestaltungsrichtung am 17.12.2026 nach dem Rundgang. Weitere Funktionen folgen in den Fachpaketen. [PR #94](https://github.com/rygos/CraftOS/pull/94) ist nach [vier erfolgreichen Prüfungen](https://github.com/rygos/CraftOS/actions/runs/50056412526) in `main` integriert. Der [Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/50059514067) war erfolgreich.

1. In der [Web-App](../operations/LOCAL-WEB.md) „Testkonto verbinden“ verwenden und den Mandanten „Nordlicht Ausbau“ öffnen. In der Übersicht die Gesellschaft „Nordlicht Technik GmbH“ kontrollieren. Ausgangsdaten sind 105 Angebotsreihen, 34 Kunden und Interessenten sowie fünf eigene Wiedervorlagen. Die Fristen ändern sich mit dem Tagesdatum.
2. Unter „Angebote nach Datum“ Zeiträume wechseln und zur Tabelle umschalten. Über „Interessenten“ die fünf passenden Einträge aufrufen. In der vollständigen Kundenliste „Werkstatt Nord GmbH“ öffnen und Adressen, Objekte und Aktivitäten prüfen.
3. Über „Übersicht“ zum Angebot „Kupferleitung im Werkraum“ wechseln. „Versionsverlauf“ und „Mit Stand 1 vergleichen“ wählen. „Standard“ steigt von 501,20 auf 709,40 EUR netto. „Komfort“ bleibt bei 653,00 EUR. Auf schmalen Geräten steht der frühere Stand vor dem späteren. Die ursprüngliche PDF ist über „Stand 1 öffnen“ erreichbar.
4. Über den Mond oben rechts in die dunkle Ansicht wechseln. Mit dem Menü oben links zwischen den Bereichen wechseln. „Mandanten“ öffnen, unter „Rollen und Rechte“ die neue Rolle ausprobieren und die Auswahl filtern. Mit „Abbrechen“ zurückkehren. Die Sonne schaltet zur hellen Ansicht zurück.
5. [Weitere Wege](../user/DASHBOARD.md#wo-finde-ich-was) mit großem und kleinem Fenster ausprobieren. Bei einer Rückmeldung helfen Bereich, Schritt, ungefähre Fensterbreite, Farbmodus und die erwartete Änderung. Keine echten Geschäftsdaten verwenden.

## Prüfung nach Ansicht

Die Kennungen entsprechen der [Prüfliste](../../DESIGN.md#9-prüfliste-zum-umbau). Ausgangspunkt sind 40 Ansichten des gemeinsamen Rahmens vor dieser Umstellung. Hinzu kommt die persönliche Sitzung mit Geräteverwaltung. 160 Vorher-/Nachher-Paare wurden bei 1440 und 390 CSS-Pixeln auf gleiche Abmessungen und Alphakanäle geprüft. Bildunterschiede sind bei einer neuen Aufteilung beabsichtigt.

| Bereich | Geprüfte Wege und Ergebnis |
| --- | --- |
| G1 · Einstieg | Namen und Kennungen der Mandanten, Auswahl und Arbeitsbereich, Benutzerliste, Status und Kontoaktivierung. Die Navigation führt direkt zur berechtigten Arbeit. |
| G2 · Zugang | Status, Anmeldung, Wiederherstellung, Profil, Sitzungen und persönliche Daten. Der Kontoname nach der eingeschränkten Löschung wird in „Mein Zugang“ geprüft. Die erneut geladene Liste meldet „Keine aktiven Zugänge.“ |
| G3 · Einrichtung | Organisationsübersicht, Gesellschaft, Konfiguration und Assistent. Eingabefelder und Untereinheiten bleiben bei einem Spaltenwechsel in Leserichtung. |
| G4 · Kunden | Verzeichnis mit Zeilen- und Spaltenköpfen, Kundenanlage und Akte, Adressen, Objekte, Aktivitäten, Verkaufschancen und Vorlagen. Die Wiedervorlage zeigt den Tag auch als maschinenlesbares Datum. |
| G5 · Betrieb | Artikel, Varianten, Preise, Stücklisten sowie neue und gespeicherte Kalkulationen. Einträge, Zahlen und zugehörige Aktionen sind auch bei schmaler Listenbreite gemeinsam lesbar. |
| G6 · Unterlagen | Dateien, Fassungen und Mappen, Importvorschau und Dubletten, Suche und leere Trefferliste. Der Browsertest öffnet einen geprüften Upload, Textvorschau und Download im isolierten Testbetrieb mit Prüfdienst. |
| G7 · Angebote | Liste, Entwurf, Verlauf, neue Fassung, Vergleich und frühere PDF. Die Nettodifferenz jedes Variantenpaares wird centgenau dargestellt. Automatisierte Fälle umfassen unveränderte Beträge, negative Differenz und Beträge jenseits der sicheren JavaScript-Ganzzahlen. |
| G8 · Administration | Netzregeln, Protokolle für Plattform und Mandant, Mitglieder, Rechte und eigene API-Zugänge. Verdeckte Rechte bleiben beim Filtern ausgewählt. Die Eingabetaste im Filter speichert nichts. Nach dem Schließen erhält die aufrufende Schaltfläche den Fokus. |

## Messungen und Korrekturen

- Im Chromium-Rundgang wurden 41 Zustände jeweils bei 390, 1440 und 1920 CSS-Pixeln hell und dunkel aufgenommen. Die Messreihe umfasst 246 Ansichten und 84 zusätzliche Ausschnitte am Seitenende. Kein horizontaler Überlauf in Dokument oder Hauptbereich. Auch die 320-Pixel-Probe blieb ohne seitliches Scrollen.
- 164 Prüfungen mit axe-core bei 390 und 1440 CSS-Pixeln und den Regelgruppen A und AA bis einschließlich WCAG 2.2 ergaben keine gemeldeten Verstöße. Für die zwei Texte über der SVG-Grafik meldete die Kontrastregel in vier Durchläufen eine offene Prüfung. Die beiden Textflächen liegen im freien Innenkreis. Auf der tatsächlich dahinterliegenden Fläche ergeben die berechneten sRGB-Farben für Zahl und Beschriftung 16,48 und 6,04 zu 1 in Hell sowie 14,68 und 8,73 zu 1 in Dunkel.
- Bei 320 Pixeln überdeckte die Kopfzeile nach dem Vergleich zeitweise eine Schaltfläche. Kopfzeile und Hauptbereich liegen jetzt in getrennten Rasterzeilen. Bei geringer Höhe kann die Kopfzeile mitscrollen. Der Test öffnet die Änderungen im Dokument, prüft die ganze Vergleichsschaltfläche und ruft die frühere Fassung auf.
- Bei doppelter Schriftgröße drängte die Suche Teile der Werkzeugleiste aus einem 1280 Pixel breiten Fenster. Die verfügbare Breite im Arbeitsbereich steuert jetzt die kompakte Suche. In acht Bereichen wurden normale Größen von 320 bis 1920 Pixeln, Querformat, doppelte Schrift, erweiterte Textabstände und erzwungene Farben geprüft. Ein Speicherfehler außerhalb des sichtbaren Ausschnitts erhielt den Fokus.
- Die Anzeigeelemente in [design.tsx](../../apps/web/src/design.tsx) und die [gemeinsame Tabelle](../../apps/web/src/RecordTable.tsx) nutzen die bestehenden Designwerte. Tabellen in schmalen Ansichten behalten ihre logischen Zeilen und Spalten trotz geänderter CSS-Darstellung. Eine zweite, versteckte Kopie der Bedienelemente ist nicht nötig.
- Je elf Zustände zusätzlich in Playwright-Firefox 162 und WebKit 27.2. Der Weg von der Anmeldung über Zeitvergleich und mobiles Menü zu Angebot, Versionsvergleich, Kundenliste und Akte blieb ohne Browserfehler und ohne seitlichen Überlauf. Bei der Kontrastprüfung waren Teile oberhalb des scrollenden Vergleichs für das Werkzeug zunächst nicht bewertbar. Am Seitenanfang waren sie ohne Befund. Diese Testbrowser ersetzen keine Geräteprüfung.

## Technische Ergebnisse

| Prüfung | Lokaler Befund |
| --- | --- |
| Web | 16 Vitest-Fälle, beide TypeScript-Prüfungen, 8 Designfälle in Chromium und beide Vite-Proxy-Prüfungen bestanden. Eine frische Installation der beiden Lockfiles lieferte denselben Web-Build wie die Arbeitskopie. |
| Server | 215 .NET-Tests, Prüfung der Modulgrenzen, vier kompilierte Architekturtests und elf EF-Modellvergleiche bestanden. Keine Modelländerung. |
| Integration | Reale Browserfälle vor und nach den Migrationen sowie mit Testanbietern (1 / 34 / 1). Flutter-Verbindungsprobe und Wiederherstellung mit 104 Tabellen, 53 Mandanten und 25 Objekten erfolgreich. |
| Laufzeit | Lighthouse 13.9.0 prüfte die beiden öffentlichen Einstiege jeweils dreimal auf Desktop und Mobil. Mediane für Leistung, automatisierte Barrierefreiheitsprüfung, Best Practices und SEO je 100. Die Zusatzbewertung für maschinelles Browsen lag bei 50. Keine Lastmessung des angemeldeten Betriebs. |
| React | Bei der lokalen Instrumentierung mit React Scan wurden keine Komponentenfehler gemeldet. Eine langsame Bildausgabe beim öffentlichen Einstieg, keine bei den gemessenen Dashboard-, Vergleichs- oder Filteraktionen. React Doctor meldet 141 statische Hinweise, unter anderem zu impliziten Schaltflächentypen, Formularzuständen und Rollen auf den responsiven Tabellen. Sie wurden nicht pauschal unterdrückt. |
| Abhängigkeiten | npm-Audit in der Web-App und im Browserprojekt einschließlich einer getrennten Prüfung der Web-Laufzeitpakete ohne Befund. Trivy prüfte die Web- und Flutter-Inventare lokal ohne hohe oder kritische Befunde. |

## Lokale Reproduktion

Mit den [festgelegten Werkzeugversionen](../operations/INSTALLATION.md) und den [Voraussetzungen des Integrationstests](TEST-INFRASTRUCTURE.md) im Projektstamm ausführen. Die [Anleitung zur Web-App](../operations/LOCAL-WEB.md) beschreibt die lokalen Testkonten und den Aufbau des Arbeitsbereichs.

```sh
python3 -B tools/project_baseline.py --check
python3 -B -m unittest discover -s tests/project
python3 -B -m unittest discover -s tests/architecture
npm --prefix apps/web test
npm --prefix apps/web run typecheck
VITE_API_BASE= npm --prefix apps/web run build
npm --prefix tests/e2e run typecheck
npm --prefix tests/e2e run test:design
python3 -B tests/integration/web_dev_proxy.py
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx -c Release --no-restore
dotnet test --solution CraftOS.slnx -c Release --no-build
python3 -B tests/architecture/check_dotnet_boundaries.py
python3 -B tests/architecture/compiled_dotnet_boundaries.py
python3 -B tests/integration/host_smoke.py --browser --providers --recovery --flutter
```

Die Browserbelege aus der Entwicklungsumgebung enthalten ausschließlich Testfälle. Es werden keine Anmeldedaten, Browserprofile oder Bildschirmaufnahmen mit internen Kennungen veröffentlicht.

## Offene Prüfungen

Eine Prüfung mit Screenreader und echten iOS- und Android-Geräten steht separat aus. Die Messungen belegen weder eine vollständige WCAG-Konformität noch eine Produktionsfreigabe. Die Vorschau zur Abnahme läuft lokal ohne externen Anmeldedienst und ohne Datei-Prüfdienst. Die betreffenden Funktionstests nutzen davon getrennte Testdienste.
