# Benutzer-API v1

[P01-04](../project/BACKLOG.md#p01-04) · [HTTP-Adapter](../../src/Api/UserEndpoints.cs) · [Vertrag](../../src/Modules/Identity/Contracts/Users.cs)

Die [gesonderte Kontoverwaltung](../operations/KONTOVERWALTUNG.md) setzt eine ausdrückliche, aktuelle Zuordnung und eine höchstens fünf Minuten alte Passwortanmeldung mit bestätigtem App-Code voraus. Das eigene Profil zeigt nur während dieses Fensters zusätzlich `canAdministerAccounts` mit dem Wert `true` und `accountAdministrationUntil` als UTC-Zeitpunkt. `canManageUsers` bleibt bei der persönlichen Anmeldung falsch. Die beiden zusätzlichen Felder verleihen keine Rechte und sind keine Eingaben.

Die Basis ist `/api/v1/users`. Es gilt eine [persönliche Sitzung](ACCESS-V1.md) oder der [lokale Testzugang](TENANCY-V1.md) mit einem eigenen Prüfpfad für das Plattformrecht. Antworten sind nicht zu speichern. Die API arbeitet ohne ausgewählten Mandanten. UUIDs in Anfragen sind Zielkennungen und gewähren keine Rechte.

| Methode und Pfad relativ zur Basis | Eingabe und Ergebnis |
| --- | --- |
| `GET /me` | `account`, `theme`, `density` und `canManageUsers` des aktuellen Kontos |
| `PUT /me` | Ersetzt `theme` und `density` des aktuellen Kontos bei passender `revision`. `displayName` ist optional; ein vom bisherigen Client mitgesendeter unveränderter Name wird akzeptiert. Eine tatsächliche Namensänderung ist nur über den Plattformverwaltungsweg zulässig (403 im persönlichen Profil). Antwort wie beim Lesen. |
| `GET` Basis | Kontoverwaltung. Optional `search` für Teiltreffer im Namen oder Benutzernamen und `offset` ab 0. Bis zu 25 Konten nach Benutzernamen, `accounts` und `hasMore`. |
| `POST` Basis | Kontoverwaltung. `handle` und `displayName`. Antwort 201 mit dem neuen Konto. Die Anlage erzeugt keine Anmeldedaten oder Mitgliedschaft. |
| `PUT /{userId}` | Kontoverwaltung. Ersetzt `displayName` und `enabled` mit der aktuellen `revision`. Das eigene Konto kann nicht gesperrt werden. |

Ein Konto enthält `id`, `handle`, `displayName`, `enabled` und `revision`. Nur das eigene Profil enthält daneben `theme` (`system`, `light`, `dark`) und `density` (`standard`, `compact`). Neue Konten starten hell mit Standardabständen. Bestehende Einstellungen bleiben erhalten. Die Kennung ist dauerhaft. Der Anzeigename wird ausschließlich über die gezielt berechtigte Plattformverwaltung geändert; die separat bestätigte Datenschutz-Zurücksetzung auf den festen neutralen Wert bleibt davon unberührt. Benutzernamen werden außen getrimmt, kleingeschrieben und eindeutig gespeichert. Zulässig sind 3 bis 48 ASCII-Buchstaben, Ziffern, Punkt, Unterstrich oder Bindestrich, beginnend mit einem Buchstaben. Das Präfix `dev-` ist für die Entwicklungsumgebung reserviert. Anzeigenamen umfassen nach dem Trimmen 1 bis 120 UTF-16-Codeeinheiten ohne Steuerzeichen.

Erfolgreiche Aufrufe liefern 200, ausgenommen die Anlage. Ungültige Eingaben und zusätzliche JSON-Felder ergeben 400, fehlender oder gesperrter Zugang 401, fehlende Plattformberechtigung oder Namensänderung im persönlichen Profil 403, unbekanntes Ziel 404, Doppelnamen, Selbstsperre oder Versionskonflikt 409. Bei Fehlern der Datenbank 503. Nach einer unterbrochenen Anlage zuerst anhand des Benutzernamens suchen.

[Bedienung](../user/BENUTZER.md) · [Prüfprotokoll](../testing/P01-04-ACCEPTANCE.md)
