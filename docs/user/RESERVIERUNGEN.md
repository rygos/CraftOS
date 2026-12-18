# Material für einen Auftrag bereitstellen

Öffnen Sie **Einkauf → Lager** und wählen Sie Gesellschaft, Lager und Artikel. Unter **Reservierungen** sehen Sie den Eigenbestand, die für Aufträge reservierte Menge und die noch verfügbare Menge. Ein Auftrag kann mehrere Reservierungen für unterschiedliche Plätze oder Chargen haben.

## Reservieren

1. Wählen Sie **Material reservieren**. Suchen Sie nach Nummer oder Titel und wählen Sie den Auftrag aus. Prüfen Sie Kunde und Auftragsnummer.
2. Wählen Sie unter **Platz und Bestand** einen der freien Bestände. Bei gekennzeichneten Artikeln sehen Sie auch Seriennummer und Charge. Für eine Seriennummer ist die Menge eins vorgegeben.
3. Geben Sie die benötigte Menge und eine Begründung ein. Mit **Reservieren** binden Sie das Material. Für einen zweiten Platz legen Sie eine weitere Reservierung an.

Für fremde Lieferantenware ist die Reservierung erst nach der [Übernahme ins Eigentum](LAGERSTRUKTUR.md) möglich. Fehlt die Schaltfläche, prüfen Sie den verfügbaren Bestand und Ihre Rechte. Die Anzeige benötigt Zugriff auf Aufträge, Kunden und Reservierungen. Änderungen erfordern Schreibzugriff am Lager. Für die Ausgabe ist zusätzlich das Buchungsrecht nötig.

## Von der Reservierung zur Ausgabe

Wählen Sie unter **Offen** die Reservierung über **Öffnen**. Bei vielen Einträgen suchen Sie nach der vollständigen Auftragsnummer. **Aktualisieren** lädt die aktuelle Auswahl neu und erhält eine bereits eingetippte Suchnummer. **Zurücksetzen** entfernt den Auftragsfilter. Mit **Abgeschlossen** sehen Sie vollständig ausgegebene oder freigegebene Vorgänge.

| Aktion | Welche Menge kann ich wählen? | Was passiert? |
| --- | --- | --- |
| Kommissionieren | Noch zu kommissionieren | Sie stellen die Ware am angegebenen Platz für diesen Auftrag zusammen. Die Menge bleibt im Eigenbestand. |
| Zurücklegen | Zur Ausgabe bereit | Sie legen bereitgestellte Ware an ihren Platz zurück. Sie bleibt für den Auftrag reserviert. |
| Ausgeben | Zur Ausgabe bereit | **Ausgabe buchen** verringert den Eigenbestand und die Reservierung. Im Verlauf erscheint der Abgang mit Lagerkürzel und Buchungsnummer. |
| Freigeben | Noch zu kommissionieren | Die ungenutzte Menge wird für andere Aufträge verfügbar. Bereits bereitgestellte Mengen legen Sie vorher zurück. |

Geben Sie jeweils die Teilmenge und den Grund an. Der **Verlauf** bleibt auch nach Abschluss lesbar. Ist Material schon ausgegeben und kommt zurück, buchen Sie es im [Bewegungsjournal als Restmaterial](BESTANDSBEWEGUNGEN.md) zur ursprünglichen Ausgabe. Die Rücknahme eröffnet keine neue Reservierung.

## Mengen am Beispiel von 20 Ventilen

| Vorgang | Eigenbestand | Reserviert | Davon bereit | Frei |
| --- | ---: | ---: | ---: | ---: |
| 12 reservieren | 20 | 12 | 0 | 8 |
| 7 kommissionieren | 20 | 12 | 7 | 8 |
| 2 zurücklegen | 20 | 12 | 5 | 8 |
| 5 ausgeben | 15 | 7 | 0 | 8 |
| 7 freigeben | 15 | 0 | 0 | 15 |

Wenn sich der Stand zwischenzeitlich geändert hat, brechen Sie die Eingabe ab, laden den Vorgang mit **Aktualisieren** neu und prüfen die Mengen. Fehlt nach dem Absenden die Rückmeldung, kontrollieren Sie zuerst Verlauf und Journal. Eine Wiederholung mit unveränderten Angaben im selben Formular verwendet dieselbe Vorgangskennung. Eine neue Erfassung erhält eine neue Kennung.
