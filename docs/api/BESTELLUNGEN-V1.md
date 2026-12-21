# Purchasing V1 · Bestellungen

[Datentypen und Schnittstelle](../../src/Modules/Purchasing/Contracts/PurchaseOrders.cs) · [Lieferanten und Artikel](PURCHASING-V1.md) · [Ablauf im Dashboard](../user/BESTELLUNGEN.md)

Basis ist `/api/v1/tenants/{tenantId}/purchasing`. Alle Aufrufe erfordern eine aktuelle Mitgliedschaft mit `purchasing.orders.read`, `purchasing.suppliers.read`, `purchasing.agreements.read` und `catalog.products.read`. `GET /access` liefert die zugeordneten Gesellschaften, das Tagesdatum für Europe/Berlin und die möglichen Aktionen. Für alle folgenden Pfade kommt `/companies/{companyId}` zur Basis hinzu. Der Server prüft die Gesellschaft und Rechte bei jedem Vorgang.

| Methode und Pfad | Inhalt | Zusätzliches Recht |
| --- | --- | --- |
| `GET /board` | Zugang, aktuelle Grenze, erste Seite der offenen Bedarfe und des Bestellverlaufs | – |
| `GET /demands`, `GET /orders` | Je bis zu 25 Einträge mit optionalem Cursor `after` aus `next` | – |
| `GET /orders/{id}` | Bestellakte mit Fassungen und Ereignissen, neueste zuerst, gegebenenfalls Sendebeleg | – |
| `GET /projects` | Sichtbare offene Projekte mit optionalem `term` und `after` | Bearbeiten und Projektzugriff |
| `GET /projects/{customerId}/{projectId}` | Projektstand und Materialpositionen. `allocated` kennzeichnet bereits verwendete Positionen. | Projektzugriff, Bearbeiten und `purchasing.plans.release` |
| `POST /limit` | `revision` der Grenze oder 0, `amount` und `reason` | `purchasing.limits.edit` |
| `POST /demands` | Liefert `demand` und bei bereits gebundener Position `orderId` | Bearbeiten, bei Projekt und Plan die entsprechenden Leserechte und Freigaben |
| `POST /orders` | `requestId`, geordnete `demandIds`, `orderDate`, optional `note` | Bearbeiten |
| `POST /orders/{id}/revisions` | `sequence`, `orderDate`, optional `note`, `reason`. Aktualisiert auch Lieferant und Rahmenvertrag. | Bearbeiten |
| `POST /orders/{id}/approvals` | `sequence`, `revision`, `net`, `reason` | `purchasing.orders.approve`, zum Überschreiten zusätzlich `purchasing.orders.unlimited` |
| `POST /orders/{id}/transmissions` | `sequence`, `revision`, `supplierId`, `confirmed: true`, optional `testLostReceipt` | `purchasing.orders.send` und Testbetrieb |
| `POST /orders/{id}/verification` | `sequence`, `revision`, `reference` | `purchasing.orders.send` und Testbetrieb |
| `POST /orders/{id}/replies` | `sequence`, `revision`, `reference`, `supplierId`, `decision` als `confirmed` oder `declined` und `message` | `purchasing.orders.test` und Testbetrieb |

Bearbeiten erfordert `purchasing.orders.edit`. Projektzugriff erfordert `projects.directory.read`, `crm.customers.read` und Zugriff auf die vollständige Projektakte. Der Status für den Testbetrieb wird vom Host gesetzt. Betragsgrenzen gelten einschließlich des Grenzbetrags. Ohne festgelegte Grenze ist die zusätzliche unbeschränkte Freigabe erforderlich.

## Eingaben und Wiederholung

Für einen Lagerbedarf ist folgender Aufbau vorgesehen. Die Beispiel-IDs durch Schlüssel des eigenen Katalogs und Lieferanten ersetzen. Eine Aufrufkennung nur für inhaltlich identische Wiederholungen verwenden.

```json
{
  "requestId": "36bdf898-cfb3-4ba7-8562-2b9ae9664eb7",
  "supplierId": "6a25f754-9f7a-4da5-8efa-92a5bd68227d",
  "supplierItem": "D-140",
  "variantId": "9d228743-a731-48d0-a6f6-ecf853cd1cfa",
  "unitNet": "10.00",
  "neededBy": "2027-01-31",
  "warehouse": "HZ-01",
  "unit": "STK",
  "quantity": "4"
}
```

