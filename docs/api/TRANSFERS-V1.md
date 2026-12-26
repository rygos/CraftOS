# Stammdatenaustausch und Zusammenführung v1

[HTTP-Vertrag](../../src/Api/TransferEndpoints.cs) · [CRM](CRM-V1.md) · [Katalog](CATALOG-V1.md) · [Bedienung](../user/DATENAUSTAUSCH.md) · [Abnahme](../testing/P02-12-ACCEPTANCE.md)

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}`. Persönlicher Zugang und aktuelle Mitgliedschaft erforderlich. Die Gründungsmitgliedschaft ist für Dateiübernahme, Dateiausgabe, Dublettenvorschläge und Bestätigung erforderlich. Allgemeine Bearbeitungsrechte allein genügen nicht. Fehlende Berechtigung ergibt 403, fremde oder fehlende Referenzen 404, ungültige Eingaben 400 und ein zwischenzeitlicher Konflikt 409. Für die lokale Erprobung stehen synthetische Entwicklungskonten zur Verfügung.

Für die Übernahme von Lieferantenartikeln und Konditionen gilt der gesonderte [DATANORM-Vertrag](DATANORM-V1.md).

## Dateien

| POST unter `/transfers` | Vertrag |
| --- | --- |
| `/preview` | `{profile,format,content}` mit Standard-Base64 der unveränderten Datei. Liefert `counts`, `issues`, `ticket` und `committed=false`. Kein Schreibvorgang. |
| `/commit` | `{file,ticket,confirmed:true}` mit identischem Vorschauobjekt als `file`. Das zeitbegrenzte, geschützte Ticket bindet zehn Minuten lang Mandant, Person, Mitgliedschaft, Profil, Format, SHA-256 der Datei und alle Mengen. Neue Prüfung im Modul in einer serialisierbaren Transaktion, atomare Übernahme erst bei Übereinstimmung. Eine erfolgreiche Antwort enthält die Mengen und `committed=true`. |
| `/export` | `{profile,format,after?}`. Antwort als Download, bei weiteren Datensätzen den Header `X-CraftOS-Next` unverändert als `after` übernehmen. Aufsteigende lokale IDs und vollständige Kundengruppen. Jede Seite liest ihren eigenen Stand. Keine seitenübergreifende Momentaufnahme. |

Maximal 1.048.576 Dateibytes und 200 Datenzeilen. Obergrenze des Upload-Requests einschließlich Base64 und Ticket 1.420.000 Bytes. Ergebnisse enthalten keine Quelldatei. `counts` enthält `rows`, `created`, `matched`, `newContacts`, `knownContacts`, `newLinks`, `knownLinks`, `manufacturers` und `groups`. `created` und `matched` beziehen sich jeweils auf Kunden oder Artikel. Bei Konflikten liefert nur die Vorschau Zeilenhinweise und kein Ticket. `line=0` steht für Dateifehler, 1 für den Kopf. JSON beginnt für die Fehleranzeige ebenfalls bei 2. `code` unterscheidet `format`, `invalid`, `ambiguous` und Konflikte mit Kontakt, Kunde, Verzeichnis oder Artikel. Die Clientanwendung vergleicht die Mengen vor und nach der Übernahme.

### Formate und Felder

| Profil | Verbindliche Spalten oder JSON-Schlüssel in der Dateisprache |
| --- | --- |
| `customers` | Kundenbezug, Nummer, Art, Name, Kontaktbezug, Kontakt, E-Mail, Telefon |
| `catalog` | Nummer, Name, Hersteller, Herstellername, Herstellerartikel, Gruppe, Gruppenname |
| `tooltime` | Kundennummer, Firma, Vorname, Nachname, E-Mail, Telefon |

- `csv` verwendet UTF-8, optional BOM, Semikolon und eine Kopfzeile. Ein Datensatz je Zeile, doppelte Anführungszeichen innerhalb eines zitierten Feldes verdoppeln. Für die [Abwehr unerwünschter Formelauswertung](https://owasp.org/www-community/attacks/CSV_Injection) werden alle Felder zitiert. Beginnt Text nach Leerraum mit einem Formelzeichen aus `= + - @` oder dem entsprechenden Vollbreitenzeichen, stellt CraftOS ein `~` voran. Ein führendes `~` wird verdoppelt. Der Leser entfernt genau diese Maskierung. Ein unmaskiertes führendes Gleichheitszeichen wird zurückgewiesen. Steuerzeichen sind unzulässig.
- `xlsx` unterstützt ein einzelnes sichtbares [SpreadsheetML-Blatt](https://learn.microsoft.com/en-us/office/open-xml/spreadsheet/how-to-create-a-spreadsheet-document-by-providing-a-file-name) mit Kopfzeile. Nur Textzellen, inline oder aus der gemeinsamen Zeichenfolgentabelle, und Leerzellen. Keine Datums- oder Zahlenkonvertierung. Maximal zehn erlaubte Bestandteile und zusammen 4 MiB entpackte XML-Daten. Größen- und Strukturlimits vor Verarbeitung, keine DTDs, externen Ziele, Makros oder Formeln. Das Profil deckt bewusst einen begrenzten Satz von Arbeitsmappen ab.
- `json` verwendet ein UTF-8-Array aus Objekten mit exakt den genannten Schlüsseln und ausschließlich Zeichenketten. Nicht benötigte Werte sind leere Zeichenketten. Keine zusätzlichen oder doppelten Schlüssel.

Die [Integrationsbibliothek](../../src/Integrations/Tabular/TabularFile.cs) hat keinen Datenbankzugang. Die Module übernehmen nur typisierte Daten. Für alle Profile gilt die Fachvalidierung der jeweiligen Stammdaten. Der Austausch dient der Neuanlage und dem exakten Wiedererkennen. Ein widersprüchlicher Bestand stoppt den gesamten Teil.

### Referenzen und Übernahme

**Kunden.** Pro Kundenbezug wiederholen sich Nummer, Art (`private`, `business` oder `prospect`) und Name unverändert. Ohne Kontakt bleiben alle vier Kontaktfelder leer. Mit Kontakt sind Bezug und Name erforderlich. Höchstens 32 unterschiedliche Kontakte je Kunde, je Zuordnung eine Zeile. Gleiche Kontaktbezüge bewahren Mehrfachzuordnungen. Der eigene Export verwendet UUIDs. Eine vorhandene lokale ID muss zusammen mit allen Fachwerten und der vollständigen Kontaktmenge übereinstimmen. Sonst verhindern Nummernkollisionen oder abweichende Zuordnungen die Übernahme.

**ToolTime.** Das Eingabeprofil ist eine ausdrückliche Zuordnung aus dem [dokumentierten Kundendatenexport](https://support.tooltime.app/de/articles/4538822-datenexporte-aus-tooltime) anhand der [Kundenfelder](https://support.tooltime.app/de/articles/6259472-kunden-anlegen). Es setzt weder feste Originalüberschriften noch eine direkte Verbindung zum Anbieter voraus. Kundennummer wird zu normalisierter Nummer und stabiler Quellreferenz. Firma wird zum Geschäftsnamen. Ohne Firma ergeben Vor- und Nachname den Privatnamen. Bei vorhandenen Personendaten entsteht je Nummer ein Kontakt mit Vor- und Nachname oder ersatzweise Firma sowie E-Mail und Telefon. Mehrere Kontakte je Kundennummer erfordern das eigene Profil. Vorab die Zuordnung mit echten Exporten des jeweiligen Betriebs prüfen.

**Artikel.** Interne Nummer und Paar aus Hersteller-ID und Herstellerartikel müssen auf denselben Artikel zeigen oder beide frei sein. Name, Gruppe und Verzeichniseinträge müssen übereinstimmen. Hersteller und Gruppe werden anhand ihrer Nummer im Mandanten erkannt, fehlende Verzeichniseinträge zusammen mit der Standardvariante `STD` angelegt. Gleiche Herstellerartikelnummern unterschiedlicher Hersteller sind eigenständig. Der Austausch enthält keine Preis-, Bestands- oder Lieferantendaten.

## Zusammenführung

- `GET /crm/customers/{id}/candidates` ermittelt für den aktiven Zielkunden aktive Kunden derselben Art mit nach Datenbank-Kleinschreibung gleichem Namen oder einer gemeinsamen Kontakt-ID. `GET /crm/customers/{id}/sources` zeigt frühere Akten mit normalem Kundenleserecht. Beide Seiten verwenden `after`, höchstens 25 Einträge und `next`.
- `POST /crm/customers/{id}/merge` verlangt `sourceId`, `sourceNumber` in exakter Schreibweise, `sourceRevision`, `targetRevision` und `confirmed=true`. Dieselbe Vorschlagsregel gilt beim Schreiben erneut. Selbstbezüge, archivierte Akten und Ketten sind ausgeschlossen. Obergrenze nach Vereinigung 32 Kontakte. Beide Revisionen steigen genau einmal.
- Die alte ID bleibt archiviert und liefert `mergedInto` im Kundenprofil. Eine Reaktivierung des alten Eintrags ist ausgeschlossen. Verknüpfte Objekte und Dokumente behalten die bisherige Kombination der IDs. Die Objektauflösung liefert die aktuelle Nummer und den Namen des Hauptprofils. Frühere Aktivitäten und Adressen bleiben in ihrer eigenen Akte. Die fachlichen Leserechte gelten unverändert.

`CustomerConsolidation` ergänzt `crm.customer_merge` und `crm.import_link` mit mandantengebundenen Fremdschlüsseln und erzwungener Zeilenisolation. Das erste Journal bindet Ausgangsrevisionen, beide IDs, Akteur und Zeitpunkt an die regulären Ereignisse `customer.archived` und `customer.updated`. Das zweite bindet Herkunft, Art und Quellreferenz an genau eine lokale ID. Die Laufzeit darf beide Tabellen nur lesen und ergänzen. Das Lesen der Importzuordnungen verlangt den gesonderten Verarbeitungskontext. Neue Stammsätze erzeugen die normalen Änderungsereignisse. Reine Vorschauen schreiben weder Zuordnungen noch Dateiinhalte.

Bei konfiguriertem [CRM-Kundennummernkreis](CRM-V1.md#mandantenweite-kunden--und-objektnummernkreise) bindet das bestehende Vorschauticket zusätzlich die genaue Edition und den geplanten Zählerstand (`numberContinuation`). Originalnummern bleiben erhalten. Ein zwischenzeitlich geänderter Stand erfordert eine neue Vorschau, auch bei unveränderten Mengen.

Beim Profil `catalog` liefern Vorschau und Bestätigung für jeden eingerichteten [Katalognummernkreis](CATALOG-V1.md#katalognummern) einen Eintrag in `catalogContinuations`. Das Ticket bindet zusätzlich `kind`, `revision`, `currentNext` und `proposedNext` je Typ. Wenn keiner eingerichtet ist, entfällt das Feld. Bereits eine zwischenzeitliche Änderung der Einstellung oder des Zählers erfordert eine neue Vorschau. Die Bestätigung übernimmt die Nummern aus der Datei auch bei aktivierter Automatik. Nur passende neue interne Nummern erhöhen die Zähler. Die gesamte Datei einschließlich der Zähler wird gemeinsam bestätigt oder verworfen.

Bricht PostgreSQL den bereits geprüften Schreibvorgang mit einem Serialisierungskonflikt ab, kann der Host die Übernahme einmal mit aktueller Berechtigung und neu ermitteltem Plan wiederholen. Die Bestätigung muss weiterhin zum Plan passen. Das gilt auch für die Katalogschreibvorgänge aus DATANORM, ELDANORM und BMEcat. Bei Zeitüberschreitungen oder unklarem Transaktionsergebnis gibt es keine automatische Wiederholung. Bei HTTP 409 den aktuellen Bestand prüfen und eine neue Vorschau anfordern.
