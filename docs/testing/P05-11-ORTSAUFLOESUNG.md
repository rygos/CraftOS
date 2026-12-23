# P05-11 · Ortsauflösung und gerichtete Fahrzeiten im lokalen Test

[Issue #277](https://github.com/rygos/CraftOS/issues/277) · [REQ-M10-L599](../project/feature-backlog/M10.json#L54-L62) · [Interner Vertrag](../../src/Modules/Scheduling/Infrastructure/PlaceRouting.cs) · [Synthetische Tests](../../tests/unit/CraftOS.Host.Tests/PlaceRoutingTests.cs)

**P05-11 und L599 bleiben offen.** Nur der Test stellt die beiden lokalen Quellen bereit. Die [manuelle Routenvorschau](P05-11-ROUTENVORSCHAU.md) bleibt unverändert. Der Prüflauf benötigt weder Netzwerk noch Datenbank, Adressen oder Standortdaten. Er löst keine Buchung aus.

## Prüfen

Nach dem [Release-Build](../operations/LOCAL-BACKEND.md) im Repository-Stamm ausführen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.PlaceRoutingTests
```

1. Der Test gibt für einen Mandanten, eine Gesellschaft und einen Planungsvorgang die Paare aus Einsatzkennung und Ortsreferenz ausdrücklich frei. Auftrag, Freigabe und beide Quellen müssen zum selben Bereich gehören. Vor der ersten Anfrage wird die Freigabe aller angeforderten Einsätze geprüft.
2. Die Ortsquelle erhält jeweils nur eine benötigte Ortsreferenz. Genau ein Treffer muss dieselbe Referenz und denselben Bereich bestätigen. Der Test verlangt je Einsatz eine eigene Referenz und eine eindeutige Ortskennung der Quelle. Zusammenfallende Orte mit mehreren Einsätzen bedürfen einer späteren fachlichen Regel.
3. Die Fahrzeitmatrix erhält nur die drei aufgelösten Kennungen. Ein vierter freigegebener, ungenutzter Einsatz bleibt außen vor. Zeitfenster und Einsatzdauer bleiben lokal. Die Antwort wird vor der [Matrixprüfung](../../src/Modules/Scheduling/Infrastructure/MatrixRouting.cs) auf die ursprünglichen Einsatzkennungen zurückgeführt. Bei Gleichstand entscheidet deren Reihenfolge wie bisher.
4. [RouteSequence](../../src/Modules/Scheduling/Infrastructure/RouteSequence.cs) minimiert die reine Fahrzeit zwischen zwei bis sechs Einsätzen. Jede Richtung hat einen eigenen Wert. Wartezeit ist zulässig. Anfahrt zum ersten Stopp und Rückfahrt entfallen.

## Erwartete Ergebnisse

Der Test verwendet die [sechs gerichteten Fahrzeiten des Beispiels](P05-11-ROUTENVORSCHAU.md#synthetischer-planungstag) vom 17.04.2031 in Berlin. Jeder Einsatz dauert 15 Minuten. Alle Besuchszeiten werden als UTC-Zeitpunkte geprüft. Die Tabelle zeigt Berliner Ortszeit.

| Zeitfenster | Besuche | Fahrt | Warten |
| --- | --- | ---: | ---: |
| A 08:00–08:30, B und C 08:30–09:45 | A 08:00–08:15, C 08:30–08:45, B 08:55–09:10 | 15 min | 10 min |
| B muss um 09:00 beendet sein | A 08:00–08:15, B 08:45–09:00, C 09:20–09:35 | 50 min | 0 min |

Ein weiterer Test prüft, dass schon ein Tick von 100 ns die günstigere Reihenfolge bestimmen kann.

| Fall | Ergebnis |
| --- | --- |
| Kein Treffer oder fehlende Kante | `Missing`, kein Plan |
| Mehrdeutige, widersprüchliche oder fremde Zuordnung | `Invalid`, kein Plan |
| Geschätzte Kante, auch in ungenutzter Richtung | `Estimated`, kein Plan |
| Zeitüberschreitung oder ausgefallene Quelle | `Unavailable`, kein Rückgriff auf ältere Ergebnisse |
| Widerruf oder Abbruch, auch während einer Anfrage | `Aborted`, verspätete Antwort verwerfen |
| A → C ausdrücklich unerreichbar | `Complete`, A → B → C in 50 Fahrminuten |
| Alle Kanten ab A ausdrücklich unerreichbar | `Complete` ohne Plan, da keine Reihenfolge die Zeitfenster einhält |

## Entscheidungen vor einem Echtbetrieb

Offen sind Anbieter und Lizenz einschließlich Zwischenspeicherung, zulässige Adressfelder, Zweck, Empfänger, Übermittlungsort und Löschfristen. Freigabe, Identität der Quellen, Isolation pro Planung und Widerruf müssen im Betrieb durchgesetzt werden. Verkehrsmittel, Verkehrsstand, Aktualität und die Behandlung gemeinsamer Ziele sind festzulegen. Zeitlimits, Kontingente, Kosten, Betriebsüberwachung und der Ausfallnachweis mit einer freigegebenen realen Quelle brauchen eine eigene Abnahme. Eine Mitarbeiterortung ist keine Voraussetzung.
