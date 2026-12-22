# P05-06 · Soll, Ist und Warnungen im synthetischen Regelprofil

[Issue #225](https://github.com/rygos/CraftOS/issues/225) · [M12, Zeilen 670–671 und 677–678](../project/feature-backlog/M12.json) · [Prüfkern](../../src/Modules/TimeTracking/Domain/WorkingTimeProjection.cs) · [Tests](../../tests/unit/CraftOS.Host.Tests/WorkingTimeProjectionTests.cs)

## Was wird verglichen?

`WorkingTimeProjection.Evaluate` erwartet die vollständigen Schichten einer Person in einer Gesellschaft für genau einen Profilzeitraum. Der Aufrufer gibt die Schichtgrenzen, Abschnitte und ein einziges gültiges Profil vor. Das Profil bestimmt das Soll für den gesamten Zeitraum, die Anrechnung je Zeitart sowie beide Warngrenzen. Alle Zahlen unten sind frei gewählte Testwerte.

Beispiel für den 4. Januar 2027 von 08:00 bis 14:00 UTC mit einer Schicht von 08:00 bis 11:00 UTC und einem Soll von 110 Minuten.

| Abschnitt (UTC) | Zeitart | Erfasst | Angerechnet |
| --- | --- | ---: | ---: |
| 08:05–08:35 | Fahrt | 30 min | 30 min |
| 08:35–08:50 | Pause | 15 min | 0 min |
| 09:00–10:30 | Arbeit | 90 min | 90 min |

Die Schicht enthält 45 Minuten Lücken (5 + 10 + 30). Es bleiben 120 Minuten anrechenbares Ist und damit 10 Minuten über Soll. Zählt das Profil stattdessen Arbeit und Pause, ergeben sich 105 Minuten, eine Differenz von −5 Minuten und null Überstunden. Die erfassten Zeiten bleiben gleich. Nur der positive Teil der Differenz `Ist − Soll` zählt hier rechnerisch als Überstunden.

## Grenzen und Warnungen

- Maßgeblich sind die angegebenen Zeitpunkte mit UTC-Versatz. Alle Zeiträume sind halboffen `[Beginn, Ende)`. Die Rechnung verwendet auch über Mitternacht ganze 100-ns-Ticks ohne Rundung oder Aufteilung nach Ortsdatum. In Berlin dauert 02:30 +02:00 bis 02:30 +01:00 am 31.10.2027 genau eine Stunde.
- **Höchstzeit** gilt für die Summe der anrechenbaren Abschnitte je vorgegebener Schicht. Erst oberhalb der Grenze entsteht eine Warnung für diese Schicht. Bei einer Höchstzeit von 120 Minuten bleibt das erste Beispiel trotz der positiven Differenz ohne Warnung.
- **Mindestruhezeit** gilt vom Ende einer Schicht bis zum Beginn der chronologisch nächsten. Nur eine kürzere Dauer erzeugt eine Warnung für diesen Zwischenraum. Direkt angrenzende Schichten sind zulässig und ergeben null Ruhezeit. Pausen und Lücken innerhalb der Schicht tragen dazu nichts bei.
- Jede Warnung nennt Art, UTC-Grenzen, Messwert und Grenzwert. Zwei Schichten von je zwei Stunden plus einem Tick mit nur einer Stunde minus einem Tick Abstand ergeben bei zwei Stunden Höchstzeit und einer Stunde Mindestruhezeit drei Warnungen in zeitlicher Reihenfolge.
- Das Profil muss einen positiven Zeitraum, ein Soll zwischen null und der Dauer dieses Zeitraums, mindestens eine anrechenbare Zeitart und zwei positive Warngrenzen vorgeben. Bei fehlendem oder ungültigem Profil bricht die Berechnung ab. Dasselbe gilt für leere Eingaben, nicht vollständig abgedeckte oder überlappende Schichten, Auftragszeiten und Fehler der [Intervallprüfung](P05-06-INTERVALLE.md), etwa negative Dauer oder eine Pause außerhalb der Schicht. Es gibt kein Teilergebnis.

## Nachweis und offene Entscheidungen

Nach dem Release-Build lässt sich der fachliche Einstieg direkt prüfen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.WorkingTimeProjectionTests
```

Die zehn Testfälle prüfen auch die Berliner Frühjahrsumstellung, Mitternacht, exakte Profilgrenzen und Abweichungen um einen Tick. Die Vollständigkeit der gelieferten Schichten, fehlende Nachbarschichten außerhalb des Zeitraums und Modellwechsel beurteilt der Kern nicht.

**P05-06 bleibt offen.** Es gibt keine gesetzlichen Vorgaben im Code und keine fachliche oder rechtliche Freigabe. Reale Modellpflege, Zuordnung, Berechtigungen, Protokollierung und Bearbeitung der Warnungen sowie die Anbindung an Erfassung und Oberfläche folgen separat. Der Prüfkern verändert keine Aufzeichnung und gibt keine Zeiten frei.
