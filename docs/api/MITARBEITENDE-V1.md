# Mitarbeiterstammdaten · HTTP-Vertrag v1

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}/personnel`. Eine aktive Mitgliedschaft und Zugriff auf die Gesellschaft sind erforderlich. Die Antwort ist mit `no-store` gekennzeichnet.

| Methode und Pfad | Verhalten |
| --- | --- |
| `GET /access` | Freigegebene `companies`, `canEdit`, `canLink` sowie die Rechte für [Abwesenheiten](#abwesenheiten) und [Qualifikationen](#qualifikationen). |
| `GET /companies/{companyId}/employees` | Aktuelle Fassungen. `term` sucht in Name, Tätigkeit und Nummer. `active=true` oder `false` grenzt ein. Maximal 40 Treffer nach ID, `next` als `after` der Folgeseite. `activeCount` und `inactiveCount` zählen vor der Filterung. `workplace` enthält die gültigen Auswahlen. |
| `POST /companies/{companyId}/employees` | Neuanlage mit `number` (1–32 Zeichen, A–Z oder 0–9 am Anfang, danach zusätzlich `._/-`) und `details`. Status muss aktiv sein. Die feste ID ist unabhängig vom Benutzerkonto. |
| `POST /companies/{companyId}/employees/{id}` | Neue Fassung mit `revision` der aktuellen Antwort und vollständigen `details`. Nummer und Stammgesellschaft bleiben fest. |

Beispiel für die Neuanlage ohne Konto

```json
{
  "number": "HH-071",
  "details": {
    "name": "Sina Vogt",
    "job": "Montage",
    "branchId": null,
    "teamId": null,
    "active": true
  }
}
```

Name und Tätigkeit sind Pflichtfelder mit höchstens 120 und 90 Zeichen. Team und Niederlassung müssen zur Gesellschaft und zueinander passen. Die Schreibantwort enthält Nummer, ID, Revision, aktuelle Angaben und den UTC-Änderungszeitpunkt.

`personnel.staff.read` erlaubt das Lesen. Für Änderungen wird zusätzlich `personnel.staff.edit` geprüft. Ohne `personnel.accounts.assign` und Schreibrecht bleiben Kontoliste und Konto-ID verborgen. Der bestehende Bezug bleibt ohne `changeAccount: true` erhalten. Bei ausdrücklicher Änderung muss `membershipId` zu einem aktiven Konto der Gesellschaft gehören oder zum Lösen des Bezugs null sein. Eine Mitgliedschaft darf je Gesellschaft höchstens einer Person zugeordnet sein, auch bei inaktiven Personen. Mandanteninhaber besitzen die Rechte über den bestehenden Eigentümerzugriff.

Fehler liefern 400 bei ungültigen Feldern oder Zuordnungen, 401 ohne gültige Anmeldung, 403 bei fehlendem Recht oder Gesellschaftszugriff, 404 bei fremdem Mandanten oder unbekannter Person und 409 bei belegter Nummer, doppelter Kontozuordnung oder veralteter Fassung. Nach unsicherem Ausgang den Stand lesen und keine Änderung blind wiederholen.

## Abwesenheiten

Basis unter `/companies/{companyId}/employees/{employeeId}/absences`. `canReadAbsences` verlangt `personnel.staff.read` und `personnel.absences.read`. `canEditAbsences` verlangt zusätzlich `personnel.staff.edit` und `personnel.absences.edit`. Der bisherige Eigentümerzugriff gilt weiter. Die Abfrage der Personalstammdaten enthält keine Abwesenheiten.

| Methode und Pfad | Eingabe und Ergebnis |
| --- | --- |
| GET Basis | Alle Fassungen der gewählten Person in dieser Gesellschaft, absteigend nach ID und Revision. Maßgeblich ist die jüngste Fassung je ID. Ein Widerruf setzt den gesamten Eintrag außer Kraft. |
| POST Basis | Direkt die unten gezeigten Felder senden. Der Host speichert Stand 1 mit sofortiger Wirkung auf die Planung. |
| POST `/{id}` | `revision` und vollständige `details` im selben Format. Unveränderte Werte lassen den Stand bestehen. Korrekturen können auch die Art ändern. |
| POST `/{id}/revoke` | Nur `revision`. Der Widerruf fügt eine endgültige Fassung an. Für eine erneute Erfassung eine neue ID anlegen lassen. |

Beispiel für einen Teilzeitraum

```json
{"kind":"school","allDay":false,"from":"2031-10-26","through":"2031-10-26","startAt":"09:15","endAt":"10:00"}
```

- `kind` ist `vacation` (Urlaub), `illness` (Krankheit) oder `school` (Berufsschule). Die Art ist vertraulich. Weitere Felder, Diagnosen, Freitexte und Nachweise sind unzulässig.
- `from` und `through` sind ISO-Daten von 2000 bis 2199 in `Europe/Berlin`. Bei `allDay: true` entfallen die Uhrzeiten oder sind `null`. Der letzte Tag zählt bis zur folgenden lokalen Mitternacht. Bei `false` sind beide Uhrzeiten in `HH:mm` erforderlich. Das Ende ist exklusiv. Fehlende und doppelte Ortszeiten, leere oder umgekehrte Zeiträume ergeben HTTP 400.
- Erfolgreiche Änderungen liefern HTTP 200 mit `id`, `revision`, `details`, `revoked`, `actorMembershipId` und `occurredAt` (UTC). Die Historie verwendet dieselbe Form. Ein veralteter Stand, die Änderung eines widerrufenen Eintrags oder eine weitere wirksame Meldung derselben Art mit identischen Grenzen ergibt HTTP 409. Andere Überschneidungen bleiben separat korrigierbar. In der [Planung](RESSOURCEN-V1.md#verfügbarkeit) wirken sie gemeinsam.

[Bedienung und Grenzen](../user/MITARBEITENDE.md#abwesenheiten-pflegen) · [Ausgeführte Prüfungen](../testing/P05-08-ACCEPTANCE.md)

## Qualifikationen

Die folgenden Pfade beginnen unter `/companies/{companyId}`. Das Verzeichnis prüft den aktuellen Gesellschaftszugriff auch beim Lesen und Verwalten des mandantenweiten Artenkatalogs. Die [Rechte](PERMISSIONS-V1.md) sind getrennt zuweisbar.

| Hinweis in `/access` | Erforderliche Kombination |
| --- | --- |
| `canReadQualifications` | `personnel.staff.read` und `personnel.qualifications.read` |
| `canEditQualifications` | Lesen wie oben, dazu `personnel.staff.edit` und `personnel.qualifications.edit` |
| `canManageQualifications` | Lesen wie oben, dazu `personnel.staff.edit` und `personnel.qualifications.manage` |

| Methode und Pfad | Eingabe und Ergebnis |
| --- | --- |
| GET `/qualification-types` | Alle aktuellen Arten des Mandanten mit `id`, `revision`, `name` und `active`. |
| POST `/qualification-types` | Verwaltung. `name` mit 1–90 Zeichen, neutral und eindeutig auch gegenüber inaktiven Arten. Liefert die aktive Art. |
| POST `/qualification-types/{id}` | Verwaltung. `revision`, `name`, `active`. Neue Fassung derselben Art bei Änderung. |
| GET `/employees/{employeeId}/qualifications` | `types` wie im Katalog und `history` der Person in dieser Gesellschaft. |
| POST `/employees/{employeeId}/qualifications` | Pflege. `qualificationId`, `kindRevision` einer aktiven Art, `validFrom` und `validThrough`. |
| POST `/employees/{employeeId}/qualifications/{id}` | Pflege. Korrektur mit `revision`, `validFrom` und `validThrough`. Person und Art bleiben fest. |
| POST `/employees/{employeeId}/qualifications/{id}/revoke` | Pflege. `revision` der zu widerrufenden Zuordnung. Eine spätere Erteilung erhält eine neue ID. |

Die drei Schreibwege für Zuordnungen liefern jeweils eine Fassung wie in `history`. Sie enthält `id`, `revision`, `qualificationId`, den damaligen `name`, beide Datumswerte, `revoked`, `actorMembershipId` und `occurredAt` (UTC). Je Zuordnung steht die neueste Revision zuerst. Nur diese Fassung kann gelten. Frühere Zeiträume werden durch eine Korrektur oder einen Widerruf nicht wieder aktiv.

Beide ISO-Daten schließen den angegebenen Berliner Kalendertag ein (2000–2199). Beginn darf Ende gleichen. Die obere Zeitgrenze ist die folgende lokale Mitternacht, auch nach einem Tag mit 23 oder 25 Stunden. Bei einer Korrektur von `{"revision":1,"validFrom":"2031-10-25","validThrough":"2031-10-26"}` reicht die neue Fassung bis 27. Oktober 00:00 Uhr Berliner Zeit ausschließlich.

HTTP 400 gilt etwa bei umgekehrtem Zeitraum, 403 bei fehlender Berechtigung und 404 bei unbekannter Person, Art oder Zuordnung im gewählten Kontext. Bei veraltetem Stand, inaktiver Neuauswahl, gleichem Namen, doppeltem unverändertem Zeitraum derselben Art oder bereits widerrufener Zuordnung folgt 409. Vor einer Wiederholung den aktuellen Stand lesen. Die [Disposition](RESSOURCEN-V1.md#pflichtqualifikation) liest keine persönliche Historie.

[Anleitung](../user/MITARBEITENDE.md) · [Wiederherstellung](../operations/RECOVERY.md) · [Prüfprotokoll](../testing/P05-01-ACCEPTANCE.md)
