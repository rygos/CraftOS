# Wareneingang V1

Basis `/api/v1/tenants/{tenantId}/purchasing/companies/{companyId}`. Die [Routen](../../src/Api/PurchasingEndpoints.cs) verwenden die [Verträge](../../src/Modules/Purchasing/Contracts/GoodsReceipts.cs). Eine Position ist durch Bestellung und ursprünglichen Bedarf bestimmt.

## Lesen

`GET /deliveries` liefert `today` nach Berliner Geschäftsdatum, bis zu 25 `items` mit Bestellpositionsnummer, Ziel, Einheit, Bestellmenge, Rückstand, Bedarfs- und Lieferdatum sowie `nextDate` und `next`. Die Folgeseite verwendet beide Werte als `date` und `after`. Sortierung nach Liefertermin und Bedarfskennung aufsteigend. Die Fortsetzung ist exklusiv. Standard sind ausstehende Positionen mit Bestellstatus `sent` oder `confirmed`. `late=true` verlangt zusätzlich einen Termin vor heute. `complete=true` liefert stattdessen vollständig angelieferte Positionen. Beide Filter zusammen und unvollständige Fortsetzungen sind ungültig.

Positionspfad `/orders/{orderId}/deliveries/{demandId}`. GET liefert die Bestellposition und ihren heutigen Stand. Die Listen `promises` und `checks` enthalten jeweils den neuesten Eintrag zuerst. Ohne Zusage gilt `neededBy`. Die Werte in `rights` gelten zusätzlich zu `places[].writable`. Bei `restricted` ist mindestens ein Eingangsbeleg wegen fehlender Platzsichtbarkeit ausgeblendet. Die Summen enthalten alle Zeilen der Position.

- `remaining = demand.quantity - received + rejected`. Abgewiesene Zeilen bleiben in `received` enthalten.
- `checking`, `blocked`, `accepted` und `rejected` zählen die Zeilenmengen nach dem letzten Prüfergebnis. Freigegebene Eingänge bleiben nach Buchung in `accepted`. Die Übernahme belegt `receipts[].posting` mit Bewegungsnummer, Kennzeichen, Konto und Zeitpunkt.
- Für die [Bedarfsermittlung](BEDARFSERMITTLUNG-V1.md) zählen je Lagerartikel Rückstand und freigegebene, noch nicht gebuchte Eingänge zum erwarteten Zugang. Eine Baustellenbestellung deckt keinen Bedarf eines anderen Lagers.

## Schreiben relativ zum Positionspfad

Alle Aufrufe verwenden POST, antworten mit der aktualisierten Position und erlauben nur die Felder des jeweiligen Befehls. Die erste Zusage und die erste Prüfung verwenden `revision: 0`, danach gilt die jeweils letzte Fassung.

| Pfad | Eingabe und Wirkung |
| --- | --- |
| `/dates` | `revision`, `expectedOn`, `reason` bis 300 Zeichen. Nur bei offenem Rest, geändertem Datum und frühestens am Bestelldatum. |
| `/receipts` | `requestId` als UUID, `placeId`, `slip` bis 48 Zeichen, `slipLine` von 1 bis 999999, `arrivedOn` zwischen Bestelltag und heute, `quantity` als positive Dezimalzeichenfolge mit maximal sechs Nachkommastellen und optional `note` bis 500 Zeichen. Bei Serienführung genau ein Stück. |
| `/receipts/{receiptId}/checks` | `revision`, `decision` und `reason` bis 300 Zeichen. Von `review` ist `blocked`, `accepted` oder `rejected` erlaubt. Von `blocked` nur noch Freigabe oder Abweisung. Beide sind endgültig. |
| `/receipts/{receiptId}/postings` | Letzte Prüffassung `revision`, dazu `serial` und `batch` entsprechend der Kennzeichenregel. Nur bei `accepted` und vorhandenem Lagerkonto. |

`slip` verwendet dieselben Regeln wie eine Katalognummer. Genau eine Zeile je Gesellschaft, Lieferant, normalisiertem Lieferschein und Zeilennummer. Die Wiederholung derselben `requestId` mit identischem Inhalt durch denselben Benutzer liefert den aktuellen Stand. Eine Belegzeile gilt vollständig für einen Zielplatz und eine Qualitätsentscheidung. Nach dem ersten Eingang scheitert eine nachträgliche Ablehnung der Gesamtbestellung.

## Grenzen und Wiederholung

Alle Aufrufe prüfen Mitgliedschaft, Gesellschaft, `purchasing.orders.read`, `purchasing.suppliers.read`, `purchasing.agreements.read`, `catalog.products.read`, `inventory.stock.read` und `purchasing.receipts.read`. Für Projektdaten kommen `projects.directory.read` und `crm.customers.read` hinzu. Termine und Eingang erfordern `purchasing.receipts.receive`, Prüfung erfordert `purchasing.receipts.inspect`. Für die Übernahme gelten das Eingangsrecht und `inventory.stock.post`. Eingang, Prüfung und Übernahme erfordern jeweils Schreibzugriff auf das Ziellager. Das Lager muss zum Lagerkürzel oder als Baustellenlager zur Projektnummer passen. Bei Varianten sind Artikel, Variante, Einheit und gegebenenfalls das Lagerkonto der Bedarfsermittlung gebunden.

Purchasing führt die Belege und Entscheidungen unter der gemeinsamen Beschaffungssperre. Für die Übernahme ruft es nach der Prüfung und dem Ende seiner Transaktion [Inventory](../../src/Modules/Inventory/Contracts/InboundStock.cs) mit einer dauerhaft zum Eingangsbeleg gehörenden internen Kennung auf. Inventory prüft das Ziel erneut, führt die Bestandsregeln aus und belegt den Zugang mit dieser Kennung. Gleiche Wiederholungen erzeugen keine zweite Bewegung. Geänderte Kennzeichen und eine freie Gegenbuchung dieses Zugangs sind ausgeschlossen. Nach einem Verbindungsabbruch zuerst die Position lesen und nur eine ausstehende Übernahme mit gleichen Kennzeichen wiederholen. Keine Buchung im Rechnungswesen.

Ungültige Eingaben ergeben 400, fehlende Rechte 403 und unbekannte oder nicht sichtbare Bezüge 404. Konflikte wie Überlieferung, abweichende Wiederholung, veraltete Fassung oder unzulässiger Zustandswechsel ergeben 409. Siehe [Bedienung](../user/WARENEINGANG.md).

Mit `rights.claims` und abgeschlossener Prüfung ermöglicht die Zeile den Zugriff auf [Retouren](RETOUREN-V1.md). Bei freigegebener Ware mit Lagerkonto ist die Übernahme erforderlich. Eine Rücksendung schreibt den historischen Wareneingang und die Rückstandsmenge nicht um.
