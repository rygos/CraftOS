# Erstverwaltung einer neuen Installation

[P01-05](../project/BACKLOG.md#p01-05) · [Anmeldung](../api/ACCESS-V1.md) · [Identität](../architecture/IDENTITY.md) · [Migrationen](DATABASE-MIGRATIONS.md)

## Freigabegrenze

Dieser Quellstand bildet den lokalen Wartungsschritt für #411 ab. Er enthält keinen freigegebenen Installer. Der Schritt allein erteilt keine laufenden Verwaltungsrechte. Die getrennte Kontoverwaltung braucht eine ausdrückliche Zuordnung und eine neue Anmeldung mit bestätigter App. Bestehende Konten, Mitgliedschaften, Schlüsselmaterial oder die bloße Zahl der Konten begründen keine Erstanlage.

Vor einem Einsatz muss der separat geprüfte Installer die Identität des Bedieners, den Auftrag für **genau diese Neuinstallation**, den leeren und unverbrauchten Zustand aller Speicher und die Herkunft der ausführbaren Dateien unabhängig belegen. Er muss eine Wiederherstellung und jeden unklaren Zustand ausschließen. Er hält den normalen Dienst gesperrt. Weder der normale Migrator noch das Entwicklungsmanifest oder die Datenbankeinrichtung dürfen diese Entscheidung treffen. Es gibt keinen HTTP-Aufruf zur Erstanlage.

## Vertrag des lokalen Schritts

1. Der verifizierte Installer hält den einzigen Auftrag in einer geschützten UTF-8-Datei. Der Aufruf lautet `dotnet CraftOS.Host.Migrator.dll first-admin` ohne weitere Argumente. Er setzt Linux x64, ein lokales, exklusives Vordergrundterminal des unprivilegierten Bedieners mit Modus `0600`, einen bereinigten Prozesskontext und `DOTNET_ENVIRONMENT=Production` voraus. Kein SSH, keine Aufzeichnung, keine Debug- oder Speicherabbilder und keine Laufzeit- oder Entwicklungszugänge.
2. `CRAFTOS_FIRST_ADMIN_FILE` und `CRAFTOS_DB_MIGRATION_FILE` enthalten ausschließlich absolute Dateipfade. Für beide Eingaben und das PEM-Vertrauenszertifikat gelten ein privates Elternverzeichnis mit Modus `0700`, eigener Besitz, eine reguläre Datei mit Modus `0400` oder `0600`, genau ein Link und höchstens 8192 Byte. Symlinks im gesamten Pfad sind unzulässig. Nur die bestehende Migrationsrolle darf über eine lokale IP mit TLS und `VerifyFull` auf die Datenbank `craftos` zugreifen. Der Treiber erhält das anhand des Auftrags verifizierte CA-Zertifikat im Speicher.
3. Der JSON-Auftrag verlangt exakt die unten stehenden Felder. Vor dem Anlegen der Rollen und Schemas bindet die ursprüngliche lokale Bootstrap-Verbindung den SHA-256-Wert der unveränderten Dateibytes an eine temporäre Tabelle. Deren Name besteht aus `craftos_first_` und den ersten 48 kleinen Hexadezimalzeichen. Die Tabelle entsteht vor sämtlichen Modulrollen und Schemas in derselben ursprünglichen Transaktion. Der Bootstrap entzieht der Laufzeitrolle den Zugang und hält nach dem Commit eine `AccessShareLock` auf dem temporären Objekt in derselben Sitzung. Der Migrator erhält weder Zugangsdaten noch Befugnisse des Bootstrap-Betreibers.
4. Der Migrator prüft die aktive Sitzung des Datenbankeigentümers, die ursprüngliche Transaktion, Objektkennungen, Rollen, leere Schemas, große Objekte, Erweiterungen, Ereignistrigger, Replikationskonfiguration, Datenbankidentität, Frist und Isolation unter der vorhandenen exklusiven Migrationssperre. Nur dann führt er die normalen Migrationen aus. Vor der Erstanlage und unmittelbar vor dem Commit prüft er den weiterhin lebenden Auftrag. Konto, Code-Prüfwert, Audit und eindeutiger Installationsnachweis entstehen in einer Transaktion. Der Auftrag bleibt außerhalb der Anwendung autorisiert. Eine aktive Bootstrap-Verbindung ersetzt keine unabhängige Prüfung durch den Installer.
5. Nur nach dem Commit erscheint der Aktivierungscode einmal auf dem geschützten Terminal. Keine Ausgabe auf Standardausgabe oder Fehlerstrom. Der verifizierte Installer muss die Entscheidung, den abgeschlossenen Vorgang und die geschützte Übergabe abgleichen, die Bootstrap-Verbindung schließen und den normalen Dienst separat freigeben. Der Befehl entsperrt die Laufzeitrolle nicht.

| Feld | Bindung |
| --- | --- |
| `purpose` | `craftos.first-admin.v1` |
| `installationId`, `decisionId`, `operatorId`, `userId` | Vier verschiedene UUIDs der Version 4. Die Bediener-ID stammt aus der unabhängigen Freigabe. Die Konto-ID bleibt über Neustarts erhalten. |
| `handle`, `displayName` | Bereits normalisierte, reguläre Kontodaten. Kein Entwicklungspräfix. |
| `caSha256` | SHA-256 der exakten PEM-Datei als 64 kleine Hexadezimalzeichen. |
| `serverId`, `databaseOid`, `postmasterMicros` | Ganzzahlen aus Systemkennung, Datenbank-OID und UTC-Startzeit des Servers in Mikrosekunden seit der Unix-Epoche. |
| `expiresAt` | UTC mit `Z`, höchstens fünf Minuten in der Zukunft. Die Freigabe muss bis zum Abschluss gültig bleiben. |

## Übergabe und Unterbrechung

Unter `/mandanten` **Konto aktivieren** wählen und den vertraulich übergebenen Code, das neue Passwort und den Gerätenamen eingeben. Im gleichen Tab die Authenticator-App bestätigen. Das gesamte Verfahren endet spätestens 15 Minuten nach Ausgabe des Aktivierungscodes. Den einmal sichtbaren Wiederherstellungscode getrennt sichern. Der Server prüft beim Tausch des Codes zusätzlich die unveränderte Frist, Revision und eine Einwegbindung des ursprünglichen Prüfwerts. Die Bestätigung der App widerruft die Einrichtungssitzung. Für die persönliche Anmeldung ein neues Zeitfenster der App verwenden.

Ein Host-Neustart lässt die unveränderte, noch gültige Sitzung mit ihrem ursprünglichen Zugangswert fortbestehen. Der Browser speichert diesen Wert ausschließlich im Arbeitsspeicher. Ein Neuladen des Tabs kann ihn verlieren. Eine verlorene Antwort, ein verlorener Wert, ein Abbruch der Migrationen, eine abgelaufene Frist oder ein Datenbankneustart vor Abschluss eröffnen keinen neuen Versuch zur Erstanlage. In solchen Fällen die Installation isoliert lassen und den tatsächlichen Stand unabhängig prüfen. Kein Zurücksetzen, keine erneute Einladung des Erstkontos und kein manuelles Entfernen von Nachweisen.

Der Datenbankstand allein beweist weder einen unberührten Datenträger noch die Aktualität einer physischen Kopie. Eine andere Cluster-, Datenbank- oder Tabellenkennung und WAL-Wiederherstellung sperren den Erstzugang. Eine identische physische Kopie kann diese Merkmale erhalten. Vor jeder Freigabe nach Wiederherstellung müssen die verantwortlichen Verfahren die vollständige Sicherung, den externen Installationsnachweis, Entscheidungen, Widerrufe, Schlüssel und Objekte unabhängig abgleichen. #420, BL-004, reguläre CI und der reale Abnahmelauf bleiben offen.

## Lokale, synthetische Prüfung

In einer isolierten Linux-Umgebung mit Release-Build, PostgreSQL 18.7, OpenSSL, Python 3, Chromium samt NSS-Werkzeugen und den gesperrten Abhängigkeiten für Web und E2E ausführen. Die Prüfung erwartet das gebaute Webpaket in `apps/web/dist`.

```sh
python3 -B tests/integration/first_admin_smoke.py --browser
```

Der Test erstellt eigene kurzlebige TLS-Datenbanken und lokale HTTPS-Hosts. Er prüft parallel gestartete Befehle und Aktivierungen, Dateirechte, Herkunft, gesperrte Alternativwege, verspätete Bestätigung, erzwungene Fehler beim Claim und bei MFA, Neustarts und unabhängige Datenbankkopien. Chromium verwendet die gebauten Webdateien und den echten HTTPS-Host. Die synthetische Bootstrap-Sitzung ersetzt weder eine Installationsfreigabe noch einen vollständigen Wiederherstellungsnachweis.
