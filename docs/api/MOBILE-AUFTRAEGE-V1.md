# Mobile Auftragszuordnung · HTTP-Vertrag v1

[Issue #294](https://github.com/rygos/CraftOS/issues/294) · [Vertrag](../../src/Modules/Scheduling/Contracts/MobileOrders.cs) · [Routen](../../src/Api/SchedulingEndpoints.cs) · [Rechte](../user/RECHTE.md#mobile-aufträge) · [Prüfung](../testing/P06-02-MOBILE-AUFTRAEGE.md)

Die Disposition verbindet eine **konkrete gebuchte Person** mit einer offenen Projektaufgabe und einer Niederlassung. Jede weitere Person einer gebuchten Gruppe benötigt eine eigene Freigabe. Frühere Buchungen bleiben ohne diese Entscheidung unsichtbar. Weder der Titel noch der Kunde, der Standort oder der heutige Teamplan ersetzen die Zuordnung.

## Geltungsbereich

Basispfad `/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/mobile-orders`. Alle Routen verlangen eine aktuelle persönliche Sitzung und Zugang zu dieser Gesellschaft. Für alle Antworten gilt `Cache-Control: no-store`. Ein API-Token oder der lokale Entwicklungszugang genügt nicht.

| Vorgang | Erforderliche Rechte des Aufrufers |
| --- | --- |
| Alle | `crm.customers.read`, `crm.properties.read`, `projects.directory.read`, `projects.orders.read` |
| Eigene Auswahl | Zusätzlich `scheduling.mobile.read` und `scheduling.personal.read` |
| Zuordnen und entziehen | Zusätzlich `scheduling.mobile.assign`, `projects.directory.edit`, `scheduling.dispatch.read`, `scheduling.dispatch.edit`, `scheduling.resources.read` und `scheduling.resources.book` |

Die bestehenden Eigentümerregeln gelten weiterhin. Die Disposition braucht die eigene aktive Niederlassung oder die bereits bestehende Berechtigung `scheduling.dispatch.central`. Auch zentrale Disposition darf Buchung und Person nur innerhalb **derselben Gesellschaft und Niederlassung** verbinden. Die allgemeinen CRM- und Projektansichten behalten ihren bisherigen Umfang. Die mobilen Einzelrechte gewähren keinen Zugriff auf diese Ansichten.

## Zuweisen, ersetzen oder entziehen

`POST /appointments/{appointmentId}/employees/{employeeId}` akzeptiert genau einen Befehl für eine Buchung und eine Person. Alle Kennungen sind UUIDs. Die Besetzung verweist auf die [Ressourcenbuchung](RESSOURCEN-V1.md) derselben Terminrevision. Die Projektakte bestätigt die Kette aus Aufgabe, Paket, Auftrag und Baustelle im angegebenen Stand.

```json
{
  "requestId": "eca77588-a4fd-4d35-9b6a-4c96e97a2624",
  "revision": 0,
  "branchId": "5b611f65-d1a8-47a8-ab22-507287ac53b9",
  "withdraw": false,
  "link": {
    "allocationRevision": 1,
    "teamId": null,
    "userId": "b9adb037-4b54-4c75-adc6-c97aa161dc85",
    "customerId": "33d8aa4f-4d8c-478e-a600-d036eb741d97",
    "projectId": "26548d25-9a9e-4d82-9c4a-9b9f63426016",
    "projectRevision": 7,
    "taskId": "245d9c81-1b7c-4ec3-8db7-0c1eaa6e453e",
    "packageId": "09d954a2-3939-4cc7-98aa-b6e7276b5549",
    "orderId": "2e8bf5f9-965e-470f-901a-a22d92b34bc8",
    "siteId": "660c10f0-768c-4a40-8dd1-70ad55343ed0"
  }
}
```

- `revision` ist der erwartete letzte Stand je Mandant, Gesellschaft, Niederlassung, Termin und Person. Der erste Stand beginnt bei 0. Die Antwort `{"revision":1,"withdrawn":false}` bestätigt den neuen Stand. Eine weitere Zuweisung ersetzt den vorherigen Bezug dieser Person für den Termin. Andere Personen und Buchungen bleiben unberührt.
- Die Sitzung der Disposition, ihre Mitgliedschaft, die gültige Mitgliedschaft der Zielperson, der Personalstand und die Zeit stammen vom Server. Das Zielkonto muss aktiv sein und genau zur gebuchten Person gehören. Ein Personalwechsel oder eine neue Personalrevision erfordert eine neue Freigabe.
- Bei einer Einzelbuchung muss die Person allein gebucht und für die Aufgabe verantwortlich sein. Für eine Teambuchung muss `teamId` genau zur gebuchten Gruppe passen. Die Person muss in der gespeicherten Besetzung stehen und aktuell zu diesem Team in der Niederlassung gehören. Die Disposition prüft auch die aktive gebuchte Leitung. Nachträglicher Teameintritt begründet keinen Zugriff.
- Die Disposition braucht eine vollständig sichtbare, bearbeitbare Projektakte. Der Kunde und der Standort müssen aktiv sein. Die Aufgabe der Art `task`, ihr Paket und das Projekt müssen offen sein. Bei eingeschränkten Standorten müssen Nutzer **und** Mitgliedschaft der Zielperson in der Leserliste stehen.
- Berechtigt sind nicht private Termine im Status `planned` oder `confirmed` mit verbleibender Einsatzzeit. Eine wirksame Abwesenheit der Person im verbleibenden Einsatzfenster sperrt die Freigabe und blendet den Eintrag aus. Nach Aufhebung der Abwesenheit kann ein ansonsten unveränderter Stand wieder sichtbar werden.

Zum Entzug genügt unter demselben Pfad ein neuer Befehl mit dem letzten Stand und ohne `link`. Die Disposition behält dafür die Prüfung ihrer Sitzung, Rechte und Niederlassung. Der Entzug bleibt auch bei stornierter Buchung, geschlossener Akte oder ausgeschiedener Zielperson möglich. Er übernimmt die bisherigen Bezüge unverändert und antwortet etwa mit `{"revision":2,"withdrawn":true}`.

```json
{
  "requestId": "afe0846a-82fa-4c14-8eba-1d184217cb5a",
  "revision": 1,
  "branchId": "5b611f65-d1a8-47a8-ab22-507287ac53b9",
  "withdraw": true
}
```

Eine Wiederholung mit derselben `requestId` ist nur für den identischen aktuell letzten Befehl desselben Kontos und derselben Mitgliedschaft möglich. Jede Wiederholung durchläuft die jeweils gültigen Prüfungen erneut. Die Anfragekennung ist innerhalb der Gesellschaft eines Mandanten eindeutig. Ein früherer Befehl kann einen späteren Entzug nicht aufheben.

## Projektübergreifende Liste und Detail

`GET` auf dem Basispfad liefert die aktuell sichtbaren eigenen Zuordnungen über alle Projekte der gewählten Gesellschaft. Die Niederlassung und die Person ergeben sich aus der Sitzung und der aktiven Personalbindung. Kunden- und Projektkennungen sind für diese Auswahl nicht erforderlich.

```json
{
  "items": [{
    "assignmentId": "2dd2db58-6015-41a8-98fb-3280d766ce3f",
    "assignmentRevision": 1,
    "orderNumber": "A-01"
  }],
  "next": null
}
```

Die Seitengröße ist 25. Bei weiteren Treffern mit `?after={next}` fortfahren. Der Zeiger bezeichnet die letzte sichtbare Zuordnungsfassung. Bei 404 die Auswahl verwerfen und neu laden. Leere Antwort ist `{"items":[],"next":null}`. Mehrere Einsätze zum selben Auftrag bleiben getrennt.

`GET /{assignmentId}` liefert `projectRevision` und unter `assignment` genau einen Eintrag mit den unten dokumentierten Feldern. Maßgebend ist die Kennung aus der Liste. Bei jedem Abruf gelten alle [aktuellen Freigabeprüfungen](../testing/P06-02-AUFTRAGSINDEX.md). Eine zurückgezogene oder inzwischen ersetzte Fassung ergibt 404, auch wenn eine spätere Zuordnung denselben Auftrag betrifft.

## Eigene Zuordnungen für ein Projekt lesen

`GET /customers/{customerId}/projects/{projectId}?after={assignmentId}` benötigt bereits bekannte Kunden- und Projektkennungen. Beim ersten Aufruf entfällt `after`. Der Server ermittelt die Person und die Niederlassung aus der aktiven Mitgliedschaft. Er berücksichtigt je Termin nur die jüngste Zuordnung. Aktuelle Termin-, Besetzungs-, Personal- und Projektstände müssen weiterhin passen. Ein Umzug zurück in die bisherige Niederlassung stellt eine alte Personalrevision nicht wieder her.

```json
{
  "projectRevision": 7,
  "items": [{
    "assignmentId": "26dee983-b3da-4a2d-bded-364271478085",
    "assignmentRevision": 1,
    "allocationRevision": 1,
    "taskId": "245d9c81-1b7c-4ec3-8db7-0c1eaa6e453e",
    "packageId": "09d954a2-3939-4cc7-98aa-b6e7276b5549",
    "orderId": "2e8bf5f9-965e-470f-901a-a22d92b34bc8",
    "orderNumber": "A-01",
    "siteId": "660c10f0-768c-4a40-8dd1-70ad55343ed0"
  }],
  "next": null
}
```

Eine Seite enthält bis zu 25 Zuordnungen, aufsteigend nach der zufälligen `assignmentId` der jeweiligen Fassung. Verschiedene Einsätze zum selben Auftrag bleiben unterscheidbar. Bei weiteren Treffern enthält `next` die letzte zurückgegebene Kennung. Sie muss bei der Folgeanfrage noch sichtbar sein. Nach einem Wechsel mit ungültigem Zeiger die Liste neu laden. Eine leere Seite ist `{"projectRevision":null,"items":[],"next":null}`. Personal-, Kontakt-, Adress-, Termin- und Verlaufsdaten werden nicht ausgegeben.

## Separat versionierte Online-Bezeichnungen (labels-v1)

`GET /{assignmentId}/labels-v1` verwendet dieselbe persönliche, aktuelle
Zuordnung und sämtliche bisherigen Rechteprüfungen wie das bestehende Detail.
Der alte Listen- und Detailvertrag enthält weiterhin **keine** zusätzlichen
Felder. Die neue Antwort enthält genau:

- `schemaVersion`: 1
- `projectRevision` und `assignment`: unverändert die acht Felder des bisherigen Details
- `customer`: ausschließlich `name` und positive `revision`
- `site`: ausschließlich `name` und positive `revision`

Die Namen sind nicht leer, höchstens 160 UTF-16-Codeeinheiten lang und enthalten
keine Steuerzeichen oder ungültigen Unicode-Sequenzen. Sie werden unverändert
angezeigt; keine Kennung ersetzt eine fehlende Bezeichnung. Name und Revision
werden zusammen aus dem jeweiligen aktiven CRM-Datensatz beobachtet.
Die bestehenden CRM-/Projekt-/Zuordnungsprüfungen und Sperren bleiben erhalten;
eine Bezeichnung ist keine Aussage über eine spätere Umbenennung und keine
Autorität für einen Schreibvorgang. Bei nicht mehr gültiger Zuordnung oder
fehlender sicherer Projektion wird keine Bezeichnung ausgegeben.

Nur Online-Leseumfang für den exakt ausgewählten Auftrag. Keine neuen Rollen,
Adressen, Kontakte, Verzeichnisdaten, Historie, Dokumente, Provider oder
Offline-Paketveröffentlichung. Keine Speicherung auf dem Gerät. Bei Wechsel
von Auswahl oder Sitzung und bei ungültiger Antwort verwirft die App die
Beobachtung.

## Geplanter Beginn im ausgewählten Online-Detail (labels-v2)

Der separat freigegebene Folgeschritt zu [#425](https://github.com/rygos/CraftOS/issues/425)
erlaubt genau einen HTTPS-GET nach ausdrücklicher Auswahl. Der kanonische
Pfad ohne Query, Body oder abschließenden Schrägstrich lautet
`/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/mobile-orders/{assignmentId}/labels-v2`.
Alle drei UUIDs verwenden Kleinbuchstaben und Bindestriche. Der Server
akzeptiert auch im Entwicklungsbetrieb dafür ausschließlich HTTPS.

Die Antwort verwendet die bisherigen Felder von `labels-v1` mit
`schemaVersion = 2` und genau einem zusätzlichen Pflichtfeld `visitStart`,
beispielsweise `2031-02-03T08:00:00+01:00`. Die unveränderten Verträge
für Liste, bisheriges Detail und `labels-v1` liefern diesen Wert nie.

Der Server leitet den Beginn ausschließlich aus `BookingStartUtc` der aktuell
gebundenen Buchungs- und Besetzungsrevision ab. Die bereits erforderlichen
sechs Rechte, alle Prüfungen der persönlichen Sitzung, der Gesellschaft,
des Projekts, der Mitarbeiter- und Teamzuordnung in der Niederlassung sowie
die Sperren für CRM und Termin gelten unverändert. Die bestehende
Sitzungsprüfung läuft vor der Projektion und vor der Ausgabe. Entzug,
Verschiebung und Stornierung geben keine Zeit und keine Bezeichnungen frei.
Eine verschobene Besetzung benötigt eine neue ausdrückliche Zuordnung.

Die UTC-Quelle muss minutengenau sein. Die Umrechnung in `Europe/Berlin`
muss das Kalenderjahr 2000 bis 2199 und den am Termin gültigen Versatz
`+01:00` oder `+02:00` ergeben. Der Server prüft die exakte Rückumwandlung
einschließlich Versatz und UTC-Zeitpunkt. Sekunden sind immer `00`, Bruchteile
sind unzulässig. Die doppelte Herbststunde bleibt durch den Versatz eindeutig.
Fehlt eine sichere Projektion, liefert die Abfrage 404 ohne Nutzdaten.

Dieser Stand gibt keinen weiteren Kalenderinhalt, kein Ende, keine Titel,
Adressen, Kontaktdaten, Personen, Historie oder zusätzlichen Kennungen aus.
Die Angabe bleibt eine Online-Beobachtung. Sie erlaubt keine Buchung, spätere
Synchronisation, Speicherung oder automatische Auswahl. Integration und
Geräteabnahme bleiben offen.

## Fehler und spätere Synchronisation

| HTTP | Bedeutung |
| --- | --- |
| 400 | Ungültiger Befehl, fehlender erwarteter Stand, unerlaubte Felder oder leere ID |
| 401 | Fehlende, abgelaufene oder entzogene Sitzung |
| 403 | Fehlende Rechte, unzulässiger Zugang oder fehlender eigener Personalbezug |
| 404 | Unbekannter oder nicht sichtbarer Bezug oder Seitenzeiger |
| 409 | Veralteter Stand, widersprüchliche Wiederholung, abgelaufener Einsatz oder wirksame Abwesenheit beim Zuordnen |

Dieser Vertrag deckt den Onlinezugriff und die Befehle der Disposition ab. Er quittiert keine mobilen Arbeitsdaten. Für [#293](https://github.com/rygos/CraftOS/issues/293) und [P06-17](https://github.com/rygos/CraftOS/issues/267) gilt auch bei Entzug **vor der ersten Synchronisation** die erneute Prüfung im späteren Schreibvorgang. Vor Anwendung und vor jeder Wiederholung müssen aktuelle Sitzung, Rechte, Gesellschaft, Niederlassung, Person, Zuordnung und alle Quellrevisionen noch zum erfassten Stand passen. Eine ältere Leseantwort ist keine Schreibfreigabe. Bei Änderung oder Entzug darf der Server weder schreiben noch Erfolg bestätigen. Der Client muss die ungesendete Arbeit geschützt als offenen Konflikt erhalten, darf sie weder als `synced` kennzeichnen noch still verwerfen oder einer neuen Zuordnung unterschieben. Die Geräteabnahme bleibt offen.
