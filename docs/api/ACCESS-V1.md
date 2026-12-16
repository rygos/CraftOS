# Anmeldung, Sitzungen und API-Zugänge v1

[P01-05](../project/BACKLOG.md#p01-05) · [HTTP-Adapter](../../src/Api/SessionEndpoints.cs) · [Vertrag](../../src/Modules/Identity/Contracts/Access.cs)

Basis `/api/v1`. JSON mit den genannten Feldern. Unbekannte Felder sind unzulässig. Nur Anmeldung und Aktivierung kommen ohne vorherige Authentifizierung aus. Für geschützte Aufrufe gilt `Authorization: Bearer …`. Keine Zugangswerte in URLs, Cookies, Protokollen oder Tickets. Die Anwendung setzt `Cache-Control: no-store`. Außerhalb des lokalen Entwicklungsprofils ist HTTPS erforderlich.

| Pfad und Methode | Inhalt und Wirkung |
| --- | --- |
| `POST /users/{userId}/activation` | Plattformverwaltung. Erstzugang eines aktiven regulären Kontos ohne Passwort. Liefert `code` und `expiresAt` für 15 Minuten. Ein neuer Code ersetzt den vorherigen. |
| `POST /auth/activate` | `code`, `password`, `device`. Verbraucht den Code, setzt das Passwort und erzeugt eine Sitzung in einer Transaktion. |
| `POST /auth/login` | `handle`, `password`, `device`. Erzeugt eine neue Sitzung. |
| `GET /sessions` | Aktive eigene Sitzungen mit `id`, `device`, `issuedAt`, `expiresAt`, `absoluteEnd` und `current`. |
| `POST /sessions/renew` | Nur mit gültiger Sitzung. Ersetzt deren Zugangswert bei gleichbleibender Kennung und absolutem Ablauf. |
| `DELETE /sessions/{sessionId}` | Beendet eine eigene Sitzung, auch zum Abmelden. |
| `GET /tenants/{tenantId}/tokens` | Eigene gültige API-Freigaben der aktuellen Mitgliedschaft. Jeweils `id`, `name`, `tenantId`, `scope` und `expiresAt`. |
| `POST /tenants/{tenantId}/tokens` | `name` und ganzzahlige `hours` von 1 bis 720. Liefert Metadaten unter `token` und einmalig `secret`. |
| `POST /tenants/{tenantId}/tokens/{tokenId}/rotate` | Ersetzt das Geheimnis mit derselben Antwortform und unverändertem Ablauf. |
| `DELETE /tenants/{tenantId}/tokens/{tokenId}` | Widerruft eine eigene API-Freigabe. |

Sitzungsausgabe und Erneuerung liefern `access`, `sessionId`, `expiresAt` und `absoluteEnd`. Das Zeitfenster beträgt 30 Minuten, die Gesamtdauer höchstens zwölf Stunden. Zeitpunkte sind UTC. Geräte- und Freigabenamen umfassen getrimmt 1 bis 80 Zeichen ohne Steuerzeichen. Der Wert eines abgelaufenen oder widerrufenen Zugangs kann nicht erneuert werden. Eine Kontosperre verwirft auch offene Aktivierungscodes.

Der feste Umfang `tenant:read` erlaubt genau `GET /tenants/{id}` für den gewählten Mandanten mit bestehender Mitgliedschaft. Die Antwort hat die Form der [Mandantenansicht](TENANCY-V1.md) mit `members: []` und `canManage: false`. Eine neu erteilte Mitgliedschaft hat eine andere Kennung. Der bisherige Zugang kann damit keine Daten lesen.

Erfolge liefern 200, Löschaufrufe 204 ohne Antwortkörper. Eingabefehler ergeben 400, fehlende oder ungültige Anmeldung 401, unzulässiger Umfang 403, unbekanntes oder nicht sichtbares Ziel 404 und widersprüchlicher Stand 409. Bei ausgeschöpftem Anmeldelimit gilt 429, bei Datenbankausfall 503. Nach verlorener Antwort den gespeicherten Stand erneut prüfen. Ein einmal ausgegebenes Geheimnis ist nicht nachlesbar.

[Bedienung](../user/ANMELDUNG.md) · [Sicherheitsgrenzen](../architecture/IDENTITY.md) · [Prüfprotokoll](../testing/P01-05-ACCEPTANCE.md)