- Bei vorhandenen aktiven Varianten ist eine davon erforderlich. Ohne Varianten entfällt `variantId`. Der Artikel muss zum aktiven Lieferanten gehören.
- Für ein Projekt entfällt `warehouse`. Stattdessen enthält `project` die Felder `customerId` und `projectId`. Bei Übernahme einer Planposition kommen in `project` noch `planId` und `projectRevision` hinzu. Dazu `releasePlan: true` auf der obersten Ebene senden. Menge und Einheit entfallen und werden aus der offenen Materialposition gelesen.
- Mengen und Preise sind positive Dezimalzeichenfolgen mit Punkt und bis zu sechs bzw. zwei Nachkommastellen. Der Preis ist netto in EUR. Der Server rundet je Zeile nach Abzug des Rahmenrabatts auf Cent, bei halben Cent aufwärts. Die Summe ist die Summe der gerundeten Positionen. Vereinbarte Freitexte lösen keine weitere Berechnung aus.
- Ein Entwurf bindet 1 bis 100 verschiedene offene Bedarfe eines Lieferanten. Seine Bestellart ist `stock`, `project` oder bei mehreren Bedarfen `combined`. Das Datum darf den ersten Bedarfstermin nicht überschreiten.
- Bei derselben `requestId` und identischem Inhalt folgt eine erneute Auskunft. Eine bereits übernommene Planzeile wird auch bei neuer Kennung erkannt. Ein veränderter Inhalt oder ein bereits anderweitig gebundener Bedarf ergibt einen Konflikt.

## Fassungen und Versand

Ein Ereignis erhöht `sequence`, ein geänderter Entwurf zusätzlich `revision`. Eine Änderung ist in `draft` oder `approved` möglich und führt zurück zu `draft`. Vor Freigabe und Versand vergleicht der Server Lieferantenfassung und Vertragsstand erneut. Eine alte Freigabe gilt nicht für die nächste Fassung.

Nur aus `approved` kann der Testadapter einen einzigen Beleg für die Bestellung erzeugen. Das lokale Postfach wird aus Gesellschaft und Lieferant ermittelt. Es gibt keine freie Empfängeradresse. `craftos.purchase.v1` enthält die Bestellnummer, Fassung, Konditionen, Lieferantenartikel, Mengen, Einheiten, Beträge und Termine. Projekt, Kunde, Lagerkürzel, Benutzer und interner Vermerk bleiben im Einkauf. `digest` ist die SHA-256-Prüfsumme der unveränderten UTF-8-Darstellung von `payload` in Großbuchstaben.

Ohne Bestätigung des Eingangs steht die Bestellung auf `uncertain`. Der Abgleich prüft Empfänger, Referenz, Fassung und Prüfsumme des vorhandenen Belegs und setzt `sent`. Er erzeugt keine Übertragung. Erst in `sent` ist eine einmalige Antwort zulässig. Die Bestellakte ist nach Verbindungsabbruch die maßgebliche Auskunft.

Die Gruppe akzeptiert höchstens 32 KiB. Unbekannte Eingabefelder und ungültige Werte ergeben HTTP 400, fehlende Rechte 403, unbekannte oder nicht sichtbare Einträge 404 und konkurrierende oder unzulässige Zustandswechsel 409. Bei Erfolg liefert der Server HTTP 200 mit der Darstellung.

Für `sent` und `confirmed` bietet der [Wareneingang](WARENEINGANG-V1.md) je Position Liefertermine, Eingänge und Prüfung. Die Zugriffsflags `receipts` und `projectReceipts` steuern die Anzeige. Eine nachträgliche Ablehnung der Bestellung wird nach dem ersten Eingang mit 409 abgewiesen.

## Rechnungsabgleich

[Vergleich und Bestätigung](RECHNUNGSABGLEICH-V1.md) verwenden die Bestellfassung und den damaligen Stand des Lieferanten. Angenommene Lieferungen decken Rechnungen höchstens bis zur noch verfügbaren Menge. Ein bestätigter Abgleich verändert keinen Lagerbestand.

## Bedarfe aus dem Lieferantenshop

Die [IDS-Routen](IDS-CONNECT-V1.md) legen ausschließlich offene Bedarfe an. Bei diesen Positionen enthält `shopSource` die Herkunft sowie `netPrice` und `priceBasis`. Die Bestellung berechnet den Positionsbetrag aus diesen Originalwerten. Ein Vertragsrabatt gilt nur für die übrigen Positionen. Enthält eine Bestellung Shoppositionen, bleibt `discount` auf Kopfebene im Testversand leer. Die Zeilen weisen den jeweils wirksamen Rabatt oder bei einer Shopposition `shopNet` und `priceBasis` aus. Ein Hinweis aus dem Shop wird nicht an das Testpostfach übertragen.

## Abfrage eines offenen Bedarfs

Bei `access.rights.inquiries` kann die Oberfläche unter der Gesellschaft die [Preisabfrage](PREISABFRAGE-V1.md) öffnen. Für den gewählten Bedarf genügt die ID. Den Bedarf nach dem ersten Bestellbezug oder unter einer anderen Gesellschaft zu verwenden ergibt HTTP 404. Die Abfrage schreibt keine Ursprungsposition und ändert keinen Preis.

## Weitere Lieferantenprofile

Der [Warenkorb aus einem Lieferantendienst](LIEFERANTENDIENSTE-V1.md#artikel-und-warenkorb) ergänzt `shopSource` um die optionalen Werte `protocol` und `reference`. Bei IDS bleiben beide leer. Das [EDIFACT-Testprofil](LIEFERANTENDIENSTE-V1.md#edifact-am-bestellvorgang) nutzt eigene Versand- und Antwortaktionen. `events[].edi` enthält gegebenenfalls `profile`, `binding`, `state`, `response` und `order`. Eine Klärung erhöht die Ereignisfolge, die Bestellfassung und der Status bleiben erhalten.
