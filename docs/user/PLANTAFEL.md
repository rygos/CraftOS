# Plantafel

Unter **Personal & Planung → Plantafel** öffnen Sie die aktuelle Woche einer Gesellschaft. Oben wechseln Sie zwischen **Tag**, **Woche** und **Monat**. **Heute** springt zurück. Das Feld **Datum** übernimmt den neuen Tag mit **Anzeigen**. In der Monatsansicht öffnen Sie einen einzelnen Tag über das beschriftete Datum.

## Zuständigkeit

Die lokale Disposition sieht innerhalb der freigegebenen Gesellschaft die eigene Niederlassung aus der aktiven Personalzuordnung. In der Rechteverwaltung kann die zentrale Disposition für alle Niederlassungen dieser Gesellschaft freigeschaltet werden. Die Freigabe ersetzt keine Lese- oder Bearbeitungsrechte. Ohne Personalzuordnung und ohne zentrale Berechtigung gibt es keinen Zugriff auf standortgebundene Belegungen.

Der Filter **Einsatzort** bezieht sich auf das Ziel, nicht den Heimatort. Bei **Hamburg → Kiel** kommt die Person aus Hamburg und arbeitet in Kiel. Der zentrale Zugriff ist für diesen Einsatz nötig. Die Suche findet auch Namen und Personalnummern. Privat belegte Zeiten bleiben ohne Titel und Ziel. Nur sichtbare Belegungen zählen. Bei gefiltertem Ort fallen verdeckte Ziele aus der Auswahl. Die fehlende Anzeige allein belegt keine freie Zeit.

## Aus der Tagesansicht planen

Wählen Sie unter **Tag** die Uhrzeit mit **+**, zum Beispiel **14:00**. Ein Klick, Antippen oder die Eingabetaste öffnet das Formular für den angezeigten Tag um 14:00 Uhr Berliner Zeit. Ein Datum, das Sie erst eingetippt haben, bleibt bis **Anzeigen** unberücksichtigt. Die Schaltfläche **Einsatz planen** oben startet weiterhin um 09:00 Uhr.

Beide Wege übernehmen einen einzeln gefilterten **Einsatzort**, sofern er beim Laden der Ressourcen weiter zur Auswahl steht. Prüfen Sie den Ort im Formular. Bei **Alle erlaubten Orte**, **Ohne Ortsbindung** oder einem entfallenen Ort bleibt das Feld auf **Ohne Ortsbindung**. Wählen Sie die verantwortliche Person selbst. Die Stunde kann bereits belegt sein. Das Öffnen reserviert keine Zeit.

## Pflichtqualifikation

