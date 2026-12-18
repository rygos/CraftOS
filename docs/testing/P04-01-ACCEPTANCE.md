# P04-01 · Lieferanten

[Issue #119](https://github.com/rygos/CraftOS/issues/119) · [Anleitung](../user/LIEFERANTEN.md) · [Purchasing V1](../api/PURCHASING-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Lieferant und Katalogschlüssel | Bestanden. REQ-M07-L523. Die Anlage normalisierte die Nummer. Im eigenen Mandanten wurde das Duplikat abgewiesen, im zweiten war dieselbe Nummer zulässig. Die Suche fand nur den aktuellen Namen und Ort. 26 Einträge erschienen ohne Lücke auf zwei Seiten. Der Katalog lieferte für KH-01 und B-71 die aktive Variante von AR-71. |
| Bewertung am Bestelldatum | Bestanden. REQ-M07-L532. Die Bewertungen für gestern und heute ergaben 4,33 und 3,33. Vor der ersten Bewertung war das Ergebnis leer. Die Probe unterschied Nachträge, Korrekturen am selben Tag und zukünftige Angaben. Die Tests für den Tageswechsel in Deutschland liefen für Sommer- und Winterzeit. |
| Rahmenvertrag und Rabatt | Bestanden. REQ-M07-L533. An beiden Randtagen galten 7,50 %, am Folgetag nichts. Eine neue Fassung mit 8 % ersetzte die Konditionen. Nach der Aufhebung blieben beide früheren Fassungen unwirksam. Zwei zeitgleiche Neuanlagen ergaben genau einen gültigen Vertrag. Ohne Leserecht fehlte der Vertragsbereich in der API. Der zweite Betrieb hatte einen eigenen leeren Verlauf. |

Der [HTTP-Test](../../tests/integration/suppliers_smoke.py) verwendet zwei echte Testkonten am Entwicklungs-Host und PostgreSQL. Die Freigabe nur zum Bearbeiten genügte weder zum Lesen noch zum Ändern von Verträgen. Nach dem Entzug des Leserechts fehlte der Vertragsbereich beim ersten neuen Abruf. Auch die Datenbank lieferte ohne gesetzten Lesekontext keine Vertragszeilen. Die positive Gegenprobe mit demselben Benutzer, Lieferantenbestand und Gesellschaftskontext lieferte den vollständigen erwarteten Verlauf. Bei paralleler Sperre und Vertragsanlage wurde anschließend kein Rabatt mehr angeboten.

## Bedienung

Der [Browsertest](../../tests/e2e/purchasing.spec.ts) hat eine Gesellschaft und einen Lieferanten angelegt, 4,67 Punkte gespeichert und den am Bestelldatum gültigen Rabatt von 7,50 % geprüft. Das Ändern des Datums blendete die alte Auskunft sofort aus. Nach Ablauf, Rückkehr zum Gültigkeitstag und bestätigter Aufhebung blieb die Bewertung beim Wiederaufruf erhalten. Enter im Begründungsfeld löste keine Aufhebung aus. Über die fokussierte Bestätigung wurde genau eine Aufhebung übermittelt.

Im ersten Gesamtlauf änderte die neue Browserprobe das Farbschema des gemeinsamen Testkontos. Der folgende Kontotest erkannte die Abweichung. Die korrigierte Probe stellt das Ausgangsschema auch im Fehlerfall wieder her und lässt die Systemeinstellung unverändert.

Zusätzlich wurden am laufenden Testsystem der Profilabruf und eine Bewertung angehalten oder unterbrochen. Der zweite Klick war gesperrt. Bei abgewiesener Bewertung blieb der Text erhalten. Nach Fehlern kehrte der Fokus auf die auslösende Schaltfläche zurück. Eine bereits gespeicherte Bewertung mit unterbrochenem Folgeabruf ließ sich ohne zweite Übertragung wieder öffnen. Die erneute Anmeldung zeigte weiterhin 4,00 Punkte.

Bei verzögerter Antwort blieben Auslöser, Fokus und Position stabil. Auch zwei Betätigungen der Bestätigung während der Übertragung erzeugten nur einen Vertragsvorgang. Die Suche bot Nummern aus der aktuellen Lieferantenliste an. Die Suche nach D-140, U-60 und erneut D-140 zeigte zwei unterschiedliche Artikelnummern in der Reihenfolge der letzten Verwendung. Beim Lieferantenwechsel war die Liste leer.

Die Sichtprüfung umfasste 16 Fälle in zwei Farbschemata bei 390, 1440 und 1920 Pixeln und 14 zusätzliche Abläufe mit abgefangenen Anfragen, Tastaturbedienung und erneutem Einstieg. In 110 Zuständen gab es keinen horizontalen Überlauf und keine automatisierten axe-Befunde. Die zwei Warnungen des Layoutprüfers betrafen die auf schmalen Geräten nur für Hilfstechnik vorhandenen Tabellenköpfe. Im Bild blieb die Kartenbeschriftung frei. In einem weiteren Lauf mit Chromium bei 200 % Zoom blieben Bewertung, Textauswahl und Vertrag in beiden Farbschemata lesbar.

Die ergänzende unabhängige Prüfung der Lieferantenansicht am 18.12.2026 hat die Korrekturen an Suchvorschlägen und Tastaturfokus bestätigt. Vier Lieferantenvorschläge und zwei verschiedene Artikelvorschläge waren erreichbar. Der Wechsel des Lieferanten leerte die Artikelliste. In den verzögerten Desktop-Abläufen blieb der Fokus beim Öffnen, Speichern und Aufheben auf der auslösenden Taste. Beide Sichtungen deckten 110 Zustände und 172 Aufnahmen sowie den Browserzoom ab.

## Technische Prüfungen am 18.12.2026

- Projektbaseline, 79 Projekttests, 41 Architekturtests und vier Prüfungen der kompilierten Architektur. Die Anwendung und ihre Verträge bleiben von der Persistenz getrennt.
- Gesperrte Paketstände, NuGet-Prüfung, Release-Build ohne Warnungen, 363 .NET-Tests und Modellabgleich für alle 13 Datenbankkontexte.
- Web-Build, Typprüfung von Web und Browserproben, 55 Vitest-Fälle und acht Designprüfungen.
- [Host und Migration](../../tests/integration/host_smoke.py) mit Browser, Anmeldeanbietern, verschlüsselter Sicherung, Wiederherstellung und Flutter. Alle 47 Tests nach Migration sowie die gesonderten Browserprüfungen vor Migration und für Anbieter bestanden. Die isolierte Wiederherstellung umfasste 134 Tabellen, davon vier befüllte Einkaufstabellen. Die Probe zur zeitpunktgenauen Wiederherstellung verwarf auch die beschädigten Sicherungen.

## Grenzen

Die lokale Prüfung betrifft die Weboberfläche und die Schnittstellen. Die Bedienung mit echten Mobilgeräten und Screenreader bleibt separat. Keine echte Lieferantenkommunikation, Bestellung, Preisgarantie oder Produktivfreigabe. Die freie Beschreibung besonderer Konditionen wird nicht maschinell interpretiert.
