# CRM v1 · Kundenaktivitäten, Vertrieb und Portal

[Bedienung und Grenzen](../user/VERTRIEB.md) · [HTTP-Operationen](../../src/Api/ActivityEndpoints.cs) · [Vertrieb](../../src/Modules/CRM/Contracts/Sales.cs) · [Aufträge](../../src/Modules/Projects/Contracts/Orders.cs) · [Nachrichten](../../src/Modules/Communication/Contracts/Messages.cs) · [Portal](../../src/Modules/CustomerPortal/Contracts/Cases.cs)

## Interne Zugriffe

Die Tabelle verwendet `T = /api/v1/tenants/{tenantId}` und `K = T/crm/customers/{customerId}`. Alle internen Zugriffe benötigen die aktive Mitgliedschaft und `crm.customers.read` oder die geschützte Mandantenverwaltung. Die aktuelle Rechteprojektion steht unter `rights.activity`. Zum Bearbeiten ist immer auch das jeweilige Leserecht nötig. Konto- und Mandantensperren gelten vor jeder Operation. API-Tokens sind ausgeschlossen. Alle Antworten sind mit `no-store` markiert. Unbekannte Felder in den Eingabe-DTOs werden verworfen, indem die Anfrage abgelehnt wird.

| Pfad | Daten und Rechte |
| --- | --- |
| GET `K/activity` | `crm.history.read`. 25 absteigend geordnete Ereignisse, `total` und optional `next` mit gemeinsam zu übernehmenden Parametern `before` (UTC), `beforeId`, `beforeRevision`. Ohne Quellrecht fehlen die betreffenden Ereignisse auch im Zähler. |
| POST `T/projects/customers/{customerId}/orders` und GET mit `/{id}` | `projects.orders.read` und für POST `projects.orders.edit`. Gesellschaftsfreigabe, `companyId`, `title` und entweder `requestId` zur [automatischen Vergabe](ORDERS-V1.md#nummernkreise-und-direkte-aufträge) oder vor der ersten Konfiguration `number`. Wiederholung für denselben Kunden, Ersteller, Titel und dieselbe Nummer bzw. Vorgangs-ID liefert das Original. Bei sichtbarem Angebotsbezug enthält der Einzelabruf `fromQuote`. Die [Auftragsgrundlage](ORDERS-V1.md) verlangt zusätzlich Zugriff auf die Angebotsdaten (`rights.activity.readOrderBasis`) und die verwendeten Vorlagenfelder. |
| POST `T/communication/customers/{customerId}/messages` und GET mit `/{id}` | `communication.messages.read` bzw. zusätzlich `.edit`. `requestId`, explizite `companyId` (null für den Mandanten), `subject`, `body`, `private`. Die API verlangt eine explizite Auswahl. `scope_kind` und `company_id` sind über eine Datenbankregel fest gekoppelt. Für `company` ist die Gesellschaftsfreigabe nötig, für `tenant` zusätzlich `communication.tenant.read` bzw. `communication.tenant.edit`. Private Nachrichten bleiben auf den Autor begrenzt. Bei Wiederholung des Aufrufschlüssels müssen Inhalt und Zuordnung übereinstimmen. |
| GET/POST `K/notes`, GET `K/notes/{id}` | `crm.notes.read` und zum Schreiben `crm.notes.edit`. `body` bis 1.600 Zeichen und Pflichtfeld `private`. Private Zeilen sind auch für andere Verwalter ausgeblendet. |
| GET/POST `T/crm/groups`, POST `K/group` | `crm.prices.read` bzw. zusätzlich `crm.prices.edit` für alle Gruppen und Preiskonditionen. Eindeutiger `code` mit `label`. Zuordnung über `since` und `groupId`, auch explizit null möglich. |
| POST `K/rates` oder `T/crm/groups/{groupId}/rates` | `code`, `currency` mit drei Buchstaben, `amount` als Dezimalstring mit Punkt (18,4), `discountBps` von 0 bis 10.000, `since` inklusive, `until` optional und exklusiv. Überschneidungsprüfung und Schreiben laufen serialisierbar. |
| GET `K/terms?code=LAB&currency=EUR&date=2026-03-01` | `group`, `groupRate`, `customerRate` und `source` mit customer vor group, sonst null. Datierte Gruppenauswahl. Keine Addition oder Rundung der Rabatte und keine Umrechnung. |
| POST `K/leads`, PUT `K/leads/{id}`, GET `T/crm/leads` | `crm.pipeline.read` und zum Schreiben `.edit`. Auf die aktuelle Mitgliedschaft begrenzt. `title` und `followUp` bei Anlage. Wechsel mit `revision`, `stage`, Termin bzw. null bei Abschluss, `qualification` nur beim Qualifizieren. Optional nach `customerId` und `dueBy` filtern. |
| GET/POST `K/ratings` | `crm.feedback.read` und zum Schreiben `.edit`. `requestId`, `score` von 1 bis 5, `comment` bis 800 Zeichen. `count` und `stars` sind Anzahl und Summe der Punkte über alle sichtbaren Ergebnisse. |
| GET/PUT `T/crm/credit`, POST `K/credit` | `crm.credit.check`. Nur der Mandantenersteller konfiguriert das Testprofil. PUT braucht `revision`, `enabled`, bei Aktivierung zusätzlich `provider=synthetic-v1`, `purpose=test`, `approval`, `basis`, `retentionDays`. POST erwartet Profilrevision und `reference`. Nur `DEMO-OK` und der Ausfalltest `DEMO-OFFLINE` sind zulässig. Keine Kundenfelder im [Adapter](../../src/Host/Web/DemoCreditAdapter.cs). |

Der [Host](../../src/Host/Web/ActivityFeedReader.cs) führt schmale Lesemodelle zusammen. Profilrevisionen stammen aus einer abgesicherten Sicht auf das CRM-Journal, Adressereignisse benötigen zusätzlich das Adressleserecht. Der Host übernimmt keine Originaltexte in eine zweite Datenbank. Die Quellen wenden ihre Rechte vor Zählung und Paginierung an. Sie werden nacheinander mit jeweils eigenem Datenbankstand gelesen. Bei Änderungen zwischen Aufrufen kann die Gesamtzahl wechseln. Nach Rechteänderungen die erste Seite neu laden. `at` und `occurredAt` sind UTC-Zeitpunkte. Bei gleichen Zeitpunkten folgen ID und Revision absteigend. Alle übrigen Seiten verwenden `after` mit dem vorherigen `next`. Geschäftstage haben das Format `YYYY-MM-DD`.

## Kundenportal

- GET/POST `T/portal/customers/{customerId}/orders/{orderId}/grants` und DELETE mit `/{grantId}` brauchen `projects.orders.read`, die Gesellschaftsfreigabe und `portal.cases.share`. Das Portal fragt das Auftragsregister nach dem richtigen Kunden und Auftrag. POST erwartet ein bekanntes aktives Konto als `userId` und eine separate, bereinigte Bezeichnung als `label`. Höchstens 25 aktive Konten pro Auftrag und eine aktive Freigabe je Konto und Auftrag. Für [Bestätigungen](ORDERS-V1.md#bestätigung-und-bereitstellung) erfolgt die Bereitstellung separat.
- GET `/api/v1/portal/{tenantId}/cases` liefert ausschließlich die aktiven Freigaben der aktuellen persönlichen Sitzung. POST mit `/{grantId}/rating` akzeptiert `score` und optional `comment`. Der Server ermittelt den Kunden und den Originalauftrag aus der Freigabe. Die Zuordnung wird bis zum Commit gemeinsam gesperrt. Wiederholte Bewertung derselben Freigabe führt zum Konflikt.
- GET `T/portal/customers/{customerId}/ratings` verlangt Feedback- und Auftragsleserecht. Nur autorisierte Gesellschaften fließen in Zeilen, Anzahl und Punktesumme ein. Der Antwort fehlt die Konto-ID. Historische Rückmeldungen bleiben nach dem Entzug des Portalzugangs erhalten. Eine erneute Freigabe hat eine eigene ID.

Fehlercodes sind 400 für ungültige Daten oder Übergänge, 401 für ungültige Anmeldung, 403 bei fehlendem Recht oder deaktiviertem Adapter, 404 bei nicht zugänglicher Zuordnung, 409 für Paralleländerungen und konkurrierende Schlüssel, 503 beim simulierten Anbieterausfall. Die Testabfrage veranlasst keine Entscheidung und keinen erneuten Versuch.

## Interne Aufgaben zu Nachrichten

Unter `/api/v1/tenants/{tenantId}/communication/customers/{customerId}` gelten die Kunden- und Gesellschaftsrechte sowie `communication.tasks.read`. Zum Zuweisen oder Erledigen ist zusätzlich `communication.tasks.edit` erforderlich. Für die Zuweisung und die Auswahl der Personen muss die Nachricht im aktuellen Kontext lesbar sein. Für die Aufgabenliste und den Abschluss kann der Nachrichtenlesezugriff fehlen.

| Methode und Pfad | Verhalten |
| --- | --- |
| `GET /messages/{id}/assignees` | Aktive Konten der Gesellschaft bzw. des Mandanten mit `userId` und `name`. Für private Nachrichten nur das eigene Konto. |
| `POST /messages/{id}/tasks` | Bis 2.048 Byte. `requestId` als neue UUID, `responsibleId`, eigenständiger `title` mit 1–160 Zeichen und `due` als Kalendertag YYYY-MM-DD. Gleiche Wiederholung liefert die bekannte Aufgabe, abweichende Wiederverwendung ist ein Konflikt. |
| `GET /tasks` | Offene Aufgaben, mit `completed=true` erledigte. Für Ersteller und zuständige Person in ihrer jeweiligen Mitgliedschaft. Bis 25 Zeilen aufsteigend nach Fälligkeit und ID. `next` als exklusives `after` verwenden. Wenn der Bezug nicht mehr sichtbar ist, die Liste neu laden. |
| `POST /tasks/{id}/completion` | Nur die zuständige Person kann abschließen. Eine erneute erfolgreiche Abfrage liefert denselben Abschlusszeitpunkt. |

[`InternalTask`](../../src/Modules/Communication/Contracts/InternalTasks.cs) enthält eigene ID, Titel, Fälligkeit, Zuständigkeit, Anlage- und gegebenenfalls Abschlusszeit, `canFinish` und optional `messageId`. Der Titel wird unabhängig vom Nachrichtenrecht angezeigt. Inhalt und Betreff werden nicht übernommen. Die Verknüpfung wird bei jedem Abruf erneut geprüft. Bei fehlendem Zugriff bleibt `messageId` null. Fehler folgen den Kundenregeln mit 400, 403, 404 und 409. [Anleitung](../user/TERMINPLAN.md#aus-einer-nachricht-eine-aufgabe-machen).

## Nachträge zu freigegebenen Aufträgen

Ein persönlicher Portalvorgang kann [gesondert vorgelegte Vertragsnachträge](CONTRACTS-V1.md) enthalten. Der Zugriff endet mit dem Entzug des Vorgangs. Weder die Bewertung noch die Zustellung einer Auftragsbestätigung legt einen Nachtrag vor.
