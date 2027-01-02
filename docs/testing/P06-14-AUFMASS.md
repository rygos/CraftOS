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

Beim Wechsel zu **cm** erscheinen 400, 300 und 250. Bei **mm** erscheinen 4000, 3000 und 2500. Die Ergebnisse bleiben gleich. Bei geschlossener Kontur genügen gültige Länge und Breite für Umfang und Grundfläche. Das Höhenfeld darf leer sein; dann zeigt die Ansicht ausdrücklich **Ohne Höhe kein Volumenergebnis.** Erst eine gültig eingetragene Höhe ergänzt das Volumen. Eine ungültig eingetragene Höhe, eine fehlende oder ungültige Länge oder Breite oder eine wieder offene Kontur unterdrückt alle Ergebnisse. Diese Regel gilt für Rechteck und L-Form gleichermaßen. Falsche Eingaben vor dem Einheitenwechsel berichtigen oder leeren. **Zurücksetzen** leert den Entwurf. **Zurück** verwirft ihn und führt zum Systemstatus.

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

Die [Rechentests](../../apps/mobile/test/rectangle_sketch_test.dart) prüfen Einheiten, Grenzwerte, offene Konturen, fehlende und ungültige Maße sowie den geschlossenen Grundriss ohne Höhe in allen drei Einheiten. Die [Widgettests](../../apps/mobile/test/measurement_page_test.dart) gehen über die Statusseite, prüfen die Rechenwege, den Einheitenwechsel, die Tastatureingabe, beschriftete Felder, die Ergebnisansage im Semantikbaum sowie die Bedienung mit 320 logischen Pixeln Breite bei 200 Prozent Schriftgröße. Die gezielte Rechteckprüfung durchläuft zusätzlich die Wechsel zwischen leerer, gültiger und ungültiger Höhe, exakte Einheitenwechsel und den unveränderten Höhen-Semantikknoten.

### Android-Feldbeschriftung (#355)

Die Editierfelder erhalten eine feste Semantik-ID (`craftos.measurement.length`, `craftos.measurement.width`, `craftos.measurement.height`) und einen Namen auf demselben Semantikknoten wie Wert und Eingabeaktionen. Die sichtbare Beschriftung wird nicht zusätzlich als zweiter Name angesagt.

Für den noch ausstehenden nativen Nachweis auf API 34 den exakten App-Commit im isolierten Android-Testlabor installieren. Das UIAutomator-XML anhand der drei IDs (Attribut `resource-id`) prüfen, nie anhand der Reihenfolge oder Koordinaten drei unbeschrifteter EditText-Knoten. Zusätzlich im Instrumentation-Probe über `Instrumentation.getUiAutomation().getRootInActiveWindow()` und `AccessibilityNodeInfo.getViewIdResourceName()` genau einen Knoten pro ID ermitteln; direkt `getHintText()`, `getText()`, `getClassName()`, `isEnabled()`, `isEditable()` und nach Fokuswechsel `isFocused()` abfragen. Das XML allein kann das Android-Hint-Attribut nicht zuverlässig zeigen. Flutter 3.50.3, Revision 493b58a7, überträgt für Textfelder den Wert als Android-Text und Label/Hinweis zusammen als natives HintText, nicht als ContentDescription.

- Vor Einheitenwahl sind die Felder deaktiviert. Nach Wahl von m sind sie leer und aktiv; die Namen lauten Länge, Meter / Breite, Meter / Höhe, Meter.
- Dieselben IDs für die Eingabe 4 / 3 / 2,5 verwenden. Name und Wert müssen getrennt erhalten bleiben. Fokuswechsel und exakte Rechenwerte prüfen.
- Nach Wechsel zu cm und mm bleiben die IDs, die Namen enthalten die neue Einheit, die Werte werden exakt umgerechnet. In cm Höhe 250,01 eingeben: keine Ergebnisse, keine Umrechnung, Fehlermeldung im zugänglichen Baum und der Feldname genau einmal. Anschließend korrigieren.
- Native Namen und Werte über den direkten AccessibilityNodeInfo-Probe nachweisen; TalkBack-Ansagen zusätzlich auf einem physischen Gerät auf doppelte, fehlende oder irreführende Ansagen prüfen.

Der Flutter-Widgettest prüft den Semantikvertrag, ersetzt aber weder den nativen Android-Probe noch die physische TalkBack-Prüfung. Diese Prüfungen sind offen, bis sie für den exakten Commit tatsächlich protokolliert sind.

