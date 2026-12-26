# Anmeldung, Sitzungen und API-Zugänge v1

[P01-05](../project/BACKLOG.md#p01-05) · [HTTP-Adapter](../../src/Api/SessionEndpoints.cs) · [Vertrag](../../src/Modules/Identity/Contracts/Access.cs)

Basis `/api/v1`. JSON mit den genannten Feldern. Unbekannte Felder sind unzulässig. Nur die Pfade unter `/auth` kommen ohne vorherige Sitzung aus. Für geschützte Aufrufe gilt `Authorization: Bearer …`. Keine Zugangswerte in URLs, Cookies, Protokollen oder Tickets. Die Anwendung setzt `Cache-Control: no-store`. Außerhalb des lokalen Entwicklungsprofils ist HTTPS erforderlich.

| Pfad und Methode | Inhalt und Wirkung |
| --- | --- |
| `POST /users/{userId}/activation` | Plattformverwaltung. Erstzugang eines aktiven regulären Kontos ohne Passwort. Liefert `code` und `expiresAt` für 15 Minuten. Ein neuer Code ersetzt den vorherigen. |
| `POST /auth/activate` | `code`, `password`, `device`. Verbraucht den Code, setzt das Passwort und erzeugt eine Sitzung in einer Transaktion. |
| `POST /auth/login` | `handle`, `password`, `device` und bei aktiver Authenticator-App der sechsstellige `code` als Zeichenkette. Erzeugt eine neue Sitzung. |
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

Für [externe Anmeldeverfahren](EXTERNAL-V1.md) gelten zusätzliche Prüfungen bei demselben lokalen Sitzungsmodell.

## Einmalige Ersteinrichtung

Ausschließlich die [lokale Erstanlage](../operations/ERSTVERWALTUNG.md) gibt den ersten Code aus. Für dieses Konto ist keine erneute Einladung möglich. Beim Tausch über den vorhandenen Aktivierungsaufruf kennzeichnet das zusätzliche Feld `enrollmentOnly` mit dem Wert `true` eine Einrichtungssitzung. Beide Ablaufzeiten entsprechen der ursprünglichen Aktivierungsfrist. Die Sitzung erlaubt nur den eigenen Faktorstatus, den Start und die Bestätigung der Authenticator-App sowie die Abmeldung genau dieser Sitzung. Eine Bestätigung widerruft auch die aktuelle Sitzung. Danach ist die erneute Anmeldung mit Passwort und frischem App-Code erforderlich. Alle üblichen Anmeldungen behalten die vier bisherigen Antwortfelder.

## Anmeldesicherheit

[P01-08](../project/BACKLOG.md#p01-08) · [HTTP-Adapter](../../src/Api/FactorEndpoints.cs) · [Vertrag](../../src/Modules/Identity/Contracts/Factors.cs). Die Verwaltung setzt eine persönliche Sitzung voraus. Für die Passkey-Aufrufe mit WebAuthn-Nachweisen und für die Ausgabe der Optionen muss der Browser den [konfigurierten Ursprung](../operations/LOCAL-BACKEND.md#anmeldesicherheit) senden.

| Pfad und Methode | Inhalt und Wirkung |
| --- | --- |
| `GET /factors` | `totpEnabled`, `passkeysAvailable`, `passkeys` mit ID, Bezeichnung und Erstellungszeit. |
| `POST /factors/totp/start` | `password`. Gibt einen Base32-Schlüssel `key`, den geschützten `state` und `expiresAt` für höchstens fünf Minuten bis spätestens zum Sitzungsablauf zurück. |
| `POST /factors/totp/enable` | `state`, `code` in derselben Sitzung. Gibt einmalig den Wiederherstellungswert unter `code` zurück. |
| `POST /factors/totp/disable` | `password`, frischer `code`. Deaktiviert die App und ihren Wiederherstellungscode. 204. |
| `POST /auth/recover` | `handle`, `password`, `recoveryCode`. Entfernt die App und alle Passkeys, widerruft sämtliche Sitzungen und API-Zugänge. 204, anschließend neu anmelden. |
| `POST /factors/passkeys/start` | Ohne Rumpf. Liefert WebAuthn-Erstellungsoptionen für das eigene Konto. |
| `POST /factors/passkeys` | `state`, `credential`, `label`, `password`, bei aktiver App auch `code`. Registriert einen Passkey. 204. |
| `POST /factors/passkeys/{id}/remove` | `password`, bei aktiver App auch `code`. Entfernt den eigenen Passkey. 204. |
| `POST /auth/passkeys/start` | Ohne Rumpf. Liefert Optionen für die Anmeldung mit einem auf dem Gerät auffindbaren Passkey. |
| `POST /auth/passkeys/finish` | `state`, `credential`, `device`, bei aktiver App auch `code`. Liefert eine Sitzung. |

Beide Passkey-Starts liefern `options`, `state` und `expiresAt` für zwei Minuten. Den Zustand unverändert und die Antwort des Browsers als WebAuthn-JSON übermitteln. Die erfolgreiche Einrichtung oder Deaktivierung der App sowie das Entfernen eines Passkeys widerrufen alle anderen Sitzungen und API-Zugänge. Die aktuelle Sitzung bleibt dabei erhalten. Eine fehlende oder ungültige Bestätigung liefert 401. Ein falscher oder unkonfigurierter Ursprung liefert 403.

[Bedienung](../user/ANMELDUNG.md) · [Sicherheitsgrenzen](../architecture/IDENTITY.md) · [Prüfprotokoll](../testing/P01-05-ACCEPTANCE.md) · [Protokolle](AUDIT-V1.md)
