# Warenkorb aus einem Lieferantenshop übernehmen

Über **Bestellungen → Offene Bedarfe → IDS-Warenkorb** vergleichen Sie Artikel aus einem Lieferantenshop mit Ihrem Artikelstamm. **Erst „Bedarfe übernehmen“ speichert die Positionen.** Eine Bestellung müssen Sie danach gesondert vorbereiten, freigeben und versenden.

## Im Shop auswählen

1. Wählen Sie die Gesellschaft für den Einkauf. Heben Sie eine bestehende Auswahl von Bedarfen auf, damit **IDS-Warenkorb** erscheint. Sie benötigen Zugriff auf Lieferanten, Konditionen, Artikel und Bestellungen sowie das Recht, Bestellungen zu bearbeiten.
2. Wählen Sie einen aktiven [Lieferanten](LIEFERANTEN.md) und dann **Sitzung starten**. Fehlt der Lieferant in der Liste, können Sie weitere Lieferanten laden. Die Uhrzeit oben zeigt das Ende der 15 Minuten an.
3. Bei einem eingerichteten Shop öffnet **Shop öffnen** einen neuen Tab. Melden Sie sich direkt beim Lieferanten an. Wählen Sie im Shop die Rückgabe des Warenkorbs ohne Bestellung. Schließen Sie nach der Bestätigung den Shop-Tab.
4. Wählen Sie im ursprünglichen CraftOS-Tab **Warenkorb abrufen**. Im lokalen Testshop genügt **Warenkorb zurückgeben**. Dieser Test bleibt auf dem eigenen System.

## Preise und Artikel prüfen

Vergleichen Sie pro Position die Lieferantenartikelnummer, den internen Artikel samt Variante, die Hinweise, die Menge, die Einheit und den Nettopreis. Auf dem Handy stehen die Werte mit Feldnamen untereinander. Die Preisbasis gibt an, für welche Menge der Shoppreis gilt.

| Beispiel aus dem Testshop | Artikel im Stamm | Menge | Shoppreis netto | Position netto |
| --- | --- | --- | --- | --- |
| IDS-15 · Kupferrohr 15 mm | K-15 · STD | 5,5 MTR | 87,45 EUR für 25 MTR | 19,24 EUR |
| IDS-22 · Eckventil 22 mm | V-22 · STD | 2 PCE | 6,30 EUR für 1 PCE | 12,60 EUR |

Für das Kupferrohr rechnet CraftOS mit 5,5 × 87,45 ÷ 25 und rundet erst die Position auf Cent. Zusammen ergeben die Positionen **31,84 EUR netto**. Ein Rahmenrabatt wird auf die Nettopreise aus dem Shop kein zweites Mal angewendet.

| Meldung | So gehen Sie vor |
| --- | --- |
| Artikelnummer nicht zugeordnet | Prüfen Sie beim [Artikel](ARTIKEL.md) die Kombination aus Lieferantennummer und Lieferantenartikelnummer. Wählen Sie anschließend **Erneut prüfen**. |
| Keine eindeutige aktive Variante | Prüfen Sie, ob es genau eine aktive Variante oder eine aktive Variante mit dem Kürzel `STD` gibt. |
| Einheit oder Währung weicht ab | Gleichen Sie die Einheit mit der [Preisbasis](PREISE.md) der Variante ab. Das Profil verarbeitet nur EUR. Eine automatische Umrechnung findet nicht statt. |
| Nettopreis fehlt | Lassen Sie den Nettopreis im Shop ergänzen. Ein Listenpreis allein reicht nicht aus. |

Bereits eine ungeklärte Position sperrt den gesamten Warenkorb. Im Testshop können Sie über **Testdaten ändern** beispielsweise den zweiten Nettopreis löschen, die Sperre prüfen und anschließend `6,30` wieder eintragen. Für eine korrigierte Rückgabe aus einem externen Shop beenden Sie die bisherige Sitzung und starten eine neue.

## Bedarf anlegen

Geben Sie unter **Als Bedarf übernehmen** das Lagerkürzel, etwa `HZ-01`, und den Bedarfstermin an. Bestätigen Sie nach der Prüfung die Angaben und wählen Sie **Bedarfe übernehmen**. Nach Änderung des Ziels oder erneuter Prüfung ist die Bestätigung wieder erforderlich. In der Arbeitsliste erkennen Sie die gespeicherten Positionen an **IDS**, Positionsnummer und Warenkorbdatum. Es entsteht noch kein Lagerbestand. Für den Einkauf geht es mit der [separaten Bestellung](BESTELLUNGEN.md) weiter.

## Unterbrechung und Abbruch

- **Zur Arbeitsliste** lässt die Sitzung offen. Öffnen Sie in derselben Anmeldung und Gesellschaft den gleichen Lieferanten erneut. Innerhalb der Laufzeit können Sie den zurückgegebenen Warenkorb wieder abrufen. Unbestätigte Formulareingaben aus dem Testshop und das Lagerziel werden dabei nicht dauerhaft gespeichert.
- **Prüfung abbrechen** beendet die laufende Abfrage. Ist die Rückgabe schon eingetroffen, verwenden Sie **Warenkorb abrufen** oder **Erneut prüfen**.
- Fehlt nach dem Speichern die Antwort, prüfen Sie zuerst mit **Erneut prüfen** oder in den offenen Bedarfen, ob die Positionen bereits vorhanden sind. Eine neue Sitzung mit neuer Bestätigung erzeugt eigene Bedarfe.
- **Sitzung beenden → Warenkorb verwerfen** entfernt den noch offenen Entwurf. Mit **Zurück zum Warenkorb** behalten Sie die Eingaben. Nach Ablauf der Sitzung oder Neustart des Servers sind ungespeicherte Rückgaben nicht mehr abrufbar. Bereits gespeicherte Bedarfe bleiben erhalten.
