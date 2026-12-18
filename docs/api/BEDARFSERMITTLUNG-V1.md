# Bedarfsermittlung V1

Basis `/api/v1/tenants/{tenantId}/inventory`. Mit der gewählten Gesellschaft beginnt der Kontopfad `L = /companies/{companyId}/levels`. Das Lagerkürzel ist ein fachlicher Schlüssel pro Gesellschaft. Für Lager mit Orten und Plätzen gilt zusätzlich [Lagerstruktur V1](LAGERSTRUKTUR-V1.md).

| Methode und Pfad | Eingabe und Ergebnis |
| --- | --- |
| GET `/access` | Zugeordnete Gesellschaften, getrennte Schalter `levels`, `post` und `prepare`. |
| GET `L` | Bis 25 Vorschläge einschließlich gedeckter oder pausierter Positionen, neueste Kennung zuerst. Filter `warehouse`, Folgeaufruf mit `after=next`. Die Seiten bilden keinen gemeinsamen eingefrorenen Stand. |
| POST `L` | `StartStock` mit Aufrufkennung, Lagerkürzel, Artikel, aktiver Variante, Einheit und Schwellen mit Revision 0. Liefert den neuen Saldo mit Sequenz 0 und Schwellenfassung 1. |
| GET `L/{id}` | Saldo, letzte 25 Schwellenfassungen und bis zu 25 Bewegungen absteigend. Bei `earlier` mit `before=earlier` ältere Buchungen abfragen. |
| POST `L/{id}/policies` | `SetLevels` mit aktueller Revision, drei Grenzen, aktivem Zustand und Begründung. Unveränderte Einstellungen sind unzulässig. |
| POST `L/{id}/movements` | `PostStockEntry` mit Aufrufkennung, aktueller Sequenz, positiver Menge und Grund. Ohne Lagerstruktur gilt `kind` gleich `in` oder `out`. Bei zugeordneten Lagern sind Platz und gegebenenfalls Lieferant nötig. Nur eigene Mengen zählen zum Saldo. |
| GET `L/{id}/proposal` | Verfügbar, Zulauf, vorgemerkt, Planbestand, Vorschlag, Zustand und unabhängige Warnung `belowMinimum`. |
| POST `L/{id}/demands` | `TakeProposal` mit aktuellem Stand, Aufrufkennung, Vorschlagsmenge, Lieferant, Lieferantenartikelnummer, Nettopreis und Bedarfstermin. Liefert den [Bedarfsbeleg](BESTELLUNGEN-V1.md), bei einer Wiederholung gegebenenfalls mit inzwischen verknüpfter Bestellung. |

Die Feldnamen stehen in [Inventory](../../src/Modules/Inventory/Contracts/StockLevels.cs) und [Purchasing](../../src/Modules/Purchasing/Contracts/Replenishment.cs). Unbekannte Eingabefelder sind unzulässig. Für Mengen Dezimaltext mit Punkt, höchstens sechs Nachkommastellen und höchstens `999999999.999999` verwenden. Die Weboberfläche nimmt auch ein Komma an. Die Grundmenge ist null. Eine Variante kann je Lager und Gesellschaft nur einmal mit ihrer festen Einheit eingerichtet werden.

```json
{
  "revision": 0,
  "minimum": "4",
  "reorder": "10",
  "target": "24",
  "enabled": true,
  "reason": "Verbrauch der letzten zwei Montagewochen"
}
```

## Berechnung und Wiederholung

`minimum <= reorder < target`. `available = onHand - reserved`. `reserved` ist die Summe der noch gebundenen eigenen Mengen über alle Plätze des Kontos. Siehe [Bestandsbewegungen](BESTANDSBEWEGUNGEN-V1.md). Unter dem Minimum ist der verfügbare Bestand kritisch. Für `projected` werden exakt gleichartige Lagerpositionen derselben Gesellschaft, Variante und Einheit betrachtet. Aus offenen Bedarfen und ihrer höchstens einen Bestellzuordnung wird die letzte Stufe ermittelt. `sent` und `confirmed` zählen zu `incoming`, `declined` entfällt, die übrigen Positionen zählen zu `pending`. Projektpositionen ohne Lager zählen nicht. Nach einem [Wareneingang](WARENEINGANG-V1.md) ist `incoming` die verbleibende Liefermenge einschließlich abgewiesener Teile zuzüglich der freigegebenen, noch nicht gebuchten Menge. Die Bestandsbuchung verschiebt diese Menge von `incoming` zu `available`. Ungeprüfte und gesperrte Teile zählen in keiner der beiden Größen.

1. Deaktivierte Schwellen ergeben `paused`. Bestehen andere offene Einheiten, ergibt die aktive Position `unit`.
2. Sonst gilt `projected = available + incoming + pending`. Bei `projected <= reorder` lautet der Zustand `needed` und die Menge `target - projected`.
3. Bei höherem Planbestand lautet er `covered`, wenn der verfügbare Bestand höchstens die Meldeschwelle erreicht, sonst `enough`. Außer bei `needed` bleibt die Vorschlagsmenge null. Das Lesen erzeugt keine Zeile.

Beim Übernehmen prüft Purchasing unter derselben gesellschaftsbezogenen Transaktionssperre wie Inventory die Mengen, Schwellenfassung und Bewegungssequenz erneut. Die Bedarfszeile bewahrt den Herkunftsbezug `stockSource`. Gleichlautende Wiederholungen mit derselben `requestId` binden die Menge einmal. Mit abweichenden Daten oder veraltetem Stand gilt 409. Für eine Schwellenänderung gilt die letzte `revision`. Nach unklarer Antwort den Verlauf prüfen.

## Zugriff

Erforderlich sind die eigene Mitgliedschaft, `inventory.stock.read`, `catalog.products.read` und für jeden Kontozugriff die Gesellschaftszuordnung. Zum Einrichten und Ändern gilt `inventory.levels.edit`, für Mengen `inventory.stock.post`. Die Übernahme verlangt zusätzlich `purchasing.orders.read`, `purchasing.orders.edit`, `purchasing.suppliers.read` und `purchasing.agreements.read`. Die Bestellfreigabe bleibt getrennt.

Die Leseantworten der Bedarfsermittlung enthalten keine Einkaufspreise und keine Lieferantenkonditionen. Einheiten oder Zuordnungen außerhalb der Eingaberegeln führen zu 400, fehlende Berechtigung zu 403 und im gewählten Kontext unbekannte Daten zu 404. Eine Überziehung, doppelte Einrichtung oder veraltete Übernahme wird mit 409 abgewiesen. Die [Bedienung](../user/BEDARFSERMITTLUNG.md) beschreibt den Wiederanlauf.
