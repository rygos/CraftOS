# Artikel und Ersatzteile v1

[HTTP-Routen](../../src/Api/CatalogEndpoints.cs) · [Catalog](../../src/Modules/Catalog/Contracts/Products.cs) · [Documents](../../src/Modules/Documents/Contracts/ArticleMedia.cs) · [AssetManagement](../../src/Modules/AssetManagement/Contracts/Components.cs) · [Bedienung](../user/ARTIKEL.md) · [Preise](PRICING-V1.md) · [Stücklisten](ASSEMBLIES-V1.md) · [Artikelübernahme](TRANSFERS-V1.md) · [Kalkulation](CALCULATIONS-V1.md)

Alle Pfade relativ zu `/api/v1/tenants/{tenantId}`. Persönlicher Zugang und aktuelle Mitgliedschaft erforderlich, keine API-Lesezugänge. UUIDs als IDs, Einträge einer Seite unter `items`, maximal 25. Bei gesetztem `next` denselben Filter mit `after` wiederholen. Erfolgreich ist HTTP 200, beim Zurückziehen 204. Unbekannte Eingabefelder und ungültige Werte ergeben 400, fehlende Rechte 403, unbekannte oder nicht sichtbare Referenzen 404, Nummernkollisionen, veraltete Revisionen, Zyklen und ungültige Wechsel 409.

## Artikel im Mandanten

| Methode und Pfad unter `/catalog` | Verhalten |
| --- | --- |
| GET und POST `/manufacturers`, `/groups` | Seite lesen oder Eintrag mit `name` und den unten beschriebenen Feldern zur Nummernvergabe anlegen. |
| GET und POST `/groups/{groupId}/features` | Bis 64 gruppeneigene Merkmale mit `code`, `name` und `kind` aus `text`, `decimal`, `boolean`. |
| POST `/products/search` | Optionale Felder `term`, `groupId`, `after`. Liefert eine Seite und die aktuellen Bedienrechte. |
| POST `/products/find` | `kind` gleich `internal` und `number` oder `manufacturer` bzw. `supplier` mit zusätzlichem `partner` als Kürzel. |
| POST `/products` | Felder zur Nummernvergabe, `name`, `manufacturerId`, `makerNumber`, `groupId`, optional `features` und `suppliers`. Legt Produkt und Variante STD gemeinsam an. |
| GET und PUT `/products/{id}` | Detail oder Änderung mit `revision`, `name`, optional `features` und `addSuppliers`. Merkmale als Paare aus `featureId` und `value`, Lieferantennummern aus `supplier` und `number`. Ausgelassene Werte bleiben bestehen. |
| POST `/products/{id}/variants` | `revision`, `code`, `name` für eine weitere von maximal 128 Varianten. |
| POST `/products/{id}/variants/{variantId}/retire` | `revision` schließt die Variante für neue Zuordnungen. |
| POST `/products/{id}/variants/{variantId}/links` | `revision`, `targetId`, `kind` aus `replacement` oder `alternative`. Bis 32 Freigaben je Quelle. Serielle Transaktionsisolation mit rekursiver Prüfung beider Kantenarten. |
| GET `/variants/{variantId}` und `/variants/{variantId}/replacement` | Original oder erster aktiver Nachfolger. Ohne Nachfolger HTTP 404. |
| GET und POST `/variants/{variantId}/labels` | Seite lesen oder ein dauerhaftes Etikett aus `barcode` und `qr` mit optionalen `batch` und `serial` anlegen. |
| POST `/identify` | `kind` gleich `barcode` oder `qr`, unveränderter `code`. Das Ergebnis enthält Etikett und ursprüngliche Variante. |

Lesen benötigt `catalog.products.read`, Schreiben zusätzlich `catalog.products.edit`, Ersatzfreigaben zusätzlich `catalog.substitutes.approve`. Interne und externe Nummern sowie Kürzel haben maximal 48 Zeichen, alphanumerischen ASCII-Anfang und optional Punkt, Bindestrich, Schrägstrich und Unterstrich. Lieferantenkürzel qualifizieren die Fremdnummer. Maximal 64 Lieferantennummern je Artikel, eine je Lieferant. Merkmalswerte als Zeichenketten mit maximal 300 Zeichen, Dezimalwerte bis 24 Zeichen mit Punkt und optionalem Vorzeichen, Wahrheitswerte `true` und `false`. Barcode bis 96 und QR-Inhalt bis 200 druckbare ASCII-Zeichen ohne Leerzeichen. Charge und Serie jeweils bis 64 Zeichen.

## Katalognummern

Die drei [Nummernkreise](../../src/Modules/Catalog/Contracts/DirectoryNumbers.cs) gelten je Mandant und internem Typ. `manufacturer` bezeichnet das Herstellerkürzel, `group` das Gruppenkürzel und `product` die interne Artikelnummer. Fremde Artikelnummern, Kennzeichnungen, Merkmale und Varianten behalten ihre eigenen Regeln.

