# Auftragsbezogene Abrechnung V1

Ergänzung zu [Billing V1](BILLING-V1.md) · [Datenvertrag](../../src/Modules/Billing/Contracts/Progress.cs) · [Betragsregeln](../../src/Modules/Billing/Application/ProgressRules.cs) · [Zahlungsjournal](../../src/Modules/Billing/Infrastructure/InvoicePayments.cs)

## Eine Akte je Auftrag

Ein Auftrag bleibt in derselben Gesellschaft und in einer einzigen Rechnungsakte. Jeder ausgestellte Beleg erhält seine eigene Nummer, Revision, Prüfsumme und unveränderliche Datei. Die Akte bewahrt alle Ausstellungen, Entwürfe, Entscheidungen und Eingänge. Das vorhandene Leserecht und die Zuweisung zur Gesellschaft sind erforderlich.

Die Eingabe `InvoiceDraft.progress` ist bei Einzelrechnung und Abrechnungsplan leer. Eine Abrechnungsreihe verwendet `months = 0` und keinen Endtermin. Mit `POST /files` wird der erste Entwurf angelegt. Über `POST /files/{id}` mit `action = edit` bereitet das Bearbeitungskonto nach einer ausgestellten Stufe den Folgestand vor. Vorherige Ausgaben bleiben erhalten. Ein bereits ausgestellter Einzelbeleg oder ein laufender Plan lässt sich auf diesem Weg nicht umwidmen.

| Feld in `progress` | Vertrag |
| --- | --- |
| `kind` | `advance` ist eine einmalige Anzahlung am Beginn. `instalment` steht für einen Abschlag und `partial` für eine gesondert abgeschlossene Teilleistung. `final` beendet eine begonnene Reihe. |
| `cumulativeNet` | Positive EUR-Dezimalzeichenfolge mit Punkt und bis zu zwei Nachkommastellen. Bei Anzahlung der vereinbarte Betrag, sonst der gesamte erreichte Leistungsstand einschließlich separat geschlossener Abschnitte. Bei `final` zwingend leer. Der Server übernimmt dann die aktuelle Auftragssumme. |
| `description` | Bis 300 Zeichen. Die abrechenbare Leistung erscheint auf dem Beleg. Interne Informationen gehören nicht hinein. |
| `previousIds` | Beim ersten Entwurf ein leeres Array. Danach exakt die IDs aus `balance.items` in Ausstellungsreihenfolge. Der Server liest die Ausgaben selbst und akzeptiert keine Auswahl, Sortieränderung oder Wiederholung. |
| `balanceDigest` | Beim ersten Entwurf `null`, danach der aktuelle Prüfwert aus `balance.digest`. |
| `confirmed` | Ausdrückliche Bestätigung der fachlichen Grundlage. Sie ergänzt die Bestätigung der Aktion. |

Die Prüfung beim Speichern, Einreichen, Freigeben und Ausstellen bindet die Akte, frühere Belege und Zahlungseingänge ein. Die Freigabe erfasst den konkreten Stand einschließlich der Anrechnung. Bei einem neuen Eingang erhält der veraltete Ausstellungsversuch 409. Nach dem Neuladen ist eine Überarbeitung mit neuer Prüfung möglich. Anzahlung und Abschlag dürfen einen früheren unbezahlten Anspruch nicht als Geldeingang darstellen. Nach dem ersten Leistungsnachweis können Stichtag und Leistungsstand nicht zurückgehen. Ein weiterer Abschlag muss den Stand erhöhen. Ein Teilabschluss lässt eine Restleistung übrig. Für eine Anzahlung ist der voraussichtliche Leistungstag heute oder später, sonst ist das erfasste Leistungsdatum bei Ausgabe höchstens der heutige Geschäftstag.

## Eingänge und Reihenfolge

`POST /api/v1/tenants/{tenantId}/billing/companies/{companyId}/files/{id}/payments` erfordert zusätzlich `billing.payments.record`. Das Recht ist von Freigabe, Ausstellung, Bearbeitung und Versand getrennt. Es dient der Bestätigung von Beispielzahlungen in einer Abrechnungsreihe.

| Feld | Prüfung |
| --- | --- |
| `requestId`, `invoiceId` | Neue Anforderungs-ID und der konkret offene Ausgangsbeleg in dieser Akte. Die identische Wiederholung mit demselben Konto liefert den aktuellen Stand. Geänderter Inhalt unter derselben ID führt zum Konflikt. |
| `balanceDigest` | Der Prüfwert der zuletzt gelesenen Zahlungslage schützt vor parallel erfassten Eingängen. |
| `reference` | Eindeutig in der Gesellschaft. Nach Trimmen und Großschreibung 1–80 Zeichen aus ASCII-Buchstaben und Ziffern, ab der zweiten Stelle auch `./_-`. Bei Wiederholung einer Zahlungsreferenz unter neuer Anforderungs-ID gilt 409. |
| `paidOn`, `amount`, `confirmed` | Tag von der Ausstellung bis heute, positiver Bruttobetrag bis zur Restforderung und ausdrückliche Bestätigung. |

