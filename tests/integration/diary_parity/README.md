# P06-13 · Berliner Tagesgrenzen zwischen C# und Dart

Lokale, synthetische Prüfung zu [#422](https://github.com/rygos/CraftOS/issues/422) auf dem [geprüften Vorschau-Stand](https://github.com/rygos/CraftOS/commit/1bb1d31beb547319498832e1f8c4c124d3996043). Der Vergleich prüft die Konsistenz mit dem eingefrorenen Regelstand. Die Vorschau ist keine Quelle für künftige Zeitzonenregeln, reale Tagesgrenzen oder Zugriffsrechte.

## Ausführen

Im Repository-Stamm einer bestehenden Linux-Buildumgebung mit Python 3, .NET SDK 10.0.405 im Suchpfad und bereits verfügbarem Flutter 3.50.3 mit Dart 3.14.3 ausführen. `FLUTTER_ROOT` bezeichnet das SDK-Verzeichnis mit `bin/cache`. Auf dem Anwendergerät ist keine Installation vorgesehen.

```sh
python3 -B tests/integration/diary_parity/run.py
```

Der Lauf liest `tzdata.zi` und `Europe/Berlin` aus `TZDIR` oder standardmäßig aus `/usr/share/zoneinfo`. Erwartet werden **tzdata 2026c** und die geprüfte TZif-Datei mit SHA-256 `5ee475f71a0fc1a32faeb849f8c39c6e7aa66d6d41ec742b97b3a7436b3b0701`. Auch eine anders kompilierte Datei derselben Version stoppt die Prüfung. Bei Änderungen sind Regelstand, Tagesgrenzen und Gegenproben unabhängig zu prüfen. Keine automatische Übernahme neuer Sollwerte.

1. Der Starter kopiert den geprüften Berliner Zoneninhalt sowie die paketfreien Projekte FieldService und CRM.Contracts mit Sperrdateien in ein privates temporäres Verzeichnis. Nur die Kopie erhält den Einstieg `Export.cs`. Der gesperrte Restore benutzt eine leere lokale Paketquelle. Der Release-Build ruft über diesen Einstieg die interne Methode [DiaryDayScope.TryBerlinWindow](../../../src/Modules/FieldService/Application/ConstructionDiary.cs) für jeden Tag vom 01.01.2000 bis 31.12.2199 auf. Die benachbarten Tage außerhalb der Spanne müssen abgelehnt werden.
2. Eine temporäre Datei enthält je Zeile Datum, UTC-Beginn und UTC-Ende, getrennt durch `|`, mit sieben Nachkommastellen und LF. Das Dart-SDK von Flutter liest die Datei und prüft die echte [Vorschaudomäne](../../../apps/mobile/lib/diary/diary_preview.dart) direkt. Beginn und Ende werden einzeln und gemeinsam zwischen +01 und +02 vertauscht. Die erste und letzte 100-ns-Einheit, der ganze Tag, leere und rückwärts laufende Intervalle sowie Übertritte um einen Tick prüfen die halboffene Grenze. Beide Mitternachtsgrenzen werden einzeln um einen Tick nach innen versetzt und müssen dann als Tagesgrenze scheitern.
3. Der Lauf endet nur bei Übereinstimmung mit `PASS`. Erwartet werden 73 049 Tagespaare, darunter je 200 kurze und lange Tage, 219 147 falsche Versatzpaare, 146 098 falsche Tickgrenzen und 584 392 Intervallprüfungen. Die Vektordatei hat SHA-256 `755834b5bda64ff24478f2c087949650c0a9bbfa481ebabe0828209d4785e6e2`. Bei Fehlern geben die Prüfungen den betroffenen Tag oder die abweichende Eingabe aus. Temporäre Daten und Buildausgaben werden beim regulären Ende und bei Ausnahmen entfernt.

Der Vergleich läuft direkt mit den beiden Domänen. Die [C#-Einzeltests](../../../docs/testing/P06-13-BAUTAGEBUCH-KERN.md) und [Flutter-Formulartests](../../../docs/testing/P06-13-MOBILE-BAUTAGEBUCH-VORSCHAU.md) bleiben separate Prüfungen. Kein Host, Gerät, Wetterdienst oder Auftragszugriff wird gestartet.
