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

Die [Ansicht](../../apps/mobile/lib/measurement/measurement_page.dart) verwendet ausschließlich temporäre Eingaben ohne Projekt- oder Personenbezug. Keine Speicherung, Dateiübernahme, Geräteanbindung, Auftragszuordnung oder Übertragung an Belege. Kein Heizlast- oder Normnachweis. Kalibrierter Grundrissimport, IFC/BIM, Projekt- und Belegrevisionen, echte Geräte und Screenreader sind getrennt zu prüfen. P06-14 und der [Meilenstein #267](https://github.com/rygos/CraftOS/issues/267) bleiben offen.

## Android-Eingabefeldbeschriftung (#355)

Beim synthetischen Android-API34-Testlabor [#332](https://github.com/rygos/CraftOS/pull/332)
waren die drei aktivierten `EditText`-Knoten im UIAutomator-XML nur in ihrer
Reihenfolge eindeutig; leere Texte/Content-Descriptions allein beweisen weder
eine fehlende native Beschriftung noch einen TalkBack-Fehler. Die gepinnte
Flutter-Android-Bridge setzt bei `IS_TEXT_FIELD` den Wert separat als `text`
und semantischen Namen/Hint bei Android API ≥28 als `hintText`. Das normale
`uiautomator dump`-XML stellt `AccessibilityNodeInfo.getHintText()` nicht
zuverlässig dar. Keine zusätzliche Content-Description/Tooltip allein zur
Automationssuche ergänzen (doppelte oder irreführende Ansage).

Die Eingabefelder bekommen ihren Namen unmittelbar über die zusammengeführten
`Semantics` (Länge/Breite/Höhe mit Meter/Zentimeter/Millimeter); die optisch
unveränderten Floating-Labels und Einheitssuffixe werden nicht doppelt in
Semantik aufgenommen. `TextField` bleibt für Textwert, Auswahl, Editier- und
Fokusaktionen, Fehlerhinweis sowie IME-Weiter/Abschließen verantwortlich.
Keine Berechnungs-, Grenzwert-, Einheiten-, Kontur- oder Tastaturänderung.

Die neue Flutter-Regression prüft alle drei Felder im deaktivierten und leeren
aktivierten Zustand, eindeutigen gemeinsamen Textfeldknoten mit korrektem
Wert/Fokus/Editieraktionen, Einheitensemantik nach Konvertierung, ungültigen
Wert mit Fehler-Hint sowie IME-Aktionsfolge. Der tatsächliche Testlauf am
vorherigen unveränderten `measurement_page.dart` aus `fe1f6c28` war
**ebenfalls erfolgreich**: Daraus folgt kein nachgewiesener bisheriger
Flutter-Semantikfehler. Am aktualisierten Stand mit Flutter 3.50.3 / Dart
3.14.3 waren die gesperrte Paketauflösung, Analyzer (kein Befund), 11
gezielte Aufmaß-/Rechentests und 146 komplette Flutter-Tests erfolgreich;
drei bestehende opt-in Live-/Continuity-Szenarien blieben übersprungen.

Noch erforderlich: direkter nativer `AccessibilityNodeInfo.getHintText()`-
Nachweis in einem separaten tatsächlichen Android-Emulator-QA-Lauf für leere
und gefüllte Werte, Fokus, Fehler und Einheitenwechsel (möglichst Vergleich
mit Ausgangsstand). Kein Beweis physischer TalkBack-/Geräteabnahme; kein
Produktiv- oder Phasenabschluss. Der Launcher `test-mobile.sh` und seine
Sicherheits-/Build-Konfigurationen bleiben unverändert.
