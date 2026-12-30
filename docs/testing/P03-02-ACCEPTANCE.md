# P03-02 · Angebotseditor

17.12.2026 · [Issue #85](https://github.com/rygos/CraftOS/issues/85) · [Anleitung](../user/ANGEBOTE.md) · [Schnittstelle](../api/QUOTES-V1.md)

## Editor öffnen · [#490](https://github.com/rygos/CraftOS/issues/490)

Der [Quellentest](../../apps/web/src/quoteSources.test.ts) prüft die Reihenfolge, alle vier Kombinationen der optionalen Leserechte, den Abbruch und verspätete Antworten. Der [Browsertest](../../tests/e2e/quote-sources.spec.ts) hält alle drei Folgeantworten zurück, bis alle drei Anfragen eingetroffen sind. Weitere Fälle prüfen den Vorlagenhinweis, GAEB mit nachgeladener Vorlage und eine spätere Ablehnung nach einem ersten Serverfehler. 401 beendet die Sitzung. 403 und 404 heben die Mandantenauswahl auf. Bei mehreren Fehlern haben diese Zugriffsfehler Vorrang.

Lokaler Einzelvergleich in Chromium 160 mit synthetischer API und beiden Quellenrechten. Jede Antwort wurde um 200 ms verzögert. Gemessen wurde vom Klick auf **Angebot erstellen** bis zum Einfügen des Hinweises oder Editors in die Seite.

| Ausgangslage | Basis `8dd4f89f` | Änderung #490 |
| --- | --- | --- |
| Keine Vorlage | 4 Anfragen, 902 ms | 1 Anfrage, 224 ms |
| Verwendbare Vorlage | 4 Anfragen, 885 ms | 4 Anfragen, 497 ms |

Die drei Folgeanfragen begannen 213, 218 und 218 ms nach Eingang der Vorlagenanfrage. Alle 16 verglichenen Eingabe- und Auswahlwerte waren identisch. Der Versuch belegt die Reihenfolge unter kontrollierter Verzögerung. Er liefert keine Aussage zur Latenz mit dem produktiven Dienst oder zur Datenbanklast.

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Firmenlayout | Bestanden. REQ-M02-L380. Die gerasterten PDF-Seiten zeigen das Testlogo, die blaue Akzentfarbe, die Wortmarke WERKRAUM NORD, Briefkopf, Rechnungsanschrift, Einleitung und Service 372. Ungültige Länge und ungültige Zeichen im Logo wurden abgewiesen. |
| Positionsauswahl | Bestanden. REQ-M02-L385. Der Server zählt Pflicht-, Alternativ-, Optional- und Bedarfspositionen gemäß Auswahl. Er verwirft doppelte IDs, fremde Zeilen, fehlende Pflichtpositionen und zwei gleichzeitig gewählte Alternativen. Eine neue Vorschau verändert die gespeicherte Summe nicht. |
| Ausstattungsvarianten | Bestanden. REQ-M02-L386. Beide Varianten haben ihre eigenen Summen. Die Paketzeile Montage enthält nur gewählte Positionen und wird in der Gesamtsumme genau einmal berücksichtigt. |
| Bausteine übernehmen | Bestanden. REQ-M02-L387. Stückliste, Leistungspaket, externer Voranschlag, Briefkopf und Textfeld wurden mit ihren Quellen übernommen. Fremde Vorlagen, ungültige Fassungen und Preisüberschreibung der Pauschale abgewiesen. Nach Änderungen von Logo, Text, Feldwert und Stamm blieben gespeicherte Inhalte und PDF-Text gleich. |
| Zweisprachige Ausgabe | Bestanden. REQ-M02-L392. Dieselbe Angebots-ID und Revision 1 zeigen 04.03.2026 und 1.251,75 EUR bzw. 04 Mar 2026 und 1,251.75 EUR. Bei fehlender Übersetzung bleibt die deutsche Ausgabe verfügbar, die englische scheitert mit 409. |
| Leserechte | Bestanden. Komponenten und Voranschlags-ID fehlen ohne die zugehörigen Quellenrechte. Die PDF-Dateien enthalten weder interne Komponenten noch Lieferantendaten. Ein verborgenes Gesellschaftsfeld sperrt die zugehörige Ausgabe. Nach dem Entzug eines Textfelds scheitern auch der Abruf und die Wiederholung der früheren Anfrage. |
| Grenzen und Wiederholung | Bestanden. Eine identische Wiederholung liefert dieselbe ID und Fassung, eine geänderte Nutzlast unter gleicher Anfrage-ID einen Konflikt. Fremdmandant und andere Gesellschaft haben keinen Zugriff. Ohne gesetzten Kontext sieht die Laufzeitrolle keine einzige Angebotszeile. Die Abschaltung des Vorlagenmoduls verhindert auch den PDF-Abruf. |

## Nachrechnung und Druck

Die folgende Rechnung verwendet die Eingabewerte der [HTTP-Probe](../../tests/integration/quotes_smoke.py). Der erste Betrag stammt aus einem gespeicherten Kostenvoranschlag. Ein Strich kennzeichnet eine abgewählte Position.

| Leistung | Grundausstattung in EUR | Komfort in EUR |
| --- | ---: | ---: |
| Planung | 180,00 | 180,00 |
| Montagesatz, 2 × 520,50 | 1.041,00 | — |
| Anschlusspaket | — | 1.300,00 |
| Abdeckung, 1,5 × 20,50 | 30,75 | — |
| Nacharbeit, 2 × 80,00 | — | 160,00 |
| Gesamt netto | 1.251,75 | 1.640,00 |

Davon entfallen bei der Grundausstattung 1.071,75 EUR auf Montage. Die Ausgaben auf Deutsch und Englisch wurden mit Poppler gerastert und der extrahierte Text zeilenweise geprüft. Die Unterschiede bei Dezimalzeichen, Einheiten, Auswahltexten und Datum ändern die Beträge nicht. Ein Langfall mit 90 Einleitungszeilen und 50 Positionen führt bis zur dritten Seite. Die letzte Position, die Paketzeile und die Nettosumme von 1.537,50 EUR sind enthalten.

## Gesamtlauf und Bedienung

205 .NET-Tests und 791 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 31 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 104 Tabellen, 53 Mandanten und 25 Objekte.

Darin enthalten sind [elf gezielte Tests](../../tests/unit/CraftOS.Host.Tests/QuoteTests.cs) und 16 HTTP-, Datenbank- und Dokumentprüfungen. Die Architekturprüfung umfasst 31 Projekte und 80 Kanten. Vier kompilierte Gegenproben bestanden. Kalkulation und Angebotseditor werden erst beim Öffnen geladen. Im Release-Build sank das anfängliche JavaScript von 514,46 auf 479,98 kB.

Der [Chromium-Fall](../../tests/e2e/activities.spec.ts) hat ein Logo und zwei Vorlagen angelegt, die Variante Basis mit 241,00 EUR sowie die Kopie Erweitert mit 286,00 EUR gespeichert, die Auswahl geändert, beide Sprachfassungen heruntergeladen und den gespeicherten Entwurf erneut geöffnet. Automatisierte A/AA-Prüfung bei 320 CSS-Pixeln. Beim zweiten Durchgang im Browser blieb die gespeicherte Summe von 513,00 EUR unter einer Vorschau von 618,00 EUR erhalten. Helle und dunkle Darstellung bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf oder Konsolenfehler. Manuelle Screenreader-Prüfung offen.

## Wechsel und Grenzen

Vor der Migration antwortete die neue Route mit 404. `TemplateLogo` ergänzt ein optionales Feld in `documents.form_edition`. `QuoteDrafts` legt `sales.quote_revision` mit erzwungener Zeilenfilterung an. Nach dem Wechsel blieben die verglichenen Organisations- und Kundendaten, Importbezüge und Zusammenführung, Objektstruktur, Preise, Stücklisten, beide Protokollversionen, beide Suchabschnitte, Briefvorlage sowie die Kalkulation über 369,64 EUR erhalten. Alle 20 geprüften Rechtefunktionen lieferten wahr.

Vor dem Wechsel Datenbank, Objekte und Konfiguration zusammen sichern. Bei einem Fehler Schreibvorgänge anhalten, den letzten geprüften Satz mit passender Anwendung separat wiederherstellen und neu hinzugekommene Daten abgleichen. Beim Rückbau der Tabellen gingen gespeicherte Angebote und Logos verloren. Drucke sind Nettoentwürfe. Versionswechsel folgen in P03-03, Freigabe und Annahme in P03-04. Keine kaufmännische, rechtliche oder produktive Freigabe.
