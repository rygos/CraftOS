# Rechnungen V1

[Bedienung](../user/RECHNUNGEN.md) · [Datenvertrag](../../src/Modules/Billing/Contracts/Billing.cs) · [Routen](../../src/Api/BillingEndpoints.cs) · [Ausstellungsprozess](../../src/Modules/Billing/Infrastructure/InvoiceWorkflow.cs)

## Zugriff und Quellen

`GET /api/v1/tenants/{tenantId}/billing` liefert die zugänglichen Gesellschaften, wirksamen Rechnungsrechte, den aktuellen Geschäftstag und `Europe/Berlin`. Alle folgenden Pfade beginnen mit `/api/v1/tenants/{tenantId}/billing/companies/{companyId}`. Die API verlangt ein Betriebskonto mit aktiver Mitgliedschaft sowie `billing.invoices.read`, `crm.customers.read` und `crm.addresses.read`. Jede Gesellschaftsoperation prüft zusätzlich die konkrete Zuweisung. Der Zugriff auf Aufträge durchläuft die [Vertragsprüfung](CONTRACTS-V1.md) einschließlich der zusätzlichen Quellrechte für übernommene Angebote.

Die Domäne Billing liest die vom Kundenstamm gewählte Rechnungsadresse und gegebenenfalls die zugeordnete Partei mit der Rolle `recipient`. Abweichende Empfänger benötigen ihre eigene Anschrift. Der Kunde und der Empfänger müssen aktiv und als Firmen- oder Privatkunde geführt sein. Der zuletzt vereinbarte Vertragsstand liefert Positionen, Währung und Nettosumme. Offene Nachträge sind ausgeschlossen. Billing liest keine fremden Tabellen. Profil und Versanddaten sind auf die Gesellschaft beschränkt.

| Pfad | Eingabe oder Ergebnis | Zusätzliches Recht |
| --- | --- | --- |
| `GET` | `items`, optionaler Folgezeiger `next` für `?after=`, Regeln und letzte vergebene laufende Nummer. Höchstens 25 Vorgänge je Seite, absteigend nach Vorgangs-ID. | Grundrechte |
| `POST /rules` | `SetInvoiceRule` mit zuletzt vergebener Regelrevision, anfangs 0. Die neue Regel ergänzt den Bestand. | `billing.rules.manage`, mit Zeitraum zusätzlich `billing.tax.publish` |
| `GET /customers/{customerId}/recipient` | Aktuelle Stammdaten, letzte Prüfung und Übereinstimmung. | Grundrechte |
| `POST /customers/{customerId}/recipient` | `SetInvoiceRecipient` mit Prüfstand, Stammdatenrevisionen, Empfänger-ID, ausgewählter Adress-ID, Ziel, Beleg des Abgleichs und Bestätigung. | `billing.recipients.verify` |
| `GET /customers/{customerId}/orders/{orderId}` | Vertrag einschließlich Positionen und Mengen, Empfängerprüfung und gegebenenfalls vorhandene `fileId`. | Vertragsleserechte |
| `POST /files` | `NewInvoice` mit `requestId` und `draft`. Liefert den neuen oder bei identischer Wiederholung vorhandenen Vorgang. | `billing.invoices.edit`, für Pläne auch `billing.plans.manage` |
| `GET /files/{id}` | Bearbeitungsstand, Verlauf, Freigabe, nächster Termin und ausgestellte Belege mit Zustellnachweis. | Grundrechte |
| `POST /files/{id}` | `InvoiceAction` mit `revision`, `digest`, `action` und ausdrücklicher Bestätigung. | Siehe Zustandswechsel |
| `POST /files/{id}/run` | `InvoiceTrigger` mit aktueller Revision, Prüfwert und Bestätigung. Verarbeitet fällige Termine eines aktiven Plans. | `billing.plans.run`, `billing.invoices.issue` |
| `GET /invoices/{invoiceId}/original` | Ursprüngliche Datei mit der ausgestellten Rechnungsnummer, auch bei einer später geänderten Regel. | Grundrechte |
| `POST /invoices/{invoiceId}/dispatch` | `DispatchInvoice` mit dem SHA-256-Wert des Originals und Bestätigung. | `billing.invoices.send` |
| `GET /invoices/{invoiceId}/receipt` | Im lokalen Empfangspostfach archivierte Kopie. Ohne Empfang liegt keine Datei vor. | Grundrechte |

Eine automatische Zustellregel setzt beim Ausstellen ebenfalls das Versandrecht voraus. Alle Schreibbefehle akzeptieren maximal 32 KiB JSON. Unbekannte Eigenschaften, manipulierte Betragsfelder und ungültige Bestätigungen werden abgewiesen. Bei 400 Eingaben oder Pflichtangaben prüfen, bei 403 Rechte und Funktionstrennung, bei 404 die Ressource und bei 409 den aktuellen Stand. Nach einer unterbrochenen Antwort zuerst erneut lesen.

