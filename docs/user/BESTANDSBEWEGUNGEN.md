# Material buchen und zurückverfolgen

Öffnen Sie **Einkauf → Lager**. Wählen Sie die Gesellschaft, ein Lager und den Artikel. **Bestand buchen** verändert Mengen. Das **Bewegungsjournal** zeigt die Herkunft der Ware. Unter **Lagerwert** sehen Sie, welche Zugänge zum gewählten Tag noch im Bestand sind. Fehlende Schaltflächen können an Ihren Lager- oder Rollenrechten liegen.

Für bereits gebundene Ware öffnen Sie [Reservierungen](RESERVIERUNGEN.md) und dort den Auftrag. Kommissionieren Sie die Ware und wählen Sie **Ausgeben**. Eine zusätzliche freie Abgangsbuchung ist dafür nicht nötig.

## Vor der ersten Buchung

Richten Sie den Artikel mit derselben Variante und Einheit in allen beteiligten [Lagern](LAGERSTRUKTUR.md) ein. Legen Sie vor dem ersten Zugang unter **Kennzeichen festlegen** fest, ob Sie eine Charge, eine Seriennummer oder beides benötigen. Geben Sie eine Begründung an. Die Regel gilt für die Variante in der ganzen Gesellschaft. Mit der ersten Buchung ist sie festgelegt.

- Eine **Charge** kann mehrere Zugänge umfassen. Für eine Entnahme wählen Sie eine Charge am gewünschten Platz.
- Eine **Seriennummer** bezeichnet eine einzelne Einheit. Eine bereits verwendete Nummer kann in derselben Gesellschaft für diese Variante nicht noch einmal als neuer Zugang erfasst werden. Das gilt auch nach einer Ausgabe oder Berichtigung.
- Bei einem Zugang können Sie die Kennzeichen eintippen oder unter **Artikeletikett lesen** den Barcode oder QR-Inhalt eines hinterlegten Etiketts eingeben. Die Eingabetaste liest den Code. Kontrollieren Sie die übernommenen Kennzeichen, bevor Sie buchen. Ein Etikett für eine andere Variante oder ohne benötigte Kennzeichen wird abgelehnt.

## Von der Werkstatt zum Auftrag

1. Buchen Sie unter **Bestand buchen** einen Zugang mit Platz, Menge und Grund. Bei einem zweiten Eingang derselben Charge erfassen Sie eine eigene Buchung. So lassen sich später unterschiedliche Preise zuordnen.
2. Wählen Sie **Umlagern**. Wählen Sie den Quellplatz und gegebenenfalls das verfügbare Kennzeichen. Prüfen Sie Ziellager und Zielplatz. Tragen Sie die Menge und einen Grund ein und klicken Sie auf **Umlagerung bestätigen**. Abgang und Zugang gehören zusammen. Auch eine Umlagerung zwischen zwei Plätzen desselben Lagers erscheint als Paar.
3. Öffnen Sie am Ziel den Artikel. Wählen Sie für einen Abgang **Auftrag zuordnen**, suchen Sie nach Nummer oder Titel und wählen Sie den Auftrag aus. Prüfen Sie die Menge und bestätigen Sie die Buchung. Ohne Zuordnung entsteht keine Auftragsausgabe. Später lässt sich dann kein Materialrest für einen Auftrag aus dieser Buchung zurücknehmen.
4. Suchen Sie im **Bewegungsjournal** nach der vollständigen Auftragsnummer. Über **Herkunft anzeigen** wechseln Sie von der Auftragsauswahl zur passenden Serie oder Charge. So sehen Sie auch die früheren Zugänge und Umlagerungen. **Zurücksetzen** entfernt alle Filter. Über **Ältere Bewegungen laden** erweitern Sie eine längere Liste.

Das Journal umfasst die zugänglichen Lager der Variante. Die Kombination aus Lagerkürzel und laufender Nummer bezeichnet genau eine Buchung. Unter **Bezug** steht die verbundene Buchung. **Zugang** nennt den ursprünglichen Beleg und die zugehörige Teilmenge. Fehlende Lagerrechte können den sichtbaren Weg verkürzen.

## Rest zurücknehmen oder Fehler berichtigen

