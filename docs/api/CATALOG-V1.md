# Artikel und Ersatzteile v1

[HTTP-Routen](../../src/Api/CatalogEndpoints.cs) · [Catalog](../../src/Modules/Catalog/Contracts/Products.cs) · [Documents](../../src/Modules/Documents/Contracts/ArticleMedia.cs) · [AssetManagement](../../src/Modules/AssetManagement/Contracts/Components.cs) · [Bedienung](../user/ARTIKEL.md) · [Preise](PRICING-V1.md) · [Stücklisten](ASSEMBLIES-V1.md) · [Artikelübernahme](TRANSFERS-V1.md) · [Kalkulation](CALCULATIONS-V1.md)

Alle Pfade relativ zu `/api/v1/tenants/{tenantId}`. Persönlicher Zugang und aktuelle Mitgliedschaft erforderlich, keine API-Lesezugänge. UUIDs als IDs, Einträge einer Seite unter `items`, maximal 25. Bei gesetztem `next` denselben Filter mit `after` wiederholen. Erfolgreich ist HTTP 200, beim Zurückziehen 204. Unbekannte Eingabefelder und ungültige Werte ergeben 400, fehlende Rechte 403, unbekannte oder nicht sichtbare Referenzen 404, Nummernkollisionen, veraltete Revisionen, Zyklen und ungültige Wechsel 409.

## Artikel im Mandanten

| Methode und Pfad unter `/catalog` | Verhalten |
| --- | --- |
| GET und POST `/manufacturers`, `/groups` | Seite lesen oder `number` und `name` anlegen. |
| GET und POST `/groups/{groupId}/features` | Bis 64 gruppeneigene Merkmale mit `code`, `name` und `kind` aus `text`, `decimal`, `boolean`. |
| POST `/products/search` | Optionale Felder `term`, `groupId`, `after`. Liefert eine Seite und die aktuellen Bedienrechte. |
| POST `/products/find` | `kind` gleich `internal` und `number` oder `manufacturer` bzw. `supplier` mit zusätzlichem `partner` als Kürzel. |
| POST `/products` | `number`, `name`, `manufacturerId`, `makerNumber`, `groupId`, optional `features` und `suppliers`. Legt Produkt und Variante STD gemeinsam an. |
| GET und PUT `/products/{id}` | Detail oder Änderung mit `revision`, `name`, optional `features` und `addSuppliers`. Merkmale als Paare aus `featureId` und `value`, Lieferantennummern aus `supplier` und `number`. Ausgelassene Werte bleiben bestehen. |
| POST `/products/{id}/variants` | `revision`, `code`, `name` für eine weitere von maximal 128 Varianten. |
| POST `/products/{id}/variants/{variantId}/retire` | `revision` schließt die Variante für neue Zuordnungen. |
| POST `/products/{id}/variants/{variantId}/links` | `revision`, `targetId`, `kind` aus `replacement` oder `alternative`. Bis 32 Freigaben je Quelle. Serielle Transaktionsisolation mit rekursiver Prüfung beider Kantenarten. |
| GET `/variants/{variantId}` und `/variants/{variantId}/replacement` | Original oder erster aktiver Nachfolger. Ohne Nachfolger HTTP 404. |
| GET und POST `/variants/{variantId}/labels` | Seite lesen oder ein dauerhaftes Etikett aus `barcode` und `qr` mit optionalen `batch` und `serial` anlegen. |
| POST `/identify` | `kind` gleich `barcode` oder `qr`, unveränderter `code`. Das Ergebnis enthält Etikett und ursprüngliche Variante. |

Lesen benötigt `catalog.products.read`, Schreiben zusätzlich `catalog.products.edit`, Ersatzfreigaben zusätzlich `catalog.substitutes.approve`. Interne und externe Nummern sowie Kürzel haben maximal 48 Zeichen, alphanumerischen ASCII-Anfang und optional Punkt, Bindestrich, Schrägstrich und Unterstrich. Lieferantenkürzel qualifizieren die Fremdnummer. Maximal 64 Lieferantennummern je Artikel, eine je Lieferant. Merkmalswerte als Zeichenketten mit maximal 300 Zeichen, Dezimalwerte bis 24 Zeichen mit Punkt und optionalem Vorzeichen, Wahrheitswerte `true` und `false`. Barcode bis 96 und QR-Inhalt bis 200 druckbare ASCII-Zeichen ohne Leerzeichen. Charge und Serie jeweils bis 64 Zeichen.

## Dateien und Einbau

Der [isolierte Prüfdienst](../operations/DOCUMENT-STORAGE.md) prüft neue Dateien vor dem Speichern und alle Inhalte vor dem Download. Bei Ausfall HTTP 503. Die eigenständige [Dokumentablage](DOCUMENTS-V1.md) hat eigene Größen- und Zugriffsgrenzen.

- Unter `/catalog/variants/{variantId}/files` liefert GET die Metadaten einschließlich Dateigröße und SHA-256. POST übernimmt `name`, `format` aus `png` oder `pdf`, `attribution` und Base64-`content`. Der dekodierte Inhalt ist auf 512 KiB begrenzt. Die Formatprüfung vergleicht äußere Kennungen. GET mit angehängter Datei-ID liefert nach Prüfsummenvergleich ein privates Attachment, DELETE zieht die Datei zurück. Dateien sind einer Variante fest zugeordnet. Katalogleserecht und `documents.catalog.read` sowie für Änderungen zusätzlich `documents.catalog.edit` erforderlich.
- GET `/assets/equipment` unterstützt `propertyId` und `after`. POST erwartet `customerId`, `propertyId`, `number` und `name`. GET bzw. POST `/assets/equipment/{equipmentId}/positions` listet Positionen bzw. übernimmt `number`, `name` und `variantId` als Sollteil. POST mit angehängtem `/{positionId}/assign` akzeptiert ausschließlich `revision`, `kind` und `code`. Eine erneute Bestätigung desselben Etiketts mit aktueller Revision ändert nichts.
- Lesen verlangt Katalog-, Kunden- und Immobilienleserecht sowie `assets.components.read`. Schreiben setzt zusätzlich `assets.components.edit` voraus. Sichtbar sind eigene Anlagen oder für die Mandantenleitung alle Anlagen dieses Mandanten. Für neue Zuordnungen prüft AssetManagement die aktive Immobilienreferenz über den CRM-Vertrag.
- Der [Host](../../src/Host/Web/CatalogAssignments.cs) prüft die Position, löst Kennzeichnung und Freigabe in Catalog auf und übergibt die gespeicherten Werte an AssetManagement. Nur das Zielmodul schreibt. Jeder Prüfschritt hat seinen eigenen Transaktionsstand. Es besteht keine verteilte Transaktion über die vorherigen Referenzprüfungen. Die Zielposition prüft die Revision im Schreibvorgang nochmals. Geplante und eingebaute Variante bleiben getrennt.