Die [Erweiterung für Abrechnungsreihen](PROGRESS-BILLING-V1.md) beschreibt `progress`, die Folgefassung nach einem ausgestellten Beleg, das zusätzliche Recht und `POST /files/{id}/payments`. Für Einzelrechnung und Abrechnungsplan bleibt die folgende Abfolge erhalten.

## Zustandswechsel

| Aktion | Voraussetzungen und Ergebnis | Zusätzliches Recht |
| --- | --- | --- |
| `edit` | Die neue `draft`-Grundlage bleibt beim selben Auftrag. Aus jedem änderbaren Stand wird ein neuer Entwurf ohne alte Freigabe. Ein aktiver Plan muss zunächst pausieren. | `billing.invoices.edit`, bei Plänen auch `billing.plans.manage` |
| `submit` | Entwurf mit übereinstimmenden Quellen einreichen. | Wie bei Bearbeitung |
| `approve`, `reject` | Nur eingereichte Fassung und nur mit Vermerk. Ersteller und einreichende Person sind von der Entscheidung ausgeschlossen. | `billing.invoices.approve` |
| `issue` | Eine unabhängige Freigabe ist bei Plänen und freigabepflichtigen Regeln erforderlich. Die freigebende Person darf nicht ausstellen. Eine einzelne Leistung darf frühestens am Leistungsdatum ausgestellt werden. Bei einem Plan bedeutet die Aktion Aktivierung. | `billing.invoices.issue`, bei Aktivierung auch `billing.plans.manage` |
| `pause`, `resume` | Wechsel zwischen aktiv und pausiert mit Begründung. Wiederaufnahme prüft Vertrag und Empfänger erneut. | `billing.plans.manage` |

Ein Vorgang hält die vorbereitende Person, die Entwurfsrevision, die vereinbarten Leistungen, die geprüfte Adresse, die Ausgaberegel, Termin, Hinweise und Beträge unter einem Prüfwert zusammen. Die Freigabe benennt zusätzlich die eingereichte Revision, Konto, Zeitpunkt und Vermerk. Eine Überarbeitung mit gleichen Beträgen erzeugt ebenfalls einen neuen Prüfwert. Das Einstellen einer neuen Empfängerfassung oder einer nun einschlägigen Regel kann eine erneute Bearbeitung erfordern.

## Beträge, Fälligkeit und Original

Der Client sendet im Entwurf die Referenzen auf Auftrag und Fassung, Empfängerprüfung, Regel, Leistungstag, Betreff, ggf. den auftragsspezifischen Bestellbezug, Grundstückshinweis und Planparameter. Nettowerte stammen vom Server. Ohne manuelle Zuordnung gilt für die inländischen EUR-Positionen der Standardsatz der Gesellschaft von 700 oder 1900 Basispunkten. Für befristete Regeln, Mischsätze, Befreiungen, Steuerschuld des Empfängers und Arbeitskosten siehe [Steuerprüfung V1](TAX-RULES-V1.md). Die Nettosumme muss der Summe der vereinbarten Zeilen entsprechen. Erst auf der Summe je Satz wird die Steuer auf zwei Dezimalstellen gerundet, bei halben Cent aufwärts. Die [Regelimplementierung](../../src/Modules/Billing/Application/InvoiceRules.cs) ordnet bekannte Einheiten den UBL-Codes zu. Eine unbekannte Einheit sperrt die Übernahme.

