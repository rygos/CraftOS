# Angebote V1 · Entwürfe

[Verträge](../../src/Modules/Sales/Contracts/Quotes.cs) · [Regeln](../../src/Modules/Sales/Application/QuoteRules.cs) · [Bedienung](../user/ANGEBOTE.md) · [Prüfung](../testing/P03-02-ACCEPTANCE.md)

## Zugriffe und Bestand

Unter `/api/v1/tenants/{tenantId}/sales/quotes` gelten aktuelle Mitgliedschaft, Gesellschaftszugriff, aktivierte Vorlagen, `sales.quotes.read`, `crm.customers.read`, `crm.addresses.read` und `documents.templates.read`. Zum Erstellen kommen `sales.quotes.compose` und `documents.templates.print` hinzu, zum PDF-Abruf `sales.quotes.print` und `documents.templates.print`.

| Aufruf | Bedeutung |
| --- | --- |
| `GET ?companyId=…&after=…` | Bis 25 Einträge pro Seite, Fortsetzung mit `next`. Die Antwort enthält die wirksamen Rechte für das Angebot. |
| `POST` | `NewQuote` mit eigener Anfrage-ID, Gesellschaft, aktivem Kunden und dessen Revision, Datum, Gültigkeit, Währung, Vorlagen und Varianten. Die erste Fassung hat Revision 1. Höchstens 256 KiB. |
| `GET /{id}?companyId=…&revision=…` | Konkreter gespeicherter Stand mit ursprünglicher Anrede, Anschriften, Fassungen und Beträgen. Komponentenbezüge und Voranschlags-ID setzen zusätzlich die Leserechte der betreffenden Quelle voraus. |
| `POST /{id}/selection` | Vorschau für Gesellschaft, Revision, Variante, Sprache und ggf. vollständige Liste gewählter Positions-IDs. Keine Speicherung. Höchstens 16 KiB. |
| `GET /{id}/pdf?companyId=…&revision=…&variantId=…&language=de` | A4-Entwurf mit der gespeicherten Auswahl dieser Fassung. Alternativ `language=en`. Kein übermittelter Betrag und keine geänderte Auswahl werden übernommen. |

Die Anwendung holt den aktuellen Kunden einschließlich der ausgewählten Anschriften über das CRM. Die Rechnungsanschrift ergänzt, sofern gewählt, den Empfängernamen. Die Datenbank beschränkt die nur ergänzbare Tabelle `sales.quote_revision` auf Mandant, Gesellschaft und Operation. Die Kombination aus Mandant, Gesellschaft, Angebots-ID und Revision ist eindeutig. Gleiche Anfrage desselben Kontos im selben Mandanten und Unternehmen wiederholen, um dasselbe Angebot abzurufen. Abweichende Nutzdaten zur selben Anfrage-ID ergeben 409. Eine fremde oder fehlende Referenz ergibt 404, fehlende Rechte sperren den Zugriff. Bei einer zwischenzeitlich geänderten Kunden- oder Vorlagenrevision neu laden.

## Positionen und Summen

Jede der bis zu acht Varianten besitzt bis zu 60 Positionen. Insgesamt sind 120 möglich. Variantennamen unterscheiden sich auch ohne Berücksichtigung der Groß- und Kleinschreibung. Nur eine der folgenden Quellen pro Zeile angeben.

- Frei eingegebene Leistung mit `name`, `unit`, `quantity` und `unitNet`. Die Menge hat bis zu sechs Nachkommastellen, der externe Einzelpreis bis zu vier. Dezimalangaben als Zeichenketten mit Punkt.
- `assembly` mit `assemblyId` und `editionId` sowie Menge und externem Einzelpreis. Die Leistungsfassung liefert Bezeichnung und Einheit. Die Auflösung über den [Katalog](ASSEMBLIES-V1.md) verlangt Artikel- und Leistungsleserecht. Komponenten und Mengen bleiben im internen Stand. Ausgemusterte Varianten verhindern die Übernahme.
- `estimateId` mit `sales.estimates.read`. Der [Kostenvoranschlag](CALCULATIONS-V1.md) liefert Titel und Gesamtnetto als Pauschale. Abweichende Währung oder zusätzliche Betragsangaben werden abgewiesen. Interne Berechnung und Kostenansätze werden nicht übernommen.

