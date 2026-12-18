# Inventur V1

Basis `/api/v1/tenants/{tenantId}/inventory/companies/{companyId}/warehouses/{warehouseId}/counts`. Siehe [Routen](../../src/Api/CountEndpoints.cs) und [Verträge](../../src/Modules/Inventory/Contracts/StockCounts.cs). Der Aufruf erfolgt im aktiven Mandanten mit Gesellschaftszuordnung, Zugriff auf das Lager und den Rechten `catalog.products.read`, `inventory.stock.read` und `inventory.counts.read`.

## Liste und Verlauf

- GET liefert je Vorgang den jüngsten Stand. Standard sind offene Differenzen. Mit `closed=true` erhält man Übereinstimmungen und entschiedene Fälle. `items` enthält bis zu 25 Einträge in absteigender Reihenfolge der Kennung. Für die nächste Seite `next` als exklusives `after` übergeben. `record` und `approve` beziehen sich auf das Lager.
- GET `/{countId}` liefert `row`, die aktuelle Kontosequenz `currentSequence`, `stale`, `canRecount`, `canReview`, `participated` und bis zu 25 Schritte in `history`, neueste Revision zuerst. Für frühere Schritte `earlier` als exklusives `before` übernehmen. Die aktuelle Zeile bleibt erhalten. `stale` sperrt die Freigabe. Verwerfen ist mit `canReview` weiterhin möglich.
- Jeder Schritt nennt Revision, Bestandssequenz, Soll, Ist, Differenz, Aktion, Grund, handelnde Person und UTC-Zeitpunkt. Bei Freigabe verweist `posting` auf die Sequenz im [Bewegungsjournal](BESTANDSBEWEGUNGEN-V1.md) des Kontos `row.accountId`.

## Erfassen

Schreibzugriff am Lager und `inventory.counts.record` sind für Suche, Zählung und Nachzählung erforderlich. Ein Code erweitert den Zugriff nicht.

1. POST `/scan` mit `placeId`, `kind` (`barcode` oder `qr`) und `code`. Ergebnis sind Konto, Etikett, Artikel, Einheit, Platz, Bestandssequenz und Stand der Kennzeichenregeln. Der Sollwert bleibt bis zur Zählung ausgeblendet. Die Kamera liefert ausschließlich den Code. Die API nimmt keine Bilder an.
2. POST an die Basis mit unverändertem `scan`-Objekt, `accountId`, `labelId`, `sequence`, `tracking`, `requestId`, `quantity` und `reason`. Ist `needsSerial` oder `needsBatch` gesetzt und das entsprechende Kennzeichen nicht auf dem Etikett hinterlegt, zusätzlich `serial` oder `batch` übergeben. Kennzeichen eines Etiketts lassen sich nicht ersetzen. Die Zuordnung wird erneut geprüft.
3. POST `/{countId}/recounts` mit `requestId`, letzter `revision`, aktueller `sequence` aus `currentSequence`, `quantity` und `reason`. Die neue Revision vergleicht mit dem aktuellen Stand. Eine geänderte Kennzeichenregel verlangt Verwerfen und einen neuen Scan.

Mengen sind Dezimalstrings zwischen `0` und `999999999.999999` mit Punkt und bis zu sechs Nachkommastellen. Bei Serienführung sind nur null oder eins zulässig. Der Vergleich umfasst den Eigenbestand am Platz einschließlich gebundener Mengen für genau diese Kennzeichen. Ältere Buchungen ohne Platz gelten am ursprünglichen Platz. Übereinstimmung schließt den Vorgang ohne Buchung. Pro Konto, Platz und Kennzeichen darf nur eine Differenz offen sein.

## Entscheiden

POST `/{countId}/reviews` mit `requestId`, `revision`, `decision` (`approve` oder `reject`) und `reason`. Erforderlich sind Schreibzugriff am Lager, `inventory.counts.approve` und `inventory.stock.post`. Niemand, der an einer der Zählungen beteiligt war, darf entscheiden. Bei `approve` prüft der Server die Bestandssequenz und Kennzeichenregeln. Er bucht die Differenz als Zugang oder Abgang mit dem Grund und der Inventurkennung. Abgang, Herkunft und gebundene Mengen werden gemeinsam geprüft. Bei `reject` bleibt der Bestand unverändert.

Alle Änderungen verwenden eine neue UUID als `requestId` und einen Grund mit höchstens 240 Zeichen. Dieselbe Anfrage derselben Person liefert bei Wiederholung den aktuellen Vorgang. Eine abweichende Wiederholung schlägt fehl. Fehler umfassen 400 für ungültige Daten, 403 für fehlende Rechte, 404 bei nicht zugänglichem Lager, unbekanntem Code oder fremdem Platz sowie 409 bei einem Konflikt mit dem gespeicherten Stand.
