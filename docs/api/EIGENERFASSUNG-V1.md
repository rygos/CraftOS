# Eigene Arbeits-, Fahrt- und Pausenzeiten · HTTP-Vertrag v1

[#217](https://github.com/rygos/CraftOS/issues/217) · [HTTP-Adapter](../../src/Api/TimeTrackingEndpoints.cs) · [Vertrag](../../src/Modules/TimeTracking/Contracts/OwnTimesheets.cs) · [Webanleitung](../user/EIGENE-ZEITEN.md) · [Abnahme](../testing/P05-06-EIGENERFASSUNG.md)

## Anlegen und Lesen

Basis `/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}/me/timesheets`

| Anfrage | Ergebnis |
| --- | --- |
| `POST` an die Basis | Vollständige Aufzeichnung anlegen. Beim ersten Speichern `201` mit Aufzeichnung und ihrer Adresse in `Location`. Bei inhaltsgleicher Wiederholung `200` mit derselben Aufzeichnung. |
| `GET` an die Basis | `200` mit `items` (jeweils `id`, `start`, `end`), `next` und `canRecord`. Bei Zugriff auf die [Auftragszeiten](AUFTRAGSZEITEN-V1.md) zusätzlich `canViewAllocations: true`. Bis zu 20 Aufzeichnungen, jüngster Beginn zuerst. Falls `next` eine ID enthält, die Folgeseite mit `?before={next}` anfordern. Am Ende ist `next` gleich `null`. |
| `GET /{id}` relativ zur Basis | `200` mit genau einer eigenen Aufzeichnung einschließlich Abschnitten und Summen. |

Alle Antworten verwenden `Cache-Control: no-store`. Alle IDs sind UUIDs ungleich der Null-UUID. Die Aufzeichnungs-ID `id` und die Dauern bestimmt der Server. Für eine beabsichtigte Anlage vergibt der Client eine stabile `requestId`. Bei ausbleibender Bestätigung dieselbe Anfrage unverändert wiederholen.

Bei passenden Rechten enthält die Liste zusätzlich `canViewCorrections: true` für den eigenen Verlauf bzw. `canReviewCorrections: true` für die Prüfliste. Übersicht und Details zeigen den wirksamen Stand einschließlich [genehmigter Arbeitsenden](ZEITKORREKTUREN-V1.md). Die Wiederholung der ursprünglichen Anlage bestätigt weiter das Original.

Für [Monatszeiten](MONATSZEITEN-V1.md) meldet die Liste bei passenden Rechten `canSubmitPeriods: true` für Einreichung und Verlauf und `canReviewPeriods: true` für die Prüfliste. Vor jedem Vorgang prüft der Host zusätzlich die aktuelle Zuordnung zur Niederlassung.

## Eigener Bereich

1. Für jede Anfrage einschließlich Wiederholungen sind eine gültige [Anmeldung](ACCESS-V1.md), aktuelle Mitgliedschaft im Mandanten und Zugriff auf die Gesellschaft erforderlich. Zum Lesen dient `timetracking.self.read`, zum Anlegen zusätzlich `timetracking.self.write`. [Rollen und persönliche Rechte](PERMISSIONS-V1.md) werden ausdrücklich zugewiesen. Personalverwaltung und Disposition verleihen diese Rechte nicht.
2. [HumanResources](MITARBEITENDE-V1.md) ermittelt über [IOwnTimeEmployee](../../src/Modules/HumanResources/Contracts/TimeTrackingEmployee.cs) die aktive Person zur eigenen Mitgliedschaft anhand der jeweils neuesten Personalstände der Gesellschaft. Fehlt eine eindeutige aktive Zuordnung, bleibt der Zugriff auch für Eigentümer gesperrt. Die Eingabe hat kein Feld für Person oder Mitgliedschaft.
3. Die Zeitaufzeichnung gehört zur ermittelten Person in Mandant und Gesellschaft. Nach einem Wechsel der Zuordnung ist eine Aufzeichnung der früheren Person unter ihrer ID nicht mehr zugänglich. Der Server prüft die Zuordnung unter einer mit HR abgestimmten Sperre und hält den geprüften Stand bis zum Transaktionsende stabil. Die Aufzeichnung verändert keinen Einsatz in der Disposition.

## Synthetisches Beispiel

Beim Wechsel von Sommerzeit auf Normalzeit liegt zwischen den beiden Angaben von 02:30 genau eine Stunde. Die anschließende Fahrt dauert im Beispiel genau einen Tick (100 ns). Der Client sendet diese Pflichtfelder per `POST` als JSON.

```json
{
  "requestId": "11111111-1111-4111-8111-111111111111",
  "start": "2026-10-25T02:30:00+02:00",
  "end": "2026-10-25T02:45:00+01:00",
  "intervals": [
    { "kind": "Work", "start": "2026-10-25T02:30:00+02:00", "end": "2026-10-25T02:30:00+01:00" },
    { "kind": "Travel", "start": "2026-10-25T02:30:00+01:00", "end": "2026-10-25T02:30:00.0000001+01:00" },
    { "kind": "Break", "start": "2026-10-25T02:35:00+01:00", "end": "2026-10-25T02:45:00+01:00" }
  ]
}
```

Dieselbe Darstellung erhält der Client beim Anlegen und beim späteren `GET /019a0000-0000-7000-8000-000000000001`. Die Lücke vor der Pause zählt zu keiner Zeitart.

```json
{
  "id": "019a0000-0000-7000-8000-000000000001",
  "start": "2026-10-25T00:30:00Z",
  "end": "2026-10-25T01:45:00Z",
  "intervals": [
    { "kind": "Work", "start": "2026-10-25T00:30:00Z", "end": "2026-10-25T01:30:00Z" },
    { "kind": "Travel", "start": "2026-10-25T01:30:00Z", "end": "2026-10-25T01:30:00.0000001Z" },
    { "kind": "Break", "start": "2026-10-25T01:35:00Z", "end": "2026-10-25T01:45:00Z" }
  ],
  "totalsTicks": { "work": "36000000000", "travel": "1", "break": "6000000000" }
}
```

## Zeitgrenzen und Wiederholungen

- Zeitpunkte enthalten Datum, Uhrzeit mit Sekunden und `Z` oder einen expliziten UTC-Versatz (`±HH:MM`). Zulässig sind bis zu sieben Nachkommastellen der Sekunde. Höhere Präzision wird abgewiesen. Vergleiche erfolgen nach dem absoluten Zeitpunkt, auch über Mitternacht. Die Antwort verwendet UTC. Der ursprüngliche Versatz wird nicht gespeichert. Die drei Dauern sind Dezimalzeichenfolgen in Ticks zu je 100 ns.
- Die [Aufzeichnung](../../src/Modules/TimeTracking/Infrastructure/RecordedShift.cs) enthält mindestens einen Abschnitt. Nur `Work`, `Travel` und `Break` sind zulässig. Aufzeichnung und Abschnitte haben positive Dauer. Für jeden Abschnitt gilt `start ≤ Abschnittsbeginn < Abschnittsende ≤ end`. Das Ende ist ausgeschlossen. Innerhalb der Aufzeichnung dürfen sich auch unterschiedliche Zeitarten nur berühren, nie überschneiden. Die Reihenfolge der Eingabe bleibt beim Lesen erhalten.
- Für die [Idempotenz](../architecture/CONTRACTS.md) zählen Mandant, Gesellschaft, Person, Vorgang und `requestId`. Bei gleichem Schlüssel vergleicht der Server die absoluten Grenzen der Aufzeichnung sowie Art und absolute Grenzen aller Abschnitte in Eingabereihenfolge. Ein anderer Versatz für denselben Zeitpunkt ist gleichwertig. Bei gleichem Inhalt erhält der Client `200` mit derselben ID und Aufzeichnung. Abweichender gültiger Inhalt führt zu `409`.
- Die Anlage speichert Anfragekennung, Grenzen und Abschnitte atomar. Parallele Anfragen derselben Person in derselben Gesellschaft werden beim Schreiben nacheinander geprüft. Überschneidungen mit schon gespeicherten Aufzeichnungen sind auch in deren Lücken unzulässig. Bei `Ende A = Beginn B` passen beide Aufzeichnungen. Ein gemeinsamer Tick führt bei unterschiedlichen Aufzeichnungen zu einem Konflikt.

## Fehler

| Status | Beispiel |
| --- | --- |
| `400` | Fehlendes oder zusätzliches Feld, ungültiger Zeitpunkt, fehlender Versatz, leere Liste, unbekannte Zeitart, Überschneidung innerhalb der Eingabe oder Pause außerhalb der Grenzen. |
| `401` | Keine gültige Anmeldung. |
| `403` | Erforderliches Recht oder eindeutige aktive Zuordnung fehlt. |
| `404` | Mandant oder Gesellschaft nicht zugänglich. Die ID eines Details oder einer Folgeseite gehört zu keiner Aufzeichnung im eigenen Bereich. |
| `409` | Dieselbe Anfragekennung hat einen anderen gültigen Inhalt oder der Zeitraum überschneidet sich mit einer bestehenden Aufzeichnung. Die gespeicherten Daten bleiben unverändert. |
| `413` | Die Anfrage überschreitet die Grenze von 65 536 Bytes. |

Für die getrennte Zuordnung gespeicherter Arbeit gilt der [Vertrag für Auftragszeiten](AUFTRAGSZEITEN-V1.md). Fremderfassung, Änderungen, Löschungen, Genehmigung, Bewertung für die Lohnabrechnung, Standort und NFC liegen außerhalb dieses Vertrags. Alle Beispieldaten sind synthetisch.
