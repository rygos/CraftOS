# P04-13 · Open Masterdata und weitere Schnittstellen

[Issue #146](https://github.com/rygos/CraftOS/issues/146) · [Anleitung](../user/LIEFERANTENDIENSTE.md) · [HTTP- und Nachrichtenvertrag](../api/LIEFERANTENDIENSTE-V1.md) · [Einrichtung](../operations/LOCAL-BACKEND.md#lieferantendienste)

## Ausgeführte Fachprüfungen am 19.12.2026

| Prüfung | Befund |
| --- | --- |
| Adapter registrieren, aktualisieren und zurücknehmen | Bestanden. REQ-M08-L540, REQ-M08-L559. Beim Austausch von 1.0 gegen 1.8.2 und zurück ergab derselbe OCI-Import 14,00 EUR. Die Prüfsumme des Hosts blieb gleich. Version 2.0 deaktivierte das betroffene Profil. Open Connect blieb abrufbar. |
| Artikel, Datenblatt, Zeichnung und Ersatzteile zuordnen | Bestanden. REQ-M08-L544, REQ-M08-L556, REQ-M08-L557. Bei V-22 stimmten IDS-22 und die Herstellernummer 22 überein. Das Datenblatt nannte EPDM. Die Zeichnung und die Liste enthielten drei Positionen. Eine fehlende Zeichnung ließ das Datenblatt intakt. Bei fremder Kennung gab es kein Ergebnis. Aktive SVG-Inhalte und falsche Dateitypen wurden abgewiesen. |
| Zwei Verzeichnisse getrennt abfragen | Bestanden. REQ-M08-L545, REQ-M08-L548. SHK-TEST meldete 4711, OPEN-TEST meldete 4812. Beide Auskünfte enthielten Status und Anschrift. Falsche Unternehmen, Versionen und Methoden wurden abgewiesen. |
| UGL-Angebot und OCI-Warenkorb getrennt prüfen | Bestanden. REQ-M08-L546, REQ-M08-L547. UGL übermittelte drei Stück für 12,60 EUR, OCI vier für 13,00 EUR. Erst die bestätigte Rückgabe erzeugte Bedarfe mit Position und Referenz. Falsche Satzart, doppelte Formularschlüssel und ungültige Beträge lieferten keinen buchbaren Warenkorb. |
| Zwei Katalogformate ohne Überschreiben übernehmen | Bestanden. REQ-M08-L549, REQ-M08-L551. EL-12 behielt DS-12, Bezeichnung, PCE und den Gültigkeitsbeginn 01.01.2027. BM-210 behielt EV-210, Eckventil 1/2 Zoll und C62. 4,80 EUR je zehn BM-211 ergaben 0,48 EUR je Stück. Unvollständige Sätze, negative Preise, DTD, abweichender Lieferant und Namenskonflikt blieben ohne Übernahme. |
| Bestellnachrichten und Klärung am Vorgang verfolgen | Bestanden. REQ-M08-L550. Die freigegebene Fassung und ihre Artikel standen in ORDERS. Eine fremde Bestellreferenz erzeugte einen Klärungseintrag bei unverändertem Status. Eine richtige ORDRSP bestätigte die Bestellung genau einmal. Eine weitere Testbestellung zeigte die Ablehnung. Manuelle Umgehung, Wiederholung und Antwort nach Lieferantensperre waren gesperrt. |
| Herstellerkonfiguration mit gewählter Variante prüfen | Bestanden. REQ-M08-L552. WAND ergab zwei Stück für 16,50 EUR. Artikel, Variante, Referenz, Position und Menge stimmten am Bedarf. Fehlende Menge, abweichende Variante, falscher Projekttyp und nicht freigegebener Dienst ergaben keine Übernahme. |
| Testbetrieb und fehlende Freigaben trennen | Bestanden. REQ-M08-L561, REQ-M08-L563. Der Host meldete alle Simulationen als Testbetrieb. Lokale und externe Testantworten blieben unterscheidbar. Ohne Freigabe, mit falschem Vertrag oder im Produktivmodus blieb die Route gesperrt. Die Voraussetzungen sind je Profil im Betriebshandbuch erfasst. |

## Daten und Berechtigungen

Der [Hosttest](../../tests/integration/trade_smoke.py) richtet mit [synthetischen Daten](../../tests/integration/trade_fixture.py) einen Artikel, zwei aktive Varianten, den Lieferanten und eine freigegebene Bestellung ein. Ohne Anmeldung, mit Lesekonto, fremder Zuordnung, selbst gewählter URL oder fehlender Testbestätigung wurde der Aufruf zurückgewiesen. Ein verändertes oder aus einem anderen Mandanten übernommenes Ticket war ungültig.

Zwei gleichzeitige Bestätigungen derselben Rückgabe ergaben je Profil dieselbe Bedarfs-ID. Eine abweichende Wiederholung mit anderem Lagerkürzel ergab HTTP 409. Es gab weiterhin nur die vorbereitete Testbestellung. Vor Bestätigung eines Katalogimports war der neue Artikel nicht auffindbar. Die Verwendung des Katalogtickets für DATANORM, eine veränderte Datei und ein fehlender Prüfhaken scheiterten.

Der EDI-Test vergleicht Bestellfassung und Ereignisfolge mit dem Sendebeleg. Nach Sperrung des Lieferanten blieb die Ereignisliste unverändert. Die Migration [TradeReplySupplier](../../src/Modules/Purchasing/Infrastructure/Migrations/20261219012439_TradeReplySupplier.cs) beschränkt das zusätzliche Leserecht für die Antwort auf den zu dieser Bestellung gehörenden Lieferanten. Andere Gesellschaften und Bestellungen erhalten dadurch keinen allgemeinen Lesezugriff.

## Unabhängiger Adapterwechsel

Neben den [automatisierten Profilprüfungen](../../tests/unit/CraftOS.Host.Tests/TradeAdaptersTests.cs) lief eine eigenständige lokale HTTPS-Gegenstelle über zwei Testmandanten. Der unveränderte Release-Host wurde mit getrennten Konfigurationen gestartet. 26 unterschiedliche Anfrage-IDs ließen sich den sieben Online-Profilen zuordnen. In diesem Versuch lieferte das OCI-Gegenkonto sieben Stück zu je 2,00 EUR. Die lokale Simulation der Tabelle oben verwendet andere Preise.

1. Adapter 1.0 registriert und denselben Import mit 1.8.2 wiederholt. Beide Vorschauen ergaben 14,00 EUR. Das alte Ticket ließ sich nach dem Wechsel nicht einlösen.
2. Adapter 2.0, fehlende Freigabe, falschen Vertrag, Produktionsmodus und unverschlüsseltes Ziel getestet. Kein nutzbarer Abruf über diese Einträge. Open Connect blieb im selben Host aktiv.
3. Version 1.0 wiederhergestellt und den Bedarf einmal übernommen. Fremde Konten, falsche Korrelation, abweichender EDI-Absender, Umleitung und zu große Antwort ergaben keine Übernahme. Bei einer Sperrung während des Abrufs wurde die Antwort verworfen. Die geprüften Hostprotokolle enthielten weder untersuchte Zugangswerte noch Bestellinhalte.

## Referenzdateien

- Der [BMEcat-Beispielkatalog](../../apps/web/public/vorlagen/bmecat-12.xml) bestand die Prüfung mit `xmllint --nonet --noout --schema` gegen `bmecat_new_catalog_1_2.xsd` aus dem [BME-Schemapaket](https://a.storyblok.com/f/104752/x/b7ed0193f6/bmecat_12_xsd_all_in_one.zip). Die zweite Position prüft die Preisbasis zehn. Das Webbeispiel für ELDANORM enthält „Druckschalter 12 V“. Der Hosttest benutzt zusätzlich „Druckschalter für Pumpen“ zur Prüfung der CP850-Umlaute.
- Das [BVBS-Schemapaket für xi:opd 1.10](https://www.bvbs.de/wp-content/uploads/2024/08/xi-opd_V1.10.zip) ließ sich lokal nicht unverändert kompilieren. `DATE_type` bezieht sich in `xi-opd_V1.10.xsd` auf `xs:datetime`. Eine nur für den Vergleich angelegte Kopie mit `xs:dateTime` als einziger Änderung akzeptierte die synthetische Rückgabe. Dies ist keine Validierung gegen ein unverändertes Verbandsschema. Der Laufzeitparser prüft den dokumentierten Ausschnitt. Die Prüfschemata sind kein Laufzeitbestandteil.

## Bedienung und Regression

Der [Browserfall](../../tests/e2e/trade-adapters.spec.ts) verarbeitet beide heruntergeladenen Beispiele über die Vorschau, öffnet den Artikel und prüft Datenblatt, Zeichnung, fehlenden Anhang und Fremdbezug. In der schmalen Ansicht folgen Rückgabe, erneute Prüfung mit gleichem Lager und Termin, Übernahme als Bedarf, Freigabe, EDIFACT-Testversand, Klärung und Bestätigung. Beim erneuten Prüfen bleibt der Fokus erhalten und die Bestätigung muss erneut erfolgen.

Der gemeinsame Warenkorb hatte im ersten Browserlauf auch bei IDS den neuen Tabellennamen. Nach der Korrektur nutzt IDS wieder „Shopartikel und Zuordnung im Artikelstamm“. Die neuen Dienste nutzen „Lieferantenartikel und Zuordnung im Artikelstamm“. Die vier gezielten [Browserprüfungen](../../tests/e2e) für DATANORM, IDS, Bestellungen und die neuen Dienste bestanden.

Die Sichtprüfung umfasste 26 Zustände je Farbschema bei 390, 1.440 und 1.920 CSS-Pixeln. Hinzu kamen schmale und mittlere Breiten, 200 Prozent Browserzoom, erzwungene Farben, reduzierte Bewegung, Tastatur, Abbruch, unterbrochene Verbindung und erneuter Abruf. Bei der Kartenansicht meldete die automatische Geometrieprüfung die optisch ausgeblendete Kopfzeile. Der Tabellenkopf hat dort eine beschnittene Fläche von 1 × 1 Pixel. Die Feldnamen neben den Werten blieben lesbar.

Release-Build und 573 .NET-Tests bestanden. Die Architekturprüfung erfasste 40 Projekte, 120 Referenzkanten und vier Prüfungen kompilierter Modulgrenzen. Die 14 EF-Modelle stimmten mit den Migrationen überein. Für die Webanwendung bestanden beide Typprüfungen, 85 Vitest-Fälle, acht Designfälle, Build und Proxy. Die Prüfläufe für den vollständigen Paketstand und der Review sind im zugehörigen Pull Request dokumentiert.

## Grenzen

Die [externen Voraussetzungen je Profil](../operations/LOCAL-BACKEND.md#offene-voraussetzungen-je-profil) bleiben offen. Nur synthetische Daten, begrenzte Formatausschnitte und isolierte Testgegenstellen wurden geprüft. Es gab keine Bestellung bei einem echten Lieferanten. Die fachliche Partnerabnahme, physische Mobilgeräte und manuelle Screenreader-Prüfung sind separat nachzuweisen.
