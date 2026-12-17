# P03-14 · Zahlungen und Mahnwesen

17.12.2026 · [Issue #113](https://github.com/rygos/CraftOS/issues/113) · [Testanleitung](../user/ZAHLUNGEN.md) · [API-Vertrag](../api/PAYMENTS-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Vereinbarung und Zahlungseingang | Bestanden. REQ-M04-L439. 2 % aus 1.437,52 EUR ergaben 28,75 EUR. Bei 1.408,77 EUR am zehnten Tag wurden zwei parallele Aufrufe als ein Zahlungseingang verarbeitet. Am elften Tag blieben bei gleichem Eingang 28,75 EUR offen. Die drei Raten 400,00, 400,00 und 637,52 EUR ergaben nach einer Teilzahlung von 510,15 EUR die Reste 0,00, 289,85 und 637,52 EUR. Die Änderung der Konditionen blieb mit Konto und Grund dokumentiert, das Original unverändert. Abweichende Summe, doppelte Bankreferenz, Überzahlung und Änderung nach Zahlung blieben gesperrt. |
| Mahnstufen und Sperren | Bestanden. REQ-M04-L440. Nach 2, 5 und 8 Tagen wurden Erinnerung, erste und zweite Mahnung über 289,85, 189,85 und 169,85 EUR im Testpostfach abgelegt. Weitere Raten blieben bis zur Fälligkeit außen vor. Mit Sperre, geänderter Empfängeranschrift, überholtem Stand oder vollständiger Zahlung entstand kein Zustellnachweis. Der Browserfall prüfte nach Sperre, Freigabe und 20,00 EUR Zahlung einen überfälligen Rest von 19,86 EUR. |
| Überweisungs-QR | Bestanden. REQ-M04-L441. ZBar dekodierte Empfänger, IBAN, Belegnummer und bei Skonto, nach Fristablauf und für die erste Rate jeweils 1.408,77, 1.437,52 und 400,00 EUR. Ungültige IBAN und unzulässige Beträge lieferten keine Nutzdaten. Im Browser wurden 117,21 EUR und der Empfänger mit Umlaut unabhängig dekodiert. |
| Online- und Kassentest | Bestanden. REQ-M04-L442. Beide Testadapter verbuchten jeweils eine bestätigte Zahlung von 1.437,52 EUR auf die richtige Rechnung. Ausstehende und abgelehnte Rückmeldungen änderten keinen Betrag. Ein anderer Beleg, eine abweichende Summe und eine fehlende Signatur blieben gesperrt. Zwei parallele Bestätigungen und ein weiterer Aufruf reduzierten die Forderung genau einmal. |

## Kontrollen

- Die [Rechenprüfungen](../../tests/unit/CraftOS.Host.Tests/InvoicePaymentTests.cs) behandeln unter anderem halbe Cent, Schaltjahr, mehrere überfällige Raten, späte Zustellung, ungültige Pläne, abgeschaltete Adapter und die Identitätsbindung einer Anbieterbestätigung.
- Die [HTTP-Probe](../../tests/integration/payment_smoke.py) verwendete zwei berechtigte Betriebskonten mit unterschiedlichen Rechten, eine fremde Gesellschaft und die PostgreSQL-Laufzeitrolle. Ein Leser konnte Zahlungen, Stichtage, Konditionen, Anbieter und Freigaben nicht selbst ändern. Die Referenz eines vorherigen Abschlags konnte im neuen Konto nicht wiederverwendet werden. Anfragen und Zahlungseingänge blockierten die Stornovorbereitung. Die OpenAPI-Ausgabe enthielt alle fünf Kontooperationen.
- Im [Browser](../../tests/e2e/billing.spec.ts) wurde die letzte Rate aus einem Rundungsrest gebildet und ein falscher Gesamtbetrag zurückgewiesen. Der Wechsel zu Skonto führte über die Ausgabe, die QR-Prüfung und zwei Anbietermeldungen zu 2,39 EUR Abzug und 0,00 EUR Rest. Ein zweiter Test erfasste nachträgliche Konditionen und prüfte den Inhalt der überfälligen Erinnerung.
- In den geprüften Ansichten mit 320, 390, 820 und 1.440 CSS-Pixeln trat kein horizontaler Überlauf auf. Der automatische A/AA-Test meldete keine Verstöße. Bei den QR-Ansichten blieb eine Kontrastprüfung unentschieden. Die visuelle Nachkontrolle führte zur Warnfarbe für überfällige Beträge und einer gemeinsamen Filterzeile auf breiten Geräten. Hell- und Dunkelmodus sowie 42 lokale Startvarianten geprüft.
- Die Bereitschaftsprobe erkannte eine aufgehobene erzwungene Zeilensicherheit auf `billing.payment_activity` und die anschließende Wiederherstellung. Unzulässige Änderungen und Löschungen wurden verweigert. Der isolierte Wiederherstellungstest umfasste 128 Tabellen, 57 Mandanten und 27 Objekte.

## Unabhängige Beleg- und Codeprüfung

Mit dem [lokalen Prüfverfahren](TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) akzeptierte KoSIT Validator 1.6.3 mit der [XRechnung-Konfiguration vom 31.08.2026](https://xeinkauf.de/xrechnung/versionen-und-bundles/) alle 18 UBL-Dokumente. Die 16 bisherigen UBL-Dateien blieben bytegleich. Die Skontozeile wurde aus UBL und der mit Poppler extrahierten CII-Datei verglichen. Das [ZUGFeRD-Profil 2.5.2](P03-12-ACCEPTANCE.md) akzeptierte die CII-Datei einschließlich Skonto. veraPDF 1.30.4 bestätigte PDF/A-3b. Alle 21 PDF-Dateien der Stichprobe bestanden qpdf.

Die erste mobile Gegenprobe mit ZBar 0.23.95 las einen Umlaut nur bei reiner Byteausgabe richtig. Nach der expliziten UTF-8-Kennung wurde auch ohne Sonderoption der vollständige Name „Küstenholz GmbH“ zusammen mit 1.408,77 EUR, IBAN und Rechnungsnummer aus dem Bildschirmbild gelesen. Ein unabhängiger Browsertest schützt „Wärmeinsel GmbH“ gegen eine Wiederholung dieses Fehlers.

## Grenzen

Die technische Prüfung betrifft Einzel- und Ersatzrechnungen, lokale Anbieter und das Testpostfach. Für Abschlagsverfahren bleibt die bisherige Zahlungszuordnung maßgeblich. Keine Aussage über echte Bank- oder Kassensysteme, TSE, Zinsen, rechtlichen Verzug, Buchung oder den Zeitpunkt einer Steuerberichtigung. Der kaufmännische Abgleich, die fachlichen Freigaben, echte Endgeräte und Screenreader bleiben gesondert abzunehmen.
