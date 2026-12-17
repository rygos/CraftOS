# Organisations-API v1

[P01-02](../project/BACKLOG.md#p01-02) · [P01-03](../project/BACKLOG.md#p01-03) · [HTTP-Adapter](../../src/Api/OrganizationEndpoints.cs) · [Modulvertrag](../../src/Modules/Tenancy/Contracts/Organizations.cs)

Basis `/api/v1/tenants/{tenantId}/organization`. Es gelten der [Zugang und die Fehlercodes der Mandanten-API](TENANCY-V1.md). Der Client gibt ausschließlich die gewünschte Auswahl an. Alle IDs sind UUIDs. Jeder Schreibaufruf hat ein JSON-Objekt mit der zuletzt gelesenen `revision` des Mandanten und den unten genannten Feldern. Weitere Felder werden abgewiesen. Änderungen benötigen die Mandantenverwaltung. Die beiden Schreiboperationen unter `/groups` sind zusätzlich mit dem [Recht `groups.edit`](PERMISSIONS-V1.md) erlaubt. Die Serverantwort hat bei Erfolg immer Status 200 und liefert die aktuelle Ansicht.

| Methode und relativer Pfad | Eingabe oder Wirkung |
| --- | --- |
| `GET` Basis | Verzeichnis mit sichtbaren Gruppen und freigegebenen Gesellschaften |
| `POST /groups`, `PUT /groups/{groupId}` | `name` legt eine Gruppe an oder benennt sie um |
| `POST /companies`, `PUT /companies/{companyId}` | `name`, `legalForm`, `seat` und optional `groupId`. Ein fehlender oder leerer Wert (`null`) hebt die Gruppenbindung auf. PUT ersetzt alle diese Felder. |
| `GET /companies/{companyId}` | Verzeichnis mit ausgewählter Gesellschaft, Rechtsdaten und Niederlassungen |
| `POST /companies/{companyId}/branches`, `PUT /companies/{companyId}/branches/{branchId}` | `name` und `code` für eine Niederlassung |
| `POST /companies/{companyId}/departments`, `PUT /companies/{companyId}/departments/{departmentId}` | `name` und optional `branchId` für eine Abteilung |
| `POST /companies/{companyId}/teams`, `PUT /companies/{companyId}/teams/{teamId}` | `name` und optional `departmentId` für ein Team |
| `PUT /companies/{companyId}/members/{userId}`, `DELETE` auf demselben Pfad | Nur `revision` im JSON-Body. Erteilt oder entzieht einem bestehenden Mandantenmitglied das Leserecht. |

Namen, Rechtsform und Sitz sind nach dem Trimmen 1 bis 120 UTF-16-Codeeinheiten lang und enthalten keine Steuerzeichen. Ein Niederlassungskürzel hat 1 bis 24 Zeichen aus A–Z, 0–9, Bindestrich und Unterstrich. Der Server trimmt es und wandelt Kleinbuchstaben in Großbuchstaben um. Es ist pro Gesellschaft eindeutig.

Die Antwort enthält `revision`, `groups` mit `id` und `name`, `companies` mit `id`, `name` und `groupId` sowie `selected`. Beim Verzeichnis und nach einer Gruppenänderung ist `selected` gleich `null`. Sonst enthält es die Gesellschaftsfelder, `legalForm`, `seat`, `branches` mit `id`, `code`, `name` sowie `access`. Nur die Verwaltung erhält dort je weiterem Mandantenmitglied `userId` und `canRead`. Für Leser bleibt das Array leer.

In `selected` stehen außerdem `departments` mit `id`, `name` und `branchId` sowie `teams` mit `id`, `name` und `departmentId`. Einheiten ohne Zuordnung haben eine übergeordnete ID von `null`. PUT ersetzt Name und Zuordnung. Fehlt die optionale ID oder ist sie `null`, wird die Zuordnung gelöst. Unbekannte oder fremde Referenzen ergeben 404. Ein Team übernimmt die Niederlassung seiner Abteilung.

Fehlender Zugriff auf einen angeforderten Stamm und unbekannte Objekte ergeben 404. Mitglieder ohne Verwaltung erhalten für Änderungen 403. Ungültige Felder oder ein Zielkonto außerhalb der Mitgliedschaft ergeben 400. Ein veralteter Stand, ein doppeltes Kürzel oder eine widersprüchliche Freigabe ergeben 409. Nach unterbrochener Übertragung den Serverstand abfragen. Ein bereits bestätigter Schreibaufruf kann mit der bisherigen Revision nicht erneut wirksam werden.

[Zugriffsmodell](../security/TENANT-ISOLATION.md) · [Prüfprotokoll](../testing/P01-02-ACCEPTANCE.md)
