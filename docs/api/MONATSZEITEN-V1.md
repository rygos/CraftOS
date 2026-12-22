# Monatszeiten · HTTP-Vertrag v1

[P05-09 · #241](https://github.com/rygos/CraftOS/issues/241) · [Vertrag](../../src/Modules/TimeTracking/Contracts/TimePeriods.cs) · [Endpunkte](../../src/Api/TimeTrackingEndpoints.cs) · [Bedienung](../user/MONATSZEITEN.md) · [Teilnachweis](../testing/P05-09-MONATSZEITEN.md)

## Zugriff

Die Basis ist `/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}`. Jede Anfrage einschließlich einer Wiederholung braucht die [persönliche Anmeldung](ACCESS-V1.md), die aktuelle Mitgliedschaft, Gesellschaftszugriff und genau eine aktive Person mit eindeutiger Niederlassung. CraftOS ermittelt die Person serverseitig. Für alle Vorgänge ist `timetracking.self.read` erforderlich.

| Pfad relativ zur Basis | Zusätzliches Recht | Ergebnis |
| --- | --- | --- |
| `GET /me/periods/{month}` | `timetracking.self.submit` | Eigener Stand mit Verlauf und ggf. Vorschaukennung |
| `POST /me/periods/{month}` | `timetracking.self.submit` | `{id, version}` |
| `GET /periods?after={id}` | `timetracking.periods.read` | Offene fremde Stände und `canDecide` |
| `POST /periods/{id}/decision` | `timetracking.periods.read` und `timetracking.periods.decide` | `{id, approved}` |

Die [Prüfung](../../src/Modules/TimeTracking/Infrastructure/PeriodReview.cs) verlangt für beide Seiten aktive Konten, aktuelle Gesellschaftszugriffe und dieselbe Zuordnung zur Niederlassung des eingereichten Stands. Konto, Mitgliedschaft und Person müssen sich jeweils unterscheiden. Eine fehlende oder geänderte Zuordnung sperrt die Entscheidung. Das gilt auch für Eigentümer. Die drei Einzelrechte verändern keine Standardrolle und gewähren keinen Zugriff auf Personal- oder Projektakten. Die Übersicht eigener Aufzeichnungen signalisiert die Rechte durch optionale `canSubmitPeriods` und `canReviewPeriods`.

## Einreichung und Entscheidung

1. `month` ist ein abgeschlossener Berliner Monat im Format `YYYY-MM`. Die Antwort enthält `month`, `current`, `items` mit Einreichung und optionaler Entscheidung in absteigender Versionsfolge sowie `blocked` und `preview`. Ein Sperrgrund ersetzt die Vorschaukennung. `Empty` bezeichnet einen leeren Erststand, `Pending` einen offenen Monatsantrag, `Correction` eine offene Korrektur und `Unchanged` den unveränderten genehmigten Stand. Die Korrektur sperrt jeden Monat, den die wirksame **oder** vorgeschlagene Schicht berührt.
2. Senden Sie genau `{"requestId":"<UUID>","preview":"<Kennung der geprüften Vorschau>"}`. Die Vorschau bindet Person, Konto, Mitgliedschaft, Gesellschaft, Niederlassung, Monat, zuletzt eingereichte Version und vollständige Quellen. Der Host berechnet den Stand unter derselben Personensperre wie bei Erfassung, Zuordnung und Korrektur erneut. Höchstens ein Antrag je Person, Gesellschaft und Monat bleibt offen.
3. Die Prüfliste zeigt bis zu 20 offene fremde Einreichungen. Beim ersten Abruf entfällt `after`. Für die nächste Seite verwenden Sie `next`, bis es `null` ist. Einträge enthalten ausschließlich `id`, `month`, `version`, `previousId`, `submittedAt`, `report` und `stale`. Die Referenz ist die UUID des Monatsantrags.
4. Senden Sie die Entscheidung mit eigener UUID und explizitem Wahrheitswert, z. B. `{"requestId":"<UUID>","approved":true}`. Beim Warten auf die Personensperre bleiben Mitgliedschaft, Berechtigungen und Personalzuordnungen durch die vorhandenen Sperren stabil. Danach prüft CraftOS beide Zuordnungen und liest Entscheidung und Konfliktvermerk erneut. Eine spätere Erfassung, Zuordnung oder ein Korrekturantrag im betroffenen Zeitraum hinterlässt in derselben Transaktion einen dauerhaften Konfliktvermerk für den offenen Stand. Auch nach Ablehnung der Korrektur kann dieser Stand nur noch abgelehnt werden. Der neue Antrag erfordert eine frische Vorschau.
5. Jede Einreichung erhält eine fortlaufende Version. `previousId` verweist auf die zuletzt genehmigte Version desselben Monats oder ist `null`. Ein abgelehnter Versuch bleibt im Verlauf erhalten. Entfällt durch eine wirksame Korrektur der letzte Zeitanteil eines genehmigten Monats, ist ein leerer Folgestand möglich.

POST liefert `201` bei Anlage und `200` mit derselben Quittung bei identischer Wiederholung. Die Anfragekennung ist pro Mandant, Gesellschaft, Konto und Vorgangstyp eindeutig. Veränderte Daten bei gleicher Kennung, offene Monate und überholte Vorschauen ergeben `409`. Fehlerhafte Eingaben ergeben `400`. Bei fehlenden Rechten oder persönlicher Zuordnung gilt `403`, bei nicht sichtbaren Zielen `404`. Antworten verwenden `Cache-Control: no-store`.

## Zeitbasis und Abgrenzung

Die [Berechnung](../../src/Modules/TimeTracking/Infrastructure/PeriodRules.cs) übersetzt Anfang und Folgeanfang des Kalendermonats in `Europe/Berlin` einzeln nach UTC. Für `[Anfang, Folgeanfang)` gelten 100-ns-Ticks ohne Rundung. `current` und `report` enthalten `intervals` mit `kind`, `start`, `end` in UTC sowie `totalsTicks` mit Dezimalstrings für `work`, `travel`, `break` und `gaps`. Lücken zählen nur innerhalb einer erfassten Schicht. Arbeit am 31. Januar ab 23:30 Uhr bis 1. Februar um 00:15 Uhr zählt 30 Minuten im Januar und 15 Minuten im Februar.

Die [internen Quellen](../../src/Modules/TimeTracking/Infrastructure/PeriodState.cs) halten Aufzeichnungs-ID, wirksame Korrekturversion und -referenz, Abschnittspositionen und auch ausgeblendete Zuordnungsreferenzen mit exakt geschnittenen Grenzen fest. Auftragszeit ist eine Teilmenge der Arbeit. Beide Ansichten lassen Quellen, Projektangaben, Abrechenbarkeit, Personendaten aus dem Verzeichnis und Korrekturgründe weg. Die Einreichung und die abschließende Entscheidung werden getrennt angefügt. Es erfolgen weder Soll- und Regelbewertung noch Umrechnung in gerundete Stunden, Projekt-Ist, Lohn, Rechnung oder externe Zustellung.
