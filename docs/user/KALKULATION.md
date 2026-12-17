# Kalkulation und Kostenvoranschlag

[Mandantenverwaltung](MANDANTEN.md) · [Leistungen](LEISTUNGEN.md) · [Preise](PREISE.md) · [Rechenregel und Schnittstelle](../api/CALCULATIONS-V1.md) · [Voranschlag ins Angebot übernehmen](ANGEBOTE.md)

## Sätze einrichten

Im gewünschten Mandanten **Kalkulation → Sätze und Marge** öffnen. Lohnkosten je Arbeitsstunde, üblichen Verrechnungssatz, Mindestmarge und Währung mit einer Begründung speichern. Jede Änderung erzeugt eine nummerierte Vorgabe für neue Berechnungen. Bei konkurrierenden Änderungen die Ansicht neu öffnen und die aktuelle Vorgabe prüfen. Die Mindestmarge gilt auch für abweichende Stundensätze.

## Berechnen

1. **Neue Kalkulation** wählen. Titel und Preisstand festlegen. Titel, direkte Positionsnamen, Einheiten und bei Standardleistungen deren Nummer sind öffentlich im Kundendokument lesbar. Keine vertraulichen Angaben in diese Felder eintragen.
2. Unter **Leistungen suchen** nach einer Stammnummer suchen oder die Liste öffnen. Die Auswahl hält eine bestimmte Fassung fest. Die Menge multipliziert alle enthaltenen Leistungen und Materialien. Für einen reinen Stücklistenfall die leere manuelle Position entfernen.
3. Zusätzliche Positionen mit Bezeichnung und Menge eintragen. Im Feld **Preis** etwa 120 EUR für eine **Preiseinheit** von zehn Stück angeben. Bei einer Staffel von 100 EUR ab zehn Stück kosten neun Stück zusammen 108 EUR, zehn genau 100 EUR. Die Schwellen müssen aufsteigen. Für Lohnpositionen Stunden und bei Bedarf einen eigenen Verrechnungssatz angeben. Bei leerem Satz gilt die Vorgabe. Die Lohnkosten ändern sich dadurch nicht.
4. Eine feste Gemeinkostenposition und einen prozentualen Zuschlag nur gemeinsam angeben, wenn beide separat anfallen. Zuschläge und Rabatt haben bis zu zwei Nachkommastellen. Die Berechnung verwendet Nettowerte in einer Währung.
5. **Berechnen und speichern** sichert den Rechenstand. Die Kosten, Zuschläge, Preisquellen und die angewandte Vorgabe sind unter **Interne Berechnungen** wieder aufrufbar. **Als Vorlage verwenden** übernimmt Eingaben für einen neuen Stand. Die gespeicherte Leistung bleibt fest, die gültigen Preise werden zum gewählten Datum erneut gelesen, die aktuellen Stundenvorgaben gelten. Bei geänderter Währung die manuellen Beträge ausdrücklich prüfen. Es gibt keine automatische Umrechnung.

## Ausgabe prüfen

- **Grundlagen fehlen** kennzeichnet etwa eine fehlende Menge, eine ausgemusterte Variante oder einen fehlenden Einkaufspreis. Preiseinheit, Staffel und Sätze müssen positiv sein. Fehlende Grundlagen zuerst ergänzen. Ein unvollständiger Stand hat keine Gesamtsumme.
- **Mindestmarge unterschritten** zeigt intern die vollständige Rechnung. Preis, Verrechnungssatz und Rabatt überarbeiten. Für beide gesperrten Zustände gibt es keinen Voranschlag.
- **Mindestmarge erreicht** erzeugt gleichzeitig einen unverbindlichen Voranschlag. Über **Voranschlag anzeigen → Voranschlag als PDF** ist das Dokument mit Positionen, Annahmen, Preisstand und Nettosumme abrufbar. Die automatische Ausgabe enthält keine separaten Lohnkosten, Zuschläge, Margen oder Lieferantenkennungen. Vor Weitergabe auch die Freitexte prüfen.

Wer nur Voranschläge lesen darf, öffnet **Kostenvoranschläge** direkt. Der Abruf verschickt nichts und löst weder Annahme noch Auftrag aus. Diese Fassung berechnet keine Umsatzsteuer und enthält keine verbindliche Preiszusage.
