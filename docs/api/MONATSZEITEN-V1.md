# Monatszeiten · HTTP-Vertrag v1

[P05-09 · #241](https://github.com/rygos/CraftOS/issues/241) · [Vertrag](../../src/Modules/TimeTracking/Contracts/TimePeriods.cs) · [Endpunkte](../../src/Api/TimeTrackingEndpoints.cs) · [Bedienung](../user/MONATSZEITEN.md) · [Teilnachweis](../testing/P05-09-MONATSZEITEN.md)

## Zugriff

Die Basis ist `/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}`. Jede Anfrage einschließlich einer Wiederholung braucht die [persönliche Anmeldung](ACCESS-V1.md), die aktuelle Mitgliedschaft, Gesellschaftszugriff und genau eine aktive Person mit eindeutiger Niederlassung. CraftOS ermittelt die Person serverseitig. Für alle Vorgänge ist `timetracking.self.read` erforderlich.

| Pfad relativ zur Basis | Zusätzliches Recht | Ergebnis |
| --- | --- | --- |
| `GET /me/periods/{month}` | `timetracking.self.submit` | Eigener Stand mit Verlauf und ggf. Vorschaukennung |
| `POST /me/periods/{month}` | `timetracking.self.submit` | `{id, version}` |
| `POST /me/periods/{id}/withdraw` | `timetracking.self.submit` | `{id, version}` der zurückgenommenen Einreichung |
| `GET /periods?after={id}` | `timetracking.periods.read` | Offene fremde Stände und `canDecide` |
| `POST /periods/{id}/decision` | `timetracking.periods.read` und `timetracking.periods.decide` | `{id, approved}` |

Die [Prüfung](../../src/Modules/TimeTracking/Infrastructure/PeriodReview.cs) verlangt für beide Seiten aktive Konten, aktuelle Gesellschaftszugriffe und dieselbe Zuordnung zur Niederlassung des eingereichten Stands. Konto, Mitgliedschaft und Person müssen sich jeweils unterscheiden. Eine fehlende oder geänderte Zuordnung sperrt die Entscheidung. Das gilt auch für Eigentümer. Die drei Einzelrechte verändern keine Standardrolle und gewähren keinen Zugriff auf Personal- oder Projektakten. Die Übersicht eigener Aufzeichnungen signalisiert die Rechte durch optionale `canSubmitPeriods` und `canReviewPeriods`.

## Einreichung und Entscheidung

1. `month` ist ein abgeschlossener Berliner Monat im Format `YYYY-MM`. Die Antwort enthält `month`, `current`, `items` mit Einreichung und optionaler Entscheidung in absteigender Versionsfolge sowie `blocked` und `preview`. Ein Sperrgrund ersetzt die Vorschaukennung. `Empty` bezeichnet einen leeren Erststand, `Pending` einen offenen Monatsantrag, `Correction` eine offene Korrektur und `Unchanged` den unveränderten genehmigten Stand. Die Korrektur sperrt jeden Monat, den die wirksame **oder** vorgeschlagene Schicht berührt. Nach einer Rücknahme entfällt diese Sperre ohne Änderung der wirksamen Zeiten.
2. Senden Sie genau `{"requestId":"<UUID>","preview":"<Kennung der geprüften Vorschau>"}`. Die Vorschau bindet Person, Konto, Mitgliedschaft, Gesellschaft, Niederlassung, Monat, zuletzt eingereichte Version und vollständige Quellen. Der Host berechnet den Stand unter derselben Personensperre wie bei Erfassung, Zuordnung und Korrektur erneut. Höchstens ein Antrag je Person, Gesellschaft und Monat bleibt offen.
3. Die Prüfliste zeigt bis zu 20 offene fremde Einreichungen. Beim ersten Abruf entfällt `after`. Für die nächste Seite verwenden Sie `next`, bis es `null` ist. Einträge enthalten ausschließlich `id`, `month`, `version`, `previousId`, `submittedAt`, `report` und `stale`. Die Referenz ist die UUID des Monatsantrags.
4. Senden Sie die Entscheidung mit eigener UUID und explizitem Wahrheitswert, z. B. `{"requestId":"<UUID>","approved":true}`. Beim Warten auf die Personensperre bleiben Mitgliedschaft, Berechtigungen und Personalzuordnungen durch die vorhandenen Sperren stabil. Danach prüft CraftOS beide Zuordnungen und liest Entscheidung, Rücknahme und Konfliktvermerk erneut. Eine spätere Erfassung, Zuordnung oder ein Korrekturantrag im betroffenen Zeitraum hinterlässt in derselben Transaktion einen dauerhaften Konfliktvermerk für den offenen Stand. Auch nach Ablehnung oder [Rücknahme der offenen Einzelkorrektur](ZEITKORREKTUREN-V1.md) bleibt für die prüfende Person nur die Ablehnung des überholten Stands. Der neue Antrag erfordert eine frische Vorschau.
5. Jede Einreichung erhält eine fortlaufende Version. `previousId` verweist auf die zuletzt genehmigte Version desselben Monats oder ist `null`. Abgelehnte und zurückgenommene Versuche bleiben im Verlauf erhalten. Entfällt durch eine wirksame Korrektur der letzte Zeitanteil eines genehmigten Monats, ist ein leerer Folgestand möglich.

## Eigene Rücknahme

Der eigene Verlauf enthält je Version `submission`, `decision`, `withdrawnAt` und `canWithdraw`. Nur bei `canWithdraw: true` kann das ursprüngliche Konto den offenen Antrag mit `POST /me/periods/{id}/withdraw` und genau `{"requestId":"<UUID>"}` zurücknehmen. Die aktive Person, Mitgliedschaft, Gesellschaft und der Mandant müssen weiterhin übereinstimmen. Ein Wechsel der Niederlassung ist dabei zulässig. Weder die frühere noch die neue Niederlassung darf nach dem Wechsel über den alten Antrag entscheiden.

Die Rücknahme setzt im Verlauf `withdrawnAt` auf den UTC-Zeitpunkt und lässt `decision` bei `null`. Eine neue Einreichung benötigt eine frische Vorschau und erhält eine eigene Version mit der aktuellen Niederlassung. Rücknahme und Entscheidung verwenden dieselbe Personensperre. Der zuerst abgeschlossene Vorgang bleibt erhalten. Ein konkurrierender anderer Abschluss ergibt `409`.

## Antworten

POST liefert `201` bei Anlage und `200` mit derselben Quittung bei identischer Wiederholung. Die Anfragekennung ist pro Mandant, Gesellschaft, Konto und Vorgangstyp eindeutig. Veränderte Daten bei gleicher Kennung, offene Monate und überholte Vorschauen ergeben `409`. Fehlerhafte Eingaben ergeben `400`. Bei fehlenden Rechten oder persönlicher Zuordnung gilt `403`, bei nicht sichtbaren Zielen `404`. Antworten verwenden `Cache-Control: no-store`.

## Zeitbasis und Abgrenzung

Die [Berechnung](../../src/Modules/TimeTracking/Infrastructure/PeriodRules.cs) übersetzt Anfang und Folgeanfang des Kalendermonats in `Europe/Berlin` einzeln nach UTC. Für `[Anfang, Folgeanfang)` gelten 100-ns-Ticks ohne Rundung. `current` und `report` enthalten `intervals` mit `kind`, `start`, `end` in UTC sowie `totalsTicks` mit Dezimalstrings für `work`, `travel`, `break` und `gaps`. Lücken zählen nur innerhalb einer erfassten Schicht. Arbeit am 31. Januar ab 23:30 Uhr bis 1. Februar um 00:15 Uhr zählt 30 Minuten im Januar und 15 Minuten im Februar.

Die [internen Quellen](../../src/Modules/TimeTracking/Infrastructure/PeriodState.cs) halten Aufzeichnungs-ID, wirksame Korrekturversion und -referenz, Abschnittspositionen und auch ausgeblendete Zuordnungsreferenzen mit exakt geschnittenen Grenzen fest. Auftragszeit ist eine Teilmenge der Arbeit. Beide Ansichten lassen Quellen, Projektangaben, Abrechenbarkeit, Personendaten aus dem Verzeichnis und Korrekturgründe weg. Einreichung, Entscheidung und Rücknahme werden getrennt angefügt. Es erfolgen weder Soll- und Regelbewertung noch Umrechnung in gerundete Stunden, Projekt-Ist, Lohn, Rechnung oder externe Zustellung.

Die [interne Monatsübergabe](MONATSUEBERGABE-V1.md) hat eigene Empfänger, Berechtigungen und Belege. Eine Genehmigung stellt die beiden Zustellaufträge bereit.
