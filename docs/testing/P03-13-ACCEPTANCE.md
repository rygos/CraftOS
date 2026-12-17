# P03-13 · Storno und Rechnungskorrektur

17.12.2026 · [Issue #111](https://github.com/rygos/CraftOS/issues/111) · [Bedienung](../user/STORNO.md) · [Schnittstelle und Abgrenzung](../api/CORRECTIONS-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Storno und Neuausstellung | Bestanden. REQ-M04-L431. Die ausgestellte Rechnung über 1.437,52 EUR blieb beim Stornoentwurf unverändert. Zwei konkurrierende Vorbereitungen ergaben einmal 200 und einmal 409. Eine Ablehnung mit anschließender Rücknahme verbrauchte keine Nummer. Für die neu vorbereitete Fassung wurde eine unabhängige Freigabe erteilt. Auch nach zwei gleichzeitigen Ausstellungen und der Wiederholung existierte genau ein Storno über −1.437,52 EUR mit −229,52 EUR Umsatzsteuer. Der Saldo betrug 0,00 EUR. Erst die separat freigegebene Ersatzrechnung über 1.100,00 EUR netto und 209,00 EUR Steuer änderte den Saldo auf 1.309,00 EUR. Nummern, Daten, Prüfwerte und Akteure geprüft. Das Original blieb bytegleich, die Vertragspositionen unverändert. Die erneute Stornierung des Ersatzes verwies auf diesen, ein zweites Storno der Quelle blieb gesperrt. |

## Kontrollen

- Die [HTTP-Prüfung](../../tests/integration/correction_smoke.py) nutzte zwei Konten, eine fremde Gesellschaft und echte PostgreSQL-Transaktionen. Änderungen am Original, fremde Konten, fehlender Grund, vorgegebene Akteurkennung, falsche Fassung, falscher Prüfwert, fehlende Freigabe und ungültige Zeilensummen wurden abgewiesen. Überholte Steuerregel, erstmalige Zustellung des zurückgenommenen Originals und zusätzliche Formatausgabe blieben gesperrt. Die Rücknahme eines Altbelegs blieb möglich.
- [Rechenprüfungen](../../tests/unit/CraftOS.Host.Tests/InvoiceCorrectionTests.cs) belegten die Neuberechnung bei gemischten Steuersätzen, Arbeitskosten, Centgrenzen und geänderter Zeilenverteilung. Eine fehlende oder doppelte Verknüpfung, ein falscher Bezugsprüfwert und eine unausgeglichene Rücknahme führten zu keinem angezeigten Saldo.
- Im separaten HTTP-Lauf mit Musterausgabe bestanden 203 Prüfschritte im regulären Testkanal. Bei der Übernahme einer älteren Testdatenbank blieben alle 116 Aktenfassungen, 29 Rechnungsoriginale, 29 Empfangskopien, neun Zahlungseinträge, drei Ausfertigungen, acht Eingänge und zwei Einkaufsübergaben erhalten.
- Der [Browsertest](../../tests/e2e/billing.spec.ts) führte von der erstmaligen Ausstellung über Storno bis zum neuen Betrag von 107,10 EUR. Ein geänderter Betrag hob eine vorab gesetzte Bestätigung auf. Unter 320, 390, 820 und 1.440 CSS-Pixeln waren die abgerufenen Ansichten ohne horizontalen Überlauf und ohne automatisch festgestellte A/AA-Verstöße. Einzelne Kontraste blieben für das Prüfwerkzeug unentscheidbar. Eine visuelle Nachkontrolle führte zu klar getrennten Zahlenspalten und dem Fokus auf der Belegkette bei abgeschlossenen Vorgängen. Beide Farbvarianten und 36 lokale Startvarianten geprüft.

## Vergleich der Dokumente

Im [lokalen Prüfverfahren](TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) akzeptierte KoSIT Validator 1.6.3 mit der [XRechnung-Konfiguration vom 31.08.2026](https://xeinkauf.de/xrechnung/versionen-und-bundles/) alle 16 UBL-Dokumente. Schema und Regelprüfung waren jeweils positiv. Die 13 bisherigen XML-Dateien stimmten bytegleich mit P03-12 überein. Neu geprüft wurden `ursprung.xml`, `storno.xml` mit Code 381 und `korrektur.xml` mit Code 384. Die beiden Folgebelege tragen Nummer und Tag der zugehörigen Rechnung. Der Ersatz verweist zusätzlich auf den Gegenbeleg.

Alle 19 PDF-Dateien der Stichprobe bestanden die Strukturprüfung mit qpdf. Die neuen Privatkundendokumente wurden zusätzlich mit Poppler ausgelesen und visuell kontrolliert. Das Storno nennt den negativen Bruttobetrag und enthält keine Überweisungsaufforderung. Die Korrektur nennt beide vorherigen Nummern. Interne Gründe fehlen in den Ausgaben.

## Gesamtlauf

311 Backendtests, zwölf EF-Modellvergleiche und vier Prüfungen der kompilierten Architektur bestanden. Typprüfung, 46 Webtests, Produktionsbuild und acht Designprüfungen erfolgreich. Der isolierte Gesamtlauf umfasste 1.191 erfolgreiche Prüfschritte mit Testanbietern, Browserläufen von 1, 42 und 1 bestandenen Tests und Flutter. Die Wiederherstellung prüfte 127 Tabellen, 57 Mandanten und 27 Dateien. Lokal gemessen wurden 17,38 Sekunden für die Wiederherstellung und 4,66 Sekunden Datenalter. Der OpenAPI-Pfad für die Korrektur wurde zusätzlich an einer migrierten Testumgebung geprüft. Die erste Backlogprüfung beanstandete eine als Implementierung eingetragene Anleitung. Nach Korrektur der Zuordnung bestanden 79 Projekt- und 40 Architekturtests sowie Baseline, Verweise, Backlog und Scans.

## Grenzen

Die technische Prüfung betrifft vollständige Stornos und Preisberichtigungen ausgestellter Einzelrechnungen. Zeitliche Abrechnungsreihen, aufeinander aufbauende Teil- und Schlussrechnungen, Korrekturen als Hybrid-PDF und die strukturierte Verarbeitung eingehender Korrekturbelege sind ausgenommen. Buchhaltung, Steuerbeurteilung, produktive Zustellung, Aufbewahrung, echte Endgeräte und Screenreader bleiben gesondert abzunehmen.
