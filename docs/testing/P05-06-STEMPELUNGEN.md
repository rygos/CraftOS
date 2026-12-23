# P05-06 und P06-03 · Stempelungen einer Schicht prüfen

[Issue #273](https://github.com/rygos/CraftOS/issues/273) · [M12, Zeilen 673 und 674](../project/feature-backlog/M12.json) · [M13, Zeilen 692 und 693](../project/feature-backlog/M13.json) · [Prüfkern](../../src/Modules/TimeTracking/Domain/StampedShift.cs) · [Tests](../../tests/unit/CraftOS.Host.Tests/StampedShiftTests.cs)

## Synthetischer Ablauf

`StampedShift` prüft im Arbeitsspeicher genau eine Schicht einer Person in einem Mandanten und einer Gesellschaft. Der Aufrufer liefert für jeden Versuch eine bereits geprüfte synthetische Verbindung und deren aktuelle Zuordnungen. Mobil braucht die Verbindung genau eine aktive Zuordnung ohne Kartenbezug. Beim stationären NFC-Beispiel muss eine interne Zuordnungsreferenz auf dem angegebenen Terminal eindeutig zur aktiven Person gehören. Ein zweiter Treffer, eine deaktivierte Verbindung oder eine unbekannte oder gesperrte Zuordnung beendet den Versuch mit einem Fehler.

| Berlin, 04.01.2027 | Quelle | Ereignis | Status danach |
| --- | --- | --- | --- |
| 08:00 | Mobil | Start | Arbeit |
| 09:30 | Mobil | Pause | Pause |
| 09:45 | Mobil | Fortsetzen | Arbeit |
| 10:15 | Stationäres NFC-Terminal | Ende | Abgeschlossen |

Das Ergebnis enthält eine Schicht mit **120 Minuten Arbeit und 15 Minuten Pause**. Bei einem Ende während der Pause bleibt der letzte Abschnitt eine Pause. Es entsteht kein zusätzlicher Arbeitsabschnitt. Vor dem Ende gibt es weder Schichtsumme noch abgeschlossene Schicht. Die [Intervallregeln](P05-06-INTERVALLE.md) gelten für alle Abschnitte. Das Ende gehört jeweils zum nächsten Abschnitt. Die Zeiten müssen in Eingabereihenfolge streng zunehmen. Maßgeblich sind UTC-Zeitpunkte mit 100 ns Auflösung, auch um Mitternacht und bei beiden Berliner Zeitumstellungen.

## Wiederholung und Grenzen

`Append` liefert einen neuen Stand. Der Aufrufer führt den jeweils letzten Stand derselben Schicht weiter. Nach erneuter Prüfung der Zuordnung liefert die identische Wiederholung denselben Stand zurück, auch nach dem Ende. Ein anderer UTC-Versatz für denselben Zeitpunkt ist zulässig. Bei gleicher Ereignisreferenz und abweichendem Zeitpunkt, Vorgang, Kanal, Verbindung oder Zuordnungsbezug gibt es einen Konflikt. Ein weiterer Start, ein Ende ohne Start oder rückläufige Zeiten verändern den bisherigen Stand ebenfalls nicht.

Die Ereignisse enthalten Quelle, Verbindung und UTC-Zeitpunkt. Der Kern verarbeitet keine Kartennummer und gibt die interne Zuordnungsreferenz weder im Ergebnis noch in Fehlermeldungen aus. Es gibt keine Standortfelder. Es erfolgt keine Speicherung oder automatische Erfassung. Bestehende wirksame oder bestätigte Zeiten bleiben unverändert. Für eine spätere Änderung einer gespeicherten Zeit gilt der bestehende [Korrekturweg](P05-09-ZEITKORREKTUREN.md).

**P05-06, P06-03 und die Geräteabnahme bleiben offen.** Die Verbindung und der Sperrstatus sind hier Testvorgaben. Der reale Betrieb erfordert authentifizierte Terminals, serverseitige Zuordnung und Sperrprüfung, Kartenausgabe und Ersatz, Hardwareauswahl, eine mobile Bedienung sowie Regeln für Offline-Dauer, Reihenfolge und dauerhafte Wiederholungen über Geräte und Schichten hinweg. Auch die Zuordnung zu Tätigkeiten und eine etwaige gesonderte Freigabe punktueller Standortnachweise stehen aus.

Nach dem Release-Build lässt sich der Kern direkt prüfen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.StampedShiftTests
```
