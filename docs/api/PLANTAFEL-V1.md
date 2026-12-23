# Plantafel · HTTP-Vertrag v1

Die Plantafel verwendet die [Kalenderrouten](KALENDER-V1.md) unter `/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/appointments`. Der Einstieg in der Navigation erfordert `scheduling.dispatch.read`. `scheduling.dispatch.central` erweitert den erlaubten Standortbereich auf alle Niederlassungen der jeweiligen Gesellschaft. Ohne dieses Zusatzrecht gilt der Standort der aktiven, mit der Mitgliedschaft verbundenen Person. Nur freigegebene Personal- und Einsatzorte erscheinen in den Listen. Für eigene Termine gelten weiterhin der persönliche Kalender und die private Sicht. Übergreifende Betriebseinträge setzen das Betriebskalenderrecht voraus.

GET mit `from` und `days` liefert die jeweiligen Intervalle ab Berliner Mitternacht. Der Montag eröffnet die Woche. GET `/{id}` liest eine einzelne aktuelle Belegung. Ein privater Fremdeintrag ist über seinen Schlüssel nicht auflösbar.

POST `/{id}/move` nimmt `revision`, `day`, `at` sowie die Zielwerte `branchId` und `employeeId` entgegen. Zeitangaben sind ein ISO-Datum und eine Berliner Uhrzeit HH:mm. Eine leere Personalzuordnung bedeutet Betriebskalender und erfordert dessen Schreibrecht. Der Server erhält die Dauer und Ursprungszeitzone. Verdeckte Ausgangswerte und Kundendaten kommen aus der gespeicherten Fassung. Übermittelte Zusatzfelder werden abgewiesen.

Eine erfolgreiche Verschiebung liefert die neue Fassung. Der Client übernimmt keine unbestätigten Koordinaten. 400 sperrt unzulässige Zeit- und Zielwerte. 403 gilt bei fehlender Befugnis und 404 bei einer unsichtbaren Ausgangsbelegung. Bei 409 lädt die Oberfläche den gültigen Stand erneut. Gleichzeitige Eingaben besitzen nur einen zulässigen Nachfolger.

## Pflichtqualifikation

Mit den [Ressourcenrechten für Buchung und Auswahl](RESSOURCEN-V1.md#pflichtqualifikation) enthält die Liste zusätzlich `qualificationTypes` (aktive ID und Name). Bearbeitbare Ressourcenbuchungen enthalten `qualification.required` und `qualification.currentId`. Bei fehlender oder inzwischen inaktiver Auswahl ist die ID leer. `required: true` bleibt bei einer bestehenden Pflicht gesetzt. Bei fehlender Deckung erscheint bei entsprechendem Lese- und Auswahlrecht `qualificationReview: true` auch am einzeln abgerufenen künftigen Einsatz.

Für eine bestehende Ressourcenbuchung akzeptieren `POST /{id}/move` und `POST /{id}` zusätzlich `requiredQualificationId` neben `revision`. Eine aktive Kennung setzt oder ersetzt die Pflicht. Weglassen oder `null` erhält die Anforderung. Eine leere UUID, eine Wahl bei einem einfachen Kalendereintrag oder bei Absage ergibt 400. Für die Auswahl fehlen ohne das Zusatzrecht die Befugnisse (403). Eine inaktive Neuauswahl oder fehlende durchgehende Gültigkeit ergibt 409. Das übrige Team, Material und die weiteren Bedingungen bleiben gebunden.

## Manuelle Routenvorschau

`POST /api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/routes/preview` ist eine lesende Berechnung mit `scheduling.dispatch.read` für eine freigegebene Gesellschaft. Keine zusätzlichen Rechte, Tabellen oder externen Dienste. Die Eingabe enthält ausschließlich diese Felder.

| Feld | Bedeutung |
| --- | --- |
| `day` | Ein ISO-Datum von 2000 bis 2199 in Europe/Berlin. |
| `stops` | Zwei bis sechs Einträge mit eindeutiger lokaler Kennung `stop` (A bis F), `earliestStart` und `latestEnd` (HH:mm am gleichen Tag) sowie positiver ganzzahliger `serviceMinutes`. Der Beginn liegt vor dem Ende. Doppelte und fehlende Ortszeiten sind unzulässig. |
| `legs` | Genau ein Eintrag pro geordnetem Paar verschiedener Stopps mit `from` und `to`. Entweder nichtnegative ganzzahlige `minutes` oder ausdrücklich `unreachable: true` ohne Minutenwert. Die Gegenrichtung wird separat angegeben. |

Die Antwort enthält `source: "manual"` und `plan`. Eine vollständige Reihenfolge minimiert die Summe der Fahrminuten zwischen Stopps. Warten ist erlaubt. Bei Gleichstand gewinnt die alphabetisch erste Folge. Anfahrt und Rückfahrt entfallen. Jeder Stopp muss spätestens zum angegebenen Ende abgeschlossen sein. Der Plan enthält `travelMinutes`, `waitMinutes` und `visits` mit `stop`, `startUtc`, `endUtc` sowie den jeweiligen Fahr- und Warteminuten vor dem Stopp. Für den ersten Stopp sind beide Werte 0.

Bei vollständiger Eingabe ohne zulässige Reihenfolge gilt HTTP 200 mit `plan: null`. Fehlende, widersprüchliche oder doppelte Verbindungen ergeben HTTP 400, fehlende Dispositions- oder Gesellschaftsrechte HTTP 403. Keine Adressen, Termin- oder Personenkennungen, keine Verfügbarkeitsprüfung und keine automatische Buchung. [Beispiele und Tests](../testing/P05-11-ROUTENVORSCHAU.md)

[Anleitung](../user/PLANTAFEL.md) · [Wiederherstellung](../operations/RECOVERY.md) · [Prüfprotokoll](../testing/P05-03-ACCEPTANCE.md)

## Lokale Routenvorschau

`GET /api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/routes/local` liefert bei aktiver [Testkonfiguration](../testing/P05-11-OSRM.md) die Version `monaco-2026-01` und die eindeutigen öffentlichen Adressen unter `addresses`. Ohne Profil gilt `version: null` mit leerer Liste. Beide Aufrufe erfordern `scheduling.dispatch.read` in der gewählten Gesellschaft. Keine zusätzlichen Rollen.

`POST` auf dieselbe URL erwartet `day` und zwei bis sechs `stops`. Jeder Eintrag enthält `window` mit den Feldern eines manuellen Stopps sowie `address` mit `postcode`, `street` und `houseNumber`. Die [Verträge](../../src/Modules/Scheduling/Contracts/LocalRoute.cs) erlauben keine weiteren Felder. Bei abgeschaltetem Profil gilt HTTP 503. Ungültige Eingaben ergeben 400, fehlende Rechte 403. Die lokale Vorschau ändert keine Belegungen.

Eine erfolgreiche Abfrage liefert `source` mit der Profilversion und `state`. Bei `complete` enthält `plan` die Besuche mit lokalen Stoppkennungen und UTC-Zeiten wie bei der manuellen Vorschau. Die Dauern heißen hier `travelSeconds` und `waitSeconds` und enthalten Zehntelsekunden. Ohne zulässige Folge bleibt `plan` leer. Für `missing` (kein Ort), `invalid` (mehrdeutig oder unplausible Matrix) und `unavailable` (Ausfall, Zeitüberschreitung oder Schätzung) gilt immer `plan: null`. Einen früheren Vorschlag vor der nächsten Abfrage ausblenden.
