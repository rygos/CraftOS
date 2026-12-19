# Preise, Einheiten und Konditionen

[Artikel und Varianten](ARTIKEL.md) · [API](../api/PRICING-V1.md) · [Prüfung](../testing/P02-06-ACCEPTANCE.md)

Für Artikeldateien mit Einkaufspreisen verwenden Sie das [DATANORM-Profil](DATANORM.md).

## Eine Preisbasis festlegen

1. Im **Artikelstamm** den Artikel und die Variante öffnen. **Preise und Einheiten** wählen.
2. Die Basiseinheit festlegen, etwa STK für Stück oder M für Meter. Eine Währung auswählen und bestätigen. Die Basis bleibt für diese Variante fest.
3. Je Gebinde ein Kürzel und die Anzahl der enthaltenen Basiseinheiten eingeben. Ein Ring mit 12,5 Metern hat den Faktor 12,5. Für einen Karton mit 50 Metern ist der Faktor 50. Bei einer geänderten Verpackung ein neues Kürzel anlegen. So bleibt die frühere Umrechnung nachvollziehbar.

## Einkauf und Verkauf

**Verkaufspreis** öffnet den Verkaufspreis der Variante. Für den Einkauf einen am Artikel hinterlegten Lieferanten wählen und **Einkaufspreis** öffnen. Fehlt der Lieferant, zuerst unter **Artikel bearbeiten** sein Kürzel und seine Artikelnummer ergänzen.

Der Nettolistenpreis bezieht sich auf die gesamte angegebene Anzahl von Gebinden. In jede neue Preisversion gehören außerdem ein Rabatt in Prozent, der erste Gültigkeitstag und der Änderungsgrund. Ein früherer Preis bleibt im Verlauf erhalten. Ein neuer Preis darf am selben Tag wie die letzte Version oder später beginnen. Bei einem Konflikt den Preisverlauf erneut öffnen und den neuesten Stand prüfen.

Unter **Stichtag prüfen** gilt für jeden Lieferanten die letzte an diesem Tag oder früher beginnende Version. Am gleichen Gültigkeitstag gewinnt die höhere Version. Dadurch wird eine vorgemerkte Preisliste ab ihrem Datum automatisch berücksichtigt. Gibt es zu diesem Datum noch keinen Preis, fehlt der Anbieter im Ergebnis. Die Liste zeigt den günstigsten Nettopreis je Basiseinheit zuerst.

| Angebot | Nettolistenpreis | Rabatt | Menge | Netto je Meter |
| --- | ---: | ---: | ---: | ---: |
| 2 Ringe zu 12,5 m | 50,00 EUR | 10 % | 25 m | 1,80 EUR |
| 1 Karton zu 50 m | 87,50 EUR | 0 % | 50 m | 1,75 EUR |

Die Preise sind Nettowerte für die Kalkulation. Die Anzeige lässt überflüssige Nachkommastellen weg. Verpackungsrundung beim Bestellen, Fracht, Umsatzsteuer und Endbeträge von Belegen gehören zur späteren Abwicklung.

## Preisliste übernehmen

Mit dem gesonderten Importrecht lässt sich unter **Preisliste einlesen** eine Tabelle desselben Lieferanten für mehrere Artikel übernehmen. Lieferantenkürzel, Bezeichnung und Startdatum angeben. Die Währung entspricht der geöffneten Variante. Aus einer Tabelle bis zu 50 Datenzeilen ohne Überschriften in dieser Reihenfolge kopieren.

1. Lieferantenartikelnummer einschließlich führender Nullen
2. Variantenkürzel
3. Gebindekürzel
4. Ganze Anzahl Gebinde
5. Nettolistenpreis für diese Anzahl
6. Rabatt in Prozent, bei fehlendem Rabatt 0

Tabulatoren und senkrechte Striche sind als Trenner möglich. Ein Beispiel für eine Datenzeile ist `0017 | STD | KARTON | 2 | 87,50 | 10`.

**Liste prüfen** zeigt eine Vorschau. Erst **Liste übernehmen** prüft alle Artikelnummern, Varianten, Einheiten und Preise gegen den Katalog und veröffentlicht die Liste gemeinsam. Wenn eine Zeile nicht passt, wird keine Preisversion gespeichert. Prüfen Sie nach einer unterbrochenen Übertragung den Verlauf. Eine Wiederholung derselben Vorschau verwendet dieselbe Vorgangs-ID. Eine neu erzeugte Vorschau ist ein neuer Vorgang.

Das Einlesen ist ein lokaler Import. Mit der [Preisabfrage](PREISABFRAGE.md) können Sie im Einkauf den aktuellen Lieferantenpreis und den verfügbaren Bestand prüfen. Die Abfrage nutzt Basiseinheit, Gebindefaktoren und Währung der Variante. Die gespeicherten Listen bleiben unverändert.

Über **Datenaustausch** können Sie auch [ELDANORM 0196 und BMEcat 1.2](LIEFERANTENDIENSTE.md#eine-katalogdatei-einlesen) einlesen. Prüfen Sie besonders Einheit, Preis je Menge und Gültigkeit. Ein Angebot aus UGL, OCI oder xi:opd verändert den Preisstamm nicht.
