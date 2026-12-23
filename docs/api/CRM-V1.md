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

[Bootstrap, Migration und Rollentrennung](../operations/LOCAL-BACKEND.md) · [Wiederherstellung](../operations/RECOVERY.md). Vor Upgrade einen geprüften Satz mit passender Anwendungsversion aufbewahren. Für den Rückfall den vorherigen Host und seine Version der Sicherung in eine getrennte Umgebung zurückspielen. Die Migration für geschützte CRM-Nummernhistorie verweigert bewusst den destruktiven Downgrade. Rückfall ausschließlich über den verifizierten Sicherungsstand vor dem Upgrade in einer getrennten Umgebung.

## Mandantenweite Kunden- und Objektnummernkreise

`GET /api/v1/tenants/{tenantId}/crm/number-series/{kind}` liefert `kind` (`customer` oder `property`), `revision`, `mode` (`manual`/`automatic`), `pattern`, `digits`, `next`, `example` (nur bei vergebbarer automatischer Nummer) und `canChange`. Der Standard ohne Konfigurationsedition ist manuell (`revision=0`). Das Mandantenkonto und das jeweilige bestehende CRM-Leserecht sind erforderlich; Objektstatus verlangt zusätzlich Objektleserecht. `canChange` erfordert Mandanteninhaberschaft und bestehendes CRM-Schreibrecht für den Typ. Kein API-Token, keine zusätzliche allgemeine Berechtigung und keine Gesellschafts-Sonderkreise im gemeinsamen CRM-Stamm.

`POST .../{kind}/preview` und `PUT .../{kind}` akzeptieren `{revision,mode,pattern,digits,first,reason}`. Vorschau liefert `{revision,minimum,next,example}` und reserviert nichts; `minimum` berücksichtigt aktuellen unveränderlichen Unterwert und exakt formatpassende historische Claims. `first` muss bei automatischer Aktivierung ausdrücklich mindestens `minimum` und höchstens `999999999999` sein; bei manueller Umschaltung darf `first=null` den bestehenden Unterwert (auch erschöpft) behalten. Das Pattern hat genau ein `{NR}`, optionale ASCII-Literale davor/danach, 1–12 Auffüllstellen und auch beim maximalen Zähler insgesamt ≤32 zulässige Zeichen. Kein Jahresreset. PUT rechnet unter Typ-Lock erneut, benötigt aktuellen Revisionsstand und nichtleeren Grund; zu niedriger/veralteter Stand ist 409. Ersatzformate sind keine Berechtigung zum Rücksetzen. Nach der letzten Nummer ist `next=1000000000000` ein eindeutiger Erschöpfungszustand, keine vergebbare Geschäftsnummer.

Beim Anlegen eines Kunden im automatischen Modus ist `customer.number=null` erforderlich; freie Eingabe wird abgelehnt. Die bestehende Request-ID und der exakte Eingabedigest bleiben verbindlich und eine identische Wiederholung liefert denselben Datensatz. `CustomerDetail.numberImmutable=true` kennzeichnet eine automatisch vergebene Kundennummer. Normale Stammdatenänderungen behalten die bisherige Nummer; alte manuelle Nummern sind nur im manuellen Modus ausdrücklich korrigierbar, jede ersetzte Nummer bleibt auch für denselben Kunden dauerhaft reserviert. Automatische Nummern sind auch nach Wechsel auf manuell unveränderlich.

`POST .../crm/customers/{customerId}/properties` erhält additiv optional `requestId` (UUID); im automatischen Modus ist sie zwingend und `number=null`. Legacy-manuelle Anfragen ohne Request-ID bleiben gültig. Identische Eingabe/Actor/Membership/Kundenbindung mit derselben Request-ID referenziert dieselbe Immobilie; anderer Inhalt/Scope ist 409. Die bereits gespeicherte Objektnummer bleibt unverändert. Die aktuelle Oberfläche sendet auch bei manueller Neuanlage eine stabile Request-ID.

Ein bestätigter CraftOS-/ToolTime-Import erhält Originalnummern, auch bei aktivem automatischem Modus, und fügt nur neue tatsächliche Claims hinzu. Bei vorhandener Kundenkreiskonfiguration enthält der Bericht additiv `numberContinuation={revision,mode,pattern,digits,currentNext,proposedNext}`. Der existierende zeitlich, datei- und kontengebundene Bestätigungsticket bindet diese exakte Fortsetzung zusätzlich zu den bisherigen Mengen. Zwischenzeitliche Zähler-/Konfigurationsänderung führt zu 409 und erfordert neue Vorschau, auch wenn Mengen gleich bleiben. Bestehende unkonfigurierte CRM- und Katalogtickets behalten ihr bisheriges Format. Alte Aliase werden nicht durch vermutete Nummernwerte ersetzt; vor Migration historisch umnummerierte Werte ohne autorisierte Altquelle sind nicht rekonstruierbar.

Vollständige Recovery enthält die fünf CRM-Tabellen für Edition, Floor, beide Claim-Typen und die technische Objekt-Request-Bindung. Der verschlüsselte mandanteneigene Business-Export enthält fachliche Edition/Floor/Claims, aber keine technischen Objekt-Replay-Receipts. Keine öffentliche Aliasliste, keine automatische Wiedereinspielung fremder Request-IDs. #365 bleibt bis zu den weiteren Fachmodulen offen.
