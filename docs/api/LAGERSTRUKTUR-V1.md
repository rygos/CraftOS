# Lagerstruktur V1

Basis `/api/v1/tenants/{tenantId}/inventory/companies/{companyId}`. Die Tabelle verwendet `W` für `/warehouses`, `L` für `/levels/{id}` mit der Kennung des Lagerkontos. Siehe [Verträge](../../src/Modules/Inventory/Contracts/Warehouses.cs), [Routen](../../src/Api/WarehouseEndpoints.cs) und [Bestandsgrenzen](BEDARFSERMITTLUNG-V1.md).

| Methode und Pfad | Verhalten |
| --- | --- |
| GET `W` | `rights`, zugängliche Lager mit Niederlassung, Zahl der Orte, Plätze und Konten, Schreibzuordnung und `structured`. Nur die Verwaltung erhält die Auswahl aller Niederlassungen und `unassigned`. |
| POST `W` | `code`, `name`, `kind`, `branchId`, `assignment` und `firstPlace` erzeugen gemeinsam das Lager und seinen ersten Platz. |
| GET `W/{warehouseId}` | Lagerkopf, alle Plätze mit letzter Entscheidung und bis zu 25 Konten mit Gefahrstoffstatus und Mengen je Platz. Fortsetzen mit `after=next`. Die Seiten sind getrennte Lesestände. |
| POST `W/{warehouseId}/places` | `location`, `locationName`, `code` und `name` wie bei `firstPlace`. Der Name eines vorhandenen Ortes muss übereinstimmen. |
| GET und POST `W/{warehouseId}/access` | Aktive andere Mitglieder der Gesellschaft und letzter Zugriffsstand. Änderung mit `membershipId`, `access` aus `none`, `read`, `book`, `revision` und `reason`. |
| GET und POST `W/{warehouseId}/places/{placeId}/permits` | Letzte 25 Entscheidungen absteigend. Mit `revision`, `allowed` und `reason` eine Änderung anhängen. Ohne Freigabe ist der Platz für Gefahrstoffe gesperrt. |
| GET und POST `L/safety` | Letzte 25 Fassungen für die Variante in der Gesellschaft. Eingabe mit `revision`, `number`, `name`, `reason` und optional gemeinsam `reference` sowie `information`. Eine Änderung erzeugt stets eine ungeprüfte Fassung. |
| POST `L/safety/decisions` | Freigeben oder zurückziehen mit `revision`, `approve` und `reason`. Eine Freigabe setzt Dokumentverweis und Information voraus. |
| GET `L` | Saldo und Journal mit optionaler `warehouseId`, Schreibzuordnung und Bewegungsadresse einschließlich Referenzen auf Platz- und Stofffreigaben. |
| POST `L/movements` | [Buchungsdaten](../../src/Modules/Inventory/Contracts/StockLevels.cs) mit `placeId` für zugeordnete Lager. Nur bei Konsignationsvorgängen kommt `supplierId` hinzu. Liefert den aktuellen Saldo. |

## Lager und Zuordnung

Erlaubt sind `main`, `outside`, `vehicle` und `site`. Nur die beiden letzten Arten erfordern eine nicht leere Zuordnung bis 120 Zeichen. Der Host liest die vorhandene Niederlassung aus Tenancy. Die Zuordnung zu Fahrzeug oder Baustelle ist eine sichtbare Bezeichnung. Der Schlüssel des Lagers ist innerhalb der Gesellschaft eindeutig, der des Orts innerhalb des Lagers und der des Platzes innerhalb des Orts. Kürzel verwenden die [Katalognormalisierung](../../src/Modules/Catalog/Contracts/CatalogNumber.cs).

Das Verzeichnis ist auch vor der ersten Registrierung lesbar. Ein Konto ohne zugeordnetes Lager kann bis dahin wie in P04-03 geführt werden. Beim Registrieren eines vorhandenen Kürzels zählt die Abfrage ältere Buchungen ohne Platz am Erstplatz. Sie ändert keine Bewegungszeile. Nach der ersten Registrierung dürfen nur Lagerverantwortliche noch nicht zugeordnete Konten lesen. Schreibzugriff erfordert ein zugeordnetes Lager.

