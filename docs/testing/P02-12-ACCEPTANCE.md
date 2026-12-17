# P02-12 · Datenimporte und Dublettenerkennung

17.12.2026 · [Issue #81](https://github.com/rygos/CraftOS/issues/81) · [Bedienung](../user/DATENAUSTAUSCH.md) · [Formate und API](../api/TRANSFERS-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Kundenzusammenführung | Bestanden. REQ-M01-L370. Zwei Vorschläge geprüft. Unberechtigte Bearbeitung, falsche Nummer, fremde ID, fehlende Bestätigung und jeweils veraltete Revisionen abgewiesen. Zwei gleichzeitige Bestätigungen ergaben einmal 200 und einmal 409. Drei verschiedene Kontakte am Ziel, beide bisherigen Kontakte an der Quelle. Beide Änderungsrevisionen entsprechen derselben Verknüpfung. |
| Bestehende Verweise | Bestanden. Auf derselben alten Kunden- und Gebäude-ID lieferten Angebot und Außendienst die aktuelle Nummer WERK-1. Ein zuvor abgelegter Vertrag blieb erreichbar. Frühere Akten und Hauptprofil beidseitig geöffnet. Reaktivierung der Quelle und Kettenbildung ausgeschlossen. |
| Artikeldubletten | Bestanden. REQ-M06-L514. Gleicher Herstellercode G-007 bei zwei Herstellern ergibt zwei getrennt auflösbare Artikel mit eigener Standardvariante. Abweichende interne Nummer, Hersteller-/Gruppenname oder abweichender Herstellerschlüssel verhindern auch gültige Begleitzeilen. Export von 202 Artikeln über zwei Seiten ohne Wiederholung. |
| Millionenprofil | Bestanden. REQ-M06-L517. Zwei Millionen echte Produktzeilen aus einer synthetischen Serie in einer isolierten Datenbank. Beide Hersteller einzeln über ihren Schlüssel aufgelöst. Die API erkannte 198 Bestandszeilen und zwei Neuanlagen. Erneute Vorschau mit 200 Treffern. Einzelheiten und Grenzen unten. |
| Dateiaustausch | Bestanden. REQ-M34-L1331. Je Format CSV, Excel und JSON sieben aktive Kunden und zwei Artikel ausgegeben, erneut geprüft und in jeweils einen leeren Mandanten übernommen. Wiederholung ohne Zuwachs. Anführungszeichen, Umlaute, Telefonnummern, Text mit Formelzeichen und ein gemeinsamer Kontakt blieben erhalten. Falsche Spalten, ungültige Datentypen, Formeln, fremde Dateiteile und Größenüberschreitungen zurückgewiesen. |
| Altbestand | Bestanden. REQ-M34-L1332. Mit dem dokumentierten ToolTime-Zuordnungsprofil zwei synthetische Kunden, zwei Kontakte, zwei Zuordnungen und vier externe Identitäten übernommen. Abbruch, fremder Mandant und veränderte Bytes schrieben nichts. Abweichender Kontakt gesperrt. Erneute Prüfung und Bestätigung meldeten alle Einträge als vorhanden. |

[HTTP- und Datenbankfälle](../../tests/integration/transfers_smoke.py) · [Dateiprüfungen](../../tests/unit/CraftOS.Host.Tests/TabularFileTests.cs) · [Browserablauf](../../tests/e2e/activities.spec.ts) · [Messskript](../../tests/performance/catalog_duplicates.sql)

181 .NET-Tests und 741 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 29 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 99 Tabellen, 49 Mandanten und 25 Objekte.

Vor dem Upgrade lieferte die neue Vorschau 404. Nach der Migration `CustomerConsolidation` waren die verglichenen Stammdaten, Kontakte, Objektstruktur, Preise, Stücklisten, beide Protokollversionen, beide Suchabschnitte, Briefvorlage und Telefonfeld unverändert. Alle 18 geprüften Rechtefunktionen lieferten wahr. Die Wiederherstellungsprobe prüft auch belegte Tabellen für Zusammenführungen und Importverknüpfungen.

## Messung und Grenzen

Das Messskript ist ausschließlich für eine leere, entbehrliche Testdatenbank mit den Katalogmigrationen vorgesehen. Es legt vorübergehend je eine Million Artikel bei M und N an, prüft die Treffer unter der Laufzeitrolle und führt `ROLLBACK` aus. Bei der lokalen Messung verblieben null Artikel.

| Zugriff | Treffer | Index | Ausführungszeit |
| --- | ---: | --- | ---: |
| Interne Nummer A-998000 | 1 | ux_product_number | 0,184 ms |
| M und M-998000 | 1 | ux_product_maker | 0,015 ms |
| N und M-998000 | 1 | ux_product_maker | 0,015 ms |
| M und M-9980000 | 0 | ux_product_maker | 0,011 ms |

Separat den Datenteil des Skripts mit der ID eines eigenen Testmandanten in einer zweiten, kurzlebigen Instanz übernommen. Je 99 Zeilen aus beiden Herstellerreihen, von 998000 abwärts in Schritten von 41, dazu eine identische Herstellernummer beim neuen Hersteller P und eine neue Nummer bei M. Die lokale HTTP-Vorschau dauerte 94,3 ms, die Bestätigung einschließlich erneuter Validierung 80,1 ms. Der Bestand wuchs von 2.000.000 auf 2.000.002. Ein abweichender interner Schlüssel in der letzten Zeile eines vorangegangenen Versuchs sperrte die Übernahme. Testinstanz und Volumes anschließend entfernt. Einzelmessungen in lokaler Umgebung, keine garantierte Latenz, keine Mehrbenutzer- oder Produktionsabnahme.

## Bedienung und unabhängige Prüfung

Chromium mit echter API. Fehlermeldung zu Zeile 3, korrigierte Vorschau, Verwerfen, erneuter Upload mit Bestätigung, XLSX-Download und Wiedererkennung im selben Mandanten. Dublettenvergleich abgebrochen, erneut geöffnet und bestätigt. Frühere Akte und Hauptprofil aufgerufen. Automatisierte A/AA-Prüfung bei 320 CSS-Pixeln. Manuelle Sichtprüfung von Vorschau und Vergleich in heller und dunkler Darstellung bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf oder Konsolenfehler.

Der erste XLSX-Test reproduzierte einen ungültig gebildeten XML-Beziehungsnamen. Nach Korrektur der URI-Bildung die Dateitests und alle drei Formate mit dem Server erneut geprüft. LibreOffice Calc 26.8.3.1 öffnete den echten Download mit neun Datenzeilen und speicherte ihn separat als XLSX. Die neu gespeicherte Datei lieferte bei Vorschau und Bestätigung sieben Kunden, sechs Kontakte und sieben Verknüpfungen. Kein Test mit Microsoft Excel oder einem produktiven ToolTime-Konto.

## Phasenprüfung und Rückfall

Die Tests aus [Kundenstamm](P02-01-ACCEPTANCE.md), [Immobilien](P02-03-ACCEPTANCE.md), [Katalog](P02-05-ACCEPTANCE.md), [Stücklisten](P02-07-ACCEPTANCE.md), [Dokumentablage](P02-08-ACCEPTANCE.md) und [Suche](P02-11-ACCEPTANCE.md) laufen gemeinsam mit der Übernahme. Damit sind die lokalen Wiederverwendungswege der Phase P02 technisch geprüft. Der externe Bonitätsnachweis zu REQ-M01-L371 bleibt ausstehend. Die gesonderten fachlichen und produktiven Freigaben bleiben offen.

Vor dem Upgrade gemeinsam Datenbank, Konfiguration und Objekte sichern. Bei Fehlmigration Schreibzugriffe stoppen, Sicherung in isolierter Umgebung mit dem bisherigen Anwendungssatz wiederherstellen und Mengen, Verweise und Leserechte vergleichen. Eine Rückmigration nach einer Übernahme würde externe Zuordnungen verlieren. Eine einzelne irrtümliche Zusammenführung ist fachlich zu klären. Keine eigenmächtige Löschung im Journal oder Wiederherstellung eines Altstands über neu hinzugekommene Daten.
