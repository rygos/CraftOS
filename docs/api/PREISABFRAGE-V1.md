# Preis- und Verfügbarkeitsabfragen V1

[Verträge](../../src/Modules/Purchasing/Contracts/PriceInquiries.cs) · [Ablauf](../../src/Modules/Purchasing/Application/InquiryDesk.cs) · [Vergleich](../../src/Modules/Purchasing/Application/InquiryRules.cs) · [HTTP-Adapter](../../src/Integrations/Tabular/WholesalePrices.cs) · [Bedienung](../user/PREISABFRAGE.md)

## Einkauf

Basis ist `/api/v1/tenants/{tenantId}/purchasing/companies/{companyId}/inquiries`. Beide POST-Aufrufe erfordern eine aktuelle Mitgliedschaft mit Gesellschaftszugriff, `purchasing.orders.read`, `purchasing.orders.edit`, `purchasing.suppliers.read`, `purchasing.agreements.read`, `catalog.products.read` und `catalog.purchase.read`. `rights.inquiries` in der [Arbeitsliste](BESTELLUNGEN-V1.md) steuert den Einstieg. Antworten sind mit `Cache-Control: no-store` gekennzeichnet.

1. `POST /options` erhält entweder `{"demandId":"<GUID>"}` oder `{"productId":"<GUID>","variantId":"<GUID>"}`. Ohne Variante schlägt CraftOS die aktive Standardvariante oder die erste aktive Variante vor. Beim Bedarf gelten ausschließlich die vorhandene Position und deren Variante. Der Bedarf muss in derselben Gesellschaft offen sein.
2. Die Antwort enthält Artikel, aktive Varianten, gewählte Variante, Basiseinheit, Währung und bei offenen Bedarfen die umgerechnete Menge. `problem` ist leer oder gibt mit `variant`, `basis` oder `unit` den Grund einer Sperre an. `suppliers` enthält nur aktive Lieferanten, deren Nummer am Artikel hinterlegt ist. `source` ist `partner`, `test` oder `missing`. Dieser Aufruf sendet keine Anfrage an einen Lieferanten.
3. `POST` auf die Basis ruft die Angebote ab. Einzelne Antworten sind durch verschiedene, neu erzeugte `requestId` gekennzeichnet. Die Reihenfolge folgt der Lieferantennummer. Frühere Preise, Konkurrenzangebote, Projektdaten und Bestellbeträge werden nicht übertragen.

Beispiel für einen bestehenden Bedarf mit zwei eingerichteten Konten, Platzhalter durch eigene IDs ersetzen.

```json
{
  "target": { "demandId": "<GUID des offenen Bedarfs>" },
  "supplierIds": ["<GUID des ersten Lieferanten>", "<GUID des zweiten Lieferanten>"]
}
```

Für den freien Abruf `target` durch Artikel und gewählte Variante ersetzen und auf oberster Ebene `quantity` ergänzen, etwa `"12.5"`. Zulässig sind positive Dezimalzeichenfolgen bis 999999999,999999 mit Dezimalpunkt und höchstens sechs Nachkommastellen. Bei einem vorhandenen Bedarf darf keine andere Menge mitgesendet werden. Die Menge eines Bedarfs in Gebinden wird mit dem Faktor der Variante in Basiseinheiten umgerechnet.

Pro Abruf sind ein bis acht verschiedene Lieferanten zulässig. Keine URL, Kundennummer, Preise, Einheit oder Währung im Browserauftrag. Unzulässige Eingaben ergeben HTTP 400, fehlende Rechte HTTP 403 oder verborgene Ziele HTTP 404. Geschlossene Bedarfe, fremde Positionen und nicht zugeordnete Lieferanten sind nicht auffindbar. Eine ungeeignete Basis, ein fehlender Zugang oder der falsche Betriebsmodus ergeben HTTP 409. Vor der Ausgabe prüft CraftOS Rechte, offenen Bedarf, Variante und die aktuellen Lieferantenstände erneut.

## Vereinbartes HTTPS-Profil

