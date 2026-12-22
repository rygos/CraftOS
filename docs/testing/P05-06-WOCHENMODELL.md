# P05-06 · Wochenmodell und Tagesauswertung

[Teil von #245](https://github.com/rygos/CraftOS/issues/245) · [M12, Zeilen 670–671 und 677–678](../project/feature-backlog/M12.json) · [Vorhandener Regelkern](P05-06-ZEITREGELN.md)

## Was der Kern prüft

Die [HR-Regeln](../../src/Modules/HumanResources/Infrastructure/WorkModelRules.cs) verlangen für Montag bis Sonntag je einen Sollwert in ganzen Minuten von 0 bis 1.440. Null ist ein ausdrückliches Soll. Für Arbeit, Fahrt und Pause ist jeweils eine Entscheidung zur Anrechnung erforderlich. Mindestens eine Zeitart muss zählen. Höchstzeit je Schicht und Mindestruhe werden in positiven ganzen Minuten angegeben. Es gibt keine voreingestellten Grenzwerte.

Eine Zuordnung gilt ab dem angegebenen Berliner Datum bis ausschließlich zum Enddatum. Ohne Enddatum bleibt sie offen. Eine zweite Zuordnung darf genau an der Grenze anschließen. Die [Auswahl](../../src/Modules/HumanResources/Infrastructure/WorkModelSelection.cs) ermittelt je Mandant, Gesellschaft, Person und Zuordnungs-ID zuerst die letzte Revision. Erst danach prüft sie Widerruf und Zeitraum. Die gespeicherte Profil-ID **und Revision** bestimmen die Regeln. Eine neue Profilrevision ändert bisherige Zuordnungen nicht. Das Beispiel wechselt am 11. Januar ausdrücklich von Revision 1 mit 110 Minuten Montagssoll zu Revision 2 mit 60 Minuten. Am 4. Januar bleiben es 110 Minuten.

Die [Tagesauswertung](../../src/Modules/TimeTracking/Domain/WorkingTimeDay.cs) erwartet alle den Berichtstag schneidenden wirksamen Schichten einer Person aus einer Gesellschaft. Beide Tagesgrenzen werden einzeln in Europe/Berlin bestimmt. Ist-Zeiten und Lücken innerhalb der Schichten werden an diesen Grenzen geteilt. Gemessen werden absolute Zeitspannen in 100-ns-Ticks ohne Rundung. Auftragszuordnungen erhöhen die Arbeitszeit nicht.

Das gewählte Soll gehört zum Wochentag des Berichts. Ohne eindeutiges Modell, bei einem am kurzen Zeitumstellungstag unerreichbaren Soll oder ohne Aktivität bleibt der Saldo offen. Eine tatsächlich erfasste, nicht angerechnete Pause ergibt dagegen ein belegtes Ist von null. Die Differenz ist anrechenbares Ist abzüglich Soll. Nur ihr positiver Anteil zählt als rechnerische Überstunden.

## Synthetische Prüffälle

Am 04.01.2027 enthält die Schicht 08:00–11:00 UTC 90 Minuten Arbeit, 30 Minuten Fahrt, 15 Minuten Pause und 45 Minuten Lücken. **Die Anrechnung bestimmt zugleich den Vergleich mit der Höchstzeit der ganzen Schicht.** Soll und Höchstzeit betragen jeweils 110 Minuten.

| Angerechnet | Ist | Differenz | Überstunden | Höchstzeitwarnung |
| --- | ---: | ---: | ---: | --- |
| Arbeit und Fahrt | 120 min | +10 min | 10 min | einmal |
| Arbeit und Pause | 105 min | −5 min | 0 min | keine |

- Eine Nachtschicht mit 110 Minuten vor und einem Tick nach Mitternacht liefert zwei Tagesanteile. Die Warnung bezieht sich in beiden Tagesansichten auf dieselbe ganze Schicht. Die Tagesgrenze erzeugt keine zweite Schicht und keine Ruhezeit.
- Unterschiedliche Regeln, eine Lücke oder eine mehrdeutige Zuordnung innerhalb der Schicht lassen die Schichtprüfung offen. Ein reiner Wechsel des Sollwerts beeinflusst die Warnungen nicht.
- Ruhe zählt zwischen tatsächlichem Ende und nächstem Beginn. Berühren sich zwei Schichten, ist die Ruhe null. Ohne bekanntes Vorgängerende ist die erste Ruhezeit ungeprüft.
- Der 05.01.2027 beginnt am 04.01. um 23:00 UTC. Vom Ende der früheren Schicht um 22:00 UTC bis 06:00 UTC sind es acht Stunden. Bei zehn geforderten Stunden entsteht genau eine Warnung. Um 08:00 UTC ist die Grenze erreicht. Ein um einen Tick später korrigiertes Vorgängerende unterschreitet sie wieder. Die frühere Arbeit fließt in keinen dieser Tageswerte ein.
- Am 28.03. und 31.10.2027 dauern die Berliner Tage 23 bzw. 25 Stunden. Die Stunde zwischen 00:30 und 01:30 UTC zählt an beiden Tagen genau 60 Minuten.

## Nachweis und Grenzen

Nach dem Release-Build laufen [Profiltests](../../tests/unit/CraftOS.Host.Tests/WorkModelTests.cs), [Tagesfälle](../../tests/unit/CraftOS.Host.Tests/WorkingTimeDayTests.cs) und der [bisherige Regelkern](../../tests/unit/CraftOS.Host.Tests/WorkingTimeProjectionTests.cs) gemeinsam.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll \
  -class CraftOS.Host.Tests.WorkModelTests \
  -class CraftOS.Host.Tests.WorkingTimeDayTests \
  -class CraftOS.Host.Tests.WorkingTimeProjectionTests
```

Dieser Teil prüft die fachliche Berechnung und die Auswahl im Speicher. Die Anbindung an gespeicherte wirksame Schichten, autorisierte HR-Pflege und eigene Auswertung, PostgreSQL-Migration, Wiederherstellung und Browserabnahme folgen getrennt. #245 und P05-06 bleiben offen. Es gibt keine fachliche oder rechtliche Freigabe, keine Zeitkontobuchung und keine Änderung tatsächlicher Monatswerte.