Die laufende Nummer steigt über Jahresgrenzen weiter. Beispiel für die erste Nummer im Beispielbetrieb ist `RE-2026-000001`. Alle Schreibvorgänge derselben Kombination von Mandant und Gesellschaft verwenden eine [Transaktionssperre](https://www.postgresql.org/docs/18/functions-admin.html#FUNCTIONS-ADVISORY-LOCKS) und lesen unter [Read Committed](https://www.postgresql.org/docs/18/transaction-iso.html) nach der Sperre erneut. Die Datenbank erzwingt eindeutige Folgenummern und Belegnummern. Für eine Einzelrechnung sind Auftrag und für einen Plan Auftrag plus Leistungstag eindeutig. Nummer, Ausstellungsgrundlage, Datei und SHA-256-Wert entstehen gemeinsam. Ein identischer erneuter Ausstellungsaufruf auf der letzten Ausgangsrevision durch dasselbe Konto gibt den gespeicherten Stand zurück.

`months` ist 0 für eine Einzelrechnung oder 1, 3, 6 bzw. 12 für den Plan. Das optionale Ende ist einschließlich. Jeder Termin wird vom ursprünglichen Kalendertag aus berechnet, unabhängig von kurzen Monaten. Der Auslöser verwendet ausschließlich die Serveruhr. Ein Lauf erzeugt höchstens zwölf fällige Belege, je Termin mit der für diesen Leistungstag wirksamen Regel. Der Anlass bleibt die genehmigte Planfassung. Jede Ausgabe speichert die tatsächlich angewandte Regel. Eine geänderte Empfängerprüfung oder ein neuer Vertragsstand sperrt den Lauf bis zur Überarbeitung. Der Aufruf startet im Betrieb mit einem ausdrücklich berechtigten Konto. Ein externer Zeitgeber ist nicht Bestandteil dieses Pakets.

## Testzustellung und Grenzen

Die Standardausgabe verwendet `test-pdf` für Privatpersonen, `test-ubl` für Firmen und `test-bund` für die ausgewählte Bundesstelle. Das Testpostfach liegt in derselben lokalen Datenbank. Die Zustellung läuft nach dem Ausstellungscommit. Ein Fehlschlag lässt das Original abrufbar. Die Datei eines bestätigten Belegs wird nicht erneut versendet. Es gibt keinen Netzwerkadapter zu einem Kunden, einer Bundesplattform oder Peppol.

Eine frische Empfängerabfrage und die im Abrechnungsbereich gesicherte Version müssen vor dem Kopieren übereinstimmen. Das Journal erfasst Vorgangsbezug, Versuch, Status, Konto und Zeitpunkt. Ziel und Kopie stehen im separaten, pro Rechnung eindeutigen Empfangsnachweis. `unavailable` bedeutet kein Empfang, `receipt_pending` eine bereits gespeicherte Kopie ohne Bestätigung, `received` bestätigten Empfang und `route_changed` eine unzulässige Abweichung. Bei verlorenem Empfangssignal wird die Bestätigung aus der ersten Kopie rekonstruiert. Downloads prüfen den Dateiinhalt erneut. Die Auslieferung erzwingt Download, Cache-Sperre, deaktivierte Typinterpretation und Sandbox.

Die Referenzfälle orientieren sich an [§ 14 UStG](https://www.gesetze-im-internet.de/ustg_1980/__14.html), [§ 12 UStG](https://www.gesetze-im-internet.de/ustg_1980/__12.html) und dem bedingten Aufbewahrungshinweis nach [§ 14b UStG](https://www.gesetze-im-internet.de/ustg_1980/__14b.html). Für den Bundesfall sind [§ 5 ERechV](https://www.gesetze-im-internet.de/erechv/__5.html), die [Leitweg-ID-Spezifikation](https://xeinkauf.de/app/uploads/2022/11/Leitweg-ID-Formatspezifikation-v2-0-2-1.pdf#page=8) und das [XRechnung-Prüfpaket](https://xeinkauf.de/xrechnung/versionen-und-bundles/) die technischen Bezugspunkte. Die deutsche IBAN wird in [deutscher Länge](https://www.bundesbank.de/de/aufgaben/unbarer-zahlungsverkehr/serviceangebot/iban-regeln) und mit Modulo 97 geprüft. Eine gültige Prüfziffer belegt weder Kontoinhaberschaft noch die tatsächliche Zuweisung einer Kennung.

Steuerliche Einordnung, Zustellpflicht, Ausnahmen und zuständiges Empfängerportal bleiben extern zu prüfen. Die Proben belegen keine allgemeine rechtliche oder steuerliche Konformität, keine Anerkennung durch eine Behörde und keine Produktionsfreigabe. Die [E-Rechnungsschnittstelle](ELECTRONIC-INVOICES-V1.md) ergänzt XRechnung, eine zusätzliche ZUGFeRD-Ausfertigung, den Eingang und den geprüften Bestellbezug. [Storno und Korrektur](CORRECTIONS-V1.md) ergänzen die Einzelrechnung um referenzierte Gegenbelege und Neuabrechnungen. Der Zahlungsausgleich erfolgt getrennt.

[Zahlungskonto V1](PAYMENTS-V1.md) ergänzt optionale Konditionen, Restbeträge, bestätigte Zahlungseingänge und Mahnstufen für Einzelrechnungen. Bei einem offenen Zahlungsauftrag oder einem bereits verbuchten Eingang ist die Stornovorbereitung gesperrt. Die Belegsumme bleibt von der Zahlung getrennt.

## Kalkulierte Pauschalen

Die aus dem Angebot übernommene interne Einheit `PAU` wird wie andere Pauschalen als `LS` ausgegeben. Der [durchgängige Abgleich](../testing/P03-ACCEPTANCE.md) vergleicht dieselben Positionen im angenommenen Angebot, Auftrag, Vertrag und strukturierten Rechnungsoriginal.
