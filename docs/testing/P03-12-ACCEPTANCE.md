# P03-12 · E-Rechnungen

17.12.2026 · [Issue #109](https://github.com/rygos/CraftOS/issues/109) · [Bedienung](../user/E-RECHNUNGEN.md) · [Datenfelder, Prüfprofile und Schnittstelle](../api/ELECTRONIC-INVOICES-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| XRechnung und ZUGFeRD | Bestanden. REQ-M04-L433. Die Rechnung mit drei Positionen ergab 150,60 EUR netto, 3,51 EUR und 19,10 EUR Steuer sowie 173,21 EUR Zahlbetrag. Bestellbezug, Käufer, Nummer und Werte wurden zwischen Anzeige, UBL, sichtbarem PDF und herausgelösten CII-Daten abgeglichen. Der Dienst wies fremde Profile, Privat- und Bundesempfänger für die zusätzliche Ausfertigung, fehlende Käuferreferenz, unbestätigte Ausgabe und abweichenden Originalhash ab. Zwei gleichzeitige Ausgaben erhielten dieselbe Ausfertigung. Das UBL-Original und der Nummernstand blieben erhalten. |
| Eingang und Bestellbezug | Bestanden. REQ-M04-L434. Ein ZUGFeRD-PDF im empfangenden Betrieb archiviert, Geschäftsdaten und SHA-256 der Anlage kontrolliert, Original bytegleich wieder abgerufen. Ein weiterer UBL-Eingang erschien nach zwei gleichzeitigen Uploads genau einmal. Eine gesperrte Datei blieb unverändert als Binärdownload verfügbar. Falscher Empfänger, abweichende Summe, fehlendes Feld, unbekanntes Profil, unvollständiges XML, normales PDF und zweites Belegformat wurden mit Prüfgrund gesperrt. Unzulässiger Upload und Testfund erzeugten keine Ablage. Getrennte Konten prüften Leserechte, gesperrte Originale und den auf eine Übergabe begrenzten Einkaufsbezug. |

## Formale Vergleichsläufe

Die [lokale Anleitung](TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) beschreibt die Wiederholung. Ausschließlich erzeugte Testbelege, keine fremden Originale und kein Online-Upload. Der unabhängige Vergleich verwendete folgende Stände.

| Gegenstand | Prüfmittel | Ergebnis |
| --- | --- | --- |
| XRechnung 3.0.2 | KoSIT Validator 1.6.3 mit der [Konfiguration vom 31.08.2026](https://xeinkauf.de/xrechnung/versionen-und-bundles/) | 13 von 13 UBL-Dateien ohne Meldungen akzeptiert. Alle 13 XML-Ausgaben bytegleich zu P03-11. |
| ZUGFeRD 2.5.2, EN 16931 | Derselbe Validator mit [Landrix-Konfiguration 8399f54](https://github.com/LandrixSoftware/validator-configuration-zugferd/tree/8399f5459df34b2af9cae0d613870649b3f17a58) für Factur-X 1.09.2 | Alle 14 aus den PDFs getrennt ausgelesenen CII-Dateien schemakonform und akzeptiert. Zwölf ohne Meldungen, zwei mit je einer Warnung. Keine Fehler. |
| PDF mit XML-Anhang | qpdf 12.4.3, Poppler und [veraPDF 1.30.4](https://docs.verapdf.org/cli/validation/) mit Profil 3b | 14 von 14 PDF/A-3b-Prüfungen bestanden. Jede eingebettete Datei stimmte bytegleich mit der Vergleichsdatei überein. Alle 17 PDF-Dateien einschließlich der drei bisherigen Druckbelege bestanden die Strukturprüfung. |
| Absichtlich veränderte Testkopien | Dieselben getrennten XML-Prüfer | Fehlende Käuferreferenz in der XRechnung mit BR-DE-15 abgewiesen. Geänderter CII-Zahlbetrag von 174,21 EUR statt 173,21 EUR mit BR-CO-16 abgewiesen. |

Die zwei Anzahlungen 7 und 18 haben im CII-Schema einen vorgeschriebenen Lieferabschnitt `ApplicableHeaderTradeDelivery`. Ohne erfolgte Lieferung, bestätigten Warenempfänger oder Lieferbeleg bleibt er leer. Der geplante Tag steht im Leistungszeitraum. Der Regelbericht weist an genau diesem Abschnitt **PEPPOL-EN16931-R008** als Warnung aus. Die Schematronspalte ist dort negativ, die Entscheidung jeweils `ACCEPTABLE`. Ein Prüfhinweis erscheint deshalb bei Anzahlungen im Ausgang. Eine Einlieferung in ein konkretes Empfängersystem bleibt gesondert zu prüfen.

Für das [KoSIT-Bundle](https://projekte.kosit.org/api/v4/projects/356/packages/maven/de/xeinkauf/xrechnung-3.0.2-bundle/2026-08-31/xrechnung-3.0.2-bundle-2026-08-31.zip) wurde SHA-256 `5f5426741a03e0b9abc7de83acd97309c09498241d132fc035f9c830be7203de` ermittelt. Der verwendete veraPDF-Installer hatte SHA-256 `04415ef3f149526a3048b9889723e81320ddf013bd891bcc7f0f297f3eadcc23`. Die Signatur wurde mit dem [veröffentlichten Schlüssel](https://software.verapdf.org/keys/KEY) geprüft. Diese Prüfmittel sind nicht Teil des Laufzeitsystems.

## Feststellungen und Nachprüfung

- Beim ersten separaten Druckversuch erforderte der PDF/A-Schalter der verwendeten Druckbibliothek eine zusätzliche Strukturierung. Die Druckausgabe wird nun in einem eigenen isolierten Schritt mit Farbprofil, Metadaten und Rechnungsdaten versehen. veraPDF meldete zunächst fehlende Zeilenenden vor den Stromabschlüssen. Die [qpdf-Option für PDF/A](https://qpdf.readthedocs.io/en/stable/cli.html#option-newline-before-endstream) behob den Befund. Alle finalen Drucke wurden erneut geprüft.
- Eine Gegenprobe erwartete bei 10,50 EUR je drei Einheiten für 2,999 Einheiten zunächst eine Abweichung. 10,4965 EUR werden korrekt auf 10,50 EUR gerundet. Die Tests prüfen jetzt diesen zulässigen Fall sowie die abweichenden 10,493 EUR bei 2,998 Einheiten. Die Berechnung blieb unverändert.
- Zwei synthetische Lieferanten teilten sich ursprünglich eine USt-IdNr. und eine Rechnungsnummer. Der zweite Datensatz wurde als Duplikat erkannt. Für den positiven Test wurde ein eigener Lieferant mit eigener Nummer erstellt. Die zweite Dateiform desselben Belegs blieb gesperrt.
- Der isolierte HTTP-Lauf ergab 182 erfolgreiche Schritte mit unterbrochener Bestätigung und 172 im regulären Testkanal. Die Umstellung einer vorhandenen Testumgebung beließ die Zählwerte für 106 Rechnungsstände, 26 Originale, 26 Testzustellungen und neun Zahlungseinträge unverändert.
- Im Browser wurde der Ablauf von der Ausstellung über Download und Upload in eine zweite Gesellschaft bis zum Originalvergleich, zum Einkauf und zur Duplikatsperre geprüft. Getrennte Konten, eine erneuerte Dateiauswahl, 32 Startvarianten sowie 320, 390, 820 und 1.440 CSS-Pixel in beiden Farbschemata waren Teil der Stichproben. Kein horizontaler Überlauf und keine automatisiert erkannten A/AA-Verstöße. Einzelne Kontraste blieben für das Prüfwerkzeug unentscheidbar.

## Gesamtlauf

303 Backendtests, zwölf EF-Modellvergleiche und vier Prüfungen der kompilierten Architektur bestanden. Die Typprüfung, 45 Webtests, der Produktionsbuild und acht Designprüfungen waren erfolgreich. Der isolierte Gesamtlauf mit Flutter und Testanbietern verzeichnete 1.160 erfolgreiche Prüfschritte, darunter Browserläufe mit 1, 41 und 1 bestandenen Tests. Aus der Sicherung wurden 127 Tabellen, 57 Mandanten und 27 Dateien in der getrennten Umgebung geprüft. Gemessene Wiederherstellungszeit 21,31 Sekunden, Datenalter 4,65 Sekunden. Diese lokalen Messwerte sind keine Betriebszusage. 79 Projekttests, 40 Architekturtests, Baseline, Backlog, Verweise und Quelltextprüfungen waren erfolgreich.

## Grenzen

Die lokale Laufzeitprüfung für Eingänge ist auf die dokumentierten Profile und Geschäftsfälle begrenzt. Sie führt keine vollständige externe Normprüfung jeder fremden Datei aus. Die isolierte Testsignaturdatenbank schützt nicht für den Echtbetrieb. Sachprüfung, Vergleich fremder PDF-Sichtdaten, produktive Aufbewahrung, Empfängerkompatibilität, externe Zustellung, unabhängige Prüfung der [Compliance-Einträge](../compliance/REGISTER.md) und die manuelle Geräte- und Screenreader-Abnahme bleiben offen.
