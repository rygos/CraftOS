# Monatsübergabe · Vertrag v1

[P05-09 · #299](https://github.com/rygos/CraftOS/issues/299) · [Bedienung](../user/MONATSUEBERGABE.md) · [Prüfung](../testing/P05-09-MONATSUEBERGABE.md) · [Monatsfreigabe](MONATSZEITEN-V1.md)

## Berechtigung und Umfang

Die [Endpunkte](../../src/Api/PeriodDeliveryEndpoints.cs) erfordern eine persönliche
Anmeldung. Der Host prüft Mandant, Gesellschaft und aktive Zuordnung zu einer
Niederlassung. Die einreichende Person muss weiterhin mit demselben Konto und
derselben Mitgliedschaft in dieser Gesellschaft und Niederlassung aktiv sein.
Die Prüfung gilt bei jeder Wiederholung. Die persönliche Sitzung wird auch nach
dem Warten auf Sperren und vor den unabhängigen Empfängerabschlüssen
sowie vor dem Quellabschluss erneut geprüft. Die letzte gültige Prüfung
ist der Autorisierungszeitpunkt; sie hält keine Sitzungssperre bis zum
anschließenden eigenständigen Transaktions-Commit. Ein gleichzeitig nach
dieser Prüfung eintretender Sitzungswiderruf und der Commit sind daher
nicht atomar geordnet. Bereits rechtmäßig bestätigte Belege bleiben
unverändert; ein fehlender Quellabschluss ist idempotent wiederholbar.
Davon getrennt wirken die gemeinsamen Sperren für beide Konten bis zum
Transaktionsabschluss. Eine parallele Kontosperre kommt entweder vor
der Zugriffsprüfung oder erst nach dem Empfang zum Zug.
Die Rechte für eigene Zeiten und für die
Monatsentscheidung gewähren keinen Empfang. Keine Standardrolle erhält neue Rechte.

| Empfänger | Berechtigungen |
| --- | --- |
| Lohn | `payroll.periods.receive` |
| Projekt | `projects.periods.receive`, `projects.time.read`, `projects.directory.read`, `projects.orders.read`, `crm.customers.read` und `crm.properties.read` |

Für jede Zuordnung prüft Projects die ursprünglich freigegebene Revision,
Auftrag, Paket, Aufgabe und Einsatzort. Der heutige Projektstand muss den Bezug
weiterhin auflösen. Das Konto benötigt Leserechte am aktuellen Einsatzort.
CRM prüft aktive Kunden und Objekte. Fehlt ein Bezug, wird die gesamte
Projektübergabe dieser Referenz gesperrt. Eine spätere Fertigstellung ändert
die historischen Zeiten nicht.

## HTTP

Basis `/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}/handoffs`.
Für `{target}` sind nur `payroll` und `projects` definiert. Alle Antworten sind
mit `Cache-Control: no-store` geschützt.

| Vorgang | Antwort |
| --- | --- |
| `GET /{target}?after={id}` | Bis zu 20 sichtbare Freigaben als `items`, dazu `next` für die Fortsetzung oder `null`. Ohne `after` beginnt die Liste am Anfang. |
| `POST /{target}/{id}` | Mit genau `{"version":2}` die angegebene Version empfangen. Bei Erfolg liefert `200` immer dieselben Felder `id`, `version`, `receiptId`, `receivedAt`. |

Jeder Eintrag enthält `id`, `month` im Format `YYYY-MM`, `version` und optional
`previousId`. Die Kennung des Vorgängers ist nur sichtbar, wenn das Konto
auch auf diese frühere Freigabe aktuell zugreifen darf. Die interne Versionsfolge
bleibt davon unberührt. `receiptId` und `receivedAt` bezeichnen den Empfang. Bei offener
Versuchsfrist gibt `retryAfter` deren Ende in UTC an. Ein bereits abgebrochener
Versuch bleibt bis zum Fristende reserviert. Alle
drei Felder sind sonst `null`. Die UUID des bestätigten Antrags dient beiden
Empfängern als stabile Nachrichtenkennung. Eine Antwort enthält keine Person,
Rohdaten, Projektposten oder Lohnwerte.

Fehlerhafte Nutzlasten führen zu `400`, fehlende Anmeldung zu `401`, fehlende
Rechte oder Empfängerzuordnung zu `403` und unsichtbare Freigaben zu `404`.
Ein beschädigter Vertragsstand wird einzeln aus der Liste ausgeschlossen.
Das Betriebsereignis 1302 enthält weder die Referenz noch Nutzdaten. Der
direkte Empfang scheitert im Lohneingang mit `409`. Ohne verifizierten
Einsatzort bleibt die Projektfreigabe unsichtbar und liefert `404`.
Den gespeicherten Stand im geschützten
Wiederherstellungsverfahren prüfen, ohne ihn erneut als neue Freigabe anzulegen.
Eine andere Version, ein laufender Versuch oder ein fehlender bestätigter
Vorgänger ergibt `409`. Bei unklarer Antwort den Beleg nachladen und gegebenenfalls
denselben Empfang wiederholen.

Bei einem Niederlassungswechsel kann dem Ziel der Eingang einer nun
unsichtbaren früheren Freigabe fehlen. Der neue Empfang bleibt dann bei `409`,
auch wenn `previousId` in der Antwort fehlt. Der [sichere Wiederanlauf](../operations/RECOVERY.md#ausstehender-vorgänger-nach-einem-niederlassungswechsel)
setzt eine zulässige Belegfolge voraus. Die fachliche Regel für die
beidseitige Freigabe innerhalb derselben Gesellschaft ist in
[#348](https://github.com/rygos/CraftOS/issues/348) freigegeben;
Umsetzung und Abnahme bleiben offen.

Pro Host sind vier gleichzeitige Abrufe über beide Ziele möglich. Weitere
Anfragen erhalten `429` und können später wiederholt werden. Die Liste prüft
höchstens 20 Kandidaten je Sperrabschnitt und erneuert anschließend die
Berechtigungsprüfung. Die Fortsetzung verwendet nur sichtbare Kennungen.

Die Projektprüfung wartet innerhalb ihrer Transaktion höchstens 1,5 Sekunden
je verschachtelter Projektsperre oder Einsatzortprüfung. Kürzere Vorgaben
der Datenbank bleiben erhalten. Bei einem PostgreSQL-Sperrzeitlimit
(`55P03`) gibt die Übergabe die Sperren frei und wiederholt den betroffenen
Schritt einmal mit aktueller Berechtigung. Auch eine angefangene Seite
wird dabei vollständig neu geprüft. Dauert die Sperre an, kann der Aufruf
weiterhin vorübergehend scheitern. Die vorhandene Reservierung und die
Belege bleiben für einen erneuten Abruf maßgeblich.

## Interne Nutzdaten

Beim Einreichen unter der Personensperre prüft TimeTracking die in diesem
Moment berechneten Monatsquellen gegen Bericht und Quellschlüssel. Es übernimmt
die präzise Schnittmenge mit dem abgeschlossenen Berliner Kalendermonat.
Der [Projektionsschreiber](../../src/Modules/TimeTracking/Infrastructure/PeriodProjectionWriter.cs)
liest dazu ausschließlich unveränderliche Zuordnungsfelder der jeweiligen
Aufzeichnung. Er speichert pro Ziel einen separaten Vertragsstand mit Prüfsumme.
Der Laufzeitrolle fehlt weiterhin jedes Leserecht auf `time_tracking.period_source`.

- Beide internen Verträge führen Freigabe-ID, feste Serien-ID der ersten
  Bestätigung, Monat, Version und gegebenenfalls Vorgänger-ID. Mandant,
  Gesellschaft und Niederlassung gehören zum geprüften Aufrufkontext.
- [Payroll](../../src/Modules/Payroll/Contracts/PayrollPeriods.cs) erhält die
  Personen-ID sowie Arbeit, Fahrt, Pause und Lücken in 100-ns-Ticks. Es gibt
  keine Projekte, Sollstunden, Korrekturgründe, Entgelte oder Zahlungen.
- [Projects](../../src/Modules/Projects/Contracts/ProjectPeriods.cs) erhält je
  Position Zuordnungs-ID, Projekt-ID und -revision, Auftrag, Aufgabe,
  Abrechenbarkeit und Ticks. Keine Personen-ID, Uhrzeiten, Pausen oder Lohndaten.
  Leere Postenlisten sind gültig. Bestehende Projektwerte bleiben unverändert.

## Speicherung und Wiederholung

1. Nur eine positive Entscheidung schreibt mit der Prüfentscheidung zwei
   Zustellaufträge in derselben TimeTracking-Transaktion. Abgelehnte,
   zurückgenommene und überholte Stände erzeugen keine Zustellung.
2. Ein berechtigtes Konto veranlasst den Empfang der angegebenen Version.
   Der [Zustelldienst](../../src/Modules/TimeTracking/Infrastructure/PeriodDeliveries.cs)
   sichert den einzelnen Versuch für 30 Sekunden nach Datenbankzeit und prüft
   den aktuellen Zugriff erneut. Es gibt keinen kontenübergreifenden Dienstzugang.
3. Jeder Empfänger bestätigt die Nachrichtenposition und seinen Beleg gemeinsam
   in einer eigenen Transaktion. Maßgeblich ist genau die letzte empfangene
   Freigabe je Mandant, Gesellschaft, Ziel und Serie. Die Reihenfolge folgt
   `previousId`, da Rücknahmen und Ablehnungen Versionsnummern verbrauchen.
   Ein früherer Beleg bleibt gültig, ohne den aktuellen Stand zurückzusetzen.
4. TimeTracking bestätigt den Empfang erst nach dem Empfänger-Commit und
   ausschließlich für den aktuellen Versuch. Ein Abbruch davor lässt den
   Auftrag wiederholbar. Dieselbe Nachricht liefert beim Empfänger den
   vorhandenen Beleg. Die Folgeversion ersetzt auch dann die vorige,
   wenn alle Zeiten entfallen. Kein Auftrag führt zu einer externen Buchung.
