# P06-15 · Längenwerte vor der Übernahme prüfen

[Issue #452](https://github.com/rygos/CraftOS/issues/452) · [M14, Zeilen 742 und 744](../requirements/MASTER-PROMPT.md#L742-L744) · [Abnahmekriterien](../project/feature-backlog/M14.json)

Die [Flutter-Vorschau](../../apps/mobile/lib/measurement/synthetic_reading_preview.dart) nutzt das [interne Dart-Modell](../../apps/mobile/lib/measurement/synthetic_reading.dart) und ist nur im [Widgettest](../../apps/mobile/test/synthetic_reading_preview_test.dart) eingebunden. Das [manuelle Aufmaß](P06-14-AUFMASS.md) bleibt unabhängig nutzbar.

## Demo im Widgettest

- **Simulation · Bluetooth-Laser** wählen. Die Vorschau zeigt **1 m** und den Originalwert **1.000 m**. Erst **Im Testentwurf bestätigen** übernimmt die Länge. LiDAR und AR liefern feste Testwerte in cm und mm. Der Hinweis auf die Simulation bleibt auch nach der Bestätigung sichtbar.
- Vor der Bestätigung **Abbrechen** oder **Zweite Antwort mit anderer Schreibweise** wählen. Beim Laser widerspricht die zweite Schreibweise `1,000 m` der ersten `1.000 m`, obwohl beide 1000 mm darstellen. Beide Aktionen verwerfen die Vorschau. Eine alte Bestätigung wirkt auch bei erneuter Auswahl desselben Beispiels nicht.
- **Testfreigabe entziehen** beendet die Simulation für diese Widgetinstanz. Für einen manuellen Test eine eigene Länge in Metern eingeben, **Eingabe prüfen** und anschließend gesondert bestätigen. Kein Beispielwert wird in das Eingabefeld übertragen.

Zum Prüfen mit der Tastatur mit Tab zur Quelle wechseln und mit Eingabe auswählen. Über **Abbrechen** weiter zu **Im Testentwurf bestätigen** wechseln und mit der Leertaste bestätigen. Die Vorschau nimmt während des Flutter-Doppeltippintervalls keine Berührung an. Der Test tippt zweimal im Abstand von 80 ms auf dieselbe Stelle und prüft anschließend die gesonderte Bestätigung.

Die Testfreigabe ist eine lokale Vorgabe für die Beispiele. Es gibt keinen Gerätezugriff, keine Produktnavigation und keine Weitergabe an den Aufmaßrechner. Mit der Widgetinstanz endet der Testentwurf.

## Ablauf im Test

1. Einen leeren `LengthDraft` für **eine** Länge anlegen. `beginSimulation` benötigt eine benannte simulierte Quelle und eine ausdrücklich gesetzte Testfreigabe. Der zurückgegebene Versuch ordnet die Antwort genau diesem Entwurf zu. Ohne Antwort bleibt die Vorschau leer.
2. Nur `receive` mit dem aktuellen Versuch, `SimulatedResult.value`, Zahl und Einheit kann eine simulierte Vorschau liefern. Beispiel für die Anzeige im Feld `label` ist **Simulation · Bluetooth-Laser · 1 m**. Die ursprüngliche Eingabe `1.000`, die Einheit m und der exakte Wert von 1000 mm bleiben erhalten. Für LiDAR und AR bleibt der Zusatz **Simulation** ebenfalls erhalten.
3. Erst `confirm` mit genau dieser Vorschau und erneut positiver Testfreigabe übernimmt sie einmalig in den Arbeitsspeicher. `discard` verwirft eine offene Vorschau. Bestätigte Längen bleiben unverändert. Eine weitere Länge braucht einen neuen Entwurf.
4. Bei Abbruch, fehlender Antwort am Ende des Versuchs oder Widerruf den Versuch über `receive` mit dem jeweiligen Fehlerstatus oder `null` beenden. Das verwirft auch eine offene Vorschau. Späte Antworten bleiben wirkungslos. Für eine manuelle Alternative explizit `proposeManual` mit eigener Eingabe wählen und die Vorschau **Manuelle Eingabe** bestätigen.

Die [Rechenregeln des manuellen Aufmaßes](P06-14-AUFMASS.md#rechenregeln) gelten unverändert. `LengthUnit.parse` prüft den Bereich 1 bis 999999 mm mit `BigInt`. Die Anzeige verwendet die ursprüngliche Einheit und ein Dezimalkomma. Eine identische Antwort zum selben Versuch erzeugt keine zweite Vorschau. Andere Zeichenfolgen oder Einheiten im selben Versuch machen die Zuordnung unsicher und verwerfen die Vorschau, auch bei gleichem Zahlenwert in Millimetern. Die Identitätsprüfung gilt innerhalb des laufenden Entwurfs. Es gibt keine Speicherung oder Wiedererkennung über Neustarts hinweg.

## Nachweis und Grenzen

Mit der [festgelegten Flutter-Toolchain](../operations/LOCAL-MOBILE.md) in `apps/mobile` und gefülltem Paketcache ausführen.

```sh
flutter --suppress-analytics pub get --offline --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/synthetic_reading_preview_test.dart test/synthetic_reading_test.dart test/rectangle_sketch_test.dart test/measurement_page_test.dart --reporter expanded
```

Die Simulation belegt keine physische Messung oder Genauigkeit. Vor echter Anbindung sind je Plattform und Gerät Modell, Protokoll, Kopplung, Herkunftsnachweis, Rechte und Widerruf sowie Kalibrierung und zulässige Abweichungen festzulegen und freizugeben. Anschließend sind die echte Messung, eine sichtbare Bestätigung mit Herkunft, Verbindungsabbruch und manueller Ausweichweg auf den unterstützten Geräten zu prüfen. Projekt-, Auftrags- und Belegübernahme liegen außerhalb dieses Modells. P06-15 und [#267](https://github.com/rygos/CraftOS/issues/267) bleiben offen.
