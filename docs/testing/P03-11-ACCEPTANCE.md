# P03-11 · Steuerregeln

17.12.2026 · [Issue #107](https://github.com/rygos/CraftOS/issues/107) · [Bedienung](../user/STEUERREGELN.md) · [Schnittstelle und Quellenstand](../api/TAX-RULES-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Mischsätze und Befreiung | Bestanden. REQ-M04-L435. Drei Positionen im XML in der Reihenfolge 7, 19, 7 Prozent. Die erste Gruppe ergab auf 50,10 EUR genau 3,51 EUR, die zweite auf 100,50 EUR genau 19,10 EUR. Gesamtbetrag 173,21 EUR. Für den separaten Mietfall betrugen Netto und Zahlbetrag je 1.208,00 EUR. Die Kategorie E enthielt den geprüften Verweis auf § 4 Nr. 12 Buchstabe a UStG. Gegenproben mit leeren, doppelten und widersprüchlichen Angaben wurden abgelehnt. |
| Kleinunternehmer | Bestanden. REQ-M04-L436. Eigene Regel und ausdrückliche Zuordnung mit Hinweis auf § 19 UStG ergaben 1.208,00 EUR ohne gesonderten Steuerbetrag. Der reguläre Stand ließ diesen Fall nicht zu. Fehlende Zuordnung, normaler Steuersatz, Verweis auf § 19 als allgemeine Befreiung und der Wegfall der internen Begründung wurden abgewiesen. |
| Steuerschuld des Empfängers | Bestanden. REQ-M04-L437. Für Bau und Gebäudereinigung enthielten die Originale jeweils AE, Empfängerkennung, die passende Fallgruppe und den Hinweis auf die Steuerschuldnerschaft. Empfängerprüfung, Leistungsdatum und Nachweis wurden abgeglichen. Der Dienst wies fehlende, abgelaufene und zu lange Nachweise, die eigene Kennung und Privatempfänger ab. |
| Getrennte Arbeitskosten | Bestanden. REQ-M04-L438. 400,00 EUR Montage und 76,00 EUR Steuer als Bestandteil von 1.437,52 EUR Rechnungsbetrag ausgegeben. Material von 650,00 EUR und unklassifizierte 158,00 EUR netto blieben außen vor. PDF-Text und gespeicherter Stand nennen allein Position 1. Die Rückkehr zur Grundregel und die erneute Kennzeichnung sind mit Grund, Konto, Positionsnummern und Regelstand im Verlauf feststellbar. |
| Zeitgrenzen und Regelkorrektur | Bestanden. REQ-M04-L447. Für dieselbe Testanzahlung von 100,00 EUR wechselte der Betrag am Stichtag von 119,00 auf 107,00 EUR. Die spätere Fassung erlaubte eine fehlende Bestellnummer. Nach Ablauf gab es keinen automatischen Rücksprung zur Grundregel. Überlappungen, erneute Ablösung und falsche Referenzen wurden abgewehrt. Nach Berichtigung von Fassung 4 durch Fassung 6 war das frühere Original samt angewandter Fassung bytegleich abrufbar. |
| Trennung der Berechtigungen | Bestanden. Ein zweites Konto mit allgemeinen Rechten zur Bearbeitung und Regelpflege konnte weder eine befristete Fassung veröffentlichen noch die geschützte Steuerzuordnung setzen oder entfernen. Die internen Nachweise wurden in der Belegausgabe nicht gefunden. |

[Backendtests](../../tests/unit/CraftOS.Host.Tests/InvoiceTaxTests.cs) · [HTTP und Datenbank](../../tests/integration/tax_smoke.py) · [Webtests](../../apps/web/src/billing.test.ts) · [Chromium](../../tests/e2e/billing.spec.ts)

## Dateien und Aktualisierung

Der [getrennte Dateilauf](TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) nutzte den in [P03-09](P03-09-ACCEPTANCE.md#originaldateien-und-format) beschriebenen KoSIT-Stand. Alle 13 XML-Dateien bestanden Schema und Schematron. Die Einzelberichte enthielten keine Fehlermeldungen, Warnungen oder Hinweise. Acht zuvor geprüfte XML-Originale waren bytegleich. Die drei PDFs bestanden die Prüfung durch qpdf. Der Arbeitskostenausweis wurde mit Poppler ausgelesen und in einer gerenderten Testseite geprüft.

Eine bestehende Vorschau wurde mit dem aktualisierten Host und Webclient gestartet. Das Schema blieb auf `ProgressInvoices`. Zusätzlich erhielten zwei Konten eine eigene Testgesellschaft mit sechs Vorgängen. Die Prüfung deckte den vorigen Zeitraum, einen Mietfall, die Freigabe einer Bauleistung, eine Rechnung mit zwei Steuersätzen und zwei private Aufträge ab.

## Dashboard

Beim ersten gezielten Chromium-Test fand die Textsuche die Auswahl für die erste Position nicht. Die Auswahl wird jetzt über die Rolle und den zugänglichen Namen angesteuert. Im erneuten Durchlauf wurden ein Satzwechsel, die USt-IdNr. des Empfängers, die Gültigkeit der Bescheinigung, das Zurücksetzen beider Bestätigungen, Prüfvermerk und Ausgabe bis zum XML-Download geprüft.

Bei der privaten Rechnung über 541,45 EUR wurden 154,70 EUR Arbeitskosten markiert. Nach Wechsel zum Standardsatz war diese Kennzeichnung weiterhin im Verlauf nachvollziehbar. Der Hilfetext für die Rückkehr zum Standardsatz ist dem Feld separat als Beschreibung zugeordnet. Die erneute Browserprüfung mit dem genauen Feldnamen war erfolgreich. Weitere Proben prüften die Sperre eines überschneidenden Zeitraums und die schreibgeschützten Daten bei einer Berichtigung.

Die Stichproben bei 320, 390, 820 und 1.440 CSS-Pixeln umfassten beide Farbschemata, die Seitenbreite und automatisierte A/AA-Prüfungen. Kein seitlicher Überlauf und keine automatisiert gemeldeten Verstöße in den untersuchten Ansichten. Einzelne Kontraste blieben für das Prüfwerkzeug unentscheidbar. Eine manuelle Screenreader- und Geräteabnahme bleibt offen.

## Abschließender Lauf

285 .NET-Tests, zwölf EF-Modellvergleiche und vier Prüfungen der kompilierten Architektur bestanden. Typprüfung, 41 Webtests, Produktionsbuild und acht Designprüfungen erfolgreich. Der Integrationslauf meldete 1.122 erfolgreiche Prüfschritte einschließlich Chromium mit 1, 40 und 1 bestandenen Szenarien in den drei Läufen. Die Wiederherstellung erfasste 124 Tabellen, 57 Mandanten und 27 Dateien in 16,459 Sekunden bei einem Alter der Daten von 4,525 Sekunden. Die synthetische Vorschau ließ sich mit allen 25 Startvarianten öffnen. Die Prüfungen von Projekt, Modulgrenzen, Baseline, Backlog und Quellen wurden erneut ausgeführt.

## Grenzen

Die fachlichen Sollbeispiele wurden für den technischen Test festgelegt. Eine unabhängige Steuerprüfung steht aus. Die [Compliance-Einträge](../compliance/REGISTER.md) bleiben offen. Keine steuerliche Einzelfallbewertung, Kontenbuchung oder Freigabe für echte Rechnungsdaten, externe Zustellung oder Produktion.
