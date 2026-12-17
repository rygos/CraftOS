# P01-08 – MFA und Passkeys

[Issue #43](https://github.com/rygos/CraftOS/issues/43) · REQ-M33-L1297 und REQ-M33-L1298 · Basis [P01-07](https://github.com/rygos/CraftOS/pull/44) auf `ed4c056`. Lokaler Rootless-Podman-Stack mit synthetischen Konten, Kestrel und Chromium.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Zweiter Faktor | Bestanden. Ohne Bestätigung bleibt die App inaktiv. Eine andere Sitzung und ein ungültiger Code können die Einrichtung nicht bestätigen. Nach Bestätigung scheitern Passwort allein, der bei Einrichtung verbrauchte und ein erneut verwendeter Code. Nur ein frischer Code erzeugt eine weitere Sitzung. Erneute Einrichtung und Abschalten mit Passwort und frischem Code geprüft. |
| Wiederherstellung | Bestanden. Nur mit Passwort und einmaligem Wiederherstellungscode. Danach beide früheren Sitzungen abgewiesen, erneute Anmeldung erforderlich. Wiederverwendung des Codes und Versuch nach Abschaltung abgewiesen. Die Datenbank enthält einen geschützten Schlüssel und einen Prüfwert. Audit für Aktivierung, Abschaltung und Wiederherstellung überprüft. |
| Passkeys | Bestanden. Virtueller CTAP2-Authentifikator mit Benutzerverifikation. Passkey hinzugefügt, abgemeldet, mit dem Passkey dasselbe Konto erreicht, Passkey entfernt und erneute Anmeldung abgewiesen. Abweichender Ursprung abgewiesen. Wiederverwendung, Antwort auf eine andere Challenge und leere Bestätigung erzeugen keine Sitzung. |
| Kombination | Bestanden. Im zweiten Browserdurchlauf mit eigenem Testkonto zunächst Passkey registriert, dann App bestätigt. Die Anmeldung mit dem Passkey allein wurde abgewiesen. Mit Passkey und neuem App-Code erfolgreich. Das Audit enthält nach der Abmeldung genau eine weitere Sitzung und ein Ereignis `passkey.used`. |
| Upgrade | Bestanden. Im vorherigen Stand Konto aktiviert, Sitzung, Mandant, Gesellschaft, Niederlassung und API-Zugang angelegt. Der Migrator ergänzt allein `LoginFactors`. Revision, Stammdaten, Mitgliedschaft, Sitzungs- und Token-IDs mit Ablauf und Aktivstatus sowie Auditanzahlen unverändert. Kein automatisch aktivierter Faktor. Rechteprüfung, Bootstrap und Readiness erfolgreich. |
| Bedienung | Bestanden. App im Browser eingerichtet, Ausgabe des Wiederherstellungscodes geschlossen und später damit zurückgesetzt, erneut mit Passwort angemeldet. In heller und dunkler Einstellung kein horizontaler Überlauf bei 320, 390, 1440 und 1920 CSS-Pixeln. |

## Reproduktion und Grenzen

[Build und Testvorbereitung](TEST-INFRASTRUCTURE.md), danach `python3 -B tests/integration/host_smoke.py --browser`. Die [HTTP- und Datenbankfälle](../../tests/integration/factors_smoke.py) scheiterten vor der Implementierung am fehlenden Endpunkt mit 404 statt 403. Nach der Umsetzung bestanden 210 Prüfungen und die Browserläufe vor und nach Migration mit einem und elf Tests. Der [WebAuthn-Ablauf](../../tests/e2e/factors.spec.ts) verwendet ein temporäres Browserprofil. Für die Kombination zusätzlich im selben Profil nach der Registrierung [eine App aktivieren](../user/ANMELDUNG.md#authenticator-app-und-passkeys), abmelden und beide Anmeldevarianten ausprobieren.

Die App ist nach persönlicher Einrichtung verbindlich. Physische Geräte, Synchronisierung von Passkeys, produktive Schlüsselverwaltung, verteilte Lastgrenzen und Wiederherstellung ohne verfügbare Nachweise sind nicht abgenommen. [Betriebsgrenzen](../operations/LOCAL-BACKEND.md#anmeldesicherheit) und [Migrationshinweise](../operations/DATABASE-MIGRATIONS.md).
