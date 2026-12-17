# Vertrag, Nachträge und Sicherheiten V1

[Bedienung](../user/NACHTRAEGE.md) · [Auftrag](ORDERS-V1.md) · [Vertragsdaten](../../src/Modules/Projects/Contracts/OrderContracts.cs) · [Sicherheiten](../../src/Modules/Projects/Contracts/ContractSecurities.cs) · [Prüfung](../testing/P03-08-ACCEPTANCE.md)

## Betrieb

Der gemeinsame Pfad lautet `/api/v1/tenants/{tenantId}/projects/customers/{customerId}/orders/{orderId}/contract`. Er setzt ein Betriebskonto, aktive Mitgliedschaft, Gesellschaftszugang, Kundenleserecht, `projects.orders.read` und `projects.contracts.read` voraus. Bei übernommenen Angeboten sind zusätzlich die Leserechte für Adressen, Angebote und Vorlagen erforderlich. Änderungen setzen einen aktiven Kunden voraus. Der Verzeichniseintrag führt `canReadContract`.

| Methode | Wirkung |
| --- | --- |
| `GET` | `order`, `revision`, `rights`, `versions`, `changes` und bei berechtigtem Zugriff `balance`. Ohne erste Vereinbarung sind beide Listen leer. Die jüngste Fassung steht jeweils am Ende. |
| `POST` | Maximal 262144 Byte. Erwartet die zuletzt gelesene `revision` ab 0 und genau eine nachstehende Aktion. Liefert den aktualisierten Stand. Ein Konflikt verlangt erneutes Lesen und Abgleichen. |
| `GET /deeds/{guaranteeId}` | Liefert mit Urkundenrecht die geprüfte Abschrift der betreffenden Bürgschaft einschließlich Verwahrort, Wortlaut, Konto, Erfassungszeit und Prüfsumme. |

| Aktion | Inhalt | Zusätzliches Recht |
| --- | --- | --- |
| `base` | `reference`, `delivery`, `confirmed: true`, bei direktem Auftrag auch `lines`. Nur einmal möglich. | `projects.contracts.edit` |
| `draft` | `baseId` des letzten Stands, `title`, `reason`, `delivery` und vollständige `lines`. Nur ein offener Vorschlag. | `projects.contracts.edit` |
| `send` | `changeId`, `grantId`, `userId`, `digest` und `confirmed: true`. Empfänger muss zum freigegebenen Auftrag gehören und sich von Bearbeitung und Versand unterscheiden. | `projects.contracts.send` und `portal.cases.share` |
| `withdraw` | `changeId` und interner `reason`. Auch nach Entzug des Vorgangs zum Beenden des offenen Nachtrags möglich. | Für Entwürfe Bearbeitung, nach Vorlage beide Versandrechte |
| `hold` | Positiver `amount`, `from`, `until` und eindeutige Sicherungsabrede in `reference`. Beginn spätestens heute. | `projects.securities.edit` |
| `receipt` | `amount`, `on` und `reference` der regulären Zahlung. | `projects.securities.edit` |
| `guarantee` | `amount`, `from`, `until`, `issuer`, `certificate`, `custody` und `wording` bis 16.000 Zeichen. Je Mandant und Gesellschaft ist die Kombination aus Bürge und Nummer einmalig. | `projects.securities.edit` und `projects.securities.deeds` |
| `release` | `holdId`, optional `guaranteeId`, `reference` der unabhängigen Prüfung. | `projects.securities.release`, bei Ablösung auch `projects.securities.deeds` |
| `payout` | `holdId`, `on`, `reference` des Auszahlungsbelegs. Nur vollständig und durch ein anderes Konto als die Freigabe. | `projects.securities.payout` |
| `return` | `guaranteeId` und `reference` der Rückgabe. Ein anderes Konto als die Erfassung dokumentiert die Rückgabe. | `projects.securities.release` und `projects.securities.deeds` |

Alle Vorgänge zu Sicherheiten und Zahlungen erfordern zusätzlich `projects.securities.read`. Ohne dieses Recht bleibt `balance` leer. Das Urkundenrecht ist `projects.securities.deeds`. Die Vertragsakte enthält nur die Betrags-, Zuordnungs- und Laufzeitdaten einer Bürgschaft. Die Abschrift wird getrennt angefordert.

## Vertragsstand und Kundenvorlage

Eine Position besteht aus `name`, `quantity`, `unit` und dem gesamten Nettobetrag `net`. Beträge sind Dezimalstrings mit Punkt und bis zu zwei, Mengen mit bis zu sechs Nachkommastellen. Jede Position muss positiv sein. Die Summe und jeder Wert liegen bei höchstens 999999999999999. Zulässig sind 1 bis 200 Positionen. Direkte Aufträge verwenden EUR. Bei einer Übernahme liest Projects für den Ausgangsstand die angenommene Variante über Sales und prüft die Summe. Eigene Zeilen im Aufruf sind dann unzulässig. Der Vertragsvergleich übernimmt keine Adressen, Signaturen, Vorlagentexte oder Kalkulationsdaten.