`fixed` ist Pflicht, in jeder `alternative`-Gruppe müssen mindestens zwei Positionen vorliegen und genau eine muss gewählt sein. Gruppenschlüssel enthalten ASCII-Buchstaben, Ziffern, Bindestrich oder Unterstrich. `optional` und `demand` zählen bei ausdrücklicher Auswahl. Mindestens eine Zeile muss gewählt sein. Menge mal Einzelpreis ergibt den Zeilenbetrag, kaufmännisch auf Cent gerundet. Die Summe der gewählten Zeilen ist der Nettobetrag der Variante. Ein `package` fasst Zeilen zu einer darin enthaltenen Teilsumme zusammen. Englische Paketnamen müssen je Paket übereinstimmen. Fehlende Pflichtzeilen, doppelte IDs, falsche Varianten, zusätzliche Betragsfelder und widersprüchliche Alternativen werden abgewiesen.

## Vorlagen und Sprachen

`german` und optional `english` verweisen je auf eine eigene freigegebene [Vorlage](TEMPLATES-V1.md) mit `formId`, `edition`, `title` und bei einem Textplatzhalter `message`. Die Vorlagen liefern Firmenauftritt, Kopf und aufgelöste Textbausteine. Nur zur Weitergabe freigegebene eigene Felder sind zulässig. Beim Laden wird die Zugriffsberechtigung auf die verwendeten Felder der historischen Vorlagen erneut geprüft. Bei normaler Änderung wird die gespeicherte Fassung nicht neu zusammengesetzt. Wird ein Feld gesperrt, ist der Zugriff auf den zugehörigen vollständigen Stand gesperrt, bis alle verwendeten Felder wieder zulässig sind.

Für eine englische Ausgabe müssen Übersetzungen für die gewählte Variante, sämtliche Positionen einschließlich abgewählter Alternativen und alle Pakete sowie die englische Vorlage vorliegen. Bei einer Lücke liefert die Ausgabe 409. Eigennamen und Anschriften bleiben unverändert. Dezimal- und Tausenderzeichen sowie Datumsangaben werden ausschließlich zur Anzeige lokalisiert. Freitext wird als Schrift gesetzt. Keine Auswertung von HTML, Skripten oder externen Bildverweisen.

## Logo und Druck

Das Logo ist ein optionaler Bestandteil der Vorlagenfassung. Die Webanwendung liest eine lokale PNG-Datei bis 2 MiB und 4096 Pixel je Seite, passt sie proportional auf weißen Hintergrund ein und sendet nur die RGB-Farbwerte von 240 × 96 Pixeln in Leserichtung. Die API akzeptiert hierfür exakt 92.160 Base64-Zeichen ohne Auffüllung. Das entspricht 69.120 Farbbytes. Der Dienst erzeugt den [Bitmap-Kopf](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-bitmapfileheader) und die [Bildzeilen](https://learn.microsoft.com/en-us/windows/win32/gdi/bitmap-storage) selbst und übergibt die begrenzte Grafik an [PDFsharp](https://docs.pdfsharp.net/PDFsharp/Topics/Bitmap-Images/Formats.html). Die ursprüngliche Bilddatei und deren Metadaten verlassen den Browser nicht.

Die Ausgabe hat höchstens 32 Seiten, verwendet eingebettete DejaVu-Schrift und bleibt als Entwurf gekennzeichnet. Positionen verwenden positive Nettowerte in einer Währung. Freigabe, Annahme, Versand und Steuerberechnung sind eigene Arbeitspakete.
