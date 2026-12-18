# IDS Connect · Einkauf V1

Das Profil empfängt Warenkörbe mit der Aktion `WKE` nach [IDS Connect 2.5](https://www.itek.de/fileadmin/user_upload/itek-website/Wissen/Standardisierung/IDS_Connect/2.5/20201225_IDS_Schnittstelle_2_5.pdf#page=17). Der externe Teil nutzt Formular-POST und das [XML-Format für empfangene Warenkörbe](https://itek-branchenwissen.atlassian.net/wiki/spaces/DKB/pages/584253523/IDS-Connect%2BVersion%2B2.5%2BSchema%2Bund%2BBeispiele). Der interne Teil gehört zur [Bestell-API](BESTELLUNGEN-V1.md). Es gibt keinen Bestellauftrag im Rückkanal.

## Sitzung und Berechtigungen

Die Basis für angemeldete Aufrufe ist `/api/v1/tenants/{tenantId}/purchasing/companies/{companyId}/ids`. Die Sitzung gehört zum Mandanten, zur Gesellschaft, zur Person, ihrer Mitgliedschaft und der Anmeldung. Für die lokale Entwicklungsanmeldung zählt der jeweilige lokale Zugang. Der Warenkorb ist einer Fassung des aktiven Lieferanten zugeordnet. Start, Prüfung und Übernahme erfordern die Gesellschaftszuordnung sowie `purchasing.orders.read`, `purchasing.orders.edit`, `purchasing.suppliers.read`, `purchasing.agreements.read` und `catalog.products.read`. Beim lokalen Testshop ist zusätzlich `purchasing.orders.test` nötig. Die eigene Sitzung kann über die gültige Anmeldung und Mitgliedschaft verworfen werden.

| Methode und Pfad relativ zur Basis | Eingabe und Wirkung |
| --- | --- |
| `POST` auf die Basis | JSON mit `supplierId` und der HTTP-Kopfzeile `Origin` des Clients. Die Antwort enthält `id`, `supplier`, `shopUrl`, `hookUrl`, `expires` und `returned`. Eine passende offene Sitzung wird ohne Verlängerung fortgesetzt. |
| `GET /{id}` | Liefert `issued`, `review`, `digest` und `demandIds`. Vor der Rückgabe sind alle vier Werte leer. Nach der Rückgabe enthält `review` den Lieferanten, die geprüften `items` und gegebenenfalls `total`. Nach der Übernahme stehen die gespeicherten IDs anstelle der Vorschau zur Verfügung. |
| `POST /{id}/demands` | Bestätigt die geprüfte Fassung. Liefert eine Liste der neuen Bedarfs-IDs in Reihenfolge der Positionen. |
| `DELETE /{id}` | Schließt die eigene Sitzung mit HTTP 204. Bestehende Bedarfe bleiben erhalten. Während der Übernahme ist das Beenden gesperrt. |

Das folgende Beispiel zeigt die Felder der Bestätigung. Lieferanten-ID und Prüfsumme stammen aus derselben Sitzung.

```json
{
  "supplierId": "c0a431bd-0acd-473e-965b-134bd693cb58",
  "digest": "<digest aus der letzten erfolgreichen Prüfung>",
  "warehouse": "HZ-01",
  "neededBy": "2027-01-02",
  "confirmed": true
}
```

Der Server akzeptiert weder nachgereichte Artikel und Preise noch vom Client bestimmte Shop- oder Rückgabeadressen. Die JSON-Anfragen sind auf 4.096 Byte begrenzt. Eine geänderte Auswahl nach erfolgreicher Übernahme ergibt einen Konflikt. Die identische Bestätigung derselben gültigen Sitzung liefert bei unverändertem Lieferanten die vorhandenen IDs. Vor einer neuen Sitzung bei unklarer Antwort die Arbeitsliste kontrollieren.

## Shop und Rückgabe

Die [Hostkonfiguration](../operations/LOCAL-BACKEND.md#ids-connect) legt die erlaubte Adresse pro Lieferant fest. Der Browser öffnet den konfigurierten HTTPS-Shop in einem getrennten Tab ohne Zugriff auf das Ursprungsfenster. Das Formular sendet nur `action=WKE`, `version=2.5`, `target=_top` und `hookurl` als `multipart/form-data`. Die Anmeldung im Shop erfolgt dort. Die Rückgabeadresse enthält einen zufälligen Einmalschlüssel mit 32 Byte in hexadezimaler Form. Sie darf nur dem vorgesehenen Shop zugänglich sein.

`POST /api/v1/ids/return/{token}` nimmt genau ein Textfeld `warenkorb` in einem Formular vom Typ `multipart/form-data` an. Erforderlich sind die vereinbarte Herkunft in `Origin` und eine bekannte Länge bis 140.000 Byte. Grenze des Felds sind 128 KiB. Keine Datei und keine URL-Parameter. Der Aufruf benötigt keine CraftOS-Anmeldung und liefert keine Fachdaten. Er ist auf 20 Anfragen je Minute und direkter Gegenstelle begrenzt. Herkunft und Schlüssel gelten gemeinsam. Eine Herkunftsangabe allein belegt keine Identität.

Eine gültige Rückgabe belegt den Schlüssel einmal. Parallel eingehende spätere Rückgaben werden verworfen. Ein fehlerhaftes Formular verbraucht den Schlüssel nicht. Der externe Erfolg führt mit HTTP 303 und `Referrer-Policy: no-referrer` zu `/ids/rueckgabe`. Die neutrale Seite zeigt einen Hinweis zur Rückkehr in das ursprüngliche Fenster. Der lokale Testshop hat `shopUrl = null`, gibt den Warenkorb vom eigenen Ursprung zurück und erhält HTTP 204.

## Unterstütztes XML-Profil

- UTF-8 im Namensraum `http://www.itek.de/Shop-Anbindung/Warenkorb/`. Der Adapter löst keine externen Verweise auf und verbietet DTDs. Er begrenzt Größe, Verschachtelung und Knotenzahl und prüft die für den Import relevanten Elemente in der vereinbarten Reihenfolge. Eine vollständige XSD-Prüfung aller Begleitdaten ist nicht Teil des Laufzeitprofils.
- `WarenkorbInfo` enthält `Date` im Format YYYY-MM-DD, `Time` im Format hh:mm:ss, `RueckgabeKZ` mit dem Wert `Warenkorbrückgabe` und `Version` mit dem Wert `2.5`. Keine Rückgabe mit Bestellung. Bei vorhandenem `OrderInfo` ist `ModeOfShipment` mit Lieferung oder Abholung erforderlich. `Cur` darf nur EUR enthalten. `OrderConfNo` ist hier unzulässig.
- Wenn der Shop `SupplierInfo/IDNo` liefert, muss die normalisierte Nummer mit der Lieferantennummer im Stamm übereinstimmen. Fehlt sie, gilt die vorab festgelegte Lieferantenzuordnung. Adress- und Kundendaten aus dem XML werden nicht in den Bedarf übernommen.
- `Order` enthält 1 bis 100 normale `OrderItem` mit `ArtNo` (maximal 15 Zeichen), `Qty` (positiv, höchstens neun Vorkomma- und zwei Nachkommastellen) und `QU` (maximal vier Zeichen). Artikelnummer und Einheit folgen den Nummernregeln des Stamms. Ein optionaler `Kurztext` bis 100 Zeichen und ein `Hinweis` bis 256 Zeichen werden angezeigt. Positionen mit Fehlerkennzeichen, Sonderpositionen und technischer Klärung werden abgewiesen.
- `NetPrice` und `PriceBasis` sind positive Dezimalwerte mit Punkt, höchstens zehn Ziffern und höchstens vier bzw. zwei Nachkommastellen. Bei fehlender Preisbasis gilt eins. Ein `OfferPrice` ersetzt keinen fehlenden Nettopreis. Die Position wird aus Menge × Nettopreis ÷ Preisbasis berechnet und auf Cent gerundet, bei halben Cent aufwärts. Die Summe ist die Summe der gerundeten Beträge. Für Position und Gesamtbetrag gilt der zulässige Geldbereich von 0,01 bis 999.999.999.999,99 EUR.

## Prüfergebnis und Speicherung

Jeder Eintrag enthält die empfangenen Angaben in `quote`, die Zuordnung in `article`, den rechnerischen Einzelpreis `unitNet`, den Positionsbetrag `net` und einen möglichen Sperrgrund `problem`. Die Auflösung nutzt Lieferantennummer und Artikelnummer im aktuellen Mandanten. Bei genau einer aktiven Variante wird diese verwendet, sonst die aktive Variante `STD`. Falls eine Preisbasis am Artikel hinterlegt ist, müssen Einheit und Währung passen. `article`, `variant`, `basis` oder `price` als Sperrgrund verhindern die gesamte Übernahme. In diesem Fall bleiben Gesamtbetrag und Prüfsumme leer.

Die Freigabe erfordert die zuletzt geprüfte, vollständige Zuordnung. Der Host bildet die SHA-256-Prüfsumme über das serverseitige Prüfergebnis und liest die Daten vor der Übernahme erneut. Purchasing vergleicht alle Positionen und prüft die Lieferantenfassung unter Sperre. Die Bedarfe werden in einer Transaktion gespeichert. Jede Position erhält eine feste Anforderungs-ID und in `shopSource` die Sitzungs-ID, Positionsnummer, das Warenkorbdatum, den ursprünglichen Nettopreis, die Preisbasis und gegebenenfalls den Hinweis. Kein Rückgabeschlüssel und kein Roh-XML gehen in die Bedarfe ein. Die spätere Bestellung rechnet aus dem ursprünglichen Preis und der Preisbasis ohne weiteren Rahmenrabatt.

## Antworten und Laufzeit

Fehlerhafte Angaben ergeben HTTP 400, unauthentifizierte geschützte Aufrufe 401, fehlende Rechte 403. Eine unbekannte, fremde oder abgelaufene Sitzung sowie ein unpassender oder verbrauchter Rückgabeschlüssel ergeben 404. Bei Änderungen des Prüfstands oder einer parallelen Übernahme gilt 409. Zu viele Rückgaben ergeben 429, fehlende Konfiguration oder erschöpfte Kapazität 503. Eine Anfrage über der zulässigen Größe kann bereits der HTTP-Server mit 413 ablehnen.

Die Laufzeit beträgt 15 Minuten ab Start. Die Instanz hält bis zu vier offene Sitzungen je Besitzer und Gesellschaft sowie höchstens 256 Einträge insgesamt. Abgelaufene Einträge sind nicht mehr benutzbar und werden beim nächsten Öffnen bereinigt, sofern kein Schreibvorgang läuft. Die Sitzung liegt im Arbeitsspeicher eines Hosts. Start, Rückgabe und Bestätigung müssen denselben Prozess erreichen. Neustart oder Instanzwechsel können die offene Prüfung beenden.