| Methode und Pfad unter `/catalog` | Vertrag |
| --- | --- |
| GET `/number-series` | Mit `catalog.products.read` alle drei Einträge mit `kind`, `revision`, `mode`, `pattern`, `digits`, `next`, `example` und `canChange`. Bei Revision 0 gilt manuelle Vergabe. Das voreingestellte Muster ist ein Vorschlag. Der erste sichere Start ergibt sich aus der Vorschau. |
| POST `/number-series/{kind}/preview` | Aktuelle `revision`, `mode` aus `manual` oder `automatic`, `pattern`, `digits`, gewünschtes `first` oder `null`, optional `reason`. Liefert `revision`, bisherigen Stand `currentNext`, sichere Untergrenze `minimum`, vorgeschlagenes `next` und unverbindliches `example`. Keine Reservierung. |
| PUT `/number-series/{kind}` | Dieselben Einstellungen mit `first` aus dem geprüften `next`, `expectedNext` aus `currentNext`, `confirmed=true` und `reason` mit 1 bis 240 Zeichen. Die Datenbank prüft den sicheren Start unter Sperre erneut. Die Antwort enthält die neue Einstellung mit erhöhter Revision. |

Vorschau und Änderung erfordern Gründungsmitgliedschaft sowie die beiden bestehenden Artikellese- und Bearbeitungsrechte. Genau ein `{NR}` in höchstens 40 ASCII-Zeichen, 1 bis 12 Mindeststellen und höchstens 48 Zeichen einschließlich der längsten Folge. Das Muster wird großgeschrieben. Ein Beispiel für `A-{NR}` mit vier Stellen und Start 37 ist `A-0037`. Nur bei gleicher kanonischer Schreibweise erhöht eine vorhandene Nummer die Untergrenze. Ein neues Muster, ein höherer manueller Wert oder ein [bestätigter Import](TRANSFERS-V1.md) kann den Zähler anheben. Der Zähler sinkt nie. `1000000000000` kennzeichnet die Erschöpfung nach der letzten zwölfstelligen Nummer.

Für POST auf `/manufacturers`, `/groups` und `/products` gilt bei manueller Vergabe weiterhin eine explizite freie `number`. Die optionale UUID `requestId` schützt Wiederholungen und `settingsRevision` prüft den aktuellen Stand. Bei automatischer Vergabe sind `number=null`, eine nichtleere `requestId` und die aktuelle `settingsRevision` erforderlich. Die endgültige Nummer wird beim erfolgreichen Speichern vergeben. Nummer, Eintrag, Standardvariante beim Artikel und Wiederholungsnachweis gehören zur selben Transaktion.

Eine identische Wiederholung im selben Mandanten, Typ, Konto und derselben Mitgliedschaft liefert dieselbe ID und Nummer mit dem aktuellen Datenstand. Andere Angaben unter derselben UUID, eine veraltete Einstellung oder ein Sperrkonflikt führen zu 409. Eine abgebrochene Transaktion verbraucht keine Nummer. Der bestehende PUT-Vertrag für Artikel erlaubt keine Umnummerierung.

## Dateien und Einbau

Der [isolierte Prüfdienst](../operations/DOCUMENT-STORAGE.md) prüft neue Dateien vor dem Speichern und alle Inhalte vor dem Download. Bei Ausfall HTTP 503. Die eigenständige [Dokumentablage](DOCUMENTS-V1.md) hat eigene Größen- und Zugriffsgrenzen.

- Unter `/catalog/variants/{variantId}/files` liefert GET die Metadaten einschließlich Dateigröße und SHA-256. POST übernimmt `name`, `format` aus `png` oder `pdf`, `attribution` und Base64-`content`. Der dekodierte Inhalt ist auf 512 KiB begrenzt. Die Formatprüfung vergleicht äußere Kennungen. GET mit angehängter Datei-ID liefert nach Prüfsummenvergleich ein privates Attachment, DELETE zieht die Datei zurück. Dateien sind einer Variante fest zugeordnet. Katalogleserecht und `documents.catalog.read` sowie für Änderungen zusätzlich `documents.catalog.edit` erforderlich.
- GET `/assets/equipment` unterstützt `propertyId` und `after`. POST erwartet `customerId`, `propertyId`, `number` und `name`. GET bzw. POST `/assets/equipment/{equipmentId}/positions` listet Positionen bzw. übernimmt `number`, `name` und `variantId` als Sollteil. POST mit angehängtem `/{positionId}/assign` akzeptiert ausschließlich `revision`, `kind` und `code`. Eine erneute Bestätigung desselben Etiketts mit aktueller Revision ändert nichts.
- Lesen verlangt Katalog-, Kunden- und Immobilienleserecht sowie `assets.components.read`. Schreiben setzt zusätzlich `assets.components.edit` voraus. Sichtbar sind eigene Anlagen oder für die Mandantenleitung alle Anlagen dieses Mandanten. Für neue Zuordnungen prüft AssetManagement die aktive Immobilienreferenz über den CRM-Vertrag.
- Der [Host](../../src/Host/Web/CatalogAssignments.cs) prüft die Position, löst Kennzeichnung und Freigabe in Catalog auf und übergibt die gespeicherten Werte an AssetManagement. Nur das Zielmodul schreibt. Jeder Prüfschritt hat seinen eigenen Transaktionsstand. Es besteht keine verteilte Transaktion über die vorherigen Referenzprüfungen. Die Zielposition prüft die Revision im Schreibvorgang nochmals. Geplante und eingebaute Variante bleiben getrennt.