Mit Buchungs- und Auswahlrecht öffnet **Einsatz planen** die [Ressourcenplanung](RESSOURCEN.md#einsatz-planen) für den angezeigten Tag. Unter **Einsatzbedingungen → Pflichtqualifikation** bei Bedarf eine Art wählen. **Zeiten prüfen** prüft die verantwortliche Person für die gesamte Dauer. Nach **Auswählen** die Zusammenfassung prüfen, **Einsatz buchen** wählen und über **Zur Plantafel** zurückkehren.

Zum Verschieben eine Ressourcenbuchung öffnen. Die bestehende Pflicht bleibt erhalten, auch wenn die Art für neue Einsätze inzwischen inaktiv ist. Eine aktive Art lässt sich ausdrücklich neu wählen. Die Auswahl zeigt keine Qualifikationsliste der Person. Bei Konflikt bleibt die bisherige Buchung erhalten.

**Qualifikation erneut prüfen** weist nach **Aktualisieren** auf eine Lücke bei einem künftigen Einsatz hin. Prüfen Sie Zeitraum und verantwortliche Person. Stimmen Sie eine Korrektur mit der Personalverwaltung ab oder wählen Sie eine geeignete andere Person oder Zeit. Nach erneuter Deckung verschwindet der Hinweis beim Aktualisieren. CraftOS bucht weder automatisch um noch sagt es selbst ab. Die [Absage im Kalender](KALENDER.md) bleibt möglich.

## Mobilen Auftrag für eine Person freigeben

Ein gebuchter Teamtermin gibt noch keinen mobilen Auftrag frei. Wenn nach der Buchung **Mobiler Auftrag** erscheint, wählen Sie **Zuordnung prüfen**, dann Projekt, Aufgabe und eine gebuchte Person. Bestätigen Sie mit **Freigeben**.

**Serverfreigabe bestätigt** bedeutet, dass der Auftrag für die ausgewählte Person beim nächsten berechtigten Online-Abruf verfügbar ist. Die Meldung sagt nichts darüber aus, ob das Gerät den Auftrag bereits empfangen hat.

Mit **Freigabe entziehen** nehmen Sie die Freigabe für diese Person zurück. Niemand rückt automatisch nach. **Stand erneut prüfen** zeigt nur den aktuellen Serverstand.

## Routenfolge prüfen

Die Fragezeichen bei den Stopp-Zeitfenstern und manuellen Fahrzeiten erklären die Aufenthaltsdauer, getrennte Fahrtrichtungen und den Unterschied zwischen fehlenden, null Minuten und unerreichbaren Fahrzeiten. Die Hilfe ändert keine Eingaben und verwirft keinen vorhandenen Vorschlag.

1. **Routenfolge prüfen** öffnen und einen Planungstag sowie zwei bis sechs Stopps wählen. A bis F sind lokale Kennungen für diese Vorschau. Pro Stopp den frühesten Beginn, das späteste Ende und die Dauer in Minuten eintragen. Der gesamte Einsatz muss in das angegebene Zeitfenster am selben Berliner Tag passen.
2. Die Fahrzeiten zwischen den Stopps für jede Richtung einzeln vorgeben. Eine bekannte Fahrzeit von null Minuten tragen Sie als **0** ein. **Unerreichbar** sperrt nur diese Richtung. Bei unbekannter Fahrzeit das Feld leer lassen und die fehlende Angabe vor der Berechnung klären.
3. **Vorschau berechnen** zeigt die Reihenfolge mit der geringsten Fahrzeit. Wartezeiten werden gesondert ausgewiesen. Die Anfahrt zum ersten und die Rückfahrt vom letzten Stopp sind ausgenommen. Bei einer Änderung verschwindet das bisherige Ergebnis.
4. **Zur Plantafel** verwirft die Eingaben. Die manuelle Vorschau fragt keinen Kartendienst ab, prüft keine Belegungen und speichert oder verschiebt keine Termine.

Bei einem Laborstart mit `./test.sh --routing` können Sie **Lokale Fahrzeiten für Monaco verwenden** einschalten. Wählen Sie pro Stopp eine der drei öffentlichen Adressen im [Testausschnitt](../testing/P05-11-OSRM.md). Die Vorschau zeigt Pkw-Fahrzeit und Wartezeit in Sekunden. Das Straßennetz stammt aus Januar 2026 und enthält keine aktuellen Verkehrsangaben. Fehlt eine verlässliche Matrix, erscheint kein Vorschlag. Ein Wechsel der Quelle verwirft den bisherigen Vorschlag. Es wird nichts gebucht.

[Beispiel mit drei Stopps](../testing/P05-11-ROUTENVORSCHAU.md)

## Termin verschieben

1. Einen bearbeitbaren Termin auf das gewünschte Datum ziehen. In der Tagesansicht verschieben Sie ihn auf die Zielstunde, die Minuten bleiben erhalten. Per Tastatur öffnen Sie dieselbe Vorschau mit der Eingabetaste. Auf dem Handy tippen Sie die Belegung an.
2. Ausgangszeit und Standort prüfen, neues Datum und Uhrzeit, gegebenenfalls Zielort oder Kalender wählen. Anfang und Ende beziehen sich auf Berlin. Bei anderen Terminzeitzonen bleibt die ursprüngliche Bezugszone erhalten.
3. **Verschiebung speichern** bestätigt genau einen Termin. Bis dahin ändert sich die Belegung nicht. Bei einer Serie bleiben die anderen Vorkommen stehen. Kundentermine verwenden die Regeln des [Testpostfachs](KALENDER.md).
4. **Zur Plantafel** öffnet den neuen Zeitraum. Bei einer konkurrierenden Änderung zeigt die Rückmeldung den aktuellen gespeicherten Stand. Wurde der Termin inzwischen abgesagt, fällt die Belegung weg. Fehlt die Antwort, prüfen Sie zuerst den Stand über **Stand neu laden**.

Einträge legen Sie im [Kalender](KALENDER.md) an. Für frühe oder späte Einsätze können Sie jede zulässige Zeit im Eingabefeld setzen. Die Stundenansicht reicht mindestens von 07 bis 18 Uhr und schließt früher oder später beginnende Einträge ein.

[Technischer Vertrag](../api/PLANTAFEL-V1.md) · [Prüfprotokoll](../testing/P05-03-ACCEPTANCE.md)
