# P01-05 – Authentifizierung

[Issue #37](https://github.com/rygos/CraftOS/issues/37) · Basis [P01-04](https://github.com/rygos/CraftOS/pull/38) auf `578dadf`. REQ-M33-L1307, REQ-M33-L1308 und REQ-M33-L1312. Lokal mit isoliertem Rootless-Podman-Stack, synthetischen Konten und Chromium.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Aktivierung | Bestanden. Nur die Plattformverwaltung stellt den Erstzugang aus. Leere Eingabe abgelehnt, gültiger Code einmal nutzbar, zweite Aktivierung ausgeschlossen. Geräteanmeldung mit eigenem Passwort. |
| Geräte und Sitzungen | Bestanden. Zwei unabhängige Anmeldungen im Web und über HTTP. Kennzeichnung des aktuellen Geräts. Nach Einzelwiderruf liefern geschützte Anfragen und Erneuerung des zweiten Geräts 401. Die erste Sitzung bleibt aktiv und lässt sich mit gleichem absolutem Endzeitpunkt erneuern. Der vorherige Wert ist ungültig. |
| Ablauf und Sperre | Bestanden. In der Testdatenbank abgelaufene Sitzungen und API-Zugänge führen zu 401. Die Kontosperre beendet bestehende Freigaben dauerhaft, auch nach Reaktivierung. Ereignisse für Anmeldung, Erneuerung, Rotation und Widerruf geprüft. |
| API-Zugänge | Bestanden. Ausgabe mit genau einem Mandanten und `tenant:read`. Nur dessen Stamm ohne Mitglieder lesbar. Änderungen, Profil, Sitzungen, fremde Mandanten und Organisationsdaten sind gesperrt. Rotation ersetzt den Wert, Widerruf entzieht den Zugriff. Austritt und Wiedereintritt beleben keinen alten Zugang. Metadaten einschließlich Ablauf stimmen nach dem Speichern exakt überein. |
| Betriebsdaten | Bestanden. Das Hostprotokoll enthielt keine der geprüften Zugangswerte. Zusätzliche Datenbankrechte an Zugangstabellen wurden durch Readiness und Bootstrap erkannt. |
| Upgrade | Bestanden. Auf P01-04 mit Betrieb, Gesellschaft, Standort, Mitgliedschaft und persönlichen Einstellungen ergänzte der Migrator `MembershipBinding` und `LoginAccess`. Der bestehende Mitgliedschaftssatz erhielt eine Kennung. Profile, Anzeigeoptionen, Mandantenrevision, Audit und Freigabe blieben gleich. Neue Zugangstabelle leer, alter Host bereit. |
| Browser | Bestanden. Aktivieren, zweites Gerät anmelden und abmelden, erneuern, API-Zugang ausstellen, rotieren und widerrufen sowie selbst abmelden. Manuelle Bedienung bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf oder Konsolenfehler. |

## Reproduktion und Grenzen

[Backend](../operations/LOCAL-BACKEND.md) und [Webtests](TEST-INFRASTRUCTURE.md) bauen. `python3 -B tests/integration/host_smoke.py --browser` umfasst die [HTTP- und Datenbankfälle](../../tests/integration/access_smoke.py) und [zwei getrennte Browserkontexte](../../tests/e2e/access.spec.ts). Für das gesonderte Upgrade die P01-04-Binaries im Teststack einsetzen, Konten, Profil und Organisation anlegen, neuen Migrator starten und den Bestand wie oben beschrieben vergleichen.

Im geprüften Host gibt es noch keinen Echtzeitkanal mit geschützten Daten. Bei Einführung eines solchen Kanals ist ein zusätzlicher Test zum Entzug laufender Verbindungen erforderlich. Die Gerätebezeichnung identifiziert eine Sitzung. Hardwarebindung, mobile Offline-Clients, MFA, föderierte Anmeldung und Produktionsfreigabe sind separat nachzuweisen.
