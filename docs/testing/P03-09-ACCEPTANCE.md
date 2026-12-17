# P03-09 · Rechnungsengine

17.12.2026 · [Issue #103](https://github.com/rygos/CraftOS/issues/103) · [Bedienung](../user/RECHNUNGEN.md) · [Schnittstelle V1](../api/BILLING-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Standardrechnung und Nummernvergabe | Bestanden. REQ-M04-L427. Zwei vereinbarte Positionen mit 3 Stück und 0,125 m ergaben 1.208,00 EUR netto, 229,52 EUR Steuer und 1.437,52 EUR brutto. Zwei gleichzeitige Ausstellungen und eine Wiederholung lieferten ein Original mit Folgenummer 1. Eine zweite Akte, geänderte Beträge im Request, ein fremder Kunde und ein veralteter Vertrag wurden abgewiesen. |
| Abrechnungsplan und Regelwechsel | Bestanden. REQ-M04-L430. Während der Pause blieb der Plan leer. Nach Wiederaufnahme führten zwei parallele Aufrufe und eine Wiederholung für zwei Termine zu genau zwei Belegen. Bei identischem Netto ergaben die beiden expliziten Testsätze 1.292,56 und 1.437,52 EUR brutto. Eigene Tests decken Berliner Tageswechsel, Schaltjahr, Monatsende und inklusives Enddatum ab. |
| Zustellung und Wiederholung | Bestanden. REQ-M04-L432. Die normale Zustellung sowie Ausfall vor Empfang und Verlust der Bestätigung nach Empfang wurden getrennt geprüft. Gleichzeitig wiederholte Abrufe bestätigten dieselbe Empfangsnummer. Alle fünf zugestellten Dateien entsprachen dem jeweiligen Original. Eine nach Ausstellung veränderte Anschrift sperrte die sechste Zustellung. Entwurfs-ID, fremdes Konto und falscher Datei-Prüfwert ergaben keine Ausgabe an das Testpostfach. |
| Freigabe einer konkreten Fassung | Bestanden. REQ-M04-L443. Einreichung, Verbot der eigenen Entscheidung, Ablehnung, Überarbeitung, Freigabe und unabhängige Ausstellung durchlaufen. Eine Änderung nach Freigabe entwertete den Prüfbezug. Die frühere Freigabe und das reine Prüfkonto konnten nicht ausstellen. Die ausgegebene Fassung verweist auf Revision, Prüfwert und Konto der unabhängigen Entscheidung. |
| Unternehmen, Privatperson und Bundesstelle | Bestanden. REQ-M04-L445. Im B2B-Fall kam die Adresse der im Kundenstamm abweichend zugeordneten Zentrale zur Anwendung. Die PDF-Prüfung mit qpdf und Poppler bestätigte das lesbare B2C-Original mit Grundstückshinweis. Für die Bundesstelle sperrten fehlende und fehlerhafte Leitweg-IDs die Einrichtung. Mit gültiger Prüfziffer gelang die Ausgabe einschließlich Bestell- und Lieferantenbezug. |
| Isolation und Verlauf | Bestanden. Der andere Betrieb konnte weder Vorgang noch Original oder Auftrag abrufen und behielt seine eigene unbenutzte Nummernfolge. Die betriebliche Zuordnung und die Berechtigungen wurden getrennt getestet. |

[Backendtests](../../tests/unit/CraftOS.Host.Tests/BillingTests.cs) · [HTTP und Datenbank](../../tests/integration/billing_smoke.py) · [Webtests](../../apps/web/src/billing.test.ts) · [Chromium](../../tests/e2e/billing.spec.ts)

## Originaldateien und Format

Die vier tatsächlich heruntergeladenen XML-Originale wurden zusätzlich lokal mit dem [offiziellen XRechnung-Prüfpaket](https://xeinkauf.de/xrechnung/versionen-und-bundles/) geprüft. Szenario EN16931 XRechnung UBL Invoice, Version 3.0.2 vom 31.08.2026, KoSIT Validator 1.6.3. Schema und Schematron bestanden für Firmenrechnung, Bundesfall und beide Termine. Viermal akzeptiert, keine Fehler und keine Warnungen in den Einzelberichten. Das Verbraucher-PDF wurde zusätzlich gerendert und visuell geprüft.

| Prüfmittel | SHA-256 |
| --- | --- |
| [Bundle](https://projekte.kosit.org/api/v4/projects/356/packages/maven/de/xeinkauf/xrechnung-3.0.2-bundle/2026-08-31/xrechnung-3.0.2-bundle-2026-08-31.zip) | `5f5426741a03e0b9abc7de83acd97309c09498241d132fc035f9c830be7203de` |
| Validator JAR | `799e64befca97d4080e03608c80b85dd5a5ecc5f4ae4f35d1116ec2855b9a7c9` |
| Konfigurationsarchiv | `2530cd107c414511c5d0462ec10f886910395abfca820db82e83d70bf01221a8` |

[Prüfung wiederholen](TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung). Die Formatprüfung ist ein separater lokaler Nachweis. Das Prüfpaket und die Belege sind nicht Teil des Quellbaums.

## Browser und Bedienung

Ein eigener Durchlauf im aktualisierten Testsystem zeigte fünf unterschiedliche Vorgänge. Beim Werftauftrag bestätigte das zweite Konto mobil die eingereichte Fassung. Im ersten Fenster wurde der Stand aktualisiert und genau eine Rechnung über 1.437,52 EUR ausgestellt. Pausieren, Fortsetzen und Verarbeiten der Hebeanlagenwartung ergaben zwei Originale mit unterschiedlichen Zahlungszielen. Das lokale Postfach bestätigte beide.

Im ersten Sichttest wurde ein Zugriffsmerkmal neben dem Firmennamen angezeigt. Der Firmenvertrag überträgt nun nur ID und Name. Der erste Wechsel von Firmen- zu Bundesausgabe ließ ein altes Pflichtfeld stehen. Der korrigierte Browserablauf prüft, dass dieses Feld verschwindet, weist eine falsche Prüfziffer ab und vergleicht danach die erfolgreich heruntergeladenen Dateien byteweise.

Bei 320, 390, 820 und 1.440 CSS-Pixeln und beiden Farbschemata gab es in den untersuchten Ansichten keinen horizontalen Überlauf. Die automatisierten Prüfungen meldeten keine Verstöße. Bei teilweise abgeschnittenen Elementen konnte axe einzelne Kontraste nicht abschließend beurteilen. Die manuelle Screenreader-Prüfung bleibt offen.

## Gesamtprüfung

Der Release-Build mit 34 Projekten, 273 .NET-Tests ohne Auslassungen, zwölf EF-Modellvergleichen und vier kompilierten Architekturproben bestand. Für den Webclient bestanden beide Typprüfungen, die Diagnose der zwölf geänderten TypeScript-Dateien, 36 Tests und acht Designprüfungen. Baseline, 79 Projekt- und 40 Architekturtests sowie die Backlogprüfung waren erfolgreich.

Der integrierte Lauf umfasste 1.039 bestätigte Schritte, die lokalen Testanbieter, Flutter und die drei Chromium-Läufe mit 1, 38 und 1 bestandenen Tests. Die Wiederherstellung verglich 123 Tabellen, 57 Testmandanten und 27 Objekte. Ein zweiter Hostlauf mit optionaler Belegausgabe zählte 1.028 bestätigte Schritte einschließlich der Prüfung, dass die Rechnungsdaten aus den Beispielen im Hostprotokoll fehlen. Die dabei exportierten vier XML-Dateien bestanden die oben beschriebene Formatprüfung erneut. Die wiederhergestellte Datenmenge stimmte auch in diesem Lauf überein.

## Grenzen

Die technische Prüfung umfasst den ausgewiesenen inländischen EUR-Fall. Es gibt keine Übermittlung an Behörden, Kunden oder Banken, keine steuerliche Freigabe und keine Produktionszulassung. Ein berechtigtes Konto startet die Verarbeitung fälliger Termine. Die fachliche Prüfung der [Rechnungsregeln](../api/BILLING-V1.md#testzustellung-und-grenzen) und die weitergehenden E-Rechnungs-, Korrektur- und Zahlungspakete bleiben eigenständig.