Die [Ansicht](../../apps/mobile/lib/measurement/measurement_page.dart) verwendet ausschließlich temporäre Eingaben ohne Projekt- oder Personenbezug. Keine Speicherung, Dateiübernahme, Geräteanbindung, Auftragszuordnung oder Übertragung an Belege. Kein Heizlast- oder Normnachweis. Kalibrierter Grundrissimport, IFC/BIM, Projekt- und Belegrevisionen, echte Geräte und Screenreader sind getrennt zu prüfen. P06-14 und der [Meilenstein #267](https://github.com/rygos/CraftOS/issues/267) bleiben offen.

## Ergänzung: L-förmiger Raum (#438)

Auf der Statusseite **Manuelles Aufmaß** öffnen. Oben vor den Eingaben stehen **Rechteck** und **L-Form**. Das Rechteck ist anfangs ausgewählt. **L-Form** öffnet den zweiten Entwurf, **Rechteck** führt zurück. Der markierte Kreis zeigt die aktive Form. Die Auswahl einer Form übernimmt keine Maße aus der anderen. Beide Entwürfe behalten ihre eigenen Eingaben, Einheiten und den Zustand der Kontur. **L-Form zurücksetzen** leert nur die L-Form. **Zurück** verlässt das Aufmaß und verwirft beide Entwürfe.

Das fest rechtwinklige Schema stellt einen Ausschnitt oben rechts dar. Außenlänge verläuft waagerecht, Außenbreite senkrecht. Beide Außenmaße schließen den Ausschnitt mit ein. Die Ausschnittslänge und -breite müssen jeweils strikt positiv und kleiner als das gleichgerichtete Außenmaß sein. Es gibt keine automatische Erkennung, Drehung oder aus Bildpunkten abgeleitete Maßangabe.

| Eingabe (m) | Beispiel |
| --- | ---: |
| Außenlänge | 5 |
| Außenbreite | 4 |
| Ausschnitt L | 2 |
| Ausschnitt B | 1 |
| Höhe (optional) | 2,5 |

Die sechs Kanten ab oben links im Uhrzeigersinn betragen 3 / 1 / 2 / 3 / 5 / 4 m. Erst nach **Kontur schließen** werden Umfang 18 m und Grundfläche 18 m² berechnet. Mit gültiger Höhe ergibt sich 45 m³; ein leeres Höhenfeld zeigt ausdrücklich kein Volumenergebnis. Eine ungültig eingetragene Höhe, unvollständiges oder ungültiges Maß, entarteter Ausschnitt oder offene Kontur liefert keine Summen. Einheitenwechsel erhalten gültige Maße ohne Rundung.

Der Rechner nutzt wie das Rechteck ganzzahlige Millimeter und exakte `BigInt`-Produkte. Die Skizze ist ausschließlich schematisch und nicht kalibriert. Kein Auftrags-/Personenbezug, keine Speicherung, keine Belege, kein Gerätezugriff oder externe Datei.

### Formwahl prüfen ([#483](https://github.com/rygos/CraftOS/issues/483), [#267](https://github.com/rygos/CraftOS/issues/267))

- Bei nicht erreichbarem Server das Aufmaß öffnen. Bisher lagen die Wechselknöpfe hinter den jeweiligen Feldern beim Zurücksetzen. Jetzt müssen bei 320 × 480 logischen Pixeln und 200 % Schrift beide Ziele direkt nach dem Öffnen ohne Scrollen erreichbar sein. Den Einstieg auf der Statusseite separat prüfen.
- Per Tab zu **L-Form** wechseln. Erst Eingabe oder Leertaste wählt die Form. Der Fokus bleibt auf der Taste. Ein weiterer Druck auf dieselbe Taste behält den Entwurf bei. Mit Tab folgt die Einheit. Im Rechteck sind es vom Seitenanfang bis zur ersten Einheit nun fünf statt drei Tabstopps.
- Eine ungültige Länge eingeben, zur anderen Form und zurück wechseln. Eingabe und Fehlermeldung müssen erhalten bleiben. Die Verbindungsprüfung darf durch den Wechsel nicht erneut starten.

Der [Navigationstest](../../apps/mobile/test/measurement_navigation_test.dart) prüft den Weg ab `MainApp` mit synthetischen Verbindungszuständen. In `apps/mobile` zusätzlich `flutter --suppress-analytics test --no-pub test/measurement_navigation_test.dart test/l_shape_page_test.dart test/measurement_page_test.dart test/l_shape_sketch_test.dart` ausführen. Die Semantikprüfung im Widgettest deckt keine native Screenreader-Abnahme ab.

Im synthetischen Flutter-Vergleich mit dem Ausgangsstand `7e654341` bei 320 × 480 logischen Pixeln brauchte der Weg vom frisch geöffneten Rechteck zur L-Form und wieder zurück bei 100 % Schrift zwei und drei Wischgesten, bei 200 % sechs und acht. Mit der Formwahl am Anfang waren es jeweils null. Gemessen wurde bis zur antippbaren Tastenmitte mit Wischgesten von 240 logischen Pixeln in 700 ms. Der eine Tipp je Wechsel blieb gleich. Der Weg von der Statusseite zum Aufmaß ist darin nicht enthalten und blieb unverändert. Bei 390 × 844 und 100 % war der Hinweg schon vorher direkt möglich. Das sind Werte aus dem Widgettest, keine Mindestzahlen oder Messungen am Gerät.
