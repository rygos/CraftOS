# Ersteinrichtung v1

Der Host stellt die Schrittfolge unter `/api/v1/tenants/{tenantId}/setup` bereit. Tenancy verantwortet den gespeicherten Zustand, die fachlichen Änderungen und die Transaktion. Alle Aufrufe erfordern einen persönlichen Zugang des aktuellen Mandantenerstellers. API-Token und delegierte Bearbeitungsrechte reichen nicht. Antworten sind mit `Cache-Control: no-store` geschützt.

| Methode und Pfad relativ zur Basis | Eingaben und Ergebnis |
| --- | --- |
| GET | Aktueller Schritt ohne Schreibzugriff. `company` beginnt mit `flowId=null` und `version=0`. Bei manuell eingerichteter Gesellschaft wird `existing` geliefert. |
| PUT /company | `flowId`, `version`, `name`, `legalForm`, `seat`. Die erste Bestätigung reserviert die künftige Gesellschafts-ID und liefert `branch`. Bereits gespeicherte Niederlassungen bleiben bei Korrekturen erhalten. |
| PUT /branch | `flowId`, `version`, `name`, `code`, `enableNumbering` (Pflichtwert true oder false). Der Schritt `review` zeigt die normalisierten Felder. |
| POST /complete | Nur `flowId` und `version` des geprüften Entwurfs. `completed` liefert die Gesellschafts-ID in `companyId`. Die Abschlussquittung enthält keine Kopie der Stammdaten. |

Antworten enthalten außerdem `step`, `name`, `legalForm`, `seat`, `branchName`, `branchCode`, `enableNumbering` und `canEnableNumbering`. Der Betreiber kann M36 für die reservierte ID gemäß [Unternehmenskonfiguration](COMPANY-SETTINGS-V1.md) zuordnen. Die Anwendung prüft die Lizenz beim Vormerken und beim Abschluss. Es werden weder ein Nummernkreis noch ein Beleg automatisch erstellt.

Der Mandant wird bei jedem Schreibzugriff für die Transaktion gesperrt. Der Entwurfsstand ist von der Mandantenrevision getrennt. Unveränderte Wiederholungen mit dem aktuellen oder unmittelbar vorherigen Stand erzeugen keine weiteren Schreibvorgänge. Ein wiederholter Abschluss mit derselben Ablauf-ID und derselben bestätigten Entwurfsversion liefert die gespeicherte Quittung. Eine neue Anlage über den Assistenten nach dem Abschluss ist ausgeschlossen. Die Berechtigung wird auch bei Wiederholungen neu geprüft.

| HTTP | Verhalten |
| --- | --- |
| 400 | Pflichtwert, Format oder JSON-Feld ungültig. Eingabe korrigieren. |
| 401, 403, 404 | Anmeldung, Mitgliedschaft, Erstellerrecht und bei Modulwahl die aktuelle Lizenz prüfen. |
| 409 | Anderer Stand oder Ablauf, unvollständiger Entwurf oder manuelle Erstanlage. Zustand neu lesen. |
| 503 | Datenbankfehler. Vor Wiederholung Zustand neu lesen. Ein Fehler innerhalb der Transaktion rollt auch vorherige Zwischenspeicherungen des Abschlusses zurück. |

[Bedienung](../user/EINRICHTUNGSASSISTENT.md) · [Datenmodell](../architecture/DATA-MODEL.md) · [Prüfung](../testing/P01-12-ACCEPTANCE.md).