Der Akteur, sein Zeitpunkt und der Anforderungsprüfwert stammen vom Server. Eine gemeinsame Transaktionssperre je Mandant und Gesellschaft serialisiert hier Eingänge und Ausstellungen. Ein zusammengesetzter Fremdschlüssel bindet jeden Eingang an genau ein Original derselben Gesellschaft. Die Tabellen werden mit erzwungener Zeilenisolation betrieben. Die neue Migration ergänzt den zulässigen Lesezugriff für den isolierten Zahlungsvorgang über [PostgreSQL-Richtlinien](https://www.postgresql.org/docs/18/sql-alterpolicy.html). Die Datei enthält keine interne Zahlungsreferenz.

## Ergebnis und Rechenweg

`terms.settlement` hält die zum Entwurf gehörende Momentaufnahme. `balance` enthält den heutigen Kontostand der ausgestellten Belege. Ein verbuchter Testeingang verändert die Momentaufnahme und das Original nicht. Bei älteren Einzelrechnungen und Plänen bleibt die optionale Erweiterung bei der Prüfsummenbildung ausgelassen.

1. `closedNet` ist der Gesamtstand der letzten eigenständig abgeschlossenen Teilrechnung. Der Nettobetrag der neuen Stufe ist der erreichte Gesamtstand abzüglich dieses Wertes. Die Anzahlung dokumentiert den angeforderten Betrag und behauptet keine frühere Leistung.
2. Steuer und Brutto ergeben sich aus dem Nettobetrag dieser Stufe. Die Berechnung verwendet Dezimalbeträge und rundet bei einem halben Cent aufwärts. Die Zahlungen auf frühere Anforderungen im offenen Abschnitt bilden `creditGross`. Den Nettoteil der Zahlung ermittelt der Server aus dem Bruttobetrag und dem Steuersatz. Die Verteilung ist auf verbleibende Netto- und Steueranteile begrenzt. Dadurch gehen Rundungsreste beim letzten Eingang vollständig auf.
3. `totals.payable` ist das Brutto dieser Stufe abzüglich der tatsächlich zugeordneten Vorauszahlungen. `creditNet` und `creditTax` erklären den Abzug. Ein negativer Zahlbetrag, eine Unterschreitung der angerechneten Bestandteile oder ein Satzwechsel im offenen Abschnitt sperren den Vorgang.
4. Eine neue Forderung löst bisherige Anforderungen im offenen Abschnitt ab. Die daraus stammenden Zahlungen bleiben erhalten. Ein gesonderter Teilabschluss beendet die Anrechnung für diesen Abschnitt. Sein eigener Rest gehört zu `separateOpenGross`. Die Summe aus diesem Rest und der aktuellen Forderung ist bei Ausgabe `openGross`. Spätere Eingänge werden in `balance` fortgeschrieben. Ein Beispiel mit konkreten [Beträgen und Buchungsfolge](../user/ABSCHLAEGE.md) zeigt den Unterschied.

## Format und Einordnung

Das deutsche Referenzszenario orientiert sich am Leistungsstand nach [§ 632a BGB](https://www.gesetze-im-internet.de/bgb/__632a.html), der gesonderten Vereinbarung einer Teilleistung nach [§ 13 Abs. 1 UStG](https://www.gesetze-im-internet.de/ustg_1980/__13.html) und dem Abzug bereits vereinnahmter Beträge und ihrer Steuer nach [§ 14 Abs. 5 UStG](https://www.gesetze-im-internet.de/ustg_1980/__14.html). Die Anzahlung benennt den geplanten Tag und den Vorauszahlungscharakter entsprechend dem [UStAE, Abschnitt 14.8](https://www.bundesfinanzministerium.de/Content/DE/Downloads/BMF_Schreiben/Steuerarten/Umsatzsteuer/Umsatzsteuer-Anwendungserlass/Umsatzsteuer-Anwendungserlass-aktuell.pdf?__blob=publicationFile&v=43#page=573).

Die UBL-Testausgabe verwendet allgemeine Rechnungstypen, 380 für Anzahlung und Schlussrechnung sowie 326 für Abschlag und Teilrechnung. Der Text benennt die fachliche Art. [Vorbelege](https://docs.peppol.eu/poacc/billing/3.0/syntax/ubl-invoice/cac-BillingReference/) enthalten Nummer und Datum. Der [Zahlungsabzug](https://docs.peppol.eu/poacc/billing/3.0/syntax/ubl-invoice/cac-LegalMonetaryTotal/cbc-PrepaidAmount/) berücksichtigt nur den noch anrechenbaren Betrag. Bei der Anzahlung beschreibt der [Zeitraum](https://docs.peppol.eu/poacc/billing/3.0/syntax/ubl-invoice/cac-InvoicePeriod/) den vereinbarten einzelnen Tag. Ein tatsächliches Lieferdatum wird dafür nicht behauptet. PDF und XML vermerken den Leistungsstand, die Referenzen und die Steueranteile.

Der Testumfang ist auf einen [Steuerfall](TAX-RULES-V1.md) je offenem Abschnitt begrenzt. Ohne gesonderten Steuerbetrag wird eine Zahlung vollständig auf das Netto angerechnet. Für die kumulative Leistungszeile gibt es keine getrennte Arbeitskostenzuordnung. Die [speziellen Baurechnungscodes](https://xeinkauf.de/xrechnung/faq) für VOB-Fälle sind kein Bestandteil dieses allgemeinen Profils. Vertragsrechtliche Einordnung, Umsatzsteuerbehandlung und Zulässigkeit des Ausgabeprofils sind fachlich vor einem realen Einsatz zu bestätigen. Zahlungsnachweise in Billing ersetzen keine Bankabstimmung, Finanzbuchung oder Kassenanbindung.
