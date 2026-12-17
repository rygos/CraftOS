# CRM v1 · Kunden und Kontakte

[Verträge](../../src/Modules/CRM/Contracts/Customers.cs) · [HTTP-Routen](../../src/Api/CustomerEndpoints.cs) · [Bedienung](../user/KUNDEN.md) · [Adressen und Geschäftsrollen](ADDRESSES-V1.md) · [Immobilien und Objektbezug](PROPERTIES-V1.md) · [Historie, Vertrieb und Portal](ACTIVITIES-V1.md) · [Zusammenführung und Übernahme](TRANSFERS-V1.md)

Der Pfad beginnt mit `/api/v1/tenants/{tenantId}/crm`. Jede Operation setzt eine aktive Mitgliedschaft und `crm.customers.read` oder die geschützte Mandantenverwaltung voraus. Sitzung bzw. lokales Testkonto verwenden. Die lesenden API-Tokens aus P01-05 sind für diesen Bereich gesperrt. Suchbegriffe stehen im JSON-Körper. Antworten verwenden `Cache-Control: no-store`.

| Methode und Pfad | Eingabe und Wirkung |
| --- | --- |
| POST `/customers/search` | `term` sucht in Nummer und Name. `kind` ist optional. `archived` ist standardmäßig falsch. `after` übernimmt den Cursor `next` der vorigen Antwort. Bis zu 25 `items` in ID-Reihenfolge und `rights`. |
| GET `/customers/{id}` | Liefert `customer`, aktuelle `rights` und bei Kontaktleserecht `contacts`. Ohne dieses Recht fehlen auch die Kontaktanzahl und alle Verknüpfungen. |
| POST `/customers` | Benötigt `crm.customers.edit`. Mit neuer `requestId` und `customer` anlegen. HTTP 201 mit Profil und Location. Identische Wiederholung im selben Mandanten durch dieselbe Person liefert das aktuelle Profil. Abweichender Inhalt mit derselben ID erzeugt einen Konflikt. |
| PUT `/customers/{id}` | Mit `crm.customers.edit`, aktueller `revision` und `customer` ändern. Die Kombination aus Mandant und Kundennummer ist eindeutig. Archivierte Kunden zuerst reaktivieren. |
| PUT `/customers/{id}/archive` | Mit `crm.customers.edit`, aktueller `revision` und explizitem `archived` archivieren oder reaktivieren. |
| POST `/contacts/search` | Zusätzlich `crm.contacts.read`. `term` sucht in Name, E-Mail oder Telefon, optional `after`. Bis zu 25 Kontakte des Mandanten, auch ohne aktuelle Zuordnung. |
| PUT `/contacts/{id}` | Zusätzlich `crm.contacts.read` und `crm.contacts.edit`. `revision`, `name`, `email` und `phone` ersetzen die zentralen Angaben. Fehlende optionale Werte werden geleert. |

## Beispiel für eine Anlage

```json
{
  "requestId": "018fa490-0642-722e-8ec6-f2c627b6b521",
  "customer": {
    "number": "KD-41",
    "kind": "business",
    "name": "Musterbau GmbH",
    "contacts": [
      { "name": "Ada Sommer", "email": "sommer@example.test" },
      { "name": "Uwe Winter", "phone": "040 12345" }
    ]
  }
}
```

Zulässige Arten sind `private`, `business` und `prospect`. `contacts` enthält maximal 32 neue Personen oder bestehende Referenzen ausschließlich mit `id`. Bei der Änderung ersetzt die Liste alle bisherigen Zuordnungen. `[]` entfernt sie, ein fehlendes Feld oder `null` erhält sie. Eine explizite Liste erfordert zusätzlich beide Kontaktrechte. Namen sind auf 160, E-Mail auf 254 und Telefonnummern auf 50 Zeichen begrenzt.

## Zugriff und Betrieb

Der Host hält während der Transaktion die geprüfte Mandantenmitgliedschaft und ermittelt die wirksamen [Rollenrechte](PERMISSIONS-V1.md). Das Modul erhält den geprüften Kontext über den Vertrag. Das getrennte Schema `crm` verwendet zusammengesetzte Mandantenschlüssel, erzwungene Zeilenfilter und eine eigene Migrationshistorie. Die Laufzeitrolle hat ausschließlich Einfügerechte auf das Änderungsjournal. Bei jeder fachlichen Revision werden Subjekt, Revision, handelndes Konto, Aktion und UTC-Zeit im selben Commit protokolliert. Das Journal enthält keine Namen, Adressen oder Telefonnummern.

400 bedeutet ungültige Daten, 401 fehlende Anmeldung, 403 fehlende Rechte, 404 fehlende oder fremde Referenz, 409 Konflikt und 503 eine nicht verfügbare Datenbank. Nach 409 den Stand neu lesen. Bei unklarem Anlageergebnis dieselbe Anfrage unverändert wiederholen. Keine Kontakte außerhalb der geprüften Zuordnung neu anlegen.

[Bootstrap, Migration und Rollentrennung](../operations/LOCAL-BACKEND.md) · [Wiederherstellung](../operations/RECOVERY.md). Vor Upgrade einen geprüften Satz mit passender Anwendungsversion aufbewahren. Für den Rückfall den vorherigen Host und seine Version der Sicherung in eine getrennte Umgebung zurückspielen. Eine Rückwärtsmigration würde die neuen CRM-Tabellen löschen.
