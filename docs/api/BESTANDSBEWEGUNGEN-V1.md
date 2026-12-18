# Bestandsbewegungen V1

Basis `/api/v1/tenants/{tenantId}/inventory/companies/{companyId}/levels/{id}`. Die Kennung bezeichnet das Lagerkonto einer Variante. Siehe [Buchungsbefehl](../../src/Modules/Inventory/Contracts/StockLevels.cs), [Journalverträge](../../src/Modules/Inventory/Contracts/MaterialJournal.cs), [Routen](../../src/Api/MaterialEndpoints.cs) und [Lagerstruktur](LAGERSTRUKTUR-V1.md).

[Reservierungen V1](RESERVIERUNGEN-V1.md) beschreibt die Abfragen, die Teilkommissionierung, das Zurücklegen und die Ausgabe aus einer Reservierung.

## Lesen und Buchen

| Methode und Pfad | Eingabe und Ergebnis |
| --- | --- |
| GET `/journal` | Optionale Filter `serial`, `batch` und `order` nach dem vollständigen Kennzeichen bzw. der Auftragsnummer. Die Filter gelten zusammen. Liefert bis zu 25 Bewegungen aller sichtbaren Konten der Variante, die Kennzeichenregel, Rechte, freie Mengen am geöffneten Konto und erlaubte Zielkonten gleicher Einheit. |
| POST `/tracking` | `revision`, `serial` und `batch` als Wahrheitswerte sowie `reason`. Die erste Fassung erwartet Revision 0. Nur vor der ersten Bewegung der Variante in dieser Gesellschaft änderbar. |
| POST `/movements` | `requestId`, erwartete letzte `sequence`, `kind`, positive `quantity`, `reason` und bei registrierten Lagern `placeId`. Weitere Felder nach Vorgang. Ergebnis ist der aktuelle Saldo am angefragten Konto. Bei einem zweiten Konto auch dieses neu laden. |
| GET `/valuation?day=YYYY-MM-DD` | Stichtag bis einschließlich heute, Standard heute in UTC. Liefert `unit`, `quantity`, `missing`, `pricedValue`, `total` und `layers` mit Restmengen je Zugang. |
| GET `/movements/{sequence}/prices` | Preisfassungen des ursprünglichen Eigenzugangs, neueste zuerst, mit Grund, Bearbeiter und Zeitpunkt. |
| POST `/movements/{sequence}/prices` | Erwartete `revision` ab 0, `unitCost` je Einheit netto in EUR und `reason`. Ein unveränderter Wert wird abgelehnt. |
| POST `/reservations` | `requestId`, `placeId`, `order`, `quantity`, `reason` und ggf. `serial` und `batch`. Bindet freien Eigenbestand. Liefert Reservierungskennung, Revision, Auftrag, Platz, Kennzeichen und verbleibende Menge. |
| POST `/reservations/{reservationId}/release` | Eigene `requestId`, aktuelle `revision`, derselbe `order`, `quantity` und `reason`. Gibt höchstens die noch nicht kommissionierte Restmenge frei. |

Die Sortierung des Journals ist absteigend nach Buchungszeit, laufender Nummer und Vorgangskennung. Für die nächste Seite `next` als `before` zusammen mit den bisherigen Filtern senden. Die Kennung muss zur sichtbaren Auswahl gehören. Die interne Kontokennung und die laufende Nummer adressieren gemeinsam eine Buchung. `related` verweist auf den Gegenbeleg, `origins` auf die Anteile ursprünglicher Zugänge. Verweise auf nicht zugängliche Lager fehlen. `returnable` nennt bei einer berechtigten Auftragsausgabe den noch rücknehmbaren Anteil.

## Form und Herkunft

Mengen und Einstandspreise sind Dezimalzeichenfolgen mit Punkt und höchstens sechs Nachkommastellen. Höchstmenge 999999999.999999, Höchstpreis 999999.999999. Ein ausdrücklich erfasster Preis von null ist zulässig. Die Begründung hat 1 bis 300 Zeichen. Seriennummern und Chargen werden getrimmt, normalisiert und in Großbuchstaben gespeichert, jeweils höchstens 64 Zeichen. Nur die in der Regel verlangten Felder mitschicken. Bei Seriennummern ist die Menge genau eins. Der erste Eingang einer Serie ist je Mandant, Gesellschaft und Variante eindeutig, auch in Konsignation. Eine Ausgabe oder Gegenbuchung erlaubt keine Wiederverwendung als neuen Eingang.

