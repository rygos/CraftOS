# Preise und Verfügbarkeit abfragen

Unter **Einkauf → Bestellungen** können Sie für einen Artikel die aktuellen Nettopreise und den gemeldeten Bestand bei bis zu acht Lieferanten vergleichen. Der Abruf ändert weder den Bedarf noch eine Preisliste. Er reserviert und bestellt keine Ware.

## Einen Artikel oder einen Bedarf auswählen

- **Mit offenem Bedarf** setzen Sie in der Arbeitsliste das Häkchen bei genau einer Position. Wählen Sie **Preisabfrage**. CraftOS übernimmt Artikel, Variante und Menge. Bei einem Gebinde wird die Menge in die Basiseinheit der Variante umgerechnet.
- **Mit eigener Menge** heben Sie eine bestehende Auswahl auf und wählen **Preisabfrage**. Geben Sie die Artikelnummer oder einen Teil der Bezeichnung ein. Ab zwei Zeichen erscheinen Vorschläge. **Suchen** ohne Eingabe zeigt den Artikelstamm. Wählen Sie den Artikel, bei Bedarf die Variante und eine positive Menge mit bis zu sechs Nachkommastellen.
- Im Suchfenster können Sie auch direkt einen der geladenen offenen Bedarfe auswählen. Weitere Bedarfe laden Sie in der Arbeitsliste.

Prüfen Sie die Gesellschaft unter der Überschrift und die Artikelnummern in der Lieferantenauswahl. Jede markierte Firma erhält beim Abruf nur ihre eigene Anfrage. Über **Preise abrufen** fordern Sie neue Antworten an. **Abfrage abbrechen** beendet das Warten. Eine bereits übermittelte Anfrage kann beim Lieferanten angekommen sein.

## Den Vergleich lesen

Bei zwölf Metern Kupferrohr können Ihnen diese drei Antworten begegnen. Alle Beträge sind netto.

| Testlieferant | Preisbezug | Je Meter | Gesamt für 12 m | Verfügbar |
| --- | --- | --- | --- | --- |
| Küstenlager | 3,10 EUR je Meter | 3,10 EUR | 37,20 EUR | 8 m |
| Nordwerk Haustechnik | 87,45 EUR je 25 m | 3,498 EUR | 41,98 EUR | 48 m |
| Werfthandel | 32,50 EUR je 2 Bund à 5 m | 3,25 EUR | 39,00 EUR | 25 m |

**Werfthandel** ist hier die günstigste vollständige Lieferung. Küstenlager bietet zwar den niedrigsten Meterpreis, kann aber nur acht Meter liefern. Auch bei einer Teilmenge bezieht sich die Summe auf die gesamten zwölf angefragten Meter. Der Vergleich enthält keinen zweiten Rahmenrabatt und keine zusätzlich berechneten Versandkosten. Die gemeldete Menge ist keine Lieferzusage.

**Datenstand** zeigt Datum und Ortszeit der Lieferantenmeldung. Antworten werden höchstens zwei Minuten angezeigt. Ein erneuter Abruf entfernt die alten Werte sofort. Antwortet ein Lieferant nicht innerhalb von drei Sekunden, sehen Sie für diesen Anbieter **Zeitüberschreitung**. Bei einer unterbrochenen Verbindung zu CraftOS können Sie die Abfrage direkt unter der Auswahl wiederholen. Nach einem Verbindungsfehler, einem Abbruch oder einer Änderung der Menge oder Auswahl bleiben keine früheren Angebote als aktuelle Preise stehen. Beim Wiederöffnen fragen Sie die Preise neu ab.

## Wenn eine Angabe fehlt

| Anzeige | Was Sie tun können |
| --- | --- |
| Kein aktiver Lieferant | Überprüfen Sie [Lieferantennummer und Artikelzuordnung](LIEFERANTEN.md). |
| Fehlende Basis oder unbekannte Bedarfseinheit | Prüfen Sie unter [Preise und Einheiten](PREISE.md) die Basiseinheit, Währung und Gebindefaktoren der aktiven Variante. |
| Kein Zugang | Lassen Sie die [Kontozuordnung der Gesellschaft](../operations/LOCAL-BACKEND.md#lieferantenabfragen) prüfen. |
| Zeitüberschreitung oder nicht erreichbar | Für diesen Anbieter fehlen Preis und Bestand. Die übrigen Antworten können Sie weiter vergleichen. Versuchen Sie einen neuen Abruf. |
| Antwort unpassend oder Stand abgelaufen | Fragen Sie neu an. Prüfen Sie bei Wiederholung Artikelnummer, Variante, Einheit und Währung mit dem Lieferanten. |
| Lieferant geändert | Gehen Sie zurück zur Arbeitsliste, aktualisieren Sie diese und öffnen Sie die Abfrage erneut. |

**Kein Bestand** bedeutet eine ausdrücklich gemeldete Null. Ein Strich steht für einen fehlenden Wert. **Keine aktuellen Angebote verfügbar** bedeutet, dass keiner der ausgewählten Lieferanten verwendbare Daten geliefert hat oder alle Angaben abgelaufen sind.

## Lokal ausprobieren

Im [Testbetrieb](../operations/LOCAL-WEB.md#lieferantenabfragen) steht unter der Überschrift „Testdaten ohne externe Übertragung“. Wählen Sie für Küstenlager **Preis und Bestand geändert** und rufen Sie erneut ab. Bei 36 Metern Bestand kosten zwölf Meter jetzt 35,40 EUR. Mit **Zeitüberschreitung** lässt sich der Ausfall genau eines Anbieters prüfen. Wählen Sie anschließend **Standard**.

[HTTP-Vertrag](../api/PREISABFRAGE-V1.md) · [Prüfprotokoll](../testing/P04-14-ACCEPTANCE.md)
