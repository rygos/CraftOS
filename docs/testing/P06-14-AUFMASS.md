# P06-14 · Manuelles Aufmaß eines Rechtecks

[Issue #288](https://github.com/rygos/CraftOS/issues/288) · [M14, Zeilen 741 und 743](../requirements/MASTER-PROMPT.md#L741-L743) · [Abnahmekriterien](../project/feature-backlog/M14.json) · [Flutter starten](../operations/LOCAL-MOBILE.md)

## Ausprobieren

1. Auf der Statusseite **Manuelles Aufmaß** öffnen. Das funktioniert auch während der Verbindungsprüfung und bei nicht erreichbarem Server. Der Rechner selbst fragt keine Daten ab.
2. **m** wählen. Als Länge `4`, Breite `3` und Höhe `2,5` eingeben. Die Skizze zeigt drei Seiten. Solange die Kontur offen ist, gibt es kein Ergebnis.
3. **Kontur schließen** aktivieren. Die vierte Seite erscheint. Für ein Rechteck mit gleichbleibender Höhe stehen die drei Rechenwege direkt an der Skizze.

| Größe | Rechnung | Ergebnis |
| --- | --- | --- |
| Umfang | 2 × (4 m + 3 m) | 14 m |
| Grundfläche | 4 m × 3 m | 12 m² |
| Volumen | 12 m² × 2,5 m | 30 m³ |

Beim Wechsel zu **cm** erscheinen 400, 300 und 250. Bei **mm** erscheinen 4000, 3000 und 2500. Die Ergebnisse bleiben gleich. Sobald ein Maß fehlt oder ungültig wird oder die Kontur wieder offen ist, verschwinden alle drei Ergebnisse. Falsche Eingaben vor dem Einheitenwechsel berichtigen oder leeren. **Zurücksetzen** leert den Entwurf. **Zurück** verwirft ihn und führt zum Systemstatus.

Die Schaltflächen lassen sich antippen oder mit Tab und Umschalt-Tab erreichen. Eingabe oder Leertaste aktiviert eine Schaltfläche. Die Leertaste schaltet die Kontur um. Auf schmalen Bildschirmen folgt die Skizze unter den Eingaben. Ein Wechsel zwischen Hell und Dunkel erhält alle Maße.

## Rechenregeln

Es gelten die direkt gemessenen Längen. Die Einheit muss ausdrücklich gewählt werden. Das Raster dient der Orientierung. Für die Lesbarkeit bleiben sehr kurze Seiten in der Zeichnung sichtbar. Aus Pixeln oder unkalibrierten Plänen werden keine Maße abgeleitet.

| Gemeinsame Einheit | Bereich pro Maß | Nachkommastellen | Umrechnung |
| --- | --- | ---: | --- |
| m | 0,001 bis 999,999 | 0 bis 3 | 1 m = 1000 mm |
| cm | 0,1 bis 99999,9 | 0 bis 1 | 1 cm = 10 mm |
| mm | 1 bis 999999 | 0 | ganze Millimeter |

Ein bis sechs Ziffern vor dem Dezimalzeichen eingeben. Komma und Punkt gelten als Dezimalzeichen. Tausendertrennung, Vorzeichen, Exponenten, Einheiten im Zahlenfeld und zusätzliche Nachkommastellen sind unzulässig. Beispielsweise steht `1.000` in der Einstellung **m** für einen Meter. `0,01` cm unterschreitet die Eingabegrenze.

Der [Rechner](../../apps/mobile/lib/measurement/rectangle_sketch.dart) arbeitet mit ganzzahligen Millimetern und `BigInt`. Die Ausgabe in m, m² und m³ hat bis zu drei, sechs und neun Nachkommastellen. Nur nachgestellte Nullen im Nachkommateil entfallen. Die kleinste positive Würfelrechnung ergibt 0,000000001 m³. Diese Darstellung beschreibt die Rechengenauigkeit und sagt nichts über die Genauigkeit der Messung vor Ort aus.

## Technische Prüfung und Grenzen

Mit der [festgelegten Toolchain](../operations/LOCAL-MOBILE.md) in `apps/mobile` ausführen.

```sh
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/rectangle_sketch_test.dart test/measurement_page_test.dart
flutter --suppress-analytics test --no-pub
flutter --suppress-analytics build linux --release --no-pub
```

Die [Rechentests](../../apps/mobile/test/rectangle_sketch_test.dart) prüfen Einheiten, Grenzwerte, offene Konturen, fehlende und ungültige Maße. Die [Widgettests](../../apps/mobile/test/measurement_page_test.dart) gehen über die Statusseite, prüfen die Rechenwege, den Einheitenwechsel, die Tastatureingabe, beschriftete Felder, die Ergebnisansage im Semantikbaum sowie die Bedienung mit 320 logischen Pixeln Breite bei 200 Prozent Schriftgröße.

### Android-Feldbeschriftung (#355)

Die Editierfelder erhalten eine feste Semantik-ID (`craftos.measurement.length`, `craftos.measurement.width`, `craftos.measurement.height`) und einen Namen auf demselben Semantikknoten wie Wert und Eingabeaktionen. Die sichtbare Beschriftung wird nicht zusätzlich als zweiter Name angesagt.

Für die Wiederholung des nativen Nachweises auf API 34 den exakten App-Commit im isolierten Android-Testlabor installieren. Das UIAutomator-XML anhand der drei IDs (Attribut `resource-id`) prüfen, nie anhand der Reihenfolge oder Koordinaten drei unbeschrifteter EditText-Knoten. Zusätzlich im Instrumentation-Probe über `Instrumentation.getUiAutomation().getRootInActiveWindow()` und `AccessibilityNodeInfo.getViewIdResourceName()` genau einen Knoten pro ID ermitteln; direkt `getHintText()`, `getText()`, `getClassName()`, `isEnabled()`, `isEditable()` und nach Fokuswechsel `isFocused()` abfragen. Das XML allein kann das Android-Hint-Attribut nicht zuverlässig zeigen. Flutter 3.50.3, Revision 493b58a7, überträgt für Textfelder den Wert als Android-Text und Label/Hinweis zusammen als natives HintText, nicht als ContentDescription.

- Vor Einheitenwahl sind die Felder deaktiviert. Nach Wahl von m sind sie leer und aktiv; die Namen lauten Länge, Meter / Breite, Meter / Höhe, Meter.
- Dieselben IDs für die Eingabe 4 / 3 / 2,5 verwenden. Name und Wert müssen getrennt erhalten bleiben. Fokuswechsel und exakte Rechenwerte prüfen.
- Nach Wechsel zu cm und mm bleiben die IDs, die Namen enthalten die neue Einheit, die Werte werden exakt umgerechnet. In cm Höhe 250,01 eingeben: keine Ergebnisse, keine Umrechnung, Fehlermeldung im zugänglichen Baum und der Feldname genau einmal. Anschließend korrigieren.
- Native Namen und Werte über den direkten AccessibilityNodeInfo-Probe nachweisen; TalkBack-Ansagen zusätzlich auf einem physischen Gerät auf doppelte, fehlende oder irreführende Ansagen prüfen.

**Tatsächlicher Teilnachweis am 24.12.2026:** Auf Produktstand `59b23e754768a53ee829195aa0bba2e21074ab80` ([PR #419](https://github.com/rygos/CraftOS/pull/419)) waren [alle vier regulären CI-Jobs](https://github.com/rygos/CraftOS/actions/runs/51525268088) grün (213 Flutter-Tests bestanden, fünf optionale übersprungen). Der getrennte [native API-34/KVM-Lauf](https://github.com/rygos/CraftOS/actions/runs/51643348050/job/159631191895) fand je drei EditText-Knoten in fünf Zuständen (leer/gefüllt in m, cm, ungültig in cm, mm), insgesamt 15/15 eindeutige Resource-IDs und deutsche Hint-Texte mit passender Einheit. Werte, aktivierter Zustand, Fokus bei der tatsächlichen SET_TEXT-Aktion, zugänglicher Fehler bei ungültiger Länge und die drei exakten Ergebnisse waren korrekt; keine doppelten Feldbezeichnungen im nativen Baum. Die QA-Apps wurden anschließend entfernt. Dieser Aufmaß-Quellstand ist unverändert in main `0cc7ce4a` integriert; dessen [reguläre CI](https://github.com/rygos/CraftOS/actions/runs/51646667484) ist wegen des separaten Backend-Sicherheitsgates [#420](https://github.com/rygos/CraftOS/issues/420) nicht insgesamt grün.

Der Flutter-Widgettest und der tatsächliche native Probe belegen Feldsemantik und Eingabeaktionen im Emulator, nicht die hörbaren Ansagen auf einem physischen Android-Gerät. Eine reale TalkBack-Prüfung (einschließlich doppelter, fehlender oder irreführender Ansagen) steht noch aus. Auch die aktuelle automatisierte Podman-Browser-Eingabe [#384](https://github.com/rygos/CraftOS/issues/384) ist ein eigener, nicht bestandener Nachweis: Der native Probe verwendet native Eingabeaktionen und testet nicht den Browser-Eingabepfad.

Die [Ansicht](../../apps/mobile/lib/measurement/measurement_page.dart) verwendet ausschließlich temporäre Eingaben ohne Projekt- oder Personenbezug. Keine Speicherung, Dateiübernahme, Geräteanbindung, Auftragszuordnung oder Übertragung an Belege. Kein Heizlast- oder Normnachweis. Kalibrierter Grundrissimport, IFC/BIM, Projekt- und Belegrevisionen, echte Geräte und Screenreader sind getrennt zu prüfen. P06-14 und der [Meilenstein #267](https://github.com/rygos/CraftOS/issues/267) bleiben offen.
