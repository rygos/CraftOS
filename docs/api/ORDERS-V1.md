# Aufträge V1 · Übernahme, Nummernkreise und Bestätigungen

[Bedienung](../user/ANGEBOTE.md#aus-einer-annahme-einen-auftrag-anlegen) · [HTTP-Vertrag](../../src/Modules/Projects/Contracts/OrderConversion.cs) · [Prüfung](../testing/P03-05-ACCEPTANCE.md)

## Vom Angebot zum Auftrag

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}/projects`. Anmeldungen, Mitgliedschaft, Leserechte und Gesellschaft werden für jeden Aufruf erneut geprüft. Die Endpunkte verwenden das persönliche Konto im Betrieb. Eine Portalannahme erteilt keine Mitgliedschaft.

| Methode und Pfad | Wirkung |
| --- | --- |
| `GET /orders/from-quote/{quoteId}?companyId=…&revision=…` | Liest die vereinbarten Leistungen. Vor der Übernahme sind `order` und `convertedBy` leer. `canCreate` setzt Bearbeitungsrecht und einen verfügbaren Vergabeweg voraus. Bei ausgeschöpfter automatischer Folge erhält die bearbeitende Person zusätzlich `numberExhausted = true`. |
| `POST /orders/from-quote/{quoteId}` | Erwartet `companyId`, die positive Angebotsrevision `revision` und die `acceptanceId` aus der Vorschau. Die Oberfläche sendet zudem die separate `seriesRevision`. Bei `numberMode = manual` ist `number` zwingend, sonst entfällt das Feld. Maximal 2048 Byte. Prüft den aktiven Kunden und speichert Eingang und Verknüpfung gemeinsam. |
| `GET /customers/{customerId}/orders/{orderId}/basis` | Ruft den verknüpften Stand zu einem Auftrag der [Kundenhistorie](ACTIVITIES-V1.md) ab. Ein Auftrag ohne Angebotsbezug hat keine solche Grundlage. |

Die Antwort enthält `terms`, `order`, `convertedBy` und `canCreate`. Die Vorschau vor der Übernahme ergänzt `numberMode` und `seriesRevision` für die aktuelle Gesellschaft. Der Auftragskopf führt Nummer, Gesellschaft, Kunden-ID, Titel der gewählten Sprachfassung, Zeitpunkt und Auftrags-ID. Das anlegende Konto steht in `convertedBy`. Ein gelesener Auftrag mit sichtbarem Angebotsbezug hat `fromQuote: true`.

| Teil der Auftragsgrundlage | Herkunft |
| --- | --- |
| Mandant, Gesellschaft, Kunde und Anschriften | Kunden-ID, damalige Kundennummer, Name, Kundenstand und alle damals ausgewählten Anschriften aus der genauen Angebotsrevision. Aktuelle CRM-Daten dienen der Zugriffs- und Bestandsprüfung. |
| Angebotsinhalt | Titel, Absender, Empfänger, Einleitung, Sprache, Ausstellungsdatum und Frist der freigegebenen Sprachfassung. |
| Leistungsumfang | Genau eine Variante. `items` enthält die ausgewählten Positionen in Angebotsreihenfolge mit Kennung, Art, Gruppe, Menge, Einheit, Einzelpreis, Positionssumme und ggf. Paket. `packages` sind bereits in `net` enthalten. Beträge sind Dezimalstrings mit Punkt und Nettosummen in der Angebotswährung. |
| Verbindlicher Stand | Angebots-ID, Revision, Freigabe-ID, Annahme-ID, Annahmezeitpunkt, Varianten-ID und SHA-256 der veröffentlichten Kopie. Zeitangaben in UTC. |

Das Modul Sales führt [Angebotsrevision und Kundenentscheidung](QUOTES-V1.md#freigabe-und-annahme). Vor der Übernahme und beim erneuten Lesen vergleicht es den geschützten Nachweis, die Veröffentlichung und die Positionen der Fassung. Der fachliche [Lesevertrag](../../src/Modules/Sales/Contracts/AcceptedOffer.cs) gibt weder Unterschrift noch interne Kosten und Änderungsgründe weiter. Projects führt `projects.customer_order` und speichert die maßgeblichen Referenzen, Prüfsumme, Betrag, Währung und Nummernfolge in `projects.order_origin`. Die vollständige Grundlage wird über den Vertrag gelesen. Damit bleibt sie an dieselben Feldrechte gebunden. Falls die Quelle nicht geprüft werden kann, erscheint keine Ersatzfassung.

## Rechte und Wiederholung

Vorausgesetzt sind `crm.customers.read`, `crm.addresses.read`, `documents.templates.read`, `sales.quotes.read` und `projects.orders.read`. Für POST ist zusätzlich `projects.orders.edit` nötig. Der separate Annahmenachweis benötigt weiterhin `sales.quotes.proof`. Eine Zuordnung im Kundenportal oder die Freigabe einer Vorgangsbezeichnung gewährt keinen Zugriff auf die internen Auftragsdaten.

Die standardmäßige Nummernfolge beginnt je Mandant und Gesellschaft mit `AU-000001`. Reservierte manuelle Nummern werden übersprungen. Für beide Anlagewege wird die Nummernvergabe je Gesellschaft mit einer [transaktionsgebundenen Sperre](https://www.postgresql.org/docs/18/functions-admin.html#FUNCTIONS-ADVISORY-LOCKS) koordiniert. Der Abruf nach dem Warten verwendet [Read Committed](https://www.postgresql.org/docs/18/transaction-iso.html#XACT-READ-COMMITTED). Eindeutige Indizes sichern Auftragsnummer, verknüpfte Fassung, Annahme und Nummernfolge ab. Ein Fremdschlüssel bindet die Herkunft an Auftrag, Kunde, Gesellschaft und Mandant.

Bei unklarer Antwort mit denselben Angaben einschließlich der eingegebenen Nummer wiederholen oder die Vorschau aufrufen. Erfolgreiche Erstanlage und Wiederholung antworten mit 200 und demselben Original einschließlich Konto und Zeitpunkt. 400 steht für fehlerhafte Eingaben, 403 für unzureichende Rechte, 404 für unbekannte oder nicht zugängliche Quellen. Ein abweichender Annahmebezug oder eine Fassung ohne Annahme ergibt 409. Bei einem Konflikt die Vorschau neu laden. Weder Projektanlage noch Versand oder Rechnung werden ausgelöst.

## Nummernkreise und direkte Aufträge

[Vertrag](../../src/Modules/Projects/Contracts/OrderDocuments.cs) · [Bedienung](../user/PROJEKTE.md#aufträge-bestätigen) · [Prüfung](../testing/P03-06-ACCEPTANCE.md)

Die Einstellungen gelten jeweils für eine Gesellschaft in einem Mandanten. Es gelten die bisherigen Rechte `crm.customers.read` und `projects.orders.read`. Änderungen und ihre Vorschau erfordern zusätzlich `projects.orders.configure` und die aktive, lizenzierte Unternehmenskonfiguration M36. Nur Konfigurationsberechtigte sehen Änderungsgrund und Konto. Für die Anlage gilt weiterhin `projects.orders.edit`.

| Aufruf unter `/companies/{companyId}/order-series` | Verhalten |
| --- | --- |
| `GET` | Liefert `revision`, `mode`, `pattern`, `digits`, `first`, `next`, `example`, `licensed` und `canChange`. Vor der ersten Konfiguration gilt `standard` mit Revision 0. Bisherige eigene Formate bleiben automatisch. Im manuellen Modus nennt `next` die Untergrenze beim Wiedereinschalten, `example` ist leer. |
| `POST /preview` | Erwartet `revision`, `mode` (`automatic` oder `manual`), `pattern`, `digits` (1–12), `first` (1–999999999999) und `reason` (1–240 Zeichen). Liefert `minimum`, `next`, `example`, `canApply` und `digest`. Ein zu niedriger Wert wird sichtbar, ohne den Zähler anzuheben. |
| `PUT` | Sendet nach Prüfung dieselben Angaben mit `confirmed: true` und dem zurückgegebenen `digest` als `preview`. Der Server berechnet die Vorschau unter derselben Vergabesperre erneut. Ein zwischenzeitlicher Auftrag, eine andere Revision, geänderte Angaben oder ein anderes Konto führen zu 409. Bei Erfolg entsteht genau eine neue Revision. |

Nur bis zur ersten expliziten Moduswahl bleibt die bisherige automatische Konfiguration ohne Modus und Vorschaufelder kompatibel. Auch dieser Weg prüft Berechtigung, Grund, Revision und Untergrenze. Nach einer expliziten Wahl kann ein älterer Client den Modus nicht zurücksetzen.

Das Muster hat bis zu 40 Zeichen. Es enthält genau einmal `{NR}`, optional einmal `{JJJJ}` oder `{JJ}` und einmal `{MM}` für das UTC-Datum. Die Ausgabe beginnt alphanumerisch, verwendet A–Z, 0–9, Punkt, Bindestrich und Unterstrich und umfasst auch mit zwölfstelliger Nummer höchstens 32 Zeichen. Die Mindeststellen füllen links mit Nullen auf. `BW-{JJJJ}-{NR}`, vier Stellen und 75 ergeben im Jahr 2027 `BW-2027-0075`. Eine Vorschau reserviert keine Nummer. Wechsel von Jahr und Format setzen die Folge nicht zurück. Ist für eine konfigurierte Gesellschaft M36 inaktiv, ist die weitere Vergabe gesperrt. Die bisherigen Aufträge bleiben lesbar.

Bei `POST /customers/{customerId}/orders` immer `companyId` und `title` übergeben. Die optionale `seriesRevision` schützt eine neue Anlage gegen zwischenzeitliche Änderungen. Ein bereits abgeschlossener Vorgang bleibt mit seinen ursprünglichen Daten wiederholbar.

- **Automatisch** erfordert eine neue UUID in `requestId` und keine explizite Nummer. Pro Konto und Gesellschaft dieselbe ID nur für denselben Vorgang verwenden. Ein anderer Titel oder Kunde zur selben ID ergibt 409.
- **Manuell** erfordert `number` ohne `requestId`. Die Eingabe wird außen gekürzt und in Großbuchstaben umgewandelt. Das erlaubte Alphabet und die Maximallänge entsprechen der automatischen Ausgabe. Eine direkte Wiederholung mit demselben Konto, Kunden, Titel und derselben Nummer liefert den ursprünglichen Auftrag. Die Nummer einer Angebotsübernahme kann nicht als direkte Wiederholung dienen.
- **Standard** erlaubt bei direkter Anlage beide Formen und überspringt bereits belegte Nummern. Angebotsübernahmen erfolgen bis zur ersten Moduswahl automatisch.

Die automatische Folge berücksichtigt frühere Einträge in `order_origin`, die Zuteilungen in `number_assignment` und den zuletzt bestätigten Start. Beim Wechsel prüft die Vorschau zusätzlich sämtliche Auftragsnummern der Gesellschaft, die dem bisherigen oder dem neuen Muster einschließlich Mindeststellen und gültiger Datumsfelder entsprechen. Die höchste passende Zahl erhöht die Untergrenze. Andere Bezeichnungen bleiben für die exakte Nummer gesperrt. Es gibt keinen eigenen Dateiimport für Aufträge. Manuell übernommene Nummern erzeugen keine fiktive automatische Folge. Die Zuteilung hält nach expliziter Konfiguration auch für manuelle Eingaben die Serienrevision fest, wobei `sequence` leer bleibt.

Bei ausgeschöpfter Folge bleibt `GET` mit `next = 1000000000000` und leerem Beispiel lesbar. Nur bei tatsächlich ausgeschöpfter Folge kann dieser Wert als `first` für den Wechsel zu `manual` bestätigt werden. Keine automatische Vergabe verwendet ihn. Neue automatische Versuche und ein Rücksetzen der Folge liefern 409.

## Bestätigung und Bereitstellung

- `GET /customers/{customerId}/orders/{orderId}/confirmation` liefert `letter`, SHA-256 als `digest`, Ausstellungszeitpunkt und Konto sowie Hinweise zur Ausgabe. Erforderlich sind Kunden-, Adress- und Auftragsleserecht, bei Angebotsbezug zusätzlich die Rechte für die Auftragsgrundlage. Vor der Ausstellung bleibt `issuedAt` leer.
- `POST` an dieselbe Adresse mit genau diesem `digest` verlangt `projects.orders.confirm`. Ein abweichender Stand ergibt 409. Die Wiederholung derselben Ausstellung liefert den ersten Stand. Absender, Empfänger, Nummer, Titel, Auftragszeitpunkt und bei Angebotsbezug die angenommene Sprachfassung, Variante, Positionen und Nettobeträge werden festgehalten. Bei direkter Anlage sind Empfänger und gegebenenfalls die gewählte Rechnungsanschrift aus dem CRM enthalten, Preise bleiben offen.
- `GET …/confirmation/pdf` rendert die gespeicherten Angaben mit dem ursprünglichen Ausstellungszeitpunkt. Vorher ist kein Download möglich. Das Schreiben ist keine Rechnung.
- Für eine Zustellung muss der Empfänger bereits eine aktive [Vorgangsfreigabe](ACTIVITIES-V1.md) haben. `POST /api/v1/tenants/{tenantId}/portal/customers/{customerId}/orders/{orderId}/grants/{grantId}/confirmation` verlangt zusätzlich `projects.orders.send` und `portal.cases.share`. Den Kontobezug mit `userId`, den ausgestellten Inhalt mit `digest` und die Prüfung mit `confirmed: true` bestätigen. Die Zuweisung an das eigene Konto ist gesperrt. Die Portalkopie ist pro Freigabe eindeutig. Der erneute Aufruf liefert denselben Zeitpunkt in `confirmationSentAt`.
- Nur das berechtigte Portalprofil sieht `confirmation: true` beim eigenen Vorgang und kann über `GET /api/v1/portal/{tenantId}/cases/{grantId}/confirmation/pdf` die Kopie abrufen. Eine spätere neue Freigabe übernimmt keine bisherige Kopie. Die Downloads setzen `Cache-Control: private, no-store`. Es erfolgt kein externer Versand.

## Vereinbarung und Vertragsänderungen

Der [Vertrag am Auftrag](CONTRACTS-V1.md) hat eigene Leserechte. Die erste Fassung eines übernommenen Auftrags verwendet die angenommene Variante. Nachträge erzeugen erst bei Kundenannahme einen neuen Stand. Die Auftragsgrundlage und die ausgestellte Bestätigung bleiben erhalten. Die direkte Erfassung einer Vereinbarung stellt kein neues Schreiben aus.

[Billing](BILLING-V1.md) übernimmt die Leistungen aus dem vereinbarten Vertragsstand und ermittelt den Rechnungsempfänger im Kundenstamm. Der Abrechnungsstand bleibt getrennt von Auftragsbestätigung, Portalnachricht und Sicherheitseinbehalt.
