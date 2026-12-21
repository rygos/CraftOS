# Mitarbeiterstammdaten · HTTP-Vertrag v1

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}/personnel`. Eine aktive Mitgliedschaft und Zugriff auf die Gesellschaft sind erforderlich. Die Antwort ist mit `no-store` gekennzeichnet.

| Methode und Pfad | Verhalten |
| --- | --- |
| `GET /access` | Freigegebene `companies` sowie `canEdit` und `canLink`. |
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

[Anleitung](../user/MITARBEITENDE.md) · [Wiederherstellung](../operations/RECOVERY.md) · [Prüfprotokoll](../testing/P05-01-ACCEPTANCE.md)