`revision` zählt alle Einträge am Auftrag. `versions[].number` zählt nur vereinbarte Stände. `changes[].sheet.number` zählt jeden angelegten Nachtrag. Der erste Stand hat keine Vorgänger-ID. Bei Annahme verweist `previousId` auf die frühere Fassung und `changeId` auf den auslösenden Nachtrag. Frühere Stände bleiben unverändert. `difference` und `days` sind die vorzeichenbehafteten Differenzen des Nettobetrags und des Kalenderdatums. Die freigegebenen Stände sind von den separaten Terminplanentscheidungen der [Projektakte](PROJECTS-V1.md#terminplan) unabhängig.

Für die Vorlage einen [Portalvorgang](ACTIVITIES-V1.md) am selben Auftrag auswählen. **Nur die persönliche Kundenanmeldung** darf die folgenden Pfade unter `/api/v1/portal/{tenantId}/cases/{grantId}/changes` verwenden.

- `GET` liefert `items` mit Vergleich, Prüfsumme, Versandzeitpunkt, Zustand und gegebenenfalls Antwort oder Rückzugszeitpunkt. Die jüngste Vorlage erscheint zuerst. Entwürfe, Konten der Bearbeitung, Rückzugsgründe und Sicherheiten gehören nicht zur Antwort.
- `POST /decision` erwartet bis zu 4096 Byte mit `changeId`, `digest`, `accepted`, `confirmed: true`, `name` und einem optionalen `comment`. Antwort und interner Nachweis verwenden denselben serverseitigen Zeitpunkt. Eine identische Wiederholung liefert die vorhandene Antwort. Eine andere Antwort auf eine entschiedene Vorlage ergibt einen Konflikt.

Ein Entwurf wird durch die Vorlage von `draft` zu `pending`. Ablehnung, Annahme oder Rückzug führen zu `rejected`, `accepted` oder `withdrawn`. Nur die Annahme übernimmt exakt den Vergleich in den aktuellen Stand. Die SHA-256-Prüfsumme bezieht sich auf die serverseitige Serialisierung des vollständigen Vergleichs. Der Client gibt die erhaltene Prüfsumme unverändert zurück. Sie ist keine elektronische Signatur.

CustomerPortal hält die aktive Freigabe während des Zugriffs mit einer geteilten Zeilensperre. Projects schreibt den Facheintrag in seiner eigenen Transaktion. Während einer Vorlage sind andere Vertrags- und Sicherungsänderungen gesperrt. Antwort und Rückzug konkurrieren um die gleiche nächste Revision. Bei einem Konflikt die Akte erneut abrufen. Eine wiedererteilte Freigabe erbt keine alten Vorlagen. Der Portalentzug beendet den Zugriff auf den Vorgang, während der interne Verlauf erhalten bleibt.

## Betragswirkung und Fehler

`balance.payable = net − retained − collected`. `releasedUnpaid` ist der darin enthaltene freigegebene, noch nicht bezahlte Anteil. Vor einer Preissenkung, einem Zahlungseingang oder einem weiteren Einbehalt werden **alle** vereinbarten Einbehalte und die regulären Zahlungseingänge berücksichtigt. Eine Auszahlung verschiebt einen freigegebenen Betrag genau einmal in die Eingänge. Derselbe Zahlungsbeleg ist innerhalb des Auftrags auch über die beiden Arten hinweg nur einmal verwendbar.

Das Tagesdatum ist das vom Server gelieferte UTC-Datum `balance.today`. Die Laufzeitgrenzen gelten einschließlich. Die prüfende Person darf den Einbehalt und die gegebenenfalls verwendete Bürgschaft nicht selbst erfasst haben. Vor Fristablauf muss die aktive Bürgschaft mindestens den Gesamtbetrag und die gesamte Restlaufzeit decken. Eine verwendete oder zurückgegebene Bürgschaft steht nicht erneut zur Verfügung. Eine eingesetzte Urkunde kann erst nach Auszahlung und Erreichen der Einbehaltsfrist zurückgegeben werden. Ein Zahlungsbeleg darf nicht in der Zukunft liegen. Ein Auszahlungsbeleg darf der Freigabe nicht vorausgehen.

Ungültige Eingaben führen zu 400, fehlende Rechte zu 403, ein unbekannter oder nicht sichtbarer Bezug zu 404 und ein unvereinbarer Zustand zu 409. Eine fehlerhafte gespeicherte Prüfsumme unterbindet die betroffene Ausgabe. Antwortdaten sind mit `no-store` gekennzeichnet. [Betrieb und Sicherung](../operations/RECOVERY.md).
