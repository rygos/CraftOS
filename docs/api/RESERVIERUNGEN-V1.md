# Reservierungen V1

Basis `/api/v1/tenants/{tenantId}/inventory/companies/{companyId}/levels/{id}/reservations`. Das Lagerkonto bezeichnet Variante, Einheit und Lager. Der [Vertrag](../../src/Modules/Inventory/Contracts/MaterialJournal.cs) wird über die [Materialrouten](../../src/Api/MaterialEndpoints.cs) angeboten. Die Auftragsprüfung erfolgt über Projects für dieselbe Gesellschaft und denselben Kunden.

## Lesen

| Methode und Pfad relativ zur Basis | Antwort |
| --- | --- |
| GET `?order=AU-207&closed=false&after={id}` | `items` mit bis zu 25 Reservierungen, neueste Kennung zuerst. `next` ist die exklusive Fortsetzung. Alle Filter sind optional. Standardmäßig erscheinen offene Reservierungen. Die Auftragsnummer wird vollständig verglichen. |
| GET `/{reservationId}?before={revision}` | `reservation` mit aktuellem Stand und `steps` mit bis zu 25 Schritten absteigend. Für die vorherige Seite `earlier` als exklusives `before` senden. Nur eine Ausgabe besitzt eine `movement`-Sequenz im [Bewegungsjournal](BESTANDSBEWEGUNGEN-V1.md). |

`HeldStock` enthält `id`, `revision`, `placeId`, `order` mit Kunden- und Auftragskennung und Auftragsnummer, `serial`, `batch`, `initial`, `quantity`, `picked`, `issued`, `released`, `reason` und `createdAt`. Alle Mengen sind Dezimalzeichenfolgen mit Punkt und bis zu sechs Nachkommastellen. Die Restbindung `quantity` umfasst die vorbereitete Menge `picked`. Es gilt `initial = quantity + issued + released`. Bei `quantity = 0` ist die Reservierung abgeschlossen.

## Schreiben

Jeder POST benötigt eine frische UUID als `requestId`, `order` mit genau `customerId` und `orderId`, eine positive `quantity` und eine `reason` mit höchstens 300 Zeichen. Die Antwort ist der aktuelle Stand des Vorgangs. Kennzeichen und Auftrag bleiben nach Anlage gebunden.

| Pfad | Weitere Felder | Obergrenze und Wirkung |
| --- | --- | --- |
| Basis | `placeId`, je nach Artikel `serial` und `batch` | Freier Eigenbestand des Platzes und Kennzeichens. Legt Revision 1 an. |
| `/{reservationId}/pick` | `revision`, `placeId` | Noch unkommissionierte Restbindung. Erhöht `picked`. |
| `/{reservationId}/put-back` | `revision`, `placeId` | Vorbereitete Menge. Verringert nur `picked`. |
| `/{reservationId}/issue` | `revision`, `placeId`, `sequence` des Lagerkontos | Vorbereitete Menge. Verringert `picked`, `quantity` und Eigenbestand in einer Transaktion und verknüpft Auftrag und Herkunft. |
| `/{reservationId}/release` | `revision` | Noch unkommissionierte Restbindung. Erhöht den freien Bestand. |

Seriennummern sind unteilbar. Die Ausgabe bucht aus den Zugangsschichten am reservierten Platz. Die Rücknahme über das Journal ist eine eigene Bestandsbewegung. Die Reservierung dokumentiert weiterhin die ursprünglich erfolgte Ausgabe.

## Rechte und Wiederholung

Erforderlich sind die Gesellschaftszuordnung, Lagerzugriff, `inventory.stock.read`, `catalog.products.read`, `projects.orders.read`, `crm.customers.read` und `inventory.stock.reserve`. Änderungen erfordern Schreibzugriff am Lager, Ausgaben zusätzlich `inventory.stock.post`. Ohne Zugriff auf Aufträge zeigen Bestandsansichten nur die Mengen. Die Datenbank prüft Mandant, Gesellschaft, Lager, Akteur und den Schreibmodus.

Alle Änderungen verwenden dieselbe Sperre für den Materialbestand einer Gesellschaft. Eine Wiederholung mit gleicher Kennung, Akteur, Bezugsdaten und normalisiertem Inhalt liefert den aktuellen Stand. Die absichtlich zusammengehörigen Einträge für Ausgabe und Abgang verwenden eine gemeinsame Kennung. Eine unabhängige Bestandsbewegung darf diese Kennung nicht wiederverwenden. Bei unklarer Rückmeldung zuerst Verlauf und Journal lesen.

Ungültige Eingaben ergeben 400, fehlende Rechte 403 und unbekannte oder nicht sichtbare Datensätze 404. Bei 409 Auftrag, Platz, Menge, Revision und im Ausgabefall die aktuelle Sequenz erneut prüfen. Eine veraltete Eingabe nicht automatisch auf einen neuen Stand übertragen.
