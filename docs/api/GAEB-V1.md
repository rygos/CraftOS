# GAEB und Leistungsverzeichnisse V1

[Verträge](../../src/Modules/Sales/Contracts/Gaeb.cs) · [Routen](../../src/Api/GaebEndpoints.cs) · [Leser](../../src/Modules/Sales/Application/GaebXml.cs) · [Ausgabe](../../src/Modules/Sales/Application/GaebWriter.cs) · [Bedienung](../user/GAEB.md)

## Zugriff und Vorgänge

Die Gruppe `/api/v1/tenants/{tenantId}/sales/gaeb` verlangt ein Betriebskonto, eine aktuelle Mitgliedschaft mit Zugriff auf die Gesellschaft, aktivierte Vorlagen sowie `sales.quotes.read` und `sales.gaeb.read`. Für den Einstieg im Angebotsbereich gelten auch die [dortigen Leserechte](QUOTES-V1.md). Das Portal hat keinen Zugriff. Alle Operationen prüfen den Kontext erneut. Schreibzugriffe laufen innerhalb einer Gesellschaft in einer Datenbanktransaktion. Die Laufzeitrolle darf vorhandene Stände weder ändern noch entfernen.

| Methode und Pfad | Eingabe | Zusätzlicher Zugriff und Ergebnis |
| --- | --- | --- |
| `GET /` | `companyId`, optional `after` | Bis 25 jüngste Entwürfe nach absteigender ID, jeweils aktueller Stand. `next` ist der nächste Cursor. `import` und `export` beschreiben die verfügbaren Aktionen. |
| `POST /preview` | `companyId`, `file` als Base64 | `sales.gaeb.import`. Gibt Dokument und SHA-256 der exakten Bytes in Großbuchstaben zurück. Bei Profilfehlern nur einen Fehlercode mit leerem Dokument und Prüfwert. Keine Speicherung. |
| `POST /` | Vorschauwerte `companyId`, `file`, `digest` sowie neue `requestId` | `sales.gaeb.import`. Prüft die Datei erneut und speichert nur den vollständig geprüften ersten Stand. |
| `GET /{id}` | `companyId`, `revision` | Exakter Stand mit Quellprüfwert, Bearbeiter, UTC-Zeit und gegebenenfalls Änderungsgrund. |
| `POST /{id}/revisions` | `companyId`, aktuelle `revision`, neue `requestId`, `reason` und `changes` | `sales.gaeb.import`. Ein bis 500 Änderungen mit eindeutiger Positions-ID `id`, positiver `quantity` als Dezimaltext und `unit`. Mindestens ein Wert muss sich ändern. Der Grund umfasst 1 bis 240 Zeichen. |
| `GET /{id}/file` | `companyId`, `revision`, `phase` als 81 oder 83 | `sales.gaeb.export`. UTF-8-XML als Anhang mit fest erzeugtem Namen, ohne Zwischenspeicherung. Auch ältere Stände sind abrufbar. |

Ein identischer Schreibauftrag mit gleichem Schlüssel im selben Konto und Gesellschaftskontext liefert den bereits gespeicherten Stand. Ein abweichender Inhalt, ein anderer Prüfwert oder eine überholte Revision ergeben 409. Ungültige Nutzdaten ergeben 400, ein zu großer HTTP-Rumpf 413, fehlende Rechte 403 und ein nicht sichtbarer Stand 404. Die Vorschau liefert bei fachlicher Ablehnung 200 mit `issue`. Das Dashboard übersetzt die stabilen [Fehlercodes](../../apps/web/src/gaeb.ts) und bietet keine Übernahme an.

## Unterstütztes Austauschprofil