**Restmaterial** ist verwendbares eigenes Material, das nach einem Auftrag zurückkommt. Wählen Sie im Journal die Ausgabe und **Rest zurücknehmen**. Prüfen Sie die noch mögliche Menge. Geben Sie Zielplatz, Menge in der angezeigten Einheit und Begründung an. **Rest zurückbuchen** übernimmt Auftrag, Kennzeichen und ursprüngliche Einstandspreise. Teilrücknahmen an verschiedenen Plätzen zählen zusammen. Für die Rückgabe von Lieferantenware verwenden Sie die [Konsignationsbuchung](LAGERSTRUKTUR.md).

**Berichtigen** steht mit dem entsprechenden Recht für den letzten einfachen Zugang oder Abgang eines Lagerkontos zur Verfügung. Prüfen Sie Platz, Kennzeichen und die vollständige Menge. Eine begründete Gegenbuchung erhält den ursprünglichen Eintrag. Bereits teilweise zurückgegebene Ausgaben können Sie nicht zusätzlich rückgängig machen.

Bei einer unterbrochenen Antwort prüfen Sie zuerst den aktuellen Stand im Journal. Laden Sie den Artikel nach einer zwischenzeitlichen Buchung erneut. Ein reservierter Anteil bleibt im Eigenbestand, steht aber für andere Entnahmen und Umlagerungen nicht mehr zur Verfügung.

## Lagerwert und fehlende Preise

Öffnen Sie **Lagerwert**. Über **Preis erfassen** tragen Sie am ursprünglichen Zugang den Nettopreis je Einheit in EUR ein. Nennen Sie den Beleg oder den Grund der Änderung. Über **Preise ansehen** prüfen Sie frühere Fassungen. Der Preis gilt auch für die aus diesem Zugang umgelagerten und zurückgenommenen Mengen. Bei Bedarf öffnen Sie das Journal, um einen bereits vollständig weitergegebenen Zugang zu finden.

CraftOS entnimmt je Lagerplatz und Kennzeichen zuerst die ältesten dort eingegangenen Mengen. Der **Stichtag** berücksichtigt Buchungen und Preisfassungen bis zum Ende des ausgewählten Tages in UTC. Lieferantenware ist ausgeschlossen. Fehlt für eine Teilmenge der Preis oder der Zugriff auf den ursprünglichen Zugang, erscheint der Gesamtwert als **Offen**. Die Ansicht zeigt die unbewertete Menge und den bewerteten Anteil getrennt. Das Ergebnis dient der internen Materialübersicht.

### Rechenbeispiel zur Kontrolle

| Vorgang | Werkstatt | Servicewagen |
| --- | ---: | ---: |
| 10 m zu 2,50 EUR und 15 m zu 3,40 EUR gehen ein | 25 m · 76,00 EUR | 0 m · 0,00 EUR |
| 12 m wechseln in den Wagen | 13 m · 44,20 EUR | 12 m · 31,80 EUR |
| Davon gehen 4 m an AU-207 | 13 m · 44,20 EUR | 8 m · 21,80 EUR |
| 2 m kommen vom Auftrag zurück in die Werkstatt | 15 m · 49,20 EUR | 8 m · 21,80 EUR |

Die 12 m im Wagen stammen aus zwei Zugängen. Die ersten 10 m kosten jeweils 2,50 EUR, die übrigen 2 m jeweils 3,40 EUR. Die ausgegebenen 4 m gehören zum ersten Zugang. Deshalb erhöht die Rücknahme von 2 m den Wert der Werkstatt um 5,00 EUR.

Für Ware aus einer Bestellung verwenden Sie den [Wareneingang](WARENEINGANG.md). **Zugang buchen** erstellt die Bewegung direkt. Eine zweite, freie Zugangsbuchung würde die Menge verdoppeln.

Eine freigegebene [Inventurdifferenz](INVENTUR.md) erscheint als Zu- oder Abgang mit der Inventurkennung und der Begründung der prüfenden Person. Korrigieren Sie einen Zählfehler durch eine neue Zählung. Der ursprüngliche Vorgang bleibt erhalten.

Verwenden Sie für die Rückgabe gekaufter Ware die [Reklamation zur Lieferscheinzeile](RETOUREN.md). Der Abgang entnimmt den Anteil des ursprünglichen Zugangs am Platz. Verfolgen Sie ihn über die Herkunft im Journal. Erfassen Sie für dieselbe Rücksendung keinen weiteren manuellen Abgang.

Bei Fahrzeugen und Baustellen können Sie auch von einem [Nachfüllvorschlag](NACHFUELLUNG.md) aus umlagern. Der Vorschlag berücksichtigt die verfügbaren Mengen an beiden Lagern und den Mindestbestand der Quelle.