Jeder ausgewählte Anbieter erhält einen getrennten POST mit Bearer-Authentifizierung und nur den folgenden JSON-Feldern. Das [serverseitige Konto](../operations/LOCAL-BACKEND.md#lieferantenabfragen) gehört genau zur Kombination aus Mandant, Gesellschaft und Lieferant. Die Artikelnummer ist die dieses Anbieters. Der Variantencode muss mit dem Partner vereinbart sein. CraftOS legt keine Preise aus den Antworten im Artikelstamm ab.

```json
{
  "requestId": "cdae93aa-4ac8-4908-b42d-4778f7572d3d",
  "account": "MUSTER-7",
  "article": "WH-15",
  "variant": "STD",
  "quantity": "12",
  "unit": "MTR",
  "currency": "EUR"
}
```

Erwartet wird HTTP 200 mit `application/json` und höchstens 16 KiB Antwortinhalt. Das Feld `request` muss alle sieben Eingabefelder unverändert enthalten. Doppelte, unbekannte oder fehlende Felder sowie ein abweichender Anfragebezug verhindern die Übernahme. Keine Cookies oder Weiterleitungen. Beispiel einer Antwort zum Zeitpunkt des Abrufs mit synthetischen Daten.

```json
{
  "request": {
    "requestId": "cdae93aa-4ac8-4908-b42d-4778f7572d3d",
    "account": "MUSTER-7",
    "article": "WH-15",
    "variant": "STD",
    "quantity": "12",
    "unit": "MTR",
    "currency": "EUR"
  },
  "asOf": "2026-12-19T10:15:00Z",
  "pack": "BUND",
  "priceQuantity": 2,
  "netPrice": "32.50",
  "available": "25"
}
```

- `asOf` ist der Datenstand in UTC mit `Z`. Er darf bei der Auswertung weder in der Zukunft noch zwei Minuten oder länger zurückliegen.
- `pack` verweist auf die Basiseinheit oder ein Gebinde aus dem [Preisstamm der Variante](PRICING-V1.md). `priceQuantity` ist eine ganze Zahl von 1 bis 1.000.000. Anzahl mal Gebindefaktor ergibt die positive Preisbasis `baseQuantity` von höchstens 1.000.000 Basiseinheiten.
- `netPrice` ist der positive, kundenspezifische Nettoendpreis für die gesamte Preisbasis in der angefragten Währung, kleiner als 100.000.000 mit höchstens vier Nachkommastellen. `available` ist der lieferbare Bestand **in Basiseinheiten**, von null bis 999999999,999999 mit bis zu sechs Nachkommastellen. Beide Werte sind Zeichenfolgen mit Dezimalpunkt.
- `unitNet` ist der Quotient aus Nettopreis und Preisbasis, auf höchstens 14 Nachkommastellen gerundet. Für `totalNet` wird die angefragte Menge direkt mit dem Nettopreis multipliziert und durch die Basis geteilt. Erst dieses Ergebnis wird kaufmännisch auf Cent gerundet. Zulässig sind 0,01 bis 999999999999,99. Keine weitere Rabattierung, Währungsumrechnung oder automatische Rundung auf Bestellgebinde. Bei Faktor 5 im Beispiel ergeben sich 10 MTR Preisbasis, 3,25 EUR je MTR und 39,00 EUR für 12 MTR.

## Rücklauf und Ausfall

Die Abfragen laufen parallel mit je drei Sekunden Zeitlimit. HTTP 200 der Einkaufs-API enthält `checkedAt`, `quantity`, `unit`, `currency` und `answers`. In jeder Zeile stehen die Anfrage-ID, Lieferant und Bezugsnummer, Quelle und entweder ein `offer` oder `problem`. Bei gültigen Angeboten kennzeichnet `complete` die vollständige Deckung der angefragten Menge. Die Oberfläche vergleicht hierfür die Gesamtsummen auf Centbasis.

| Problem | Auslöser |
| --- | --- |
| `invalid` | Unpassender Bezug, fehlerhafte Felder oder Mengen, unbekanntes Gebinde oder Zeit in der Zukunft |
| `expired` | Datenstand abgelaufen |
| `timeout` | Zeitlimit überschritten |
| `unavailable` | Verbindungsfehler, HTTP-Fehler, Weiterleitung oder überschrittenes Antwortlimit |
| `changed` | Lieferant während des Abrufs gesperrt oder geändert |

Bei einem Problem ist `offer` vollständig leer. Andere passende Antworten bleiben nutzbar. Es gibt keinen Rückgriff auf Einkaufslisten oder frühere Antworten. Die Anzeige läuft spätestens mit `expiresAt` ab, abgeleitet aus `asOf` plus zwei Minuten. Die Webanwendung berücksichtigt zusätzlich die seit dem Start der Anfrage verstrichene Zeit. Abbruch, Neuabruf und Wechsel der Auswahl entfernen bisherige Werte. Die Webanwendung wartet höchstens zwölf Sekunden auf die gesamte Antwort der Einkaufs-API. Bei einer Unterbrechung kann der Abruf für die bisherige Auswahl wiederholt werden. Die Abfrage ist rein lesend.

## Testbetrieb

Nur bei eingeschaltetem [lokalem Testadapter](../operations/LOCAL-BACKEND.md#lieferantenabfragen) und `purchasing.orders.test` sind Testantworten mit `"test":true` möglich. Ohne `testCase` gilt das Standardbeispiel. Die Werte `changed`, `timeout`, `expired` und `unrelated` verändern gezielt die erste gewählte Antwort in der Reihenfolge der Lieferantennummern. Ein Testauftrag kann keinen konfigurierten Partner aufrufen. Das Profil setzt eine Vereinbarung und technische Prüfung je echtem Partner voraus.
