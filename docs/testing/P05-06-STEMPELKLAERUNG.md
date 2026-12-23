# P05-06 · Zeitstempel in Eingangsreihenfolge klären

[Teilaufgabe #297](https://github.com/rygos/CraftOS/issues/297) · [P06-03](../project/P06-MEILENSTEIN.md)

Der bisherige chronologische Stempelkern aus #275 bleibt unverändert. Die neue
interne Fachprobe `PendingStampedShift` nimmt einzelne, bereits geprüfte
Ereignisse unabhängig von ihrer Ankunftsreihenfolge an. Sie speichert im
unveränderlichen Modell maximal 1024 Ereignisse, aber noch keine Zeitintervalle.
Ein NFC-Ende allein ist kein Beginn und keine Arbeitszeit. Eine unbekannte
Grenze wird bei der Prüfung einer neuen Monatsfreigabe nicht als Null gewertet.
Endet der Vorgang genau an Berliner Mitternacht, gehört die Endgrenze nicht
mehr zum folgenden Monat. Bei widersprüchlichen Grenzen ist keine sichere
Abgrenzung möglich.

Erst ein ausdrücklich vollständiger, zeitlich geordneter Ereignisnachweis
(alle Ereigniskennungen, keine fehlenden, doppelten oder fremden Kennungen)
darf die vorhandene Zustandsmaschine auswerten. Der Aufrufer muss die
Vollständigkeit dieses Nachweises vertrauenswürdig feststellen. Ein bloß vom
Client behaupteter Nachweis der Start- und Endkennung reicht nicht. Die
Kandidatenprüfung ist kein Schreibvorgang. Ein mit der Schicht
überschneidender, bereits freigegebener Berliner Monat sperrt den Kandidaten.
Auch nach der Auflösung bleibt der Vorgang im Modell ausstehend; erst die
spätere dauerhafte Übernahme darf den Monat entsperren.

Der Aufrufer muss den vertrauenswürdigen Mandanten-, Gesellschafts-, Personen-
und Niederlassungsbezug vor jedem Eingang prüfen, die aktive Geräte-/Karten-
Zuordnung zu genau diesem Bezug feststellen und die Monatsprüfung unter
derselben Sperre wie die spätere Buchung wiederholen. Die Fachprobe kontrolliert
den übergebenen Bezug sowie die aktive eindeutige Verbindung aus #275; sie
ist keine Geräteauthentifizierung. Eine bereits autorisiert aufgenommene
Stempelung ist ein historischer Nachweis; Wiederholungen prüfen die
aktuellen Zuordnungen erneut. Der Rückzug eines eigenen ausstehenden Vorgangs
im Fachmodell bewahrt die Ereignisse und liefert keine Zeitintervalle. Die
verbindliche Rückzugsberechtigung und Aufbewahrung sind noch im Server zu
implementieren. Keine Rohkartenkennung, kein GPS, keine Standortaufzeichnung.

## Reproduzierbare synthetische Fachtests

- Stationäres Ende kommt zuerst, genau am 1. Januar 2027 um 00:00 Uhr
  in Berlin. Der vorherige Monat bleibt ungeklärt, der Januar erhält keine
  Minuten. Der mobile Beginn kommt verspätet, anschließend Fortsetzen und
  Pause. Erst der vollständige geordnete Nachweis ergibt genau 120 Minuten
  Arbeit und 15 Minuten Pause im Dezember, nicht 135 Minuten Arbeit.
- Ein Arbeitstick vor und ein Pausentick nach Mitternacht bleiben in zwei
  Monaten getrennt. Überlappung mit einem freigegebenen Monat verweigert die
  Auswertung; es wird kein Altstand verändert.
- Wiederholung mit identischem Inhalt erzeugt kein zweites Ereignis; ein
  abweichender Inhalt, eine widerrufene oder mehrdeutige Zuordnung, ein
  falscher Personalbezug sowie eine fremde Niederlassung werden abgewiesen.
- Rückzug, widersprüchliche Ereignisse, fehlende Nachweise und unvollständige
  Grenzen erzeugen keine gültige Schicht.

Nach dem regulären Release-Build im Repository-Stamm:

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.PendingStampedShiftTests -class CraftOS.Host.Tests.StampedShiftTests
```

Offen bleiben insbesondere persistente Klärung und Quittierung, SQL-Sperren
und Monatsintegration, sichere mobile Übertragung, Terminalkonto, Kartenregister,
eingeschränkte NFC-Schnittstelle, tatsächliches USB-Lesegerät und Betrieb,
optionaler ausdrücklich freigegebener Standortnachweis sowie HTTP-, Browser-,
Wiederanlauf- und Geräteabnahme. Diese Fachprobe ist weder eine abgeschlossene
NFC-Funktion noch eine technische Gesamtfreigabe für P05-06, P06-03 oder #297.
