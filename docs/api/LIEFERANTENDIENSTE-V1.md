# Lieferantendienste und Kataloge v1

[Bedienung](../user/LIEFERANTENDIENSTE.md) · [Einrichtung, Wechsel und Freigaben](../operations/LOCAL-BACKEND.md#lieferantendienste) · [Ausgeführte Prüfungen](../testing/P04-13-ACCEPTANCE.md)

Alle Pfade liegen unter `/api/v1/tenants/{tenantId}`. Die [HTTP-Endpunkte](../../src/Api/TradeEndpoints.cs) arbeiten mit dem angemeldeten Konto. IDs sind GUIDs, Kalendertage haben das Format `yyyy-MM-dd`. Preise, Mengen und Preisbasen sind Dezimalzeichenfolgen mit Punkt. Lokale Katalogdateien und Anfragen an Testadapter haben getrennte Zugriffswege.

## Artikel und Warenkorb

`GET /trade/products/{productId}` liefert `today` und `links[]`. Ein Eintrag verbindet `companyId`, `company`, `supplierId`, `supplier`, Lieferantennummer `number` und Artikelnummer `article`. Jede Route enthält `id`, `standard`, `release` und `local`. Eine leere Freigabe (`release: null`) kennzeichnet einen inaktiven Anschluss. Ohne passende Zuordnung ist die Liste leer.

Erforderlich sind der Zugriff auf die Gesellschaft, `catalog.products.read`, `catalog.purchase.read`, `purchasing.orders.read`, `purchasing.orders.edit`, `purchasing.orders.test`, `purchasing.suppliers.read` und `purchasing.agreements.read`. Open Masterdata setzt zusätzlich `documents.catalog.read` voraus. Der Server ermittelt die zulässigen aktiven Lieferanten über die Bezugsnummern des Artikels.

| Aufruf unter `/trade/products/{productId}` | Eingabe und Wirkung |
| --- | --- |
| `POST /requests` | `companyId`, `supplierId`, `profile`, `test: true`. Nur `opd` verlangt und akzeptiert `variantId`. Die lokale Simulation erlaubt optional `scenario: "missing"` bei `omd` oder `"unknown"` bei `omd`, `ugl`, `oci` und `opd`. Keine URL, Kontodaten oder Rückgabe aus dem Browser. |
| `POST /demands` | `ticket` aus `cart.digest`, `warehouse`, `neededBy` und `confirmed: true`. Erfolgreich kommen die Bedarfs-IDs in Positionsfolge zurück. Keine automatische Bestellung. |

Die Antwort auf den Abruf enthält `standard`, `reference`, `status`, `problem` und `test: true`. Sie ist genau einem Artikel, Lieferanten und Konto zugeordnet.

- `received` liefert `product` mit `supplierPid`, `manufacturerPid`, `description`, optionalem `dataSheet` als Text, `drawing` als Base64-SVG und `parts[]` mit Positionsnummer, Nummer, Beschreibung und Menge. Bei einer Verzeichnisauskunft liefert `company` Server, ID, Name und verfügbare Anschrift. Beide Antworten sind nur zur Ansicht.
- `review` enthält `cart` mit `issued`, `review`, `digest` und `demandIds`. Nur eine vollständig zugeordnete Rückgabe mit Nettosumme erhält ein Ticket. Es ist zehn Minuten an Mandant, Mitgliedschaft, Benutzer, aktuelle Anmeldung und Artikel gebunden. Der Server prüft vor der Übernahme erneut Profil, Konto, Lieferant, Artikelrevision, Varianten, Einheiten, Preise und Gesamtsumme.
- `blocked` meldet `inactive`, `basis`, `connection`, `timeout` oder `message`. Eine gesperrte Antwort enthält weder Dokument noch Warenkorb. Eingabe- und Berechtigungsfehler bleiben davon getrennt. Es gelten die üblichen HTTP-Fehler 400, 401, 403, 404 und 409.

Die Positionsidentität wird aus Mandant, Gesellschaft, Lieferant, Profil, Konto, Partner, externer Referenz und Position gebildet. Bei identischer Wiederholung gibt der Einkauf die gespeicherten IDs zurück. Widersprüche oder nur teilweise vorhandene Positionen führen zum Konflikt. `shopSource.protocol` und `shopSource.reference` ergänzen den [Warenkorbvertrag](IDS-CONNECT-V1.md) für diese Dienste.

## Separater Adaptervertrag

CraftOS spricht mit einem für das jeweilige Fachprofil eingerichteten **Testadapter**. Dieser setzt die konkrete Partneranbindung um. Die folgenden Grenzen beschreiben die von CraftOS ausgewerteten Teilmengen. Der [Vertrag](../../src/Integrations/Tabular/TradeAdapters.cs) ist keine universelle Implementierung der genannten Standards.

`POST` an die konfigurierte HTTPS-Adresse, Bearer-Authentifizierung und `application/json`. Die Anfrage führt `requestId` als neue GUID, `contract` gleich `craftos.trade/1`, `release`, `standard`, `account` und `partner`. Dazu kommen `article`, `makerNumber`, `variant`, `unit` und `order`. Nicht benötigte Felder enthalten `null`. Verzeichnisabfragen erhalten keine Artikelnummer. Nur für die EDI-Antwort enthält `order` den ORDERS-Text.

Erwartet werden HTTP 200, `application/json`, dieselben sechs Bezugswerte sowie `test: true`, `reference`, `mediaType` und `content` als Base64. Doppelte und fremde Schlüsselnamen sind unzulässig. Inhalt höchstens 524.288 Bytes vor der Base64-Kodierung, profilspezifisch auch weniger. Kennungen beginnen mit einem ASCII-Buchstaben oder einer Ziffer. Danach sind zusätzlich Punkt, Bindestrich, Unterstrich und Schrägstrich zulässig. Referenzen haben höchstens 48 Zeichen. Die XML-Leser untersagen DTDs, externe Auflösung und Verarbeitungsanweisungen und begrenzen Tiefe und Knotenzahl.

| Profil und exakter Wert für `standard` | `mediaType` | Empfangenes Testprofil und Bezug |
| --- | --- | --- |
| `omd` · `Open Masterdata 1.0.5` | `application/json` | [Produktdaten](https://itek.de/wissen/verzeichnis-branchenstandards/open-masterdata) im vereinbarten JSON-Ausschnitt. `supplierPid` und Referenz müssen der Bezugsnummer, `manufacturerPid` der Herstellernummer entsprechen. `basic.productShortDescr` ist Pflicht. `documents[]` und `sparepartlists[]` sind optional. |
| `shk` · `SHK-Connect 2.0` | `text/xml` | [Verzeichnisauskunft](https://itek-branchenwissen.atlassian.net/wiki/spaces/DKB/pages/94535707) als SOAP 1.1 mit `GetAllgemeineAuskunftAntwort`, Status 0 oder 10 und genau einem Unternehmen. ID, Partner und Referenz müssen gleich sein. |
| `open` · `Open Connect 2.0` | `text/xml` | Eigener Zugang zum [Verzeichnisprofil](https://itek-branchenwissen.atlassian.net/wiki/spaces/DKB/pages/94535722/Schnittstelle%2BProzessnutzer%2BHandwerkssoftware). Gleiche Nachrichtenform, eigener Server, eigene Partner-ID und Freigabe. |
| `ugl` · `UGL 4.0 PA` | `text/plain` | [Preisangebot](https://www.label-software.de/wp-content/uploads/2019/07/ugl_schnittstelle.pdf) in CP850 mit 200 Bytes je Satz und CRLF. KOP mit Konto, Partner, PA, ersten 15 Zeichen der Anfrage-ID im Format N und Angebotsreferenz. POA je Position mit Menge und Nettogesamtpreis, Abschluss END. |
| `oci` · `OCI 4.0` | `application/x-www-form-urlencoded` | [Warenkorbfelder](https://help.sap.com/doc/srm/1.0/en-US/attachments/3362936504/OCI_4.0_Documentation.pdf) in UTF-8. `NEW_ITEM-` mit `VENDORMAT`, `DESCRIPTION`, `QUANTITY`, `UNIT`, `PRICE`, `CURRENCY`, optional `PRICEUNIT` und `EXT_QUOTE_ID` als Referenz. Indizes lückenlos ab `[1]`. Kein freier Rücksprung an eine Shop-URL. |
| `opd` · `xi:opd 1.10` | `application/xml` | [Konfiguration](https://www.bvbs.de/wp-content/uploads/2023/10/xi-opd_V1.10_Handbuch.pdf) mit `PROJECTDATA version="1.1"`, `PROJECTTYPE` gleich `konfiguration`, Anbieter und Angebotsnummer. Je normaler Position `ARTNO`, `PRICE`, `PRICEBASE`, `QU`, `QTY` und `SYSTEM_REFERENCE` mit `SYSTEM` gleich `variant` und Variantencode in `ID`. |
| `edi` · `EDIFACT D.01B` | `application/edifact` | Übermittlung der gespeicherten ORDERS und eine [ORDRSP](https://www.gs1.org/sites/default/files/docs/eancom/s4/ordrsp.pdf) für die ganze Bestellung. Bezug über `RFF+ON`. Das unten beschriebene bilaterale Profil hat keine EANCOM-Zertifizierung. |

Bei Open Masterdata haben Dokumente `type`, `filename`, `mediaType` und `content` in Base64, höchstens 65.536 Bytes je Datei. Zulässig sind ein UTF-8-Datenblatt `DB` als `.txt` / `text/plain` und eine Zeichnung `TZ` als `.svg` / `image/svg+xml`. Der [Dokumentleser](../../src/Integrations/Tabular/TradeDocuments.cs) baut ein neues SVG aus einfachen Linien, Kreisen, Rechtecken, Pfaden und Text mit begrenzten Attributen im Rahmen `0 0 640 220` auf. Links, Ereignisse und Skripte werden abgewiesen. Es gibt keinen Abruf fremder Dokument-URLs. Bis zu 100 Ersatzteile haben `position`, `number`, `description` und ganzzahlige `quantity`.

Angebote und Konfigurationen enthalten 1 bis 100 Positionen in EUR. Der angefragte Artikel und seine Einheit müssen vorkommen, bei xi:opd zusätzlich der gewählte Variantencode. Der [Profilparser](../../src/Integrations/Tabular/TradeCarts.cs) prüft den fachlichen Bezug. Purchasing übernimmt nur vollständig prüfbare Positionen über den vorhandenen Warenkorbvertrag.

## Katalogdateien

Für Mandanteninhaber gibt es `POST /transfers/{profil}/preview` und `POST /transfers/{profil}/commit`. Die Vorschau erhält `supplierId`, `manufacturerId`, `groupId`, `validFrom` und `content` in Base64. Grenze 4 MiB und 3.000 Artikel. Listenrabatte und Gruppenrabatte bleiben DATANORM vorbehalten. `format`, `origin`, `reference` und `effective` ergänzen den bisherigen Bericht. `issues` benennt Code und Zeile, bei Dateifehlern Zeile 0.

- `eldanorm` verarbeitet das [Profil 0196](https://www.volie.de/assets/files/elda0196.pdf) in CP850, 128 Bytes je Satz mit CRLF, optional abschließend Byte 26. V und K, dann Artikel A1 mit passendem B-Satz zur Lieferanten- oder Herstellernummer. Preisart 3, Nettobetrag in Eurocent, Preis je 1, 10, 100 oder 1.000 Einheiten. Das gemeinsame Gültigkeitsdatum der B-Sätze übersteuert `validFrom`.
- `bmecat` verarbeitet [BMEcat 1.2](https://www.bme.de/services/bmecat/downloads_BMEcat), `T_NEW_CATALOG` im Namensraum des neuen Katalogs oder ohne Namensraum. Je Artikel eine Lieferantenkennung, Kurztext, Bestelleinheit und genau ein positiver `net_customer`-Preis in EUR. `PRICE_QUANTITY` ist eine positive ganze Zahl, standardmäßig 1. Ein mitgelieferter `SUPPLIER_ID` vom Typ `buyer_specific` muss zum gewählten Lieferanten passen. [Beispieldatei](../../apps/web/public/vorlagen/bmecat-12.xml).

Beide Formate unterstützen Stück (`PCE` bei ELDANORM, `C62` bei BMEcat), `MMT`, `CMT`, `MTR`, `KGM`, `LTR` und `MTK`. Es gibt keine automatische Gleichsetzung verschiedener Einheitencodes. Für eine Änderung muss der Bericht fehlerfrei sein. Die Übernahme erhält `file` mit der identischen Vorschau-Eingabe, das zehn Minuten gültige `ticket` und `confirmed: true`. Bei geändertem Profil, Inhalt, Benutzer, Stammdatenstand oder Prüfbericht ist eine neue Vorschau erforderlich. Es gibt keine Teilübernahme und keine Löschverarbeitung.

## EDIFACT am Bestellvorgang

Basis `/trade/companies/{companyId}/orders/{orderId}/edi`. `GET` liefert die für diese Bestellung ermittelte Route. Die Aktionen prüfen Gesellschaft, Testberechtigung, aktiven Lieferanten, letzte Ereignisfolge `sequence` und Bestellfassung `revision`. Beide POST-Aufrufe verlangen zusätzlich `supplierId` und `confirmed: true`. Der [Einkaufsvertrag](BESTELLUNGEN-V1.md) bleibt für Freigabe, Status und Belege maßgeblich.

1. `POST /dispatch` verlangt eine freigegebene Fassung und Versandrechte. Der Dienst legt eine ORDERS in das lokale Testpostfach. `BGM+220` trägt die eindeutige Sendereferenz. `LIN`, `QTY`, `DTM` und `MOA` enthalten Lieferantenartikel, Menge, Bedarfstag und Nettobetrag. Das Ereignis führt `edi.state = sent`. Es findet noch kein Partneraufruf statt.
2. `POST /answer` verlangt `reference` aus `transmission.reference` und den Status `sent`. Der Adapter erhält die gespeicherte ORDERS. Wiederholungen derselben Sendereferenz muss er als dieselbe Bestellung behandeln. Nur die lokale Simulation kennt optional `scenario` gleich `unknown` oder `declined`. Ohne Angabe simuliert sie eine Bestätigung.
3. Der [Nachrichtenleser](../../src/Integrations/Tabular/Edifact.cs) prüft Sender, Empfänger, Nachrichtenkennung, Datum, Beteiligte, Bezugsnummer und Abschlusssegmente. Bei einer fremden Bestellreferenz erhält das Ereignis `edi.state = clarify`, der Bestellstatus bleibt `sent`. Bei passendem Bezug erhält es `processed`. `BGM+231` mit Funktion 29 bestätigt und 27 lehnt ab. `edi.response` und `edi.order` halten Antwortnummer und Bezug fest.
4. Eine doppelte Antwortnummer, eine andere Bindung oder ein geänderter Vorgang führt zum Konflikt. Manuelle Antworten über den Standardweg ersetzen keine EDIFACT-Antwort. Die Gegenstelle wird außerhalb der Datenbanktransaktion aufgerufen, vor dem Anhängen prüft Purchasing den Stand erneut.
