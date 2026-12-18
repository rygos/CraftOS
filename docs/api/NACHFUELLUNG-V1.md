# Nachfüllung V1

Basis `/api/v1/tenants/{tenantId}/inventory/companies/{companyId}`. Die [Lagerstruktur](LAGERSTRUKTUR-V1.md) liefert Vorschläge. Der [Buchungsbefehl](BESTANDSBEWEGUNGEN-V1.md) bestätigt eine Umlagerung. Vertragsquellen sind [Warehouses.cs](../../src/Modules/Inventory/Contracts/Warehouses.cs) und [MaterialJournal.cs](../../src/Modules/Inventory/Contracts/MaterialJournal.cs).

## GET `/warehouses/{warehouseId}`

Pro Seite höchstens 25 Lagerartikel. Für die nächste Seite `?after={next}` verwenden. Der Wert `items[].refill` ist null, wenn das Lager kein Fahrzeug oder keine Baustelle ist, das Ziel inaktiv ist oder kein Fehlbestand vorliegt. Andernfalls enthält er `missing`, `status` und gegebenenfalls `source`. Mengen sind Dezimalzeichenfolgen mit Punkt und bis zu sechs Nachkommastellen. Lesen schreibt weder eine Buchung noch einen Auftrag.

- `missing` ist der positive Unterschied zwischen `stock.limits.target` und `stock.available`. Der frei verfügbare Eigenbestand berücksichtigt aktive Reservierungen. Meldebestand, offene Bestellungen und Konsignationsware fließen nicht ein.
- `ready` deckt die ganze Fehlmenge, `partial` einen Teil. `source` enthält `accountId`, `warehouse`, `name`, letzte Buchungsnummer `sequence`, Schwellenrevision `revision`, abgebbare Menge `supply` und vorgeschlagene Menge `quantity`.
- `restricted` bedeutet fehlendes Buchungsrecht am Ziel oder allgemein. `safety` bedeutet fehlende Freigabe von Artikel oder Zielplatz. `unavailable` bedeutet, dass keine nutzbare Quelle ermittelt wurde. In allen drei Fällen ist `source` null.

Die Quelle ist ein buchbares Haupt- oder Außenlager in derselben Gesellschaft mit gleicher Artikelkennung, Variante und Einheit. Abgebbar ist der freie Bestand abzüglich eines aktiven Mindestbestands, mindestens null. Die Vorschlagsmenge ist durch Fehlmenge, abgebbare Menge und Restkapazität bis 999999999,999999 begrenzt. Bei Seriennummern zählen nur ganze Geräte. Zuerst gilt die höchste Deckung, dann dieselbe Niederlassung und zuletzt das ordinal kleinste Kürzel. [Berechnung und Auswahl](../../src/Modules/Inventory/Infrastructure/Refills.cs).

## POST `/levels/{sourceAccountId}/movements`

Erst nach Prüfung und Bestätigung senden. `GET /levels/{sourceAccountId}/journal` liefert die freien Bestände in `labels` sowie buchbare Plätze in `destinations`. Nur eigene Ware mit `supplierId` null und positivem `free` auswählen. Je Kombination aus Platz, Charge und Seriennummer eine Buchung. Im Beispiel stehen die UUIDs für die konkrete Buchung, Quellplatz, Zielkonto und Zielplatz.

```json
{
  "requestId": "f9301c07-8eee-424c-83ea-30756fc81051",
  "sequence": 2,
  "kind": "move",
  "unit": "STK",
  "placeId": "0ca546d6-a62e-400d-85f0-02ab1d9aeded",
  "quantity": "7",
  "reason": "Nachfüllung BUS-3",
  "target": {
    "accountId": "63144ab0-fe55-42c6-bc16-23d67bca4a41",
    "placeId": "f30f8533-9444-427e-a751-a887c3f321c2",
    "sequence": 1,
    "refill": { "source": 1, "target": 1 }
  }
}
```

`target.refill.source` entspricht `refill.source.revision`, `target.refill.target` entspricht `stock.limits.revision` am Ziel. Beide müssen positiv sein. `serial` und `batch` sind je nach Kennzeichenregel mitzusenden. Eine gewöhnliche Umlagerung ohne `refill` behält ihren bisherigen Vertrag.

Der Host prüft unter der gemeinsamen Bestandssperre erneut Rechte, beide Buchungsnummern, Schwellen, Deckung, Platz, Kennzeichen, Freigaben und Verfügbarkeit. `inventory.stock.post` ersetzt keine Lagerzuordnung. Beide Bewegungen werden gemeinsam gespeichert. 200 liefert den aktuellen Quellsaldo. Das Ziel neu lesen. Bei unklarer Antwort mit derselben `requestId` und denselben Daten wiederholen. Ungültige Form oder Einheit ergibt 400, fehlende Berechtigung 403, ein nicht sichtbares Konto 404 und ein geänderter Stand oder eine Übermenge 409. Bei einem Konflikt den Bedarf neu laden.
