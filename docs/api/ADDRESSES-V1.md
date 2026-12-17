# Adressbuch v1

[Verträge](../../src/Modules/CRM/Contracts/Addresses.cs) · [Routen](../../src/Api/AddressEndpoints.cs) · [Bedienung](../user/ADRESSEN.md)

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}/crm/customers/{customerId}/addresses`. Die [CRM-Regeln](CRM-V1.md) gelten auch hier. Zusätzlich erfordert der Abruf `crm.addresses.read`, das Schreiben `crm.addresses.edit` und `crm.customers.edit`. Die Mandantenverwaltung hat alle genannten Rechte. Kontaktrechte sind unabhängig. Der Kontext für den PostgreSQL-Zeilenfilter enthält auch die geprüfte Kunden-ID.

| Aufruf | Bedeutung |
| --- | --- |
| GET | Aktuelle Kundenrevision, `canEdit`, alle Adressen mit `selected` pro Verwendungszweck und zugeordnete Parteien mit aktueller Nummer, Name und Archivstatus lesen. |
| POST | Mit `revision` und `address` eine Adresse ergänzen. |
| PUT `/{addressId}` | Mit `revision` und vollständiger `address` korrigieren. Die Art darf sich dabei nicht ändern. |
| PUT `/selection` | Mit `revision`, `addresses` und `parties` die gesamte Auswahl ersetzen. Beide Listen sind erforderlich. Leere Listen lösen die Zuordnungen. |

Eine Adresse hat die Felder `kind` (billing, delivery, property oder site), `street` (bis 160 Zeichen), `postalCode` (Text bis 20 Zeichen), `city` (bis 100 Zeichen) und `country` (zwei ASCII-Buchstaben). Die syntaktische Prüfung ersetzt keine Prüfung der Zustellbarkeit. Die Revision in allen Schreibanfragen ist die des **Kunden**. Ein erfolgreicher Schreibvorgang liefert das neue Adressbuch und erhöht die Kundenrevision einschließlich Journal in derselben Transaktion.

## Auswahl

```json
{
  "revision": 6,
  "addresses": [
    { "kind": "billing", "addressId": "018fa490-0642-722e-8ec6-f2c627b6b521" }
  ],
  "parties": [
    { "role": "principal", "partyId": "018fa490-0642-722e-8ec6-f2c627b6b501" },
    { "role": "owner", "partyId": "018fa490-0642-722e-8ec6-f2c627b6b502" },
    { "role": "recipient", "partyId": "018fa490-0642-722e-8ec6-f2c627b6b503" }
  ]
}
```

Der Server prüft jede Kombination aus Mandant, Kunde, Adressart und Adresse. Die Datenbank erzwingt sie auch über einen zusammengesetzten Fremdschlüssel. `partyId` muss bei der Zuweisung einen aktiven Kunden des Mandanten bezeichnen. Die Partei wird bis zum Commit gegen gleichzeitige Änderungen gesperrt. Spätere Archivierung ist im Abruf sichtbar. Verbraucher müssen eine aktive Zuordnung vor der Verwendung erneut prüfen. Aus `principal`, `owner` oder `recipient` entsteht keine Zugriffsberechtigung.

400 bei ungültigen oder doppelten Arten und Rollen, 403 bei fehlendem Recht, 404 bei nicht verwendbarer Referenz und 409 bei archiviertem Kunden oder veraltetem Stand. Ein Fehler verwirft die gesamte Transaktion.

## Betrieb

Vor dem Upgrade mit einem bestätigten Sicherungssatz den [Bootstrap und den Migrator](../operations/LOCAL-BACKEND.md) ausführen. Die additive Migration `CustomerAddresses` ergänzt `crm.address`, `crm.selected_address` und `crm.customer_party`. [Wiederherstellung und Mandantenexport](../operations/RECOVERY.md) nehmen alle drei auf. Für den Rückfall den vorherigen Host und dessen geprüften Satz in einer getrennten Umgebung wiederherstellen. Eine Rückwärtsmigration würde die neuen Daten entfernen.
