# Technische Phasenprüfung P03

[Phasenziel](../project/BACKLOG.md#p03) · [Einzelprüfungen](ACCEPTANCE-MATRIX.md) · [Letztes Paket](P03-16-ACCEPTANCE.md)

## Prüfumfang

Die [Matrix](ACCEPTANCE-MATRIX.md) führt alle 16 Pakete der Phase mit eigenem Prüfprotokoll. Im [Feature-Backlog](../project/FEATURE-BACKLOG.md) haben die 52 federführend P03 zugeordneten Anforderungen eine Implementierung und ausgeführte Nachweise. [P03-03](P03-03-ACCEPTANCE.md) trägt unter anderem zur Freigabe und Umwandlung der Angebotsfassungen bei. Es zählt dadurch keine dieser Anforderungen doppelt. Mitwirkungsbeiträge zu späteren Phasen schließen deren Anforderungen nicht ab.

Die Statusangabe bezieht sich auf den technischen Prüfumfang. Für die Integration gelten die [vier Pflichtprüfungen](../../CONTRIBUTING.md#review-und-branchschutz) des letzten Pull Requests zu [P03-16](https://github.com/rygos/CraftOS/issues/117) und die Kontrolle auf `main`.

## Vom Angebot zur Originalrechnung

Die gemeinsame HTTP-Prüfung verwendet denselben synthetischen Kunden und dieselbe Angebotsfassung über mehrere Module hinweg. Sie erfasst keine Ersatzpositionen in der Rechnung. Die [Auftragsprüfung](../../tests/integration/order_document_smoke.py) übergibt die tatsächliche Kundenannahme und die daraus erzeugte Vertragsfassung direkt an den [Rechnungsvergleich](../../tests/integration/quote_to_invoice_smoke.py).

| Übergang | Geprüftes Ergebnis |
| --- | --- |
| [Angebot](../../tests/integration/quotes_smoke.py) → [Portal](../../tests/integration/quote_approval_smoke.py) | Aus der ersten Variante gehen Planung, Montagesatz und Abdeckhaube in die bestätigte Auswahl ein. Alternative und ungewählte Bedarfsposition bleiben außen vor. |
| Kundenannahme → Auftrag → Vertrag | Die Fassung und Auswahl liefern dieselben drei Positionen mit Menge, Einheit und Nettobetrag. Der übernommene Auftrag hat eine eigene eindeutige Nummer. Die Vertragsgrundlage nimmt keine zusätzlich eingesandten Positionen an. |
| Vertrag → Abrechnung | Die Rechnungsfunktion prüft Auftrag, Vertrags-ID und Empfängeranschrift. Eine eingeschleuste Nettosumme, eine andere Vertragsfassung und eine Ausstellung ohne Berechtigung werden abgelehnt. |
| Ausgestellte Rechnung → UBL-Datei | Der SHA-256-Wert stimmt mit dem gespeicherten Original überein. Namen, Mengen, Einheiten, Positionswerte, Rechnungsempfänger und Gesamtbeträge wurden am XML geprüft. KoSIT Validator 1.6.3, Konfiguration XRechnung 3.0.2 vom 02.09.2026, meldete für das Beispiel „ACCEPTABLE“. |

**Sollrechnung** Die kalkulierte Planung beträgt 180,00 EUR. Zwei Montagesätze zu 520,50 EUR ergeben 1.041,00 EUR. Für die Abdeckhaube sind 1,5 × 20,50 EUR vereinbart. Damit ergeben sich 1.251,75 EUR netto, im Testfall 237,83 EUR Umsatzsteuer bei 19 Prozent und 1.489,58 EUR Zahlbetrag.

Der erste Lauf erreichte die Rechnung nicht. Der [Angebotseditor](../../src/Modules/Sales/Application/QuoteComposer.cs) kennzeichnet einen Voranschlag als `PAU`. Diese interne Einheit fehlte in der [Einheitenzuordnung](../../src/Modules/Billing/Application/InvoiceRules.cs). Die Korrektur übersetzt sie wie die übrigen Pauschalen in `LS` gemäß der [Einheitenliste](https://docs.peppol.eu/poacc/billing/3.0/2026-Q4/codelist/UNECERec20/). Der wiederholte Test prüft die interne und externe Einheit ausdrücklich. Für die unabhängige Nachprüfung die Ausgabe `angebot-auftrag.xml` über `--invoice-samples` im [Hosttest](TEST-INFRASTRUCTURE.md) erzeugen.

## Gemeinsamer Belegtest

Der [Prüflauf](TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) mit dem aktuellen Stand erzeugte 19 UBL-Belege und 15 in PDFs eingebettete CII-Dateien. Die 33 XML-Ausgaben aus P03-14 blieben bytegleich. Die neue Datei `angebot-auftrag.xml` ergänzt den oben beschriebenen Ablauf. Alle 34 Dateien stimmten mit den Prüfsummen der jeweiligen KoSIT-Berichte überein.

- Alle 19 UBL-Belege und 13 CII-Dokumente bestanden die Prüfung ohne Meldung.
- Die beiden ZUGFeRD-Anzahlungen 7 und 18 erhielten wie in [P03-12](P03-12-ACCEPTANCE.md) die Entscheidung `ACCEPTABLE`, aber wegen des leeren Lieferabschnitts im Regeltest `valid="false"` mit der Warnung `PEPPOL-EN16931-R008`. Der geplante Tag ist kein Nachweis einer erfolgten Lieferung. Vor dem Einsatz für solche Anzahlungen die Annahme mit dem jeweiligen Empfänger prüfen.
- qpdf prüfte alle 21 PDFs. Die 15 mit Poppler ausgelesenen Anhänge entsprachen den einzeln geprüften Dateien. veraPDF 1.30.4 bestätigte für alle 15 Hybridbelege PDF/A-3b.

## Nachvollziehbarkeit der Änderungen

- Der [Umwandlungstest](../../tests/integration/order_conversion_smoke.py) weist getrennt nach, dass auch ein späterer interner Entwurf weder die frühere Angebotsannahme noch den Auftrag ersetzt.
- Die [Vertragsprüfung](P03-08-ACCEPTANCE.md) prüft abgelehnte und angenommene Nachträge gegen den vorangehenden Vertragsstand.
- Die [Abschlagsprüfung](P03-10-ACCEPTANCE.md) vergleicht Forderungen, tatsächlich zugeordnete Eingänge und den Restbetrag der Schlussrechnung. Die [Korrekturprüfung](P03-13-ACCEPTANCE.md) sichert den Bezug zum ursprünglichen Beleg.
- Der [Mängeltest](P03-16-ACCEPTANCE.md) führt die Projektakte nach Festschreiben der Nachkalkulation fort, ohne den ursprünglichen Bericht zu ändern.

Diese technischen Vergleiche gelten für die getesteten Inlandsfälle und die in den Einzelprotokollen beschriebenen Grenzen. Der Test eines Belegs bestätigt keine allgemeine rechtliche oder steuerliche Richtigkeit. Fachliche Freigaben, echte Geräte, manuelle Barrierefreiheitsprüfung, externe Anbieter und Produktionsbetrieb bleiben getrennt nachzuweisen.
