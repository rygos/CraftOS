# P03-15 · GAEB-Import und -Export

17.12.2026 · [Issue #115](https://github.com/rygos/CraftOS/issues/115) · [Testanleitung](../user/GAEB.md) · [Schnittstelle](../api/GAEB-V1.md)

## Fachlicher Vergleich

| Prüfung | Befund |
| --- | --- |
| Leistungsverzeichnis einlesen und exportieren | Bestanden. REQ-M02-L391. Die [Testdatei](../user/beispiele/Lesegarten.x83) lieferte drei Bereiche und vier Positionen. Nach Export als X81 und X83 in den LV-Versionen 3.3 und 3.4 ergab das erneute Einlesen jeweils dieselben Gliederungsregeln, IDs, Nummernteile, Texte, Einheiten und Mengen. Die Position 01.02.0010.A behielt 30,125 m². Eine Aufmaßänderung erzeugte einen zweiten Stand mit 31,625 m² und protokolliertem Grund. Im geänderten Export wich nur diese Menge ab. |

Die [HTTP-Prüfung](../../tests/integration/gaeb_smoke.py) verwendete zwei Konten, eine zweite Gesellschaft und die PostgreSQL-Laufzeitrolle. Die Vorschau erzeugte keinen Datensatz. Bei parallelen Wiederholungen derselben Übernahme und Änderung blieb es bei jeweils einem Stand. Ein abweichender Prüfwert, wiederverwendeter Schlüssel mit anderem Inhalt und veralteter Stand blieben gesperrt. Der Leseberechtigte konnte weder importieren noch herunterladen. Nach Entzug des Leserechts war auch der zuvor sichtbare Stand gesperrt.

Die [Regeltests](../../tests/unit/CraftOS.Host.Tests/GaebTests.cs) erfassten zusätzlich ein flaches Verzeichnis, reinen Langtext, Absatzgrenzen, ungültige Daten, unzulässige Gliederung, doppelte Kennungen, unbekannte Felder, DTD, Zeichencodierung und übergroße Dokumente. Bei beschädigter Datei, zusätzlicher Phase, unzulässiger Nachkommastelle in einer späten Position und ungültiger Einheit lieferte der Server keinen Teilentwurf. Die Größengrenzen für XML und HTTP wurden getrennt geprüft. Die OpenAPI-Ausgabe enthielt alle sechs Vorgänge.

## Unabhängige Schemata

Für die [lokale Gegenprobe](TEST-INFRASTRUCTURE.md#gaeb-lokal-gegenprüfen) wurden die [offiziellen LV-Pakete](https://www.gaeb.de/de/service/downloads/gaeb-datenaustausch/) außerhalb des Projekts entpackt. Geprüfte SHA-256-Werte der Archive:

| Ausgabe | Archiv | SHA-256 |
| --- | --- | --- |
| 3.3 | [2021-05](https://www.gaeb.de/wp-content/uploads/2021/06/2021-05_Leistungsverzeichnis.zip) | `d4f19a79c46119ba6a7bbca1067bc2a26ccadb60d1b5fd8a82725f45b491e203` |
| 3.4 | [2026-09](https://www.gaeb.de/wp-content/uploads/2026/12/2026-09_Leistungsverzeichnis.zip) | `68fab5432252165b2f94e7fa6ea9ba5478f58c6aafe2f41d465e7322853f0987` |

Die Eingabe bestand die X83-Prüfung mit xmllint. Die vier Ausgaben und die geänderte X83-Datei bestanden die jeweilige XSD-Prüfung mit libxml2 über lxml. Für jede Ausgabe wurde das Schema anhand von Ausgabe und Phase ausgewählt. Keine fremden Schemata im Quellbaum und kein Abruf durch den Server.

## Dashboard

- Der [Browsertest](../../tests/e2e/activities.spec.ts) hat eine beschädigte Eingabe zurückgewiesen, den Langtext gesucht, eine vierte Nachkommastelle gesperrt, die Stände verglichen und die Mengenangabe im X81-Download gelesen. Die Übernahme befüllte vier Positionen mit leeren Preisen. Mit 2,00 EUR je Einheit ergab der gespeicherte Angebotsentwurf 204,75 EUR netto.
- Die [Webtests](../../apps/web/src/gaeb.test.ts) prüfen vollständige Texte, unveränderte Währung, Preisfelder, Mengen und die Grenzen der Angebotskopie. Umfangreiche Verzeichnisse bleiben im GAEB-Bereich vollständig erhalten.
- In den Ansichten mit 320, 390, 820 und 1.440 CSS-Pixeln trat kein horizontaler Überlauf auf. Der automatische A/AA-Test meldete keine Verstöße. Bei schmalen Ansichten war eine Kontrastprüfung unentschieden. Die visuelle Nachkontrolle führte zur zweispaltigen Zusammenfassung am Tablet und zur gemeinsamen Zeile für Menge und Einheit auf dem kleinen Handy. Hell- und Dunkelmodus sowie 45 lokale Startvarianten geprüft.

## Einrichtung und Wiederherstellung

Der erste Gesamtlauf zeigte, dass die laufende Anwendung ein zusätzliches Löschrecht auf `sales.gaeb_draft` erkannte, das Einrichtungsskript aber nicht. Seit der Korrektur prüfen beide dieselbe Rechtefunktion. Im zweiten Gesamtlauf haben beide den abweichenden Zustand abgelehnt. Die Wiederherstellung umfasste 129 Tabellen, 58 Mandanten und 27 Dateien. Alle 45 Fachabläufe im Browser sowie die getrennten System- und Anmeldeprüfungen liefen durch.

## Grenzen

Technische Prüfung des [beschriebenen Austauschprofils](../api/GAEB-V1.md#unterstütztes-austauschprofil). Kein vollständiger Austausch aller GAEB-Elemente, keine bepreiste Angebotsabgabe oder Zertifizierung. Fachliche Praxisdateien, echte Geräte und Screenreader bleiben gesondert abzunehmen.
