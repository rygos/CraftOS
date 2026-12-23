# Mandanten-API v1

P01-01 · [REQ-M32-L1274](../requirements/MASTER-PROMPT.md#L1274) · [HTTP-Adapter](../../src/Api/TenantEndpoints.cs) · [Modulvertrag](../../src/Modules/Tenancy/Contracts/Tenants.cs)

Basis `/api/v1/tenants`. Routen in `/openapi/v1.json` unter `Development`. Eine [Sitzung oder ein API-Zugang](ACCESS-V1.md) oder der [lokale Testzugang](../operations/LOCAL-BACKEND.md#lokale-testkonten) wird als `Authorization: Bearer …` übergeben, nicht als Cookie, URL-Parameter oder Konto-ID. API-Zugänge erlauben nur die Einzelansicht ihres Mandanten ohne Mitglieder. Jede Anfrage benötigt eine gültige Identität. Die Auswahl ist kein dauerhaft gespeicherter Sitzungskontext. Antworten sind mit `Cache-Control: no-store` gekennzeichnet. Keine automatische Weiterleitung oder Wiederholung durch die Web-App.

Für Gruppen, Gesellschaften, Niederlassungen und Lesefreigaben gilt der [Organisationsvertrag](ORGANIZATION-V1.md). Änderungen dort und an Mitgliedschaften teilen sich dieselbe Mandantenrevision.

| Methode und relativer Pfad | Eingabe | Erfolg |
| --- | --- | --- |
| `GET` Basis | keine | `200` mit `userId` und `tenantIds` (UUID-Array, ggf. leer); nur eigene Zuordnungen, keine Stammdaten. |
| `GET /choices` | optional `after` | Eigene Mandantennamen und ID in [Seiten zu zwölf Einträgen](DASHBOARD-V1.md). |
| `GET /{id}/workspace` | Mandanten-ID | [Möglichkeiten zur Navigation](DASHBOARD-V1.md), ohne fachliche Daten. |
| `POST` Basis | JSON `requestId` (neue, nicht leere UUID je Anlage), `name` | `201` mit `Location` und Mandant. Das anlegende Konto wird erstes Mitglied mit Verwaltung. |
| `GET /{id}` | angeforderte Mandanten-ID | `200` mit Mandant nach Prüfung der aktuellen Mitgliedschaft. |
| `PUT /{id}` | JSON `name` und `revision` | `200` mit aktualisiertem Mandanten. |
| `PUT /{id}/members/{userId}?revision=N` | Konto-ID und aktueller Stand, kein Body nötig | `200` mit Mandant nach Aufnahme eines aktiven [Benutzerkontos](USERS-V1.md). |
| `DELETE /{id}/members/{userId}?revision=N` | Konto-ID und aktueller Stand | `200` mit Mandant nach Entzug. |

Die Mandantenansicht besteht aus `id` (UUID), `name` (Text), `revision` (positive Ganzzahl ab 1), `canManage`, `canRename`, `canEditGroups` (jeweils Boolean) und `members` (Array von Konto-UUIDs, für Leser immer leer). Nur die Verwaltung erhält die Liste. Additiv liefert `memberIdentities` eine Liste aus `id`, `displayName` und dem unveränderlichen `handle`, ausschließlich für aktive Konten aus der bereits autorisierten, aktuellen Mitgliederliste. Nicht verfügbare Konten behalten ihre UUID in `members`, jedoch ohne Namensdaten. Namen werden je Anfrage anhand der aktuellen Kontodaten gelesen; eine Namensänderung erhöht nicht die Mandantenrevision. Leser, delegierte Rechte und API-Lesezugänge erhalten eine leere `memberIdentities`-Liste. Es gibt keinen zusätzlichen Verzeichniszugriff. In der Oberfläche steht der Anzeigename vor Benutzername und weiterhin kopierbarer UUID; identische Namen sind anhand des Benutzernamens unterscheidbar. Die beiden [delegierbaren Rechte](PERMISSIONS-V1.md) erweitern den Lesezugang. Beim API-Lesezugang sind alle drei Schalter aus. Der Name darf nach Entfernen äußerer Leerzeichen 1–120 UTF-16-Codeeinheiten enthalten. Steuerzeichen sind auch am Rand unzulässig. Namen sind keine Schlüssel. Zusätzliche JSON-Felder in Anlage und Umbenennung sind nicht zulässig. Keine durch den Client gesetzten Rechte, Eigentümer oder Mandanten-IDs bei der Anlage.

## Fehler und Wiederholungen

| Status | Bedeutung |
| --- | --- |
| `400` | Formfehler, ungültiger Name, leere Request-ID, unbekanntes oder gesperrtes Konto bei Aufnahme oder fehlender erforderlicher Query-Parameter. |
| `401` | Fehlender, abgelaufener oder nicht aktivierter Zugang. `WWW-Authenticate: Bearer`. |
| `403` | Zugehörigkeit allein berechtigt nicht zur Verwaltung. |
| `404` | Unbekannter oder nicht zugänglicher Mandant; keine Unterscheidung nach außen. Ungültige UUID-Routen werden nicht gebunden. |
| `409` | Abweichende Revision, bereits vergebene Request-ID desselben Kontos (auch bei geändertem Inhalt), bereits bestehende bzw. fehlende Mitgliedschaft oder Änderung der eigenen Verwaltung. |
| `503` | Datenbankoperation nicht möglich. Vor Wiederholung aktuellen Stand abrufen. |

Für denselben Anlageversuch dieselbe `requestId` beibehalten. Es wird kein zweiter Mandant erzeugt und keine frühere Antwort nachgespielt. Erfolgreiche Änderungen erhöhen die Revision um eins; bei paralleler Änderung gewinnt nur ein Aufruf. Fehler benötigen keinen auswertbaren Nachrichtentext. Die Clients zeigen eigene Meldungen an. [Grenzen und Prüfungen](../security/TENANT-ISOLATION.md).