Grundlage sind die [Leistungsverzeichnisse des GAEB](https://www.gaeb.de/de/service/downloads/gaeb-datenaustausch/) und die [Fachdokumentation 3.4](https://www.gaeb.de/wp-content/uploads/2026/12/Fachdokumentation_GAEB-DA-XML_3.4_2026-09.pdf), insbesondere Abschnitt 4. Die XML-Namensräume haben die Form `http://www.gaeb.de/GAEB_DA_XML/DA{phase}/{version}`. Die unterstützten LV-Schemastände sind 3.3 mit `2021-05` und 3.4 mit `2026-09`. X81 und X83 verwenden jeweils den unbepreisten gemeinsamen Ausschnitt. Bei Ausgabe wird die Phase in Namensraum und `Award/DP` gesetzt. Die Dateiendung ist kein Prüfkriterium.

| Feld im XML | Zuordnung und Prüfung |
| --- | --- |
| `GAEBInfo` | Version, Ausgabemonat und Datum. Optionale Uhrzeit und Programmbezeichnung werden geprüft. Die Ausgabe nennt CraftOS als Erzeuger und behält das Quelldatum. |
| `PrjInfo` | Optionales Projekt mit `NamePrj`, `LblPrj`, Währung `Cur` und optionaler Bezeichnung `CurLbl`. |
| `Award/BoQ` | Ein Verzeichnis mit eindeutiger XML-ID, `BoQInfo/Name`, `LblBoQ`, optionalem Datum und Textmodus. |
| `BoQBkdn` | Reihenfolge, Typ, optionale Bezeichnung, Länge, Zahlentyp und optionale Ausrichtung. Bis fünf Ebenen, Los nur an erster Stelle, danach Position und ggf. einstelliger Index. Insgesamt höchstens 14 Stellen. |
| `BoQBody/BoQCtgy` | Vollständig belegte Ebenen mit ID, `RNoPart`, Titel `LblTx` und untergeordnetem Körper. Keine Mischformen mit unbesetzten Ebenen. |
| `Itemlist/Item` | ID, `RNoPart` und optionaler `RNoIndex` bleiben Zeichenketten. Getrennte Nummernteile bleiben beim Export erhalten. Gleichwertige numerische Geschwister mit abweichenden führenden Nullen werden abgewiesen. |
| `Qty`, `QU` | Menge größer als null mit maximal acht Vor- und drei Nachkommastellen. Einheit 1 bis 4 Zeichen. Schlussnullen der Menge können entfallen. |
| `Description` | `OutTxt` mit Kurztext, `DetailTxt` mit Langtext, `AllTxt` mit beidem. Einfache `span`-Texte, Absätze und Zeilenumbrüche. Bereichstitel bis 240, Kurztext bis 500 und Langtext bis 4.000 Zeichen. Absatzgrenzen werden als Zeilenumbrüche ausgegeben. |

Die Laufzeit liest ohne DTD oder externen Resolver. Der Vorlauf begrenzt Dateigröße auf 1 MiB, XML-Tiefe auf 32, Knoten auf 40.000 und Attribute je Knoten auf zwölf. Vorschau und Import akzeptieren maximal 1.400.000 Byte JSON, Änderungen 524.288 Byte. Bis zu 250 Bereiche und 500 Positionen sind möglich. Eine übergroße normierte Ausgabe ist ebenfalls unzulässig. Mehrdeutige IDs, zusätzliche Felder, fremde Namensräume, weitere Phasen, Anlagen, Formatvorlagen, Preise und Sonderpositionen führen zur vollständigen Ablehnung. Das Original wird nicht archiviert.

Die [unabhängige Schemaprüfung](../testing/P03-15-ACCEPTANCE.md) erfolgt außerhalb des Servers. Der Leser unterstützt das beschriebene Profil, keine beliebigen schemagültigen Dateien. Die Angebotskopie übernimmt die vollständigen Positionstexte mit Nummern, Einheiten und Mengen in eine neue, unbepreiste Variante. Sie behält keine dynamische Bindung an das Verzeichnis. Die bestehenden Grenzen von 60 Positionen je Variante und 160 Zeichen je Positionsbezeichnung gelten auch hier.
