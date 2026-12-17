# Zahlungsstand einer Ausgangsrechnung · API v1

[Issue #113](https://github.com/rygos/CraftOS/issues/113) · [Bedienung](../user/ZAHLUNGEN.md) · [Abnahme](../testing/P03-14-ACCEPTANCE.md) · [Ausgangsbelege](BILLING-V1.md)

## Bezug und Zugriff

Unter `/api/v1/tenants/{tenantId}/billing/companies/{companyId}/invoices/{invoiceId}/account` bezieht sich eine Forderung auf genau eine ausgestellte Einzel- oder Ersatzrechnung. Es gelten die Leserechte für die Gesellschaft, Rechnungen, Kunden und Adressen. Die Zuordnung zum Mandanten und zur Gesellschaft wird vor jedem Zugriff geprüft. Alle hier beschriebenen Vorgänge verwenden die vorhandene Größenbegrenzung von 32 KiB.

| Methode und Pfad relativ zum Konto | Wirkung | Zusätzliches Recht |
| --- | --- | --- |
| GET | Zahlungsstand, Raten, Historie, Stichtag, laufende Anfrage und nächste Mahnstufe | Leserechte |
| GET `/qr` | Aktuelle Anweisung einschließlich PNG in Base64 oder Diagnose | Leserechte |
| POST mit `terms` | Vereinbarung protokollieren | `billing.payments.manage` |
| POST mit `collect` | Bestätigten Kontoauszug zuordnen | `billing.payments.record` |
| POST mit `schedule`, `hold`, `release` | Fristen festlegen oder ändern, sperren oder freigeben | `billing.reminders.manage` |
| POST mit `remind` | Nächste fällige Stufe einmal im Testpostfach ablegen | `billing.reminders.send` |
| POST mit `connect` | Anfrage beim Online- oder Kassentestadapter | `billing.payments.connect` und `billing.payments.record` |
| POST mit `simulate` | Lokalen Testtag einer Rechnung vorziehen | `billing.payments.simulate` |
| POST `/test-reply` | Signierte Rückmeldung zu einer offenen Testtransaktion erzeugen | `billing.payments.simulate` |
| POST `/confirm` | Rückmeldung prüfen und verarbeiten | `billing.payments.connect` und `billing.payments.record` |

Die Liste liefert je aktiver Einzelrechnung `payment` mit Status, offenem Rest, nächster Fälligkeit, Sperre, laufender Zahlung und `reminderDue`. Die Vorgangsakte liefert zusätzlich den vollständigen Stand in `account`. Der Betrag auf dem Original ändert sich nie. Bei `cancelled` ist der Rest null Euro. Der Zustand `correction` blockiert neue Zahlungsvorgänge bis zur Entscheidung. Sobald eine Zahlung verbucht oder angefragt wurde, lehnt Billing einen Stornoentwurf ab. Eine abgelehnte Zahlungsanfrage gibt den Beleg wieder frei.

## Bestätigter Befehl

POST am Konto erwartet `requestId` (neue UUID), `revision`, `digest` aus GET, `action` und `confirmed: true`. Jede Änderung an Vereinbarung, Fristen, Sperre oder Testtag erfordert zusätzlich `reason` mit 1–300 Zeichen. Serverzeit, Identität, Kundenbezug, Konto und Gesellschaft kommen vom Server. Unbekannte oder nicht zur Aktion passende Felder werden abgewiesen.

Beispiel für einen Zahlungseingang. Prüfwert, Fassung und Kennung vor dem Senden ersetzen.

```json
{
  "requestId": "242d881d-b9ef-44c9-864a-a1f82537efd1",
  "revision": 0,
  "digest": "Prüfwert aus GET",
  "action": "collect",
  "confirmed": true,
  "amount": "510.15",
  "reference": "BANK-7302-1",
  "paidOn": "2026-12-17"
}
```

- `amount` ist ein positiver EUR-Dezimalstring mit höchstens zwei Nachkommastellen. Der Tag liegt zwischen Ausstellung und aktuellem Stichtag einschließlich. Die Referenz beginnt mit Buchstabe oder Ziffer, erlaubt zusätzlich Punkt, Schrägstrich, Unterstrich und Bindestrich, maximal 80 ASCII-Zeichen. Die normalisierte Referenz ist je Gesellschaft über beide Zahlungsjournale hinweg eindeutig. Zahlungen werden der ältesten offenen Rate zuerst zugeordnet.
- Ein Gesellschaftsschloss serialisiert Schreibzugriffe vor dem erneuten Lesen. Die Fassung und der SHA-256-Prüfwert binden Beleg, letzte Vorgangsentscheidung, Tag und Kontoverlauf. Dieselbe Befehlskennung bei identischer Eingabe und Identität legt keinen zweiten Eintrag an. Abweichende Wiederholungen und überholte Stände ergeben 409. Ungültige Eingaben ergeben 400, fehlende Rechte 403 und unbekannte Belegkennungen 404.
- Das Journal `billing.payment_activity` erlaubt der Laufzeit nur Lesen und Anfügen im aktuellen Akteurs-, Mandanten-, Gesellschafts- und Operationskontext. Die Revision steigt je Beleg. Fremdschlüssel binden Beleg und Zahlungsanfrage. Eindeutige Indizes begrenzen Befehle, Transaktionsreferenzen und Endergebnisse.

## Vereinbarungen und Belegformate

`InvoiceDraft.plan` darf bei einer Einzelrechnung mit `billing.payments.manage` gesetzt werden. Bestehende Entwürfe mit Konditionen erfordern dieses Recht auch zum Bearbeiten. Fehlende Angaben behalten das Zahlungsziel der Gesellschaft. Nach der Ausstellung bucht `terms` eine eigene Vereinbarung mit unverändertem Original, solange weder Zahlung noch Erinnerung vorliegt. Der Modus `standard` hebt eine abweichende Vereinbarung auf.

- `{"mode":"discount","discountDays":10,"discountBasisPoints":200}` gewährt 2 % des Bruttozahlbetrags bis zehn Kalendertage ab Ausstellung. Erlaubt sind 1–9.999 Basispunkte und eine positive Frist bis zum Zahlungsziel. Die einmalige Bruttoreduktion wird auf zwei Dezimalstellen kaufmännisch gerundet. Nur der erste Eingang über den exakten reduzierten Betrag mit fristgerechtem Zahlungstag nutzt den Abzug. Spätere, geringere oder aufgeteilte Zahlungen lösen keinen automatischen Abzug aus.
- `{"mode":"instalments","instalments":[{"days":7,"amount":"400.00"},{"days":21,"amount":"400.00"},{"days":42,"amount":"637.52"}]}` erfordert 2–24 positive Raten, streng aufsteigende Fristen bis 730 Tage und die vollständige Rechnungssumme. Das Dashboard verteilt ganze Cent und addiert den Rest zur letzten Rate. Der Server prüft jede Rate. Der letzte Termin ist die Endfälligkeit im Original, der erste offene Termin bestimmt den Kontostand.
- UBL verwendet `PaymentTerms/Note`, CII `SpecifiedTradePaymentTerms/Description`. Die Skontozeile folgt [DE-R-018](https://docs.peppol.eu/poacc/billing/3.0/2026-Q4/rules/ubl-peppol/DE-R-018/) mit abschließendem LF. Die Leser erlauben diesen Zeilenabschluss gezielt für die Skontoangabe und vergleichen den Text ohne Abschluss. Eine Ratenvereinbarung nennt jeden Termin und Betrag. Ein eingelesener Konditionentext ist reine Anzeige und erzeugt keine Überweisung. Ein tatsächlicher Skontoabzug erfordert eine getrennte steuerliche Prüfung, siehe [§ 17 UStG](https://www.gesetze-im-internet.de/ustg_1980/__17.html).

## Mahnstufen

`schedule` enthält `{"reminderAfter":2,"firstAfter":5,"secondAfter":8}`. Alle Abstände zählen ab dem ältesten noch offenen Fälligkeitstag, ganzzahlig aufsteigend von 1 bis 365. Eine Stufe kann frühestens am Tag nach der letzten Zustellung für diese Fälligkeit folgen. Die offene Summe umfasst alle Raten, deren Termin vor dem Stichtag liegt. Der Ausgleich einer Rate verschiebt die Bezugsfälligkeit zur nächsten offenen Rate. Eine Sperre bleibt bis `release` bestehen.

`remind` liest den aktuellen CRM-Empfänger und prüft beim Schreiben erneut die Gesellschaft, die bestätigte Route, den Restbetrag, die Fälligkeit, offene Anfragen und die Sperre. Geänderte Zuordnungen oder eine zwischenzeitliche Zahlung verhindern die alte Aktion. Prüfung und Ablage erzeugen einen gemeinsamen Journaleintrag mit Betreff, Nachricht, Kanal, Ziel, Stufe, Betrag, Empfangskennung und Prüfwert. Das lokale Postfach ist über den Kontoverlauf einsehbar. Es gibt keinen externen Versand und keinen automatischen Lauf. `simulate` setzt ausschließlich im lokalen Testbetrieb `testDate` vorwärts, höchstens bis 1.095 Tage nach Ausstellung.

Diese Kalendertage sind Testparameter. Gesetzliche Verschiebungen, Eintritt des Verzugs, Zinsen und Kosten sind gesondert zu prüfen, siehe [§ 193 BGB](https://www.gesetze-im-internet.de/bgb/__193.html), [§ 286 BGB](https://www.gesetze-im-internet.de/bgb/__286.html) und [§ 288 BGB](https://www.gesetze-im-internet.de/bgb/__288.html).

## Überweisungs-QR

Das eingeschränkte Profil nach [EPC069-12 v3.1](https://www.europeanpaymentscouncil.eu/sites/default/files/kb/file/2024-03/EPC069-12%20v3.1%20Quick%20Response%20Code%20-%20Guidelines%20to%20Enable%20the%20Data%20Capture%20for%20the%20Initiation%20of%20an%20SCT.pdf) verwendet Version 002, SCT, UTF-8 mit expliziter Zeichencodierung, Fehlerkorrektur M, QR-Version höchstens 13 und konservativ höchstens 330 Nutzbytes. LF trennt die Datenfelder. Für das deutsche SEPA-Testkonto bleibt das BIC-Feld leer. Empfänger und [geprüfte deutsche IBAN](https://www.bundesbank.de/de/aufgaben/unbarer-zahlungsverkehr/serviceangebot/iban-regeln) stammen aus der freigegebenen, historisierten Gesellschaftsregel des Originals. Der unstrukturierte Verwendungszweck ist die Rechnungsnummer. Betrag zwischen 0,01 und 999.999.999,99 EUR, ohne Gruppierung, mit Dezimalpunkt. Vorrang haben ein noch verfügbarer Skontobetrag, anschließend die überfällige Summe und sonst die nächste offene Rate.

Bei ungültiger IBAN, Betrag oder Feldlänge liefert der Server `error` mit `iban`, `amount` oder `fields` und kein Bild. Bezahlte oder gesperrte Zahlungsvorgänge liefern 409. Weder der Browser noch ein Kontobefehl kann ein anderes Zahlungskonto vorgeben. Die Darstellung ist eine Eingabehilfe, keine Anweisung an eine Bank.

## Testadapter

`connect` enthält `channel` gleich `online` oder `till` sowie den exakten `amount` aus `claim.payNow`. Solange eine Anfrage offen ist, sind weitere Zahlungen, Vereinbarungs- und Terminänderungen, Mahnungen und Stornos gesperrt. Die Mahnsperre bleibt bedienbar. `/test-reply` benötigt die entsprechende `intentId`, `confirmed: true` und `status` gleich `pending`, `declined` oder `confirmed`.

Die unveränderte Antwort geht an `/confirm`. Zwei getrennte prozesslokale Schlüssel authentifizieren die Testdaten mit HMAC-SHA-256 über die versionierte Nachricht einschließlich Mandant, Gesellschaft und Beleg. Die Prüfung umfasst außerdem Kanal, Rechnungsnummer, Betrag, EUR, Stichtag und aktive Anfrage. Die Integrität wird vor der Gutschrift geprüft. Eine identische Wiederholung liefert den aktuellen Stand. Ausstehende und abgelehnte Meldungen ändern die Forderung nicht. Bei Neustart eine frische Meldung für dieselbe offene Anfrage anfordern. Im Journal bleiben Referenz, Kontobezug, Datum, Ergebnis und Prüfwert, keine Signatur oder Kartendaten.

Die Adapter und das Testdatum setzen Development mit lokalen Testkonten voraus. Keine Zahlungsabwicklung, Kassenführung, TSE, Rückzahlung, Bankabstimmung oder produktive Anbindung. Die Finanzbuchhaltung und die rechtliche Freigabe bleiben getrennt.
