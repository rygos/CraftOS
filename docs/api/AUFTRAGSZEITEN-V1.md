# Eigene Auftragszeiten · HTTP-Vertrag v1

[Issue #228](https://github.com/rygos/CraftOS/issues/228) · [Eigene Zeiten](EIGENERFASSUNG-V1.md) · [Vertrag](../../src/Modules/TimeTracking/Contracts/OwnAllocations.cs) · [Endpunkte](../../src/Api/TimeTrackingEndpoints.cs) · [Bedienung](../user/EIGENE-ZEITEN.md#arbeit-einer-tätigkeit-zuordnen) · [Abnahme](../testing/P05-07-AUFTRAGSZEITEN.md)

Eine Zuordnung weist einen Teil bereits gespeicherter Arbeit einer offenen Projektaufgabe zu. Die Zeitaufzeichnung bleibt unverändert. Alle Zuordnungen in dieser Version sind ungeprüft. Es entstehen keine Projekt-Ist-Werte, Freigaben, Rechnungen oder Lohnbuchungen.

## Zugriff

Basis `/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}/me/timesheets/{id}`. Die ID gehört zu einer eigenen gespeicherten Aufzeichnung. [Anmeldung](ACCESS-V1.md), aktuelle Mitgliedschaft, Gesellschaftszugriff und genau eine aktive persönliche Zuordnung zur Mitgliedschaft sind bei jedem Zugriff einschließlich Wiederholungen erforderlich. Die Zuordnung gilt auch für Eigentümer. Die eingebaute Eigentümerregel für Fachrechte bleibt bestehen.

| Aktion | Erforderliche [Fachrechte](PERMISSIONS-V1.md) |
| --- | --- |
| Eigene Zuordnungen und Summen lesen | `timetracking.self.read`, `timetracking.self.allocate`, `crm.customers.read`, `crm.properties.read`, `projects.directory.read` und `projects.orders.read` |
| Offene Aufgaben für die Auswahl laden und eine Zuordnung schreiben | Alle Leserechte der vorigen Zeile sowie `timetracking.self.write` und `timetracking.billability.set` |

Beide neuen Rechte werden gezielt vergeben. Standardrollen und bestehende Zuweisungen bleiben unverändert. `projects.time.read` betrifft eigenständig geführte Projektwerte. Aus der Verantwortung für eine Aufgabe folgt kein Baustellenzugriff.

## Auswahl

1. Die Liste der [eigenen Aufzeichnungen](EIGENERFASSUNG-V1.md) liefert `canViewAllocations: true` bei vorhandenem Leseumfang. Fehlt das Feld, entfällt der Einstieg.
2. Offene Projekte der Gesellschaft im vorhandenen `GET /api/v1/tenants/{tenantId}/projects/overview?companyId={companyId}` suchen. Optional `term` und `after` zum Suchen und Blättern benutzen. Archivierte Kunden und abgeschlossene Projekte sind von der Auswahl ausgeschlossen.
3. `GET /activities?customerId={customerId}&projectId={projectId}` relativ zur Basis liefert `projectRevision` und `items`. Jedes Element enthält `taskId`, `title`, `packageId`, `package`, `orderId`, `orderNumber`, `siteId` und `site`. Als Tätigkeitsschlüssel dient die ID der offenen Planaufgabe vom Typ `task`. Checklisten und Meilensteine sind ausgeschlossen.

Der Server prüft Kunde, Gesellschaft, Projektstand, Aufgabe, offenes Paket, zugehörigen Teilauftrag und sichtbare aktive Baustelle über den [Projektvertrag](../../src/Modules/Projects/Contracts/ProjectActivities.cs). Bei einer eingeschränkten Baustelle gilt die aktuelle Leserliste samt Mitgliedschaft. Es gibt keine Zuordnung über gleiche Namen, eine frei eingegebene Auftragsnummer oder eine übermittelte Person.

## Speichern

`POST /allocations` relativ zur Basis erwartet genau die folgenden Felder. Das Beispiel verwendet synthetische IDs und 45 Minuten Montage.

```json
{
  "requestId": "11111111-1111-4111-8111-111111111111",
  "customerId": "22222222-2222-4222-8222-222222222222",
  "projectId": "33333333-3333-4333-8333-333333333333",
  "projectRevision": 17,
  "taskId": "44444444-4444-4444-8444-444444444444",
  "start": "2028-02-01T08:00:00+01:00",
  "end": "2028-02-01T08:45:00+01:00",
  "billable": true
}
```

- `billable` ist ausdrücklich `true` oder `false`. Die Angabe erzeugt keine Rechnung. IDs sind UUIDs ungleich der Null-UUID. Der Projektstand ist eine positive Ganzzahl aus der Auswahl.
- Beginn und Ende verwenden ISO-Zeitpunkte mit Sekunden, optional bis zu sieben Nachkommastellen und `Z` oder explizitem UTC-Versatz. Der Server vergleicht absolute UTC-Ticks zu 100 ns ohne Rundung. Das Intervall `[start, end)` hat positive Dauer und muss vollständig in den Arbeitsabschnitten derselben Aufzeichnung liegen. Direkt aufeinanderfolgende Arbeitsabschnitte sind zulässig. Ein Tick Fahrt, Pause, Lücke oder Überschneidung mit einer anderen Zuordnung derselben Person in der Gesellschaft reicht zur Ablehnung.
- Die erste Anlage liefert `201` mit `id` der Zuordnung und `timesheetId`. Die `requestId` gilt pro Mandant, Gesellschaft und Person. Unveränderte Wiederholungen mit denselben absoluten Zeitpunkten liefern `200` und dieselben IDs. Bei weiterhin sichtbarem Bezug bleibt die Bestätigung auch nach einer Projektänderung abrufbar. Eine neue Zuordnung verlangt den aktuellen offenen Stand.
- Die Speicherung ergänzt unveränderlich Zeitgrenzen, Bezüge, Abrechenbarkeit, Anfragekennung, Projektstand, Akteur, Mitgliedschaft und Erfassungszeit in TimeTracking. Projekt- und Personalstände bleiben während der Anlage stabil. [Sperren und Datenhaltung](../adr/0005-postgres-isolation.md#eigene-zeitaufzeichnungen) gelten auch bei parallelen Anfragen.

## Lesen und Summen

`GET /allocations` liefert `200` mit `canAllocate` für die Neuanlage, `workTicks` der Aufzeichnung, `totalsTicks`, den Gruppierungen `projects`, `orders` und `tasks` sowie `items` in zeitlicher Reihenfolge. Jede Gruppe enthält `id`, `label` und `totalsTicks`. Die Gruppierung verwendet IDs. Alle Dauern sind dezimale Tick-Zeichenketten.

Bei zwei Stunden Arbeit, 45 Minuten abrechenbarer Montage und 30 Minuten nicht abrechenbarer Prüfung ergeben sich folgende Summen im Antwortauszug.

```json
{
  "workTicks": "72000000000",
  "totalsTicks": {
    "assigned": "45000000000",
    "billable": "27000000000",
    "nonBillable": "18000000000"
  }
}
```

Ein Eintrag enthält `id`, `timesheetId`, `customerId`, `projectId`, `projectNumber`, `projectName`, den gespeicherten `projectRevision`, `activity` mit den Feldern der Auswahl, `start` und `end` in UTC, `billable` sowie `durationTicks`. Die Bezeichnungen stammen aus der aktuell sichtbaren Projektakte. Historische Zuordnungen bleiben nach Erledigung der Aufgabe einsehbar, solange ihre Bezüge zugänglich sind.

Fehlt der aktuelle Zugriff auf einen Bezug, entfallen der Eintrag und sein Beitrag zu allen angezeigten Zuordnungssummen. Die Arbeitszeit bleibt vollständig erhalten. Aus der Differenz lässt sich daher keine sicher freie Restzeit ableiten. Der Server berücksichtigt beim Überschneidungstest auch zwischenzeitlich ausgeblendete Zuordnungen.

## Rückmeldungen

Alle Antworten verwenden `Cache-Control: no-store`. Abgelehnte Anlagen ändern weder Arbeitszeit noch Zuordnungen oder Projekt.

| Status | Bedeutung |
| --- | --- |
| `400` | Fehlendes, zusätzliches oder ungültiges Feld, unvollständiger Zeitpunkt oder nicht positive Dauer. |
| `401` | Gültige Anmeldung fehlt. |
| `403` | Fachrecht oder eindeutige aktive Zuordnung fehlt. |
| `404` | Mandant, Gesellschaft, eigene Aufzeichnung oder Projektbezug fehlt oder ist nicht zugänglich. |
| `409` | Geänderter Inhalt zur selben Anfragekennung, veralteter Projektstand, abgeschlossene Aufgabe, abgeschlossenes Paket oder Projekt, fehlende Arbeitsdeckung oder Überschneidung. |
| `413` | Die Anfrage überschreitet 65 536 Bytes. |

Die Arbeitsdeckung und `workTicks` berücksichtigen das [wirksame Arbeitsende](ZEITKORREKTUREN-V1.md). Ändert sich der Stand während des Lesens, die Übersicht nach `409` neu laden. Neue Zuordnungen machen einen offenen Korrekturantrag auf dieser Aufzeichnung prüfbedürftig und sperren seine Genehmigung. Die Korrektur einer Zuordnung, ihre Freigabe und die einmalige Übergabe an eine geprüfte Quelle bleiben gesondert. Für Rundung und Vermeidung doppelter Quellenübernahmen ist eine gesonderte Festlegung erforderlich.
