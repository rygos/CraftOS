# Organisations-API v1

[P01-02](../project/BACKLOG.md#p01-02) · [P01-03](../project/BACKLOG.md#p01-03) · [HTTP-Adapter](../../src/Api/OrganizationEndpoints.cs) · [Modulvertrag](../../src/Modules/Tenancy/Contracts/Organizations.cs) · [Unternehmenskonfiguration](COMPANY-SETTINGS-V1.md)

Basis `/api/v1/tenants/{tenantId}/organization`. Es gelten der [Zugang und die Fehlercodes der Mandanten-API](TENANCY-V1.md). Der Client gibt ausschließlich die gewünschte Auswahl an. Alle IDs sind UUIDs. Jeder Schreibaufruf hat ein JSON-Objekt mit der zuletzt gelesenen `revision` des Mandanten und den unten genannten Feldern. Weitere Felder werden abgewiesen. Änderungen benötigen grundsätzlich die Mandantenverwaltung. Ausnahmen sind die unten beschriebenen einzelnen Feldänderungen und Gruppenrechte. Die beiden Schreiboperationen unter `/groups` sind zusätzlich mit dem [Recht `groups.edit`](PERMISSIONS-V1.md) erlaubt. Die Serverantwort hat bei Erfolg immer Status 200 und liefert die aktuelle Ansicht.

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

Die Antwort enthält `revision`, `groups` mit `id` und `name`, `companies` mit `id`, `name` und `groupId` sowie `selected`. Beim Verzeichnis und nach einer Gruppenänderung ist `selected` gleich `null`. Sonst enthält es die Gesellschaftsfelder, je nach Freigabe `legalForm`, `seat`, `branches` mit `id`, `code`, `name` sowie `access`. Nur die Verwaltung erhält dort je weiterem Mandantenmitglied `userId`, `canRead`, `legalFormAccess` und `seatAccess`. Für Mitglieder ohne Verwaltung bleibt das Array leer. `editableFields` enthält die für das eigene Konto bearbeitbaren Felder.

In `selected` stehen außerdem `departments` mit `id`, `name` und `branchId` sowie `teams` mit `id`, `name` und `departmentId`. Einheiten ohne Zuordnung haben eine übergeordnete ID von `null`. PUT ersetzt Name und Zuordnung. Fehlt die optionale ID oder ist sie `null`, wird die Zuordnung gelöst. Unbekannte oder fremde Referenzen ergeben 404. Ein Team übernimmt die Niederlassung seiner Abteilung.

Fehlender Zugriff auf einen angeforderten Stamm und unbekannte Objekte ergeben 404. Für Änderungen ohne erforderliches Recht gilt 403. Ungültige Felder oder ein Zielkonto außerhalb der Mitgliedschaft ergeben 400. Ein veralteter Stand, ein doppeltes Kürzel oder eine widersprüchliche Freigabe ergeben 409. Nach unterbrochener Übertragung den Serverstand abfragen. Ein bereits bestätigter Schreibaufruf kann mit der bisherigen Revision nicht erneut wirksam werden.

## Feldrechte, Suche und Export

Alle Pfade relativ zur oben genannten Basis. Beide Zugriffsstufen werden unabhängig festgelegt. Zulässig sind `hidden` (keine Ausgabe), `read` und `edit` (einschließlich Lesen). Schreibaufrufe geben die aktualisierte Organisationsansicht zurück.

| Methode und Pfad | Eingabe und Wirkung |
| --- | --- |
| PUT `/companies/{companyId}/members/{userId}/fields` | `revision`, `legalForm` und `seat` als Zugriffsstufen. Nur die Verwaltung darf einem anderen Mitglied den Datensatz so erstmals freigeben oder die Feldrechte ersetzen. Beide Felder sind erforderlich. |
| PUT `/companies/{companyId}/fields/{field}` | `revision` und `value` für genau ein zulässiges Feld (`legalForm` oder `seat`) mit Schreibrecht. Die Regeln für Textlängen gelten wie beim Gesamtprofil. |
| POST `/search` | `query` als Text mit bis zu 120 Zeichen, optional `after` als ID der letzten geprüften Gesellschaft. Leer durchsucht alle sichtbaren Zeilen. |
| GET `/companies/{companyId}/export` | Einzelne JSON-Zeile mit den aktuell sichtbaren Stammdaten als Anhang `gesellschaft-{companyId}.json` mit `application/json` und `Cache-Control: no-store`. |

Eine Zeile enthält `id`, `name` und ausschließlich die jeweils freigegebenen Felder `legalForm` und `seat`. Die Suche vergleicht den getrimmten Suchtext mit Name und freigegebenen Werten ohne Beachtung der Großschreibung. Die Antwort enthält `items` mit passenden Zeilen und `next` als Fortsetzung oder `null`. Pro Anfrage werden maximal 25 freigegebene Gesellschaften in ID-Reihenfolge geprüft. Bis `next` gleich `null` ist, kann auch eine Seite ohne Treffer weitere Seiten haben. Bei Änderungen zwischen Aufrufen gelten jeweils die aktuellen Rechte.

Der Server prüft jede Exportanfrage einschließlich der Feldrechte vor der [Auftragsübergabe](../security/TENANT-ISOLATION.md#gemeinsame-prüfung-p01-15). Bei ausgelasteter Warteschlange, Zeitüberschreitung oder nicht verfügbarem Dienst erhält der Aufrufer HTTP 503 ohne Datei. Ein späterer Versuch durchläuft die Berechtigungsprüfung erneut. Die Antwort enthält keine Auftrags-, Konto- oder Mitgliedschaftskennungen.

Die bisherige Erteilung per PUT auf `/members/{userId}` gibt beide Felder zum Lesen frei. DELETE entfernt den gesamten Zugriff einschließlich Feldrechten. [Abnahme P01-07](../testing/P01-07-ACCEPTANCE.md).

[Zugriffsmodell](../security/TENANT-ISOLATION.md) · [Prüfprotokoll](../testing/P01-02-ACCEPTANCE.md)