## Buchungsregeln

Die Menge ist positiver Dezimaltext mit höchstens sechs Nachkommastellen. Jede Buchung prüft `requestId`, `sequence` und `reason`. Gleiche Wiederholungen liefern den aktuellen Saldo. Eine andere Sequenz, Menge, Buchungsart, Begründung, Lieferant oder Platz bei Wiederverwendung einer Kennung führt zum Konflikt. Neue Buchungen und Änderungen der Berechtigungen oder Freigaben verwenden dieselbe Transaktionssperre je Mandant und Gesellschaft wie die Bedarfsermittlung.

| `kind` | Eigene Menge | Menge des Lieferanten |
| --- | --- | --- |
| `in` | + Menge | unverändert |
| `out` | − Menge | unverändert |
| `consign` | unverändert | + Menge |
| `take` | + Menge | − Menge |
| `return` | unverändert | − Menge |

Die Konsignationsmenge wird je Platz und Lieferant ermittelt. Ein Zugang erfordert einen aktiven, dem Artikel zugeordneten Lieferanten. Für die Übernahme muss der Lieferant aktiv sein. Die Rückgabe vorhandener Ware bleibt auch nach Deaktivierung möglich. Eine Übernahme ist eine einzelne Journalzeile. Nur eigene Mengen gehen in die Bedarfsermittlung ein. Eine erfasste Gefahrstoffvariante benötigt für `in`, `consign` und `take` die aktuelle Stoff- und Platzfreigabe. Die Buchung speichert die beiden Revisionen.

Revisionsgebundene Entscheidungen beginnen bei `revision=0` und speichern Grund, Akteur und UTC-Zeitpunkt. Die Sicherheitsinformation darf bis 1.200 Zeichen und mehrere Zeilen enthalten. Unbekannte Felder und ungeeignete Eingaben führen zu 400, fehlende Rechte zu 403, unbekannte oder nicht sichtbare Datensätze zu 404 und veraltete Fassungen, Fehlmengen oder Sperren zu 409.

## Zugriffsgrenzen

`inventory.stock.read`, `catalog.products.read` und die Gesellschaftsmitgliedschaft bilden die Basis. `inventory.warehouses.manage` verwaltet Struktur und Zugriffsstände. Sonst gelten der letzte Zugang je Lager sowie die aktive Mitgliedschaft und Benutzerkennung. `book` ersetzt keine Fachrechte. Die Antwort `writable` bezeichnet die Lagerzuordnung. Zum Buchen bleibt `inventory.stock.post` erforderlich, zum Anlegen eines Lagerkontos oder Ändern der Schwellen `inventory.levels.edit`.

`inventory.consignment.post` und `purchasing.suppliers.read` ergänzen das Buchungsrecht bei Lieferantenware. Ohne das Leserecht werden Fremdmengen je Platz zusammengefasst. Namen, Nummern und Kennungen der Lieferanten fehlen. Die Gefahrstoffpflege nutzt `inventory.hazards.edit`, Entscheidungen `inventory.safety.approve`, Platzfreigaben `inventory.places.release`. Alle drei erfordern Schreibzuordnung am jeweiligen Lager. Der Gefahrstoffstand gilt gesellschaftsweit je Variante.

Die [Bestandsbewegungen](BESTANDSBEWEGUNGEN-V1.md) ergänzen den Buchungsbefehl um Seriennummer, Charge, Ziel, Auftragsbezug und Gegenbeleg. Das Journal liefert die zugänglichen Bezüge und die aktuell freien Mengen.

`rights.counts` zeigt die Leseberechtigung für die [Inventur](INVENTUR-V1.md) an. Die konkrete Lagerfreigabe und die getrennten Zähl- und Prüfberechtigungen werden im jeweiligen Lager ausgewertet.

In Fahrzeug- und Baustellenlagern liefert `items[].refill` den aktuellen [Nachfüllvorschlag](NACHFUELLUNG-V1.md) für den geladenen Lagerartikel oder null. Die Buchung bleibt ein eigener Vorgang.
