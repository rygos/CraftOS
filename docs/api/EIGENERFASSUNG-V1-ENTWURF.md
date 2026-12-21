# Eigene Arbeitszeiten · Entwurf für einen HTTP-Vertrag v1

**Vorschlag zu [#171](https://github.com/rygos/CraftOS/issues/171).** Die beschriebenen Routen sind nicht implementiert. Es gibt keine Freigabe für den Laufzeitbetrieb. [P05-06](../project/BACKLOG.md#p05-06) bleibt offen.

Der Entwurf behandelt Arbeit, Fahrt und Pause aus [M12](../project/feature-backlog/M12.json) (REQ-M12-L668, L670 und L677). Die [bisherigen Prüfungen](../testing/P05-06-INTERVALLE.md) belegen Intervallregeln und isolierte Speicherung. Alle folgenden HTTP-Regeln sind Vorschläge.

## Anlegen und Lesen

Vorgeschlagene Basis `/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}/me/timesheets`

| Anfrage | Ergebnis |
| --- | --- |
| `POST` an die Basis | Eine vollständige Aufzeichnung anlegen. Bei Erfolg `201` mit der Aufzeichnung und ihrer Adresse in `Location`. |
| `GET /{id}` relativ zur Basis | Genau eine eigene Aufzeichnung als `200` lesen. Die ID stammt aus der Antwort auf `POST`. |

Beide Antworten verwenden `Cache-Control: no-store`. Alle IDs sind UUIDs ungleich der Null-UUID. Der Client vergibt je beabsichtigter Anlage eine stabile `requestId`. Der Server vergibt die Aufzeichnungs-ID `id` und berechnet die Dauern.

## Wer darf welche Aufzeichnung sehen?

1. Der Host prüft bei jeder Anfrage einschließlich Wiederholungen das angemeldete Konto, die aktive Mitgliedschaft im gewählten Mandanten und den Zugriff auf die gewählte Gesellschaft. Für das Lesen ist eine eigene Leseberechtigung vorgesehen, für das Anlegen zusätzlich eine Schreibberechtigung. Personalverwaltung und Disposition verleihen diese Rechte nicht.
2. [HumanResources](MITARBEITENDE-V1.md) soll über eine schmale, versionierte Abfrage genau eine aktive Person der Gesellschaft zur aktuellen Mitgliedschaft ermitteln. Fehlende, inaktive oder mehrdeutige Zuordnungen schließen den Zugriff aus. Das gilt auch für Eigentümer. Der Client kann weder Person noch Mitgliedschaft vorgeben.
3. TimeTracking bindet Anlage und Abruf an Mandant, Gesellschaft, ermittelte Person und Aufzeichnungs-ID. Nach einem Wechsel der Zuordnung berechtigt die bisherige ID allein zu keinem Zugriff auf Zeiten der früheren Person. Die Zeitgrenzen beschreiben die eigene Aufzeichnung. Sie erzeugen oder ändern keinen Einsatz in der Disposition.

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
- Auch bei gleichzeitigen Anfragen darf pro Schlüssel nur eine Aufzeichnung entstehen. Zuordnung der Anfrage und vollständige Aufzeichnung sind gemeinsam zu bestätigen oder zu verwerfen. Der vorhandene Schlüssel der [Speicherkomponente](../../src/Modules/TimeTracking/Infrastructure/TimeTrackingDbContext.cs) allein leistet diese Wiederholungsprüfung noch nicht. Die Behandlung von Überschneidungen zwischen verschiedenen Aufzeichnungen bleibt gesondert zu entscheiden.

## Fehler und offene Freigaben

| Status | Beispiel |
| --- | --- |
| `400` | Fehlendes Pflichtfeld, zusätzliches Feld, ungültige ID, fehlender Versatz, leere Liste, unbekannte Zeitart, Überschneidung oder Pause außerhalb der Grenzen. |
| `401` | Keine gültige Anmeldung. |
| `403` | Erforderliche Berechtigung oder eindeutige aktive Zuordnung fehlt. |
| `404` | Mandant oder Gesellschaft nicht zugänglich oder die ID bezeichnet keine Aufzeichnung im eigenen Bereich. Fremde und unbekannte Aufzeichnungen ergeben dieselbe Antwort. |
| `409` | Die Anfragekennung ist im selben Bereich bereits mit anderem Inhalt belegt. Die bestätigte Aufzeichnung bleibt unverändert. |

Vor einer Umsetzung sind die Personenzuordnung, die Rechte für Lesen und Anlegen sowie das Verhalten bei einem Zuordnungswechsel während der Anfrage ausdrücklich zu klären. Spätere Integrationstests müssen diese Entscheidungen für getrennte Mandanten, Gesellschaften und Personen sowie parallele Wiederholungen belegen. Für Webhost, zentralen Migrator, Datenbankrollen, Zugriffsrechte und Richtlinien zur Zeilenisolation ist eine separate Laufzeitfreigabe erforderlich. Dieser Entwurf ändert keine bestehenden Rechte.

Außerhalb des Entwurfs liegen Fremderfassung, Änderungen und Löschungen, Aufträge einschließlich der Frage ihrer zeitlichen Deckung, Arbeitszeitmodelle, Lohn, Standort und NFC. Alle Beispieldaten sind synthetisch.
