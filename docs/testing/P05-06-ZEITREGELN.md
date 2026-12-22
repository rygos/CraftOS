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

## Ruhe vor der ersten Schicht · [#246](https://github.com/rygos/CraftOS/issues/246)

`Evaluate(profile, shifts, priorShiftEnd)` berücksichtigt für die erste Schicht das bekannte Ende der unmittelbar vorherigen Schicht derselben Person und Gesellschaft. Maßgeblich ist die Mindestruhe des Profils der **späteren** Schicht. Nur der Endzeitpunkt geht in die Prüfung ein. Arbeit, Fahrt, Pause, Lücken und Soll des früheren Zeitraums bleiben vollständig außerhalb des Berichts.

Ohne Vorgänger (`Evaluate(profile, shifts)` oder `priorShiftEnd: null`) entfällt die erste Ruheprüfung. Eine fehlende Warnung bestätigt dann keine ausreichende Ruhe. Für alle weiteren Schichten gilt jeweils das Ende der vorherigen Schicht im Bericht.

Der Vorgänger darf spätestens zum Profilbeginn enden. Ein späteres Ende würde Zeit im Bericht auslassen. Ein solches Ende, `DateTimeOffset.MinValue` (kein früherer Schichtbeginn möglich) oder eine leere Schichtliste führen wie andere unplausible Eingaben zu einem Argumentfehler ohne Teilergebnis. Beginnt die erste Schicht genau beim Ende des Vorgängers am Profilbeginn, beträgt die Ruhe null.

Der 05.01.2027 beginnt in Berlin am 04.01. um 23:00 UTC. Die frühere Schicht lief am 04.01. von 20:00 bis 22:00 UTC. Das neue synthetische Profil verlangt zehn Stunden Ruhe und hat zwei Stunden Soll.

| Neue Schicht am 05.01. (UTC) | Ruhe | Warnungen | Arbeit im Bericht |
| --- | ---: | ---: | ---: |
| 06:00–08:00 | 8 h | 1 | 120 min |
| 08:00–10:00 | 10 h | 0 | 120 min |

Bei korrigiertem Ende liefert der Aufrufer den aktuellen Zeitpunkt erneut. Für den Beginn um 08:00 UTC löst ein um einen Tick späteres Vorgängerende die Warnung aus. Beim ursprünglichen oder um einen Tick früheren Ende bleibt sie aus.

## Nachweis und offene Entscheidungen

Nach dem Release-Build lässt sich der fachliche Einstieg direkt prüfen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.WorkingTimeProjectionTests
```

Die Testfälle prüfen auch beide Berliner Zeitumstellungen. Von 01:30 +01:00 bis 03:30 +02:00 im Frühjahr und zwischen den beiden 02:30 im Herbst verstreicht jeweils eine Stunde. Für eine Stunde Mindestruhe entsteht keine Warnung, für eine Stunde plus einen Tick genau eine mit denselben UTC-Grenzen wie bei zwei Schichten im selben Profil. Der Aufrufer muss die Vollständigkeit der Schichten, die Herkunft des Vorgängerendes und die Profilwahl sicherstellen.

**P05-06 bleibt offen.** Es gibt keine gesetzlichen Vorgaben im Code und keine fachliche oder rechtliche Freigabe. Reale Modellpflege, Zuordnung, Berechtigungen, Protokollierung und Bearbeitung der Warnungen sowie die Anbindung an Erfassung und Oberfläche folgen separat. Der Prüfkern verändert keine Aufzeichnung und gibt keine Zeiten frei.
