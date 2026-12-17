# Berechtigungsabhängige Suche v1

[Bedienung](../user/SUCHE.md) · [Vertrag](../../src/Api/SearchEndpoints.cs) · [Abnahme](../testing/P02-11-ACCEPTANCE.md)

`POST /api/v1/tenants/{tenantId}/search` mit persönlicher Sitzung oder lokalem Testzugang. Keine API-Schlüssel. Der Suchtext bleibt im JSON-Body.

```json
{ "query": "Halle 472", "scope": "all", "offset": 0 }
```

- `query` enthält maximal 120 Zeichen, mindestens einen Buchstaben oder eine Ziffer und keine Steuerzeichen. `scope` ist optional und akzeptiert `all`, `customers` oder `documents`. `offset` ist die Zahl der zu überspringenden sichtbaren Treffer, standardmäßig null Einträge.
- `customers` und `documents` zählen die erlaubten Treffer im gewählten Bereich. `items` enthält bis zu 20 Einträge in der Reihenfolge Kunden, danach Dokumente, jeweils aufsteigend nach ID. Für die nächste Seite den Wert von `next` als `offset` übergeben. Bei `null` endet die Liste. Rechte und Daten werden pro Seite neu bestimmt. Nach Änderungen ab Position 0 suchen.
- Jeder Treffer enthält `module`, `id`, `title`, `source`, `excerpt` und bei Dokumenten die Versionsnummer `version`. Der Ausschnitt ist reiner Text. Die Zeichen » und « markieren Treffer in Dokumenten. Den Wert niemals als HTML einsetzen. Die Einzelsicht erneut über `GET …/crm/customers/{id}` oder `GET …/documents/{id}` abrufen.
- Bei ungültiger Eingabe HTTP 400. Ein fehlender Quellzugriff ergibt keine Treffer aus der betreffenden Quelle. Eine entzogene Mitgliedschaft sperrt die Abfrage. Bei konkurrierenden Änderungen (409) neu suchen. Wenn für eine bestehende Datei die verifizierten Originalbytes fehlen, kann die Nachindizierung scheitern (503). Speicher prüfen und neu suchen.

## Quellen und Freigaben

Der [Host](../../src/Host/Web/GlobalSearch.cs) verbindet die beiden Modulverträge und prüft Mitgliedschaft und beteiligte Leserechte nochmals vor der Rückgabe. Es gibt keinen Suchcache, keine Vorschlagsliste und keine Verwendung alter Treffer bei einem Fehler. Die Antwort gilt für den Abfragezeitpunkt. Die Module verwenden eigene Transaktionen.

| Quelle | Sichtbarkeit und Inhalt |
| --- | --- |
| [CRM](../../src/Modules/CRM/Infrastructure/DirectorySearch.cs) | Aktive Kunden mit `crm.customers.read`. `customer` durchsucht Nummer und Name. `contact` berücksichtigt verknüpfte Kontaktnamen ausschließlich mit `crm.contacts.read`. Keine Telefon-, E-Mail- oder Adresssuche. Mehrere Kontakte zählen zusammen als ein Kunde. |
| [Documents](../../src/Modules/Documents/Infrastructure/DocumentSearch.cs) | Benötigt Kunden- und Dokumentleserecht. Nur eigene, persönlich zugewiesene oder mit Teamrecht zugängliche [Dokumente](DOCUMENTS-V1.md). Zugehörige Kunden, Gebäude, Projekte und Anlagen werden vor dem Zählen über die Quellmodule geprüft. Nur die neueste freigegebene Version wird gezählt. `text` bezeichnet TXT-Inhalt, `ocr` tatsächlich erkannten Text, `title` Titel oder Dateinamen. Je Dokument nur ein Treffer. |

## Index und Betrieb

Die PostgreSQL-Konfiguration `simple` und `plainto_tsquery` verbinden Suchwörter mit UND. Alle Wörter müssen innerhalb derselben Quelle vorkommen, etwa im selben Kontaktnamen oder Textabschnitt. Die Suche wertet keine benutzerdefinierten Suchoperatoren aus. Wortformen und Wortteile werden nicht erweitert. Für PDF und PNG steht der Inhalt erst nach der [Texterkennung](../operations/DOCUMENT-PROCESSING.md) zur Verfügung. Bei ODT stehen ausschließlich Titel und Dateiname zur Verfügung.

Neue UTF-8-Textdateien erhalten bei Freigabe mit der Version verknüpfte Abschnitte von höchstens 32.768 UTF-16-Codeeinheiten. Die Aufteilung bevorzugt Leerraum. Sehr lange Zeichenfolgen ohne Wortgrenzen und Begriffe über der PostgreSQL-Lexemgrenze sind nicht verlässlich suchbar. PostgreSQL aktualisiert die GIN-Indizes auf Text und OCR mit der jeweiligen Transaktion. Frühere Versionen bleiben durch die Versionsbindung von aktuellen Treffern ausgeschlossen.

Für ältere TXT-Dateien holt die erste berechtigte Dokumentsuche fehlende Abschnitte anhand der freigegebenen Originale nach. Verknüpfungen, Prüfsummen und aktuelle Version werden dabei geprüft. Die erste Suche kann daher länger dauern. Das vollständige Backup enthält die abgeleiteten Texte. Der Mandantenexport überträgt das Original und lässt die neu erzeugbaren Abschnitte weg. Nach einer Wiederherstellung Suche und Dateizugriff gemeinsam prüfen.
