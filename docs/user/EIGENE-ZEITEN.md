# Eigene Zeiten erfassen

Öffnen Sie im richtigen Betrieb **Personal & Planung → Eigene Zeiten**. Bei mehreren Gesellschaften wählen Sie die passende Gesellschaft. CraftOS verwendet Ihre aktive Verknüpfung im [Personalverzeichnis](MITARBEITENDE.md). Sie wählen keine Person aus.

## Im Testlabor ausprobieren

Melden Sie sich mit dem [lokalen Testzugang](../operations/TESTLABOR.md) an. Wählen Sie **Nordhafen · Einsatzplanung → Personal & Planung → Eigene Zeiten**. Ihr Testkonto ist bereits mit **Alex Beispiel (NH-217)** verknüpft.

1. Öffnen Sie die Aufzeichnung vom **15.01.2026, 07:30 bis 12:00 Uhr**. Die vier Abschnitte stehen in der Tabelle unten.
2. Wählen Sie **Zur Übersicht → Zeit erfassen** und als Zeitart **Arbeit**. Stellen Sie für Beginn und Ende den **15.01.2026** ein. Tragen Sie **12:00** bis **12:30** in Berliner Ortszeit ein.
3. Wählen Sie **Zeit speichern**. Die Bestätigung zeigt 30 Min. Arbeit. Unter **Zur Übersicht** stehen nun zwei Aufzeichnungen. Beim nächsten Laborstart bleibt nur das neu angelegte Ausgangsbeispiel.

## Arbeit, Fahrt und Pause

1. Wählen Sie **Zeit erfassen** und die **Zeitart**. Tragen Sie Beginn und Ende in Berliner Ortszeit ein. Das Datum am Ende darf ein anderer Tag sein.
2. Mit **Abschnitt hinzufügen** übernehmen Sie das letzte Ende als neuen Beginn. Wählen Sie die passende Zeitart für den neuen Abschnitt.
3. Prüfen Sie die Angaben vor **Zeit speichern**. Die Bestätigung zeigt die einzelnen Abschnitte und je eine Summe für Arbeit, Fahrt und Pause. Eine nachträgliche Änderung oder Löschung ist hier nicht möglich.
4. **Zur Übersicht** zeigt die neuesten Aufzeichnungen zuerst. Öffnen Sie einen Eintrag, um die Details auch nach einer neuen Anmeldung wiederzusehen. Mit **Ältere Aufzeichnungen** blättern Sie weiter, mit **Neueste laden** kehren Sie zur ersten Seite zurück.

Beispiel für einen Arbeitstag

| Zeitart | Beginn | Ende | Dauer |
| --- | --- | --- | --- |
| Fahrt | 07:30 | 08:00 | 30 Min. |
| Arbeit | 08:00 | 10:00 | 2 Std. |
| Pause | 10:00 | 10:15 | 15 Min. |
| Arbeit | 10:30 | 12:00 | 1 Std. 30 Min. |

Die Summe für Arbeit beträgt 3 Std. 30 Min. Die Lücke von 10:15 bis 10:30 zählt zu keiner Zeitart. Die Aufzeichnung belegt den gesamten Zeitraum von 07:30 bis 12:00. Eine weitere Aufzeichnung kann um 12:00 beginnen. Bei einer Überschneidung bleibt der gespeicherte Stand erhalten.

## Über Mitternacht und bei der Zeitumstellung

- Bei 23:30 bis 00:30 setzen Sie das Enddatum auf den Folgetag. Die Uhrzeit kann auch Sekunden und bis zu sieben Nachkommastellen enthalten.
- Am 31.10.2027 kommt 02:30 in Berlin zweimal vor. Wählen Sie bei **Beginn** das erste Vorkommen mit UTC+02:00 und bei **Ende** das zweite mit UTC+01:00, um genau eine Stunde zu erfassen.
- Am 28.03.2027 gibt es 02:30 in Berlin nicht. Prüfen Sie die richtige Uhrzeit. Von 01:30 bis 03:30 vergeht an diesem Tag eine Stunde. Die Zeitzone des Geräts ändert diese Angaben nicht.

## Wenn etwas fehlt

Fehlt der Menüpunkt oder **Zeit erfassen**, lassen Sie die [Rechte](RECHTE.md#eigene-zeiten) prüfen. Auch der Eigentümer benötigt Gesellschaftszugriff und genau eine aktive Verknüpfung zwischen Mitgliedschaft und Person in dieser Gesellschaft.

Fehlt nach dem Speichern die Antwort, senden Sie die Angaben im selben Formular unverändert erneut. Nach einem Seitenwechsel prüfen Sie zuerst die Übersicht. Die Einträge zeigen die erfassten Zeiten ohne Lohnberechnung, Genehmigung oder Zuordnung zu einem Auftrag.
