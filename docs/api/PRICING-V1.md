# Katalogpreise v1

[Verträge](../../src/Modules/Catalog/Contracts/Pricing.cs) · [HTTP-Routen](../../src/Api/PricingEndpoints.cs) · [Regeln](../../src/Modules/Catalog/Infrastructure/PricingRules.cs) · [Bedienung](../user/PREISE.md)

Basis `/api/v1/tenants/{tenantId}/catalog/variants/{variantId}/pricing`. Persönlicher Zugang und aktuelle Mitgliedschaft. Alle Abfragen erfordern `catalog.products.read` und ein im Mandanten sichtbares Ziel. Änderungen sind nur für aktive Varianten zulässig.

| Methode und Zusatzpfad | Vertrag |
| --- | --- |
| GET ohne Zusatz | Einheit, Währung, verfügbare Gebinde und Bedienrechte. Kein Preis enthalten. Lieferantenschlüssel nur mit Einkaufsleserecht. |
| POST `/basis` | `unit` und `currency` einmalig festlegen. Erstellt die Basiseinheit mit Faktor 1. |
| POST `/packs` | `code` und `factor` als Dezimalzeichenkette. Bis zu 64 Gebinde einschließlich Basiseinheit. |
| POST `/editions` | `kind` ist `sale` oder `purchase`. Im Einkauf ist `supplier` das am Artikel hinterlegte Kürzel. Im Verkauf entfällt es. `revision` ist der letzte bekannte Stand dieser Reihe, vor dem ersten Preis 0. Dazu `reason` und `terms`. |
| GET `/history` | `kind` und bei Einkauf `supplier` wie oben. Absteigend bis zu 25 Versionen. Das ausgegebene `beforeRevision` bei Bedarf als gleichnamigen Parameter übergeben. |
| GET `/compare` | `kind` und `on` als Kalenderdatum. Für den Stichtag zählt das größte zulässige `validFrom`, bei gleichem Datum die höchste Revision. Ein Anbieter ohne wirksame Version liefert keine Zeile. |

Einheiten setzen `catalog.products.edit` voraus. Je Preisart gelten `catalog.sale.read` bzw. `catalog.purchase.read` und für die Pflege zusätzlich das jeweilige `.edit`. Die Importberechtigung `catalog.purchase.import` erfordert auch beide Einkaufsrechte. Ein entzogenes Recht verhindert selbst eine erneute Importbestätigung. Preise und Listen sind für die Laufzeitrolle ausschließlich lesbar und einfügbar. Die Zeilensicherheit prüft Mandant und Vorgang. Ein Verkaufszugriff hat keine Sicht auf Einkaufswerte oder Importbelege.

## Preis und Rechenweg

Ein unveränderlicher Stand enthält die Artikelvariante, die Preisart, den Lieferanten bei Einkauf, Revision, Datum, Gebindereferenz, Anzahl, Betrag, Rabatt, Berechnungsregel, Grund, Urheber und UTC-Erfassungszeit. Die unveränderlichen Fremdschlüssel verbinden ihn mit Faktor, Basiseinheit und Währung. In `terms` stehen die folgenden Werte.

| Feld | Zulässiger Wert |
| --- | --- |
| `validFrom` | ISO-Kalenderdatum, Jahre 1900–9998. Kein früherer Beginn als in der vorangehenden Version. |
| `currency` | EUR, CHF, GBP oder USD, identisch mit der Währung der Variante. Keine Umrechnung. |
| `pack`, `quantity` | Hinterlegtes Kürzel mit bis zu 16 Zeichen und ganze Anzahl 1–1.000.000. |
| `amount` | Positiver Nettolistenpreis für alle Gebinde zusammen, unter 100.000.000 mit bis zu vier Nachkommastellen. |
| `discount` | Rabatt in Prozent ab 0 und unter 100, bis zwei Nachkommastellen. Fehlt das Feld, gilt 0. |

Die API transportiert Dezimalwerte in beiden Richtungen als Zeichenketten mit Punkt. Faktoren liegen über 0 und unter 1.000.000 mit maximal sechs Nachkommastellen. Die Basismenge ist auf 1.000.000 begrenzt. Die Regel `net-pack-v1` multipliziert Anzahl und Faktor zur Basismenge und bildet den Nettopreis aus Listenpreis mal (100 minus Rabatt) geteilt durch 100. Der Preis je Einheit ist der Nettopreis geteilt durch die Basismenge. Seine Darstellung rundet auf bis zu 14 Dezimalstellen zur geraden Nachbarziffer bei Gleichstand. Die Sortierung vergleicht die ungerundeten Quotienten per Kreuzprodukt. Bei Preisgleichheit entscheidet das Lieferantenkürzel. Keine Rundung von Rechnungsbeträgen.

## Listenimport

POST `/api/v1/tenants/{tenantId}/catalog/pricing/imports` übernimmt eine Liste unter einer im Mandanten eindeutigen `requestId` (UUID). Dazu `supplier`, `reference` als Änderungsgrund und `lines` mit je `number` (externe Nummer), `variantCode` und `terms`. Grenze von 50 eindeutigen Varianten und 65.536 Byte je Anfrage. Der Host löst jede Nummer für den angegebenen Lieferanten auf. Die gesamte Liste wird in einer serialisierbaren Transaktion angenommen oder verworfen. Die Antwort enthält `requestId`, `supplier` und die erzeugten `priceIds`. Gleiche deserialisierte Eingaben einschließlich Reihenfolge unter derselben ID liefern die vorhandene Quittung. Andere Daten unter derselben ID ergeben einen Konflikt.

Erfolgreiche Aufrufe liefern HTTP 200. Ungültige Werte oder Felder ergeben 400, fehlende Rechte 403, fremde oder unbekannte Referenzen 404, Versions- oder Gültigkeitskonflikte 409 und übergroße Anfragen 413. Beim gleichzeitigen Schreiben in dieselbe Reihe den Stand nach einem Konflikt neu abrufen. Für einen unklaren Importzustand die identische Liste mit ursprünglicher ID wiederholen.

## Zeitlich begrenzte Lieferantenantworten

Die [Preisabfrage](PREISABFRAGE-V1.md) verwendet die Preisbasis und die Gebinde der Variante für den Vergleich im Einkauf. Die Antwort legt keine neue Preisfassung an. Bei einem Ausfall wird kein gespeicherter Listenpreis als aktuelle Lieferantenmeldung ausgegeben.