- `in` und `out` buchen am angegebenen Platz. Eine Ausgabe kann `order = {customerId, orderId}` erhalten. Der Host liest dazu den Auftrag beim Kunden, prüft die Gesellschaft und übernimmt die Auftragsnummer. Die vorhandenen Arten `consign`, `take` und `return` erfordern `supplierId`.
- `move` verlangt zusätzlich `target = {accountId, placeId, sequence}` mit einem anderen Platz und der erwarteten letzten Zielsequenz. Bei einem Konto erhalten `move-out` und `move-in` zwei aufeinanderfolgende Nummern. Bei zwei Konten erhält jedes seine nächste Nummer. Die zweite Seite hat eine eigene interne Vorgangskennung.
- `rest` wird am ursprünglichen Ausgabekonto aufgerufen. `against` ist die Nummer der belegten Ausgabe. `placeId`, `order`, `unit` und Kennzeichen müssen dazu passen. `target` bestimmt den Zugang. Teilrücknahmen werden an der Ausgabe über alle Zielkonten summiert. Die verwendbaren Anteile folgen den ursprünglichen Mengen abzüglich bereits zurückgenommener Anteile. Der Abgang wird nicht ein zweites Mal gebucht.
- `reverse` erfordert `against` gleich der letzten Nummer sowie den vollständigen Betrag, Platz, etwaige Zuordnung und Kennzeichen der einfachen Ein- oder Ausgangsbuchung. Die Gegenbuchung zu einem Eingang entnimmt dessen jüngsten Anteil. Die Gegenbuchung zu einem Ausgang stellt dessen ursprüngliche Anteile wieder her. Bereits zurückgenommene, umgelagerte oder berichtigte Bewegungen sind ausgeschlossen.

## Transaktion und Wiederholung

Schreibzugriffe nutzen die gemeinsame Transaktionssperre für Beschaffung und Lager je Mandant und Gesellschaft. Unter dieser Sperre werden Platz, Einheit, Variante, Zielstand, Freigaben, Herkunft, Eigenbestand und offene Reservierungen geprüft. Entnahme und Zugang werden gemeinsam gespeichert. Ein Fehler lässt beide Seiten unverändert. Die Bestände ergeben sich aus dem Journal. Reservierungen verringern die freie Menge. Eine reine Freigabe erzeugt keinen Wareneingang.

Bei unklarer Antwort denselben normalisierten Befehl mit derselben Vorgangskennung senden. Für neue Bewegungen bindet ein SHA-256-Prüfwert Benutzer, Mandant, Gesellschaft, Konto und Befehl. Die Wiederholung prüft die Rechte erneut und liefert den aktuellen Saldo. Für ältere Buchungen ohne Prüfwert werden die bisherigen Buchungsfelder verglichen. Reservierungen und Freigaben prüfen die Felder ihres jeweiligen Belegs. Verwenden Sie für jede eigenständige Aktion eine frische Kennung. Eine unabhängige Bewegung darf die Kennung einer Reservierung oder Freigabe nicht erneut verwenden. Auftragsbezüge gelten nur am zugehörigen Lagerkonto. Bei Änderung des Inhalts oder veralteter Sequenz bzw. Revision den Konflikt klären und den Stand neu lesen. Ungültige Eingaben ergeben 400, fehlende Rechte 403, unbekannte bzw. nicht sichtbare Belege 404 und konkurrierende Änderungen 409.

## Stichtag und Berechtigungen

FIFO gilt je Platz, Seriennummer und Charge in der Reihenfolge des Zugangs am Platz. Altbestände ohne Platz zählen am Erstplatz. Lieferantenbestand wird erst durch Übernahme eigener Bestand. Überträge, Rücknahmen und Gegenbuchungen behalten die Referenzen auf die preisgebenden Eingänge. Alle Bewegungen und Preisstände vor 00:00 UTC des Folgetags werden berücksichtigt. Maßgeblich ist die höchste bis dahin erfasste Preisrevision pro Zugang. Die Summe der Produkte aus Restmenge und Einzelpreis wird kaufmännisch auf zwei Nachkommastellen gerundet. Bei fehlendem Preis oder fehlender Sicht auf das Herkunftskonto ist `missing` positiv und `total` null. `pricedValue` enthält den bewerteten Anteil.

Die [Lagerrechte](LAGERSTRUKTUR-V1.md) gelten auch hier. Grundrechte sind `inventory.stock.read`, `catalog.products.read` und die Gesellschaftszuordnung. Buchungen brauchen `inventory.stock.post` sowie Schreibzugriff an jeder beteiligten Stelle. Die Lagerverwaltung setzt Kennzeichenregeln. Für Gegenbuchungen gilt zusätzlich `inventory.stock.correct`. Für Auftragssicht, Reservierungen und die Korrektur von Ausgängen sind `projects.orders.read` und `crm.customers.read` nötig. Zum Reservieren und Freigeben kommt `inventory.stock.reserve` hinzu. Preise und Werte erfordern `inventory.valuation.read`, Preisänderungen zusätzlich `inventory.valuation.edit` und Schreibzugriff am Herkunftslager. Die Datenbank beschränkt Preisfassungen und Auftragsbezüge gesondert.

Für eine [Nachfüllung](NACHFUELLUNG-V1.md) nimmt `move` zusätzlich `target.refill` mit den positiven Schwellenrevisionen `source` und `target` an. Die Einheit ist dann Pflicht. Ohne diese Angabe bleibt der bisherige Auftrag für eine gewöhnliche Umlagerung unverändert.
