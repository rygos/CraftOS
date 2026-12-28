# P06-14 · Maßstab einer synthetischen Skizze

[Issue #453](https://github.com/rygos/CraftOS/issues/453) · [M14, Zeilen 741, 743 und 745](../requirements/MASTER-PROMPT.md#L741-L745) · [Abnahmekriterien](../project/feature-backlog/M14.json)

Das [Dart-Modell](../../apps/mobile/lib/measurement/sketch_calibration.dart) wird in [synthetischen Tests](../../apps/mobile/test/sketch_calibration_test.dart) und einer [isolierten Flutter-Demo](../../apps/mobile/lib/measurement/sketch_calibration_preview.dart) verwendet. Das [manuelle Aufmaß](P06-14-AUFMASS.md) funktioniert weiterhin unabhängig davon.

Die Demo ist ausschließlich im [Widgettest](../../apps/mobile/test/sketch_calibration_preview_test.dart) eingebunden. Der dicke Abschnitt oben links markiert 10 RE. **m** wählen, `1.000` eingeben und **Referenz prüfen** drücken. Erst **Maßstab bestätigen** zeigt die berechneten Werte. Jede neue Revision benötigt eine neue Eingabe und Bestätigung. Bei ungültiger oder rückläufiger Revision bleibt die Skizze ausgeblendet.

## Referenz prüfen und bestätigen

1. Eine `SketchCalibration` für genau eine Skizzen-ID erstellen und mit `beginRevision` die Revision wählen. Beide Nummern liegen zwischen 1 und 2147483647. Nur eine höhere Revisionsnummer wechselt die Basis. Ungültige Wechsel liefern `null` und lassen die aktive Revision unverändert. Bei fehlgeschlagenem Wechsel muss der Aufrufer die Bearbeitung der angeforderten Basis abbrechen.
2. Zwei Punkte dieser Revision wählen. Eine Rastereinheit (RE) hat auf beiden Achsen dieselbe Länge. Die Koordinaten sind ganze Zahlen von −1000000 bis 1000000. Zulässig sind ausschließlich waagerechte und senkrechte Strecken mit verschiedenen Endpunkten. Auch eine 3-4-5-Diagonale ist ausgeschlossen. Diese Einschränkung hält das Modell frei von Winkelannahmen und Näherungen.
3. Mit `propose` die reale Referenzlänge und die ausdrückliche Einheit m, cm oder mm vorlegen. [LengthUnit.parse](../../apps/mobile/lib/measurement/rectangle_sketch.dart) prüft die Eingabe nach den manuellen Regeln. Die Vorschau enthält beide Punkte, die Revision, die Strecke in RE, den Eingabetext, die Einheit und den exakten Wert in Millimetern.
4. Nur `confirm` mit genau der zuletzt vorgelegten Vorschau aktiviert den Maßstab. Jede erneute Eingabe, auch eine ungültige, ersetzt die offene Vorschau. `discard` verwirft sie. Ein bestätigter Maßstab lässt sich innerhalb der Revision nicht ändern.

Beim Revisionswechsel verfallen Vorschau und aktiver Maßstab. Ein neuer Entwurf benötigt eine eigene Bestätigung. Punkte eines anderen Entwurfs passen selbst bei gleichen Nummern nicht. Bereits berechnete Ergebnisse behalten ihre unveränderlichen Punkte und ihre ursprüngliche Referenz im Arbeitsspeicher. Diese lokale Zuordnung belegt weder einen Dateistand noch eine fachliche Freigabe.

## Rechenweg und Genauigkeit

Für 10 RE wird `1.000` m eingegeben, also 1000 mm. Daraus folgen mit demselben Maßstab auf beiden Achsen

| Größe | Herleitung | Ergebnis |
| --- | --- | --- |
| Länge | 40 RE × (1000 mm / 10 RE) | 4000 mm = 4 m |
| Breite | 30 RE × (1000 mm / 10 RE) | 3000 mm = 3 m |
| Fläche | 40 RE × 30 RE × (1000 mm / 10 RE)² | 12000000 mm² = 12 m² |

Eine Fläche erfordert vier verschiedene Rechteckecken in Umlaufrichtung und den Startpunkt als fünften Punkt. Beide Richtungen sind zulässig. Offene, gekreuzte, entartete oder revisionsfremde Konturen liefern keine Fläche.

`SketchMeasure` liefert Rechenweg, Einheit und einen gekürzten Bruch aus zwei `BigInt`-Werten. Bei 1000 mm pro 3 RE entsprechen 2 RE exakt 2000/3 mm und eine Fläche von 2 × 5 RE exakt 10000000/9 mm². Jede abgeleitete Seitenlänge muss bereits vor der Division im Bereich 1 bis 999999 mm liegen. Bruchteile werden weder gerundet noch automatisch in manuelle Eingaben übernommen. Die Rechengenauigkeit sagt nichts über die Genauigkeit einer realen Messung aus.

## Prüfung und offene Abnahme

Mit der [festgelegten Toolchain](../operations/LOCAL-MOBILE.md) und gefülltem Cache in `apps/mobile` ausführen.

```sh
flutter --suppress-analytics pub get --offline --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/sketch_calibration_preview_test.dart test/sketch_calibration_test.dart test/rectangle_sketch_test.dart test/measurement_page_test.dart --reporter expanded
```

Die Tests prüfen unter anderem alle 6561 Folgen von vier Eckpunkten im 3 × 3-Raster mit anschließendem Rückweg zum Start. Genau 72 ergeben gültige Rechtecke.

Es gibt keinen Maßstab aus DPI, Bildschirmgröße oder Bildpunkten. Für echte Grundrisse bleiben sichere Formate und Größenlimits, unveränderliche autorisierte Planrevisionen, Prüfung auf Verzerrungen und Messabweichungen, sichtbare Bestätigung und Darstellung sowie Höhen- und Volumennachweis offen. Die revisionsfeste Übernahme freigegebener Positionen in Angebote und Rechnungen (L745) erfordert eigene Rechte- und Dublettenprüfungen. Keine Datei, Geräteanbindung, Speicherung oder Belegübernahme gehört zu diesem Test.
