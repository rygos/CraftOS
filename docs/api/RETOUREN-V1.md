# Retouren V1

Basis `/api/v1/tenants/{tenantId}/purchasing/companies/{companyId}/orders/{orderId}/deliveries/{demandId}/receipts/{receiptId}/claims`. Siehe [Routen](../../src/Api/PurchasingEndpoints.cs), [Datentypen](../../src/Modules/Purchasing/Contracts/SupplierClaims.cs) und [Wareneingang](WARENEINGANG-V1.md).

Die Position muss unter den Rechten für den Wareneingang sichtbar sein. Hinzu kommt `purchasing.claims.read`. Auch für eine Gutschrift ist zum Schreiben ein buchbarer Lagerplatz erforderlich. Eine abgewiesene Zeile ist sofort reklamierbar, eine freigegebene bei vorhandenem Lagerkonto erst mit nachgewiesenem Zugang. In Prüfung oder gesperrt ergibt 409.

## Lesen und Schreiben

Jeder erfolgreiche Aufruf gibt 200 und das aktuelle `ClaimSheet` der Zeile zurück. Mengen und Geldbeträge sind Dezimalzeichenfolgen mit Punkt. Referenzen haben bis zu 48 Zeichen, beginnen mit einem ASCII-Buchstaben oder einer Ziffer und erlauben zusätzlich Punkt, Unterstrich, Bindestrich und Schrägstrich. Sie werden großgeschrieben. Ein Grund umfasst 1 bis 300 Zeichen.

| Methode und relativer Pfad | Eingabe | Zusätzliche Berechtigung |
| --- | --- | --- |
| GET | Keine | Leserechte wie oben |
| POST | `requestId` als neue UUID, positive `quantity` mit bis zu neun Vor- und sechs Nachkommastellen, `reason` | `purchasing.claims.edit` |
| POST `/{claimId}/returns` | `reference` des Rücksendebelegs. Die Menge folgt aus der Reklamation. | `purchasing.claims.return`, bei Lagerabgang auch `inventory.stock.post` |
| POST `/{claimId}/steps` | `requestId`, `revision`, `action`, `reason`. Nur bei `credit` zusätzlich `reference` und positiver Nettobetrag `net` in EUR mit bis zu zwölf Vor- und zwei Nachkommastellen. | `purchasing.claims.edit` für `cancel`, `purchasing.claims.credit` für `credit`, `purchasing.claims.approve` für `approve` oder `decline` |

`receiptId` identifiziert die Lieferscheinzeile. `available = received - open - returned` ist die verbleibende Reklamationsmenge. Sie sagt nichts über den aktuell freien Bestand aus. `stocked` bedeutet, dass es einen gebuchten Zugang gibt. `rights` fasst die zulässigen Tätigkeiten je Platz zusammen. `items` benennt je Vorgang Kennung, Menge, Grund, Konto, Zeitpunkt, Status, gegebenenfalls Rücksendebeleg `dispatch`, `canReview` und die absteigend sortierte `history`.

## Übergänge und Wiederholungen

1. `open` belegt die Menge auf der Eingangszeile, auch bei parallelen Anfragen. Bei Seriennummern ist nur ein ganzes Gerät zulässig. `cancel` setzt den Status auf `cancelled` und gibt die Menge frei.
2. Die Rücksendung wechselt von `open` nach `returned`. Ohne Lagerzugang wird der Schritt `dispatch` in Purchasing erfasst. Dann ist `dispatch.sequence` null. Bei Lagerzugang belegt ausschließlich die einmalige Bewegung von Inventory den Abgang. `dispatch.reference` enthält den Buchungsgrund einschließlich Beleg und Bezug, `dispatch.sequence` die Buchungsnummer. Die Bewegung erhöht die Revision in Purchasing nicht. Das Lager prüft die noch freien Mengen des ursprünglichen Zugangs am Platz einschließlich Seriennummer und Charge. Bestellrückstand und Qualitätsentscheid ändern sich nicht.
3. `credit` ist nach `returned` oder `declined` erlaubt und erzeugt `review`. Dieselbe Gutschriftsnummer darf je Lieferant und Gesellschaft nur einmal offen oder freigegeben sein. Die zweite Person braucht `canReview`. Nur sie kann den aktuellen Vorschlag durch `approve` abschließen oder mit `decline` zur Korrektur zurückgeben. `approved` ist endgültig.
4. Übergeben Sie für `steps` die jüngste Revision aus `history`, bei leerem Verlauf `0`. Verwenden Sie beim Wiederholen einer Eröffnung oder eines Schrittes dieselbe UUID und dieselben Daten. Der Abgang ist durch die interne Buchungskennung der Reklamation gebunden. Nach Verbindungsabbruch zuerst GET ausführen und einen fehlenden Abgang nur mit demselben Beleg wiederholen.

Ungültige Eingaben ergeben 400, fehlende Rechte und eigene Prüfung 403, unbekannte oder ausgeblendete Bezüge 404. Eine Übermenge, fehlende Ursprungsmenge, ein abweichender Wiederholungsversuch, eine veraltete Revision oder ein unzulässiger Zustandswechsel ergeben 409. Es erfolgt keine Buchung im Rechnungswesen.
