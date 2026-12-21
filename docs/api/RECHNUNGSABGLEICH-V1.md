# Rechnungsabgleich V1

[Bedienung](../user/RECHNUNGSABGLEICH.md) · [Prüfung](../testing/P04-15-ACCEPTANCE.md) · [Rechnungseingang](ELECTRONIC-INVOICES-V1.md) · [Bestellwesen](BESTELLUNGEN-V1.md) · [Projektakte](PROJECTS-V1.md)

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}/billing/companies/{companyId}`. Die Beleg-ID ist die `incomingId` des archivierten Eingangs. Die ID der Übergabe ist davon verschieden.

| Aufruf | Wirkung |
| --- | --- |
| GET `/purchases?after={id}` | Liefert pro Seite bis zu 25 übergebene Referenzen. Bei Vergleichsrecht enthält `matched` die bereits zugeordneten Eingangs-IDs dieser Seite. Sonst ist `canCompare` falsch und `matched` null. |
| GET `/purchases/{incomingId}/match` | Prüft die Belege ohne Buchung. Eine bestehende Zuordnung behält ihre ursprünglichen Mengen, Preise und Lieferscheine. Den Freigabestand liest der Host aus der Projektakte. |
| POST `/purchases/{incomingId}/match` | Prüft Belege und Rechte erneut, ordnet bei Übereinstimmung die Lieferungen zu und erfasst offene Projektkosten. Liefert den Vergleich mit aktuellem Status. |

## Eingabe und Berechtigungen

Die Liste verwendet die [Leserechte für die Rechnungsübergabe](ELECTRONIC-INVOICES-V1.md). Für den Vergleich werden zusätzlich zu `billing.invoices.read`, `crm.customers.read`, `crm.addresses.read` und `billing.purchases.read` die folgenden Rechte benötigt.

- `billing.incoming.read`, `catalog.products.read` und `inventory.stock.read`.
- `purchasing.orders.read`, `purchasing.suppliers.read`, `purchasing.agreements.read`, `purchasing.receipts.read` und `purchasing.claims.read`.
- `projects.directory.read`, `projects.orders.read`, `projects.costs.read` und `crm.properties.read`. Betroffene Projektakten müssen vollständig und die verwendeten Lagerplätze sichtbar sein.

Für die Bestätigung sind `purchasing.orders.edit` und `billing.incoming.transfer` erforderlich. Für neue Projektwerte kommt `projects.values.edit` hinzu. Die Freigabe über die Projektakte erfordert Kostenleserecht und `projects.values.approve` bei einer anderen Person. Ein Vergleich enthält keine Bankverbindung und keine Originaldatei.

Der POST übernimmt `orderId`, `revision`, `digest` und `receiptKey` aus dem GET sowie `confirmed: true`. `accounts` enthält genau einen Eintrag je **Bestellposition mit Projektanteil**. Jeder Eintrag enthält die numerische `position` und die `packageId` aus `account.target` oder einer zulässigen `account.options`-Zeile. Für eine reine Lagerrechnung ist `accounts` ein leeres Array. Der Client liefert weder Preise und Mengen noch Freigaben oder Projektkosten.

`digest` bindet das Rechnungsoriginal, `revision` die Bestellfassung und `receiptKey` die vorgeschlagenen Lieferpositionen mit ihren Teilmengen. Der Schlüssel ist ein serverseitig erzeugter Vergleichswert, den der Client unverändert zurückgibt. Nach einem Austausch der Lieferung ist die alte Auswahl auch bei gleicher Gesamtmenge ungültig.

## Belege und Kontierung

Der [Host](../../src/Host/Web/InvoiceMatching.cs) verbindet die Verträge der drei Module. Billing prüft den archivierten Eingang und die einmalige Übergabe. Purchasing vergleicht den Absender mit der in der Bestellung festgehaltenen Lieferantenfassung, die Artikel mit den Bedarfen und die Lieferungen mit ihren tatsächlichen Lagerbuchungen und Reklamationen. Projects prüft das Arbeitspaket unter der aktuellen Projektrevision und übernimmt den **Nettobetrag der Rechnungsposition**. Die Module greifen nicht gegenseitig auf Tabellen zu.

- Unterstützt sind geprüfte Rechnungen vom Typ 380 ohne Vorbeleg oder geplante Lieferung. Der Bestellbezug gilt je Gesellschaft für eine versandte oder bestätigte Bestellung. Der Bestelltag darf nicht nach dem Rechnungstag liegen.
- Eine Zeile muss über Bezeichnung, Artikelnummer oder Lieferantenartikelnummer eindeutig sein. Wiederholte Zuordnungen auf dieselbe Bestellposition innerhalb einer Rechnung sind gesperrt. [Einheiten und Rechenweg](../../src/Modules/Purchasing/Application/MatchingRules.cs) berücksichtigen Preisbasis und Rahmenrabatt. Shopnettopreise enthalten ihre Konditionen bereits. Positionsbeträge werden kaufmännisch auf Cent gerundet. Auch die letzte Teilrechnung muss den offenen Nettowert exakt ausgleichen.
- Nur angenommene, bei Lagerbezug tatsächlich gebuchte Eingänge zählen. Pro Lieferscheinzeile werden nicht zurückgenommene Reklamationen und zuvor zugeordnete Mengen abgezogen. Die Zuordnung erfolgt nach Eingangstag und ID. Die Reservierung für einen Auftrag verbraucht keine Rechnungsmenge.
- Bei einer Abweichung liefert der GET ein `problem` am Beleg oder an der Zeile. `canConfirm` ist falsch. Solange keine Bestätigung vorliegt, wird der Vergleich bei jedem Lesen neu berechnet. Es gibt keine automatische Toleranz und keine Teilfreigabe einer abweichenden Rechnung.
- Der freigegebene Materialplan bestimmt das Arbeitspaket. Bei direktem Projektbedarf muss ein Paket desselben Projekts mit Auftragsbezug gewählt werden. Eine geänderte Planquelle, ein fehlendes Ziel oder eine bereits geschlossene Akte sperren neue Kosten.

## Wiederholung und Fehler

Der Einkauf serialisiert die erneute Prüfung mit Lieferungen und Reklamationen je Mandant und Gesellschaft. `purchasing.invoice_match` speichert die Zuordnung einmal je Eingang, einschließlich Bestellfassung, Positionen, Lieferanteilen, gewählten Zielen, Zeitpunkt und Konto. Die Projektakte fasst die offenen Kosten je Projekt in einer eigenen Revision zusammen. Das Feld `purchase` belegt Eingang, Rechnungsposition, Bestellung, Auftrag und Lieferscheinzeilen. Ein Wert bleibt bis zur Fremdfreigabe in Prüfung.

Die beiden Schreibschritte haben eigene Transaktionen. Bei einer Unterbrechung kann `matchedAt` bereits gesetzt und `account.recorded` noch falsch sein. Den Stand erneut lesen, Konflikte in der Projektakte klären und mit den gespeicherten Zielen fortsetzen. Bereits erfasste Werte werden über Eingang und Bestellposition wiedererkannt. `account.approved` folgt der Projektfreigabe. Ein identischer erneuter POST erzeugt keinen weiteren Wert.

| HTTP | Behandlung |
| --- | --- |
| 400 | Fehlende Bestätigung, ungültige Zuordnungen oder unbekannte Eingabefelder korrigieren. |
| 403 | Gesellschaft, Kostenrechte, Projektumfang und Sichtbarkeit der Lieferorte prüfen. |
| 404 | Sichtbaren, geprüften und an den Einkauf übergebenen Eingang verwenden. |
| 409 | Abweichung, veralteter Stand, belegte Quelle oder widersprüchliches Ziel. Aktuellen Stand lesen und vor erneutem Bestätigen prüfen. |
| 503 oder Verbindungsabbruch | Nach Wiederanlauf per GET feststellen, welche Schritte bereits gespeichert sind. |

Der Ablauf erzeugt keine Überweisung, Finanzbuchung, automatische Lieferantengutschrift oder nachträgliche Änderung einer abgeschlossenen Kostenübernahme. Spätere Retouren und Korrekturen müssen anhand der verknüpften Quellen gesondert behandelt werden.
