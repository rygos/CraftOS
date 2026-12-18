# P04-08 · Inventur

[Issue #132](https://github.com/rygos/CraftOS/issues/132) · [Anleitung mit Nachzählung](../user/INVENTUR.md) · [API](../api/INVENTUR-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Platzbezogene Inventur per Barcode und QR-Code mit unabhängiger Freigabe | Bestanden. REQ-M09-L574. Im mobilen Browser wurde ein EAN-13 erkannt. Der Hosttest ermittelte bei 24 Stück am Platz und 22 gezählten zunächst −2. Ein Zugang von drei Stück sperrte die Freigabe. Die Nachzählung ergab 26 von 27 Stück. Zwei gleichzeitige Freigabeaufrufe der zweiten Person erzeugten zusammen genau einen Abgang in Buchung 4 mit Herkunft aus Buchung 1. Falscher Platz, unbekannter Code und eigene Freigabe wurden abgelehnt. |

Der [Hosttest](../../tests/integration/count_smoke.py) verwendete zwei Personen, mehrere Lager und mehrere Plätze. Er prüfte auch den Abschluss einer Übereinstimmung ohne Bestandsänderung, eine Mehrmenge von zwei Stück, ein fehlendes Gerät mit Seriennummer und Charge, eine getrennte zweite Charge sowie eine geänderte Kennzeichenregel. Eine reservierte Menge blieb trotz versuchter Abgangsbuchung bestehen. Verwerfen veränderte keinen Bestand. Bei 25 Nachzählungen blieb die ursprüngliche Zählung über die Folgeseite abrufbar. Beide beteiligten Personen waren von der Freigabe ausgeschlossen.

## Speicherung und Wiederherstellung

Die Migration `20261218123432_StockCounts` ergänzt `inventory.stock_count` mit Zeilenrichtlinien sowie Prüfungen für Betriebsrolle, Lager, Platz, Aktion und Buchungsbezug. Allgemeiner Bestandszugriff allein öffnete auch auf SQL-Ebene keinen Zählverlauf. Der Test mit paralleler Freigabe fand genau eine nicht direkt umkehrbare Bewegung im Journal. Eine Wiederherstellungsprobe prüfte 159 Tabellen, 72 Mandanten und 32 Objekte.

## Bedienung im Browser

Der [Browserablauf](../../tests/e2e/counts.spec.ts) verwendete einen synthetischen Videostream mit EAN-13 und die echte Codeerkennung im Web. Am Beispiel von 20 Eckventilen blieben 17 bei der ersten und 19 bei der zweiten Zählung im Verlauf. Das Journal blieb bis zur Freigabe unverändert. Ein Fehler bei der Fokusführung nach **Aktualisieren** war vor der Korrektur reproduzierbar. Der neue Test prüft den Fokus nach der Antwort.

In einem getrennten Versuch zählte eine Person neun von zehn Winkeln. Eine zweite gab den Abgang frei und öffnete die Bewegung WERK / 2 mit Herkunft WERK / 1 aus der Zählung. Die erste Person konnte die abgeschlossene Zählung erneut öffnen. Die Kontrollbilder für Code 128 und QR führten zum Winkel und zum Prüfgerät PG-530. Bei Erkennung, Schließen, Abbruch, ausgeblendetem Dokument, Verlassen der Seite und verspätet eintreffendem Stream endeten die simulierten Videospuren. Bei verweigertem Zugriff stand die Codeeingabe zur Verfügung.

Die unabhängige Prüfung von Gestaltung und Bedienung bestand nach Ergänzung der [Gestaltungsdokumentation](../../DESIGN.md) und des erfolgreichen Buchungswegs. Geprüft wurden 164 Zustände in 209 Aufnahmen und 36 Vergleichspaare, darunter beide Farbschemata, kleine Bildschirme bis 320 Pixel Breite, 200 Prozent Browserzoom, Zeitüberschreitung und erneute Anmeldung. Die automatischen Prüfungen fanden keinen horizontalen Seitenüberlauf und keine axe-Verstöße. Hinweise auf überdeckte Überschriften betrafen die in der Kartenansicht optisch ausgeblendete Kopfzeile.

## Technische Prüfungen am 18.12.2026

- Release-Build, 447 .NET-Tests ohne Fehler oder Auslassung einschließlich der [Zählregeln](../../tests/unit/CraftOS.Host.Tests/CountTests.cs), Modellabgleich aller 14 Datenbankkontexte und vier Prüfungen kompilierter Modulgrenzen.
- Web-Build, beide Typprüfungen, 73 Vitest-Fälle, acht Designprüfungen und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 54 Browserfällen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Flutter-Analyse, Tests und Linux-Release-Build. Prüfungen der Abhängigkeiten, Entwicklungsimages, Datenbanken, Überwachung und der Wiederherstellung auf einen Zeitpunkt.

## Grenzen

Die Weboberfläche wurde mit synthetischen Kamerastreams geprüft. Eine physische Smartphone-Kamera, Geräteabnahme und manuelle Screenreader-Prüfung stehen aus. Die Zählung erfordert eine Serververbindung. Keine externe Inventur- oder Produktionsfreigabe. Die lokalen Prüfungen belegen keinen erfolgreichen Lauf auf GitHub. Siehe [BL-005](../project/BLOCKERS.md).
