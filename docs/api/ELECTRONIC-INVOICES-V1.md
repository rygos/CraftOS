# Elektronische Rechnungen V1

17.12.2026 · [Bedienung](../user/E-RECHNUNGEN.md) · [Prüfung](../testing/P03-12-ACCEPTANCE.md) · [Rechnungsengine](BILLING-V1.md)

## Unterstützte Daten

Inländische EUR-Testrechnungen, Dokumenttyp 380 oder 326, ein Leistungstag oder ein eintägiger Leistungszeitraum für die Anzahlung, Zahlung per SEPA-Überweisung mit deutscher IBAN und eindeutiger Referenz. Absender mit deutscher USt-IdNr., vollständigen Kontaktdaten und übereinstimmender Kontakt- und Endpunktadresse. Beide Parteien mit deutscher Adresse, Endpunkt über das Schema EM und Käuferreferenz. Auswahl und Preise kommen im Ausgang ausschließlich vom ausgestellten Beleg.

- [XRechnung 3.0.2](https://xeinkauf.de/xrechnung/versionen-und-bundles/) als UBL 2.1 Invoice, Anpassungskennung mit `xrechnung_3.0`, Prozess `urn:fdc:peppol.eu:2017:poacc:billing:01:1.0`. Prüfstand des [Sommerpakets 2026](https://xeinkauf.de/aktuelles/xrechnung/xrechnung-bugfix-summer-2026/). Bei Bundesempfängern ist der Ausgang an die hinterlegte Leitweg-ID gebunden.
- [ZUGFeRD 2.5.2](https://www.ferd-net.de/publikationen-produkte/publikationen/detailseite/zugferd-252-deutsch) bzw. Factur-X 1.09.2 im Profil EN 16931, CII D22B mit Leitlinie `urn:cen.eu:en16931:2017`. Zusätzliche Ausfertigung nur für bereits ausgestellte B2B-Belege. PDF/A-3b mit sRGB-Ausgabeprofil, XMP-Erweiterung, einer Datei `factur-x.xml` und Zuordnung `Alternative`. [Version 2.6](https://www.ferd-net.de/publikationen-produkte/publikationen/detailseite/zugferd-26-deutsch) ist kein freigeschaltetes Profil.
- Beim Eingang bezeichnen diese Namen die verwendeten Regelstände. Die Kennungen im XML identifizieren die Profilfamilie und belegen keine bestimmte Patchversion der ausstellenden Software.

| Geschäftsdaten | UBL | CII |
| --- | --- | --- |
| BT-1, BT-2, BT-3, BT-5 | ID, IssueDate, InvoiceTypeCode, DocumentCurrencyCode | ExchangedDocument mit ID, IssueDateTime und TypeCode, InvoiceCurrencyCode |
| BT-9, BT-10, BT-13 | DueDate, BuyerReference, OrderReference/ID | DueDateDateTime, BuyerReference, BuyerOrderReferencedDocument/IssuerAssignedID |
| Lieferant, Empfänger und Kontakt | AccountingSupplierParty und AccountingCustomerParty | SellerTradeParty und BuyerTradeParty im Kopf |
| BT-72 bzw. Beginn und Ende des Zeitraums | Delivery oder InvoicePeriod | ActualDeliverySupplyChainEvent oder BillingSpecifiedPeriod |
| Zahlungsweg, Verwendungszweck und Konto | PaymentMeans und PayeeFinancialAccount | SpecifiedTradeSettlementPaymentMeans, PaymentReference und PayeePartyCreditorFinancialAccount |
| BT-126, BT-129, BT-131, BT-146 und BT-149 | InvoiceLine mit InvoicedQuantity, LineExtensionAmount und Price | IncludedSupplyChainTradeLineItem mit BilledQuantity, LineTotalAmount und NetPriceProductTradePrice |
| Basis, Steuerbetrag, Kategorie und Satz je Gruppe | TaxTotal mit TaxSubtotal | ApplicableTradeTax mit BasisAmount und CalculatedAmount |
| Netto, Steuer, Brutto, Anrechnung und Zahlbetrag | LegalMonetaryTotal und TaxTotal | SpecifiedTradeSettlementHeaderMonetarySummation |

Die Menge bezieht sich auf eine exakte Preisbasis. Preis mal Menge geteilt durch Bezugsmenge ergibt den Positionswert, kaufmännisch auf Cent gerundet. Das Verfahren prüft die Summen je Steuergruppe und den Zahlbetrag nach Anrechnung. Es unterstützt die [Steuerfälle](TAX-RULES-V1.md) S mit 7 oder 19 Prozent sowie E und AE mit Begründung und gegebenenfalls Empfängerkennung. Höchstens 200 positive Zeilen mit eindeutigen IDs, Beträge mit maximal zwei und Preis und Menge mit maximal sechs Nachkommastellen. Keine separaten Zu- und Abschläge, Sammelanhänge, Fremdwährungen oder frei ergänzbaren XML-Felder.

## Schnittstelle und Rechte

Basis `/api/v1/tenants/{tenantId}/billing/companies/{companyId}`. Die [Verträge](../../src/Modules/Billing/Contracts/Electronic.cs) erfordern aktiven Mandanten- und Gesellschaftszugriff sowie die Leserechte für Rechnungen, Kunden und Adressen. Die zusätzlichen Rechte stammen aus dem Rechnungsindex.

| Methode und Pfad | Zusatzrecht | Ergebnis |
| --- | --- | --- |
| POST `/invoices/{invoiceId}/formats` | `billing.formats.create` | `digest` des Originals, `profile` gleich `zugferd-2.5.2-en16931` und `confirmed` gleich wahr. Unveränderliche Ausfertigung mit eigener Prüfsumme. |
| GET `/invoices/{invoiceId}/zugferd` | Allgemeiner Rechnungszugriff | PDF-Anhang zum ausgestellten Original. |
| POST `/incoming` | `billing.incoming.read` und `billing.incoming.receive` | JSON mit `format` gleich `ubl` oder `zugferd`, `original` als Base64 und `confirmed` gleich wahr. Prüfbericht mit Eingangs-ID und Hash. |
| GET `/incoming` oder `/incoming/{id}` | `billing.incoming.read` | Liste oder Prüfbericht. Keine Originalbytes in der Antwort. |
| GET `/incoming/{id}/original` | Zusätzlich `billing.incoming.original` | Unveränderte Datei. Für gesperrte Originale neutraler Binärdownload. |
| POST `/incoming/{id}/transfer` | `billing.incoming.read` und `billing.incoming.transfer` | `digest` der archivierten Datei, identische `orderReference` und ausdrückliche Bestätigung `confirmed`. |
| GET `/purchases` | `billing.purchases.read` | Bestellbezüge mit Rechnungsnummer, Lieferant, Beträgen und Übergabenachweis. Ohne Original und Bankverbindung. |

Listen liefern maximal 25 Zeilen mit Folgemarke `next` für `?after=`. Unzulässige Eingaben, fehlende Rechte, unbekannte Objekte, widersprüchliche Stände und ausgefallene Dienste ergeben 400, 403, 404, 409 bzw. 503. Eine fachlich abgewiesene, bereits archivierte Datei liefert ihren Bericht mit Status `rejected`. Kein erneuter Zustellauftrag und keine neue Rechnungsnummer bei wiederholter Ausfertigung.

## Verarbeitung und Grenzen

1. [Billing](../../src/Modules/Billing/Infrastructure/ElectronicLedger.cs) prüft den Originalhash und vergleicht die gelesenen Geschäftsdaten des UBL-Originals mit den neu erzeugten CII-Daten. Beide Darstellungen müssen im vereinbarten Umfang übereinstimmen. Der [lokale Dienst](../operations/DOCUMENT-PROCESSING.md) verpackt die Druckausgabe und prüft das bytegleiche Auslesen des Anhangs. Nummer, Kontakt- und Zahlungsangaben stammen aus derselben Fassung. Interne Entscheidungsgründe, Prüfbelege und Benutzer-IDs gehen nicht an den Empfänger.
2. Eingangskanal ist der manuelle Upload. Nur für diesen Endpunkt gilt eine Höchstgröße von 5.700.000 Byte für den HTTP-Anfragekörper. XML bis 524.288 Byte, PDF bis 4.194.304 Byte. Vor der Bearbeitung laufen Berechtigungs- und Dateiprüfung. Bei PDF werden im isolierten Arbeitsprozess der Container, genau ein Rechnungsanhang, die Beziehung, die Profilmetadaten und die Einbettung kontrolliert. Keine eingebettete PDF-Ansicht im Web. Anzeige ausschließlich als Text aus den gelesenen Feldern.
3. [XML-Leser](../../src/Modules/Billing/Application/ElectronicRules.cs) mit gesperrter DTD, deaktiviertem Resolver, begrenzter Tiefe und geschlossener Feldfolge. Bei abweichenden Inhalten kein automatisches Übernehmen unbekannter Felder. Die Codes `syntax`, `structure`, `profile`, `required`, `receiver`, `amount`, `tax`, `container` und `duplicate` führen zu einer Sperre mit lokaler Erklärung. Bei erfolgreichem Abgleich gilt `checked` mit Grund `complete`.
4. Identische Eingänge werden je Gesellschaft am SHA-256 wiedererkannt. Der zweite Beleg mit abweichenden Bytes, gleicher Lieferanten-USt-IdNr. und gleicher Nummer bleibt gesperrt. Nur ein geprüfter Eingang kann genau einmal mit seinem Digest an die Liste für den Einkauf übergeben werden. Die Datenbank erzwingt zusätzlich die Verknüpfung mit Gesellschaft, Status und Prüfsumme. Ohne Bestellnummer kein Übertrag. Nach der Übergabe prüft der [Rechnungsabgleich](RECHNUNGSABGLEICH-V1.md) Bestellung und tatsächliche Lieferungen. Die Liste enthält dafür zusätzlich `canCompare` und `matched`.
5. Sachliche Richtigkeit, Identität, Kontoinhaberschaft und Widersprüche zwischen einer fremden PDF-Ansicht und ihrem XML sind gesondert zu prüfen. Der Laufzeitdienst prüft einen dokumentierten Ausschnitt. Die externen Schema-, Schematron- und PDF/A-Läufe erfolgen separat für die technischen Muster. Die [Hinweise des BMF](https://www.bundesfinanzministerium.de/Content/DE/FAQ/e-rechnung.html) bilden die Grundlage für die ausstehende fachliche Beurteilung. Keine Qualifizierung als Langzeitarchiv, keine externe Rechnungseinlieferung und keine Zahlungsfreigabe.

Die ausgehenden [Storno- und Korrekturbelege](CORRECTIONS-V1.md) verwenden eigene UBL-Typen. Die zusätzliche ZUGFeRD-Ausfertigung wird für diese Typen und nachträglich für stornierte Originale nicht erzeugt. Eine vor dem Storno erzeugte Ausfertigung bleibt abrufbar. Die Eingangsprüfung gibt diese neuen Typen nicht an den Einkauf weiter.
