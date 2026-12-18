# P04-10 · Fahrzeug- und Baustellenlager

[Issue #137](https://github.com/rygos/CraftOS/issues/137) · [Anleitung zum Nachfüllen](../user/NACHFUELLUNG.md) · [API](../api/NACHFUELLUNG-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Automatische Nachfüllvorschläge für Fahrzeuge und Baustellen mit getrennter Umlagerung | Bestanden. REQ-M09-L583. Nach der Absenkung von 15 auf acht Stück schlug das Fahrzeug sieben aus WERK vor. Beide Salden blieben beim Lesen gleich. Ohne buchbare Quelle blieb die Umlagerung gesperrt. Mit Reservierung und Mindestbestand waren fünf von acht fehlenden Stück verfügbar. Gleichzeitige Bestätigungen führten zu einer Umlagerung. Nach der Restbuchung bis zum Soll verschwand der Vorschlag. |

Der [Hosttest](../../tests/integration/refill_smoke.py) nutzte zwei Konten. Ein Leserecht am Fahrzeug genügte nicht zum Buchen. Bei entzogenem Zugriff auf die Quelle lieferte die Antwort weder deren Kürzel noch die Kontokennung. Eine geänderte Schwelle oder eine neue Reservierung verhinderte die Bestätigung eines überholten Vorschlags. Die gleichzeitige Wiederholung mit gleicher Kennung lieferte zweimal denselben Beleg. Bei abweichenden Kennungen konnte nur ein Auftrag den Restbedarf buchen.

Der Test mit Seriennummer und Charge prüfte die Verwechslung eines Geräts, eine abweichende Charge, eine Teilmenge und eine entzogene Platzfreigabe. Erst nach Freigabe wurde das richtige Gerät übertragen. Bei der Baustelle blieb ein Bestand mit abweichender Einheit unberücksichtigt. Das Außenlager konnte die vollständigen 25 Meter zum gewählten Platz liefern.

## Bedienung im Browser

Der [Browserablauf](../../tests/e2e/refills.spec.ts) prüfte die Aktion, Abbrechen, die Mengengrenze bis zur sechsten Nachkommastelle, die getrennte Buchung von sieben und fünf Stück sowie das Journal bei 320 Pixel Breite und reduzierter Bewegung. Im Testlabor sank der Restbedarf nach dem Nachfüllen von drei Kabelschellen von sieben auf vier. Nach vier weiteren verschwand der Vorschlag. Bei der Mantelleitung waren 4,5 Meter der passenden Charge verfügbar. Auch das Prüfgerät mit Seriennummer und acht Eckventile für die Baustelle wurden über das Formular umgelagert.

Gestaltung und Bedienung bestanden die unabhängige Prüfung anhand von 146 Zuständen mit 289 Aufnahmen und 80 Vergleichspaaren. Beide Farbschemata, 320 bis 1920 Pixel Breite, 200 Prozent Browserzoom, Tastatur, Zeitüberschreitung und Unterbrechung waren vertreten. Keine axe-Verstöße oder horizontaler Seitenüberlauf. In der Kartenansicht stehen die optisch ausgeblendeten Spaltennamen an den jeweiligen Feldern. Die größeren Zahlen zeigen Mengen an. Ergänzend blieben nach zwei Anmeldungen im selben Lager zunächst zwei Stück Restbedarf und anschließend der aufgefüllte Bestand ohne Vorschlag erhalten. Das Journal ließ sich öffnen.

## Betrieb und Wiederherstellung

Keine neue Tabelle. Der Wiederherstellungstest prüfte 161 Tabellen, 76 Mandanten und 32 Objekte mit anschließendem Hoststart. Bei der separaten [Wiederherstellung auf einen Zeitpunkt](../operations/RECOVERY.md) endete die Prüfung gelegentlich schon beim Serverstart, bevor PostgreSQL die Wiederherstellung abgeschlossen hatte. In einem auf ein Viertel eines CPU-Kerns begrenzten Testcontainer ließ sich das reproduzieren. Mit begrenzter Wartezeit auf das Ende der Wiederherstellung und Verbindungsbereitschaft bestanden der reguläre Lauf sowie fünf gedrosselte Wiederholungen einschließlich der Gegenproben.

## Technische Prüfungen am 18.12.2026

- Release-Build, 464 .NET-Tests einschließlich der [Nachfüllregeln](../../tests/unit/CraftOS.Host.Tests/RefillTests.cs), Modellabgleich aller 14 Datenbankkontexte und vier Prüfungen kompilierter Modulgrenzen.
- Web-Build, beide Typprüfungen, 77 Vitest-Fälle, acht Designprüfungen und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 55 Browserfällen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Flutter-Analyse, Tests und Linux-Release-Build. Prüfungen der Abhängigkeiten, Entwicklungsimages, Datenbanken und Überwachung.

## Grenzen

Nur eingerichtete Lagerartikel mit aktivem Zielbestand. Keine automatische Reservierung, Bestellung oder Umlagerung. Offene Bestellungen sind vor der Umlagerung separat zu prüfen. Physische Geräte und manuelle Screenreader-Prüfung stehen aus. Die lokalen Prüfungen belegen keinen erfolgreichen Lauf auf GitHub. Siehe [BL-005](../project/BLOCKERS.md).
