# P03-16 · Abnahmen und Gewährleistung

[Issue #117](https://github.com/rygos/CraftOS/issues/117) · [Testanleitung](../user/ABNAHMEN.md) · [Schnittstelle](../api/ABNAHMEN-V1.md) · [Phasenprüfung](P03-ACCEPTANCE.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Mangel vom Fotobeleg bis zur unabhängigen Bestätigung | Bestanden. REQ-M03-L415. Ein Mangel in der Halle erhielt Ort, Beschreibung, ein geprüftes Teamfoto und eine verantwortliche Person. Nach der Neuzuweisung folgten Meldung, Rückgabe, zweite Meldung mit neuer Fotoversion und genau eine Bestätigung bei zwei gleichzeitigen Anfragen. Die erste Version blieb erhalten. |
| Zwei Teilabnahmen und eine Gesamtabnahme | Bestanden. REQ-M03-L416. Die Abnahmen in Halle und Lager am 10. und 17. Juni 2024 blieben mit und ohne Vorbehalt getrennt. Das Gesamtprotokoll vom 20. Juni referenzierte beide Daten. Die erste Abnahme erfasste nur das erledigte Paket. Eine Umbenennung und erneutes Öffnen dieses Pakets wurden abgewiesen. |
| Fristgrundlagen je abgenommener Leistung | Bestanden. REQ-M03-L417. Für die zweite Leistung gab es anfangs keinen Beginn. Unterschiedliche Termine, Rückstellung und begründete Vereinbarung blieben im Verlauf. Fehlende Fundstelle, falscher Bezug und abweichender Start bei Bezug auf die Abnahme waren gesperrt. Die ursprüngliche Nachkalkulation blieb nach weiteren Einträgen unverändert. |

Der [HTTP-Test](../../tests/integration/inspections_smoke.py) arbeitete gegen die migrierte PostgreSQL-Datenbank und den lokalen Objektspeicher. Eine private, sachfremde oder einer anderen Baustelle zugeordnete Datei, eine überholte Fotoversion, fehlende Dokumentenrechte und eine unbekannte Person wurden abgewiesen. Ohne Fotorecht blieb die Meldung ohne Dokument-ID lesbar. Ohne Abnahmerecht entfiel der Vorgangsbereich vollständig. Der auf eine Baustelle beschränkte Zugriff konnte auch über den Nachweis keine Gesamtprotokolle der anderen Baustelle abrufen.

Das gespeicherte Protokoll enthielt den Namen der abnehmenden Testperson nicht im Klartext. Der separate Abruf lieferte nach Berechtigungsprüfung Namen, Linien und Prüfsumme. Die [Regeltests](../../tests/unit/CraftOS.Host.Tests/InspectionTests.cs) behandeln unter anderem unsichtbare Namensteile, nicht bestätigte Erklärungen, leere und übergroße Zeichnungen, die beiden Arten des Fristbeginns sowie das Festschreiben der Nachkalkulation. Die OpenAPI-Ausgabe zeigte beide neuen Wege. Die bestehende Akte liefert die berechtigte Leseansicht.

## Bedienung

Der [Browsertest](../../tests/e2e/activities.spec.ts) hat ein Projekt aus einem Auftrag aufgebaut, eine Teilabnahme mit Vorbehalt erfasst, die getrennte Anzeige des Namens geprüft und den gleichen Anfangs- und Endtag zurückgewiesen. Ein beschädigtes JPEG führte zu keinem Fotobeleg. Aus einem gültigen synthetischen JPEG mit 1.600 × 800 Pixeln entstand die wieder lesbare Kopie mit 1.200 × 600 Pixeln. Nach der Behebungsmeldung fehlte dem meldenden Konto richtigerweise die Bestätigung. Nach dem Aktualisieren blieb der Fall in der Filterung „Prüfung ausstehend“ erhalten.

Im ergänzenden Test mit zwei Browserkontexten wurde der Fall zurückgegeben, nach erneuter Meldung bestätigt und eine Gesamtabnahme mit gezeichneter Unterschrift geprüft. Die später zurückgestellte Vereinbarung zeigte die früheren Daten weiterhin im Verlauf. Die [Webtests](../../apps/web/src/inspections.test.ts) prüfen Größenbegrenzung, Fotofilter, Friststatus und die Zuordnung zur ursprünglichen Teilabnahme.

Bei 320, 390, 820 und 1.440 CSS-Pixeln kein horizontaler Überlauf. Bei wenig Platz wechselt die erweiterte Projektleiste auf die Bereichsauswahl. Hell und Dunkel sowie 51 Startvarianten der lokalen Vorschau geprüft. Die automatisierten A/AA-Prüfungen meldeten keine Verstöße. Die Kontrastprüfung war teilweise unentschieden. Eine manuelle Screenreader- und Geräteabnahme steht aus.

## Gemeinsamer Prüflauf

Am 17.12.2026 bestanden 349 Backendtests, zwölf EF-Modellvergleiche, vier Prüfungen der kompilierten Architektur, die Typprüfungen, 55 Webtests und acht Designprüfungen. Der Hostlauf mit den lokalen Testanbietern und dem Flutter-Client umfasste 1.326 erfolgreiche Einzelprüfungen. Chromium bestand einen Fall vor der Migration, alle 46 danach und den gesonderten Anbietertest. Beim Wiederanlauf wurden 129 Tabellen, 59 Mandanten und 32 Objekte verglichen. Die zusätzlich geprüften Rechnungsdateien und die zwei bekannten Hinweise zu Anzahlungen stehen im [Phasenbericht](P03-ACCEPTANCE.md).

## Grenzen

Die Projektakte führt technische Nachweise. [§ 640 BGB](https://www.gesetze-im-internet.de/bgb/__640.html) und [§ 634a BGB](https://www.gesetze-im-internet.de/bgb/__634a.html) sind Referenzen für die gesonderte Fachprüfung. Es gibt keine automatische Feststellung einer Abnahme, Beurteilung einer Unterschrift, Prüfung der Anspruchsvoraussetzungen oder Berechnung der Verjährung. VOB/B, Identität, Vertretung und Vertragsart bleiben Teil der Einzelfallprüfung. Die Testumgebung verwendet ausschließlich erfundene Daten und einen lokalen Testscanner.
