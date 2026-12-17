# Kalkulation V1

[Verträge](../../src/Modules/Sales/Contracts/Calculations.cs) · [Engine](../../src/Modules/Sales/Application/CostEngine.cs) · [Rechenregel](../../src/Modules/Sales/Application/CostMath.cs) · [Prüfung](../testing/P03-01-ACCEPTANCE.md) · [Angebote](QUOTES-V1.md)

## Operationen

Basis ist `/api/v1/tenants/{tenantId}/sales`. Die Routen verlangen eine aktuelle Kontositzung und Mitgliedschaft. Interne Berechnungen verlangen gemeinsam `sales.costs.read` und `catalog.purchase.read`. `sales.costs.configure` und `sales.costs.calculate` sind voneinander unabhängig und setzen für die jeweilige Aktion beide Leserechte voraus.

| Methode und Pfad | Wirkung |
| --- | --- |
| `GET /cost-policy` | Aktuelle Rechte und ggf. Vorgabe. Bei reinem Voranschlagsrecht bleibt die Vorgabe leer. |
| `PUT /cost-policy` | Neue Version mit erwarteter Revision, zunächst 0. Unterstützt EUR, USD, GBP und CHF. Positive Lohn- und Verrechnungssätze, Mindestmarge in Basispunkten von 0 bis 9999, Begründung bis 240 Zeichen. |
| `POST /calculations` | Rechenstand mit Anfrage-ID, Vorgaberevision, Preisdatum, Titel, Zuschlägen und mindestens einer direkten Position oder einer Leistungsfassung. Bis 256 KiB. |
| `GET /calculations`, `GET /calculations/{id}` | Interne Liste bzw. Stand mit Bezug, Eingaben, historischen Sätzen, Rechenregel, Kostenansätzen, Staffel, Preisquellen, Ergebnis und etwaigen Lücken. |
| `GET /estimates`, `GET /estimates/{id}`, `GET /estimates/{id}/pdf` | Separates Recht `sales.estimates.read`. Nur Kundensicht und ausdrücklich unverbindliches PDF. |

Listen verwenden bis zu 25 Einträge pro Seite und `?after={next}`. Ein wiederholter, inhaltlich identischer Rechenauftrag desselben Kontos im selben Mandanten liefert den vorhandenen Stand. Dieselbe Anfrage-ID mit anderer Eingabe oder eine überholte Vorgabe ergibt 409. Fehlerhafte Preiseinheiten und ungültige Staffeln ergeben 400. Ein gespeicherter Stand mit fehlenden Grundlagen oder zu niedriger Marge ist fachlich gesperrt. Die zugehörige externe Ressource fehlt.

Beispiel mit einer Staffel und einem eigenen Stundensatz. Dezimalangaben sind Zeichenketten mit Punkt. Datumsangaben sind Kalendertage.

```json
{
  "requestId": "974115e7-572f-4f2c-9384-a9ee91fbc304",
  "policyRevision": 1,
  "priceDate": "2026-03-04",
  "title": "Hof mit Montage",
  "terms": { "overheadBps": 0, "riskBps": 0, "profitBps": 0, "discountBps": 0 },
  "items": [
    { "kind": "material", "name": "Anker", "quantity": "10", "unit": "Stk", "priceUnit": "10",
      "amount": "120", "bands": [{ "from": "10", "amount": "100" }] },
    { "kind": "labor", "name": "Montage", "quantity": "2", "unit": "H", "priceUnit": "1", "rate": "63" }
  ]
}
```

Eine optionale Quelle `standard` enthält `assemblyId`, `editionId`, `quantity` und ggf. `rate`. Sie verlangt zusätzlich `catalog.products.read` und `catalog.assemblies.read`. Auflösung über den [Katalog](CATALOG-V1.md) mit der festgelegten Stücklistenfassung. Je Variante gilt der erste gültige Einkaufspreis des Vergleichs zum Preisstand. Berechnungsbasis ist der rabattierte Nettobetrag für die gesamte Bezugsmenge. Währung, Einheit und Variante müssen übereinstimmen. Zeitsummen werden von Minuten in Stunden umgerechnet. Verkaufspreise ersetzen keine fehlenden Einkaufspreise.

## Rechenregel `net-cost-v1`

1. Je Position gilt Menge mal Betrag geteilt durch Preiseinheit. Bei bis zu 16 streng steigenden Staffeln gilt die höchste erreichte Untergrenze einschließlich der Schwelle für die gesamte Menge. Für Lohn getrennt Stunden mal Lohnkosten und Stunden mal Verrechnungssatz ermitteln. Ein eigener Satz ersetzt nur den zweiten Wert. Manuelle Beträge bis vier, Mengen und Preiseinheiten bis sechs Nachkommastellen. Bis 100 aufgelöste Positionen.
2. Direkte Kosten sind Material, Lohnkosten, Fahrt und Fremdleistungen. Den prozentualen Gemeinkostenzuschlag ausschließlich auf diese Summe anwenden. Selbstkosten sind direkte Kosten plus fixe und prozentuale Gemeinkosten.
3. Die Verrechnungsbasis ersetzt in den Selbstkosten die Lohnkosten durch die verrechneten Stundenbeträge. Risiko auf die Verrechnungsbasis, Gewinn auf Basis plus Risiko, Rabatt auf die Summe einschließlich Risiko und Gewinn. 100 Basispunkte entsprechen einem Prozent. Zuschläge höchstens 1000 %, Rabatt unter 100 %.
4. Positionsbeträge sowie jede Zuschlags- und Abzugsstufe mit Dezimalarithmetik auf Cent runden. Exakte Hälften vom Nullpunkt weg. Nichtpositive Kosten, Basis- oder Endbeträge werden abgewiesen. Die Mindestmarge ist erreicht, wenn `(netto − Selbstkosten − Risiko) × 10000 ≥ netto × minimumBps`. Erst die angezeigte Prozentzahl wird auf vier Stellen gerundet.
5. Die externe Summe wird proportional zu den direkten Verrechnungsbeträgen verteilt. Für jede Position den gerundeten kumulierten Anteil am Gesamtbetrag abzüglich der schon zugewiesenen Centbeträge ansetzen. Fixe Gemeinkosten bleiben intern. Die letzte direkte Position gleicht den Rundungsrest aus.

## Protokoll und Grenzen

`sales.cost_policy`, `sales.calculation` und `sales.estimate` sind für die Laufzeit nur ergänzbar. Vorgaben, abweichende Sätze, Regel, Sperrgrund, anwendendes Konto und Zeitpunkt bleiben nachvollziehbar. Kein Übergehen der Mindestmarge. Der Dienst liest die Quellen über ihre jeweiligen Schnittstellen und prüft beim Schreiben erneut Mitgliedschaft, Rechte und Vorgaberevision. Die Anwendung speichert Berechnung und gegebenenfalls Kundensicht in einer Transaktion. Verschiedene Katalogabfragen bilden keine verteilte Transaktion. Die tatsächlich verwendeten Preis-IDs und Fassungen bleiben im internen Ergebnis. Die Datenbank beschränkt Zugriffe je Mandant und Operation. Bei reiner Voranschlagsabfrage hat die Operation keinen Zugriff auf die internen Tabellen.

Eine automatisch erzeugte PDF-Datei bildet den gespeicherten Stand ab. Titel und Texte direkter Positionen werden übernommen. Interne Kalkulation und Einstandspreise werden nicht als zusätzliche Felder ausgegeben. Ein externer Betrag kann bei fehlendem Aufschlag dem Einstandspreis entsprechen. Kein Versand, keine steuerliche Freigabe und keine Angebotsannahme.
