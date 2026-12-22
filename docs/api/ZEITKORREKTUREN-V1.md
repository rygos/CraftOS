# Zeitkorrekturen · HTTP-Vertrag v1

[P05-09 · #236](https://github.com/rygos/CraftOS/issues/236) · [Eigene Zeiten](EIGENERFASSUNG-V1.md) · [Vertrag](../../src/Modules/TimeTracking/Contracts/TimeCorrections.cs) · [Endpunkte](../../src/Api/TimeTrackingEndpoints.cs) · [Bedienung](../user/ZEITKORREKTUREN.md) · [Teilabnahme](../testing/P05-09-ZEITKORREKTUREN.md)

Die Verwaltung betrifft ausschließlich das Ende des chronologisch letzten Arbeitsabschnitts einer eigenen Aufzeichnung. Eine Genehmigung ändert die wirksame Arbeitszeit. Alle [Auftragszuordnungen](AUFTRAGSZEITEN-V1.md) bleiben unverändert und ungeprüft. Eine Korrektur löst weder eine [Monatsfreigabe](MONATSZEITEN-V1.md) noch eine Übergabe an Lohn, Rechnung oder Projekt-Ist aus.

## Zugriff

Alle Aufrufe einschließlich Wiederholungen erfordern eine [persönliche Anmeldung](ACCESS-V1.md), Mitgliedschaft, Gesellschaftszugriff und die eindeutige, aktive Verknüpfung der eigenen Mitgliedschaft mit einer Person in dieser Gesellschaft. Die Zuordnung wird serverseitig bestimmt. Es gibt keine Personenauswahl. Die Rechte sind einzeln zuweisbar.

| Vorgang | Erforderliche Rechte |
| --- | --- |
| Eigener Verlauf | `timetracking.self.read`, `timetracking.self.correct` |
| Eigener Antrag oder Rücknahme | Zusätzlich `timetracking.self.write` |
| Offene fremde Anträge | `timetracking.self.read`, `timetracking.corrections.read` |
| Entscheiden | Zusätzlich zum Lesen fremder Anträge `timetracking.corrections.decide` |

Die [Organisationsprüfung](../../src/Host/Web/TimeCorrectionScope.cs) verlangt für den Antrag eine aktuelle, eindeutige Niederlassung. Für die Prüfung müssen beide Konten aktiv, die Mitgliedschaften und Gesellschaftszugriffe aktuell und beide [Personen](../../src/Modules/HumanResources/Infrastructure/TimeTrackingEmployee.cs) weiter der Niederlassung des Antrags zugeordnet sein. Eine Teamzuordnung ersetzt keine Niederlassung. Bei einem Wechsel bleibt die Entscheidung gesperrt, solange die ursprüngliche Zuordnung fehlt. Die Rücknahme durch die antragstellende Person erfordert dasselbe Konto, dieselbe Mitgliedschaft und unverändert dieselbe eindeutig aktive Person in Mandant und Gesellschaft. Die aktuelle Niederlassung ist dafür unerheblich. Auch Eigentümer können eigene Anträge weder genehmigen noch ablehnen. Konto, Mitgliedschaft und Person der prüfenden Seite müssen sich jeweils von der beantragenden Seite unterscheiden. Der Vorgang gewährt keinen Zugriff auf das Personalverzeichnis.

## Anfragen

Basis `/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}`. Alle IDs sind UUIDs ungleich der Null-UUID. Antworten verwenden `Cache-Control: no-store`.

| Methode und Pfad relativ zur Basis | Ergebnis |
| --- | --- |
| `GET /me/timesheets/{id}/corrections` | `200` mit `original`, `effective` (je eine vollständige [Aufzeichnung](EIGENERFASSUNG-V1.md)), `version`, `workStart`, `workEnd`, `canRequest` und `items` in absteigender Antragsfolge. Ohne Arbeit sind beide Arbeitsgrenzen `null`. Ein Eintrag enthält `request`, `decision` (`approved` und `decidedAt` oder `null`), `withdrawnAt` (UTC-Zeitpunkt oder `null`) und `canWithdraw`. Nur wenn `decision` und `withdrawnAt` beide `null` sind, ist der Antrag offen. |
| `POST /me/timesheets/{id}/corrections` | Einen Antrag anlegen. `201` mit der Antrags-ID in `id`. |
| `POST /me/timesheets/{id}/corrections/{correctionId}/withdraw` | Offenen eigenen Antrag zurücknehmen. Der Körper enthält nur `{"requestId":"33333333-3333-4333-8333-333333333333"}`. `201` mit der Antrags-ID in `id`. |
| `GET /corrections` | `200` mit `canDecide`, `items` und `next`. Bis zu 20 offene, aktuell prüfbare Vorschläge nach aufsteigender Antrags-ID. Bei `next` ungleich `null` mit `?after={next}` fortsetzen. |
| `POST /corrections/{id}/decision` | Über die angegebene Antrags-ID einmal entscheiden. `201` mit `id` und `approved`. |

Ein Vorschlag enthält ausschließlich `id`, `baseVersion`, `start` (Beginn des letzten Arbeitsabschnitts), `previousEnd`, `proposedEnd`, `reason` und `requestedAt`. Die Prüfliste enthält weder die vollständige Aufzeichnung noch Personal-, Kunden- oder Projektfelder. Der Server hält Akteur, Zeit und Anfragekennung fest. Die ursprüngliche Mitgliedschaft bleibt über den Antrag nachvollziehbar. Der Verlauf liefert keine internen Kontokennungen.

Beispiel für die erste Änderung einer synthetischen Aufzeichnung von 08:00 bis 10:00 in Berlin am 25.04.2028

```json
{
  "requestId": "11111111-1111-4111-8111-111111111111",
  "baseVersion": 0,
  "end": "2028-04-25T09:30:00+02:00",
  "reason": "Montage früher beendet"
}
```

Die zweite Person sendet an die Entscheidungsadresse des Antrags eine eigene Anfragekennung. Eine Ablehnung verwendet ausdrücklich `false`.

```json
{
  "requestId": "22222222-2222-4222-8222-222222222222",
  "approved": true
}
```

## Stand und Grenzen

- Der ursprüngliche Stand hat Version 0. Nur die Genehmigung erhöht die wirksame Version um eins. Die [Projektion](../../src/Modules/TimeTracking/Infrastructure/EffectiveShifts.cs) verwendet Original und jüngste Genehmigung für Detail, Übersicht, Überschneidungsprüfung und Auftragsdeckung. Ein offener, zurückgenommener oder abgelehnter Antrag hat keine Auswirkung auf Zeiten und Summen.
- `baseVersion` muss dem wirksamen Stand entsprechen. Pro Aufzeichnung kann nur ein Antrag offen sein. `reason` ist nach Entfernen äußeren Leerraums 1 bis 240 UTF-16-Codeeinheiten lang. Steuerzeichen sind ausgeschlossen. Nur die sachliche Zeitabweichung angeben.
- Das geänderte Ende ist ein absoluter Zeitpunkt mit Sekunden, explizitem UTC-Versatz oder `Z` und höchstens sieben Nachkommastellen. Die Antwort zeigt UTC. Ein Tick entspricht 100 ns. Das Ende muss sich ändern und strikt nach dem Beginn liegen. Ein späterer Abschnitt darf direkt anschließen. Fahrt, Pause und alle übrigen Abschnitte bleiben erhalten. Endete die letzte Arbeit am ursprünglichen Aufzeichnungsende, bewegt sich dieses Ende mit. Sonst bleibt die äußere Grenze einschließlich einer nachfolgenden Lücke bestehen.
- Die [Antragsprüfung](../../src/Modules/TimeTracking/Infrastructure/TimeCorrections.cs) vergleicht den gesamten wirksamen Aufzeichnungszeitraum mit den übrigen Zeiten derselben Person. Auch derzeit unsichtbare Zuordnungen müssen vollständig von Arbeit gedeckt sein. Eine Zuordnung darf genau am neuen Arbeitsende enden.
- Erfassung, Zuordnung, Antrag, Rücknahme und [Entscheidung](../../src/Modules/TimeTracking/Infrastructure/CorrectionReview.cs) verwenden dieselbe Personensperre. Eine später kollidierende Aufzeichnung oder jede neue Zuordnung dieser Aufzeichnung hinterlegt in derselben Transaktion einen unveränderlichen Konfliktvermerk. Der Vermerk enthält nur Mandant, Gesellschaft und Antrag. Die Genehmigung prüft nach dem Warten die aktuellen Bindungen, den freigegebenen Berechtigungskontext, Version und Konflikte. Die prüfende Seite liest keine fremden Auftragszeiten. Nach Konflikt kann sie ablehnen. Anschließend ist ein neuer Antrag mit erneuter Deckungsprüfung möglich.
- Rücknahme und Entscheidung schließen sich aus. Wer zuerst abschließt, bestimmt den Verlauf. Eine Rücknahme bleibt als eigener Eintrag beim Antrag erhalten. Sie entfernt ihn aus der Prüfliste und gibt den Platz für einen neuen Antrag zur aktuellen Version frei. Die Niederlassung wird beim neuen Antrag erneut ermittelt.
- Für eine Wiederholung denselben Inhalt mit derselben `requestId` im selben Bereich senden. Die Bestätigung hat dann Status `200`, auch nach einer Entscheidung. Für den Antrag zählen Aufzeichnung, antragstellende Person und Bindung, Ausgangsversion, absoluter Zeitpunkt und bereinigte Begründung. Eine Rücknahme kann nur für den ursprünglichen Antrag wiederholt werden, auch nach einem Folgeantrag. Für die Entscheidung zählen Antrag, prüfende Person und Bindung sowie Ergebnis. Ein neuer Vorgang braucht eine neue Kennung. Die Wiederholung der ursprünglichen Zeiterfassung bestätigt immer das Original.

## Fehlerrückgaben

| Status | Bedeutung |
| --- | --- |
| `400` | Fehlendes, unbekanntes oder ungültiges Feld, keine Arbeit, unverändertes Ende oder ungültiger Abschnitt. |
| `401` | Anmeldung fehlt oder ist ungültig. |
| `403` | Erforderliches Recht oder eigene eindeutige aktive Zuordnung für den Vorgang fehlt. |
| `404` | Gesellschaft, Aufzeichnung oder Antrag nicht im zugänglichen Bereich, einschließlich eigener Anträge im Prüfpfad. |
| `409` | Abweichende Wiederholung, falscher Stand, bereits offener Antrag, bereits erfolgte Entscheidung oder Rücknahme, zeitlicher Konflikt. Keine Daten zu anderen Vorgängen im Fehler. |
| `413` | Über 65 536 Bytes im persönlichen Erfassungspfad bzw. 4 096 Bytes im Entscheidungspfad. |
