# Verwaltung von Anmeldekonten

[P01-04](../project/BACKLOG.md#p01-04) · [Benutzer-API](../api/USERS-V1.md) · [Anmeldung](../api/ACCESS-V1.md) · [Identität](../architecture/IDENTITY.md)

## Was die Freigabe erlaubt

Die gesonderte Zuordnung in `identity.account_administration` erlaubt mit frischer Bestätigung die Suche nach regulären Anmeldekonten, ihre Anlage, die Änderung von Anzeigename und Sperrstatus sowie die Ausgabe eines kurzen Erstzugangs für ein aktives Konto ohne Passwort. Ein bereits aktiviertes Passwort bleibt erhalten. Eine Einladung gilt 15 Minuten. Der Einmalcode für das ursprüngliche Erstkonto ist über diesen Weg gesperrt.

Die Zuordnung erteilt keine Mitgliedschaft, Mandantenleitung, Gesellschaftsfreigabe, Rollen-, Netzwerk-, Audit-, Anbieter- oder Systemrechte. Sie öffnet keine fremden Faktoren, Sitzungen, Schlüssel oder API-Zugänge. Individuelle persönliche Rechte bleiben unabhängig. Eine Kontosperre beendet wie bisher alle Zugänge des Zielkontos und verwirft offene reguläre Einladungen. Eine Entsperrung belebt diese Zugänge nicht wieder.

## Herkunft und Entzug

Der eigenständige Migrationsstand beginnt ohne Zuordnung. Kein vorhandenes Konto, kein Entwicklungsmanifest und keine Rolle aus einem Mandanten wird übernommen. Wenn die vorausgehende Erstverwaltung installiert ist, übernimmt die Migration nur den gültigen, unabhängigen Erstauftrag. Bei einem gemeinsamen Neuaufbau bindet der Datenbanktrigger die Zuordnung an genau dessen Konto-, Entscheidungs- und Bediener-ID in derselben Transaktion. Eine frühe Zuordnung vor Abschluss der Einrichtung bleibt ohne bestätigte Neuanmeldung wirkungslos.

Es gibt keine Möglichkeit, über Kontoverwaltung, Einladung oder Profil weitere Verwalter zu ernennen. Die Laufzeitrolle hat auch auf Datenbankebene keinen direkten Zugriff auf Zuordnungen oder MFA-Nachweise. Eine zweite, unabhängig freigegebene Zuordnung ist Voraussetzung für den Entzug der letzten nutzbaren Berechtigung. Die Einrichtung eines zusätzlichen Vergabeverfahrens ist von dieser Stufe nicht gedeckt. Die Ersatzzuordnung im Test ist ausschließlich eine synthetische Datenbankvorgabe.

Der separate Wartungsweg für den Entzug ist `identity.withdraw_account_administration(subject, decision, request, approver)`. Er verlangt die vorhandene Migrationsverbindung, die Identity-Eigentümerrolle und die übliche Transaktionsisolation `READ COMMITTED`. Nur eine unabhängig autorisierte Wartung darf die vier UUIDs bereitstellen. Sie bezeichnen das betreffende Konto, dessen exakte ursprüngliche Entscheidung, den eindeutigen Entzugsauftrag und den bestätigten Bediener. Das Zielkonto darf den eigenen Entzug nicht als Bediener bestätigen. Die Datenbank ersetzt keine Betreiberidentifikation.

Bei Erfolg werden der dauerhafte Entzugsvermerk, Zeitpunkt und Audit-Eintrag gemeinsam gespeichert. Ein bereits entzogener oder unpassender Auftrag liefert `false`. Ein fehlender nutzbarer Ersatz blockiert den Entzug. Eine Aktivierung, Entsperrung oder erneute Migration nimmt einen Entzug nicht zurück. Der Entzug beendet das gesonderte Verwaltungsrecht. Die persönliche Sitzung kann aktiv bleiben. Bei Verdacht auf Missbrauch das Konto separat sperren und den Betriebsablauf für Sicherheitsvorfälle befolgen.

## Anmeldung und Sperren

Eine frische lokale Passwortanmeldung mit tatsächlich geprüftem, noch nicht verwendetem App-Code gibt höchstens fünf Minuten Verwaltungszugriff. Der Nachweis verlangt dieselbe aktive persönliche Sitzung, denselben Zugangswert, dieselbe geschützte App-Bindung und eine aktuelle Zuordnung. Erneuerung, Aktivierung, externe Anmeldung, Passkey und API-Token erzeugen keine Verwaltungsbestätigung. Bei Ablauf abmelden und erneut mit Passwort und frischem App-Code anmelden. Die Prüfung gilt serverseitig bei jedem Aufruf und nach Sperrwartezeiten. Die Profilanzeige dient nur der Bedienung.

Sperren und Entzug prüfen unter derselben Transaktionssperre, ob ein anderes aktives reguläres Konto mit gültiger Zuordnung, Passwort und App verbleibt. Selbstsperre ist ausgeschlossen. Bei einer aktiven Zuordnung sind die Deaktivierung und die Rücksetzung des Faktors gesperrt. Vorher ist der geordnete Entzug mit einem nutzbaren Ersatz erforderlich. Verlust des letzten Faktors begründet keine neue Erstanlage und keine automatische Wiederherstellung.

## Neustart und Wiederherstellung

Ein reiner Host-Neustart verlängert keine Frist. Ein Datenbankneustart erfordert einen neuen MFA-Nachweis. Eine fremde Cluster-, Datenbank- oder Tabellenkennung und WAL-Wiederherstellung sperren die Zuordnung. Keine Wiederherstellung allein anhand der Datenbank freigeben. Insbesondere kann eine identische physische Kopie alte Entscheidungen enthalten oder spätere Entzüge vermissen. Die vollständige unabhängige Prüfung von Sicherung, Entscheidungen, Entzügen, Schlüsseln, Objekten und Zugängen bleibt Voraussetzung für jeden Wiederanlauf. Kein Eingriff in das Sicherungsformat und keine automatische Neuzuordnung.

## Synthetische Prüfung

Das lokale Labor erwartet Linux, PostgreSQL 18.7, OpenSSL, einen Release-Build mit .NET 10, Python 3 sowie für Chromium die NSS-Werkzeuge, die gesperrten Abhängigkeiten für E2E und das gebaute Webpaket. Es startet isolierte TLS-Datenbanken und HTTPS-Hosts ohne vorgegebene Benutzer oder fremde Verbindungen.

```sh
python3 -B tests/integration/account_admin_smoke.py --browser
```

Im späteren gemeinsamen Prüfstand mit der Erstverwaltung zusätzlich `--with-first-admin` angeben. Diese Variante beginnt mit dem lokalen Einmalbefehl. Die Tests umfassen Entzug während einer wartenden Anfrage, gleichzeitige gegenseitige Sperrung, fehlende Ersatzberechtigung, gescheiterte Audit-Schreibvorgänge, MFA-Verfall, Mandantentrennung, Tokenwiderruf und isolierten Datenbank-Restore. Sie ersetzen weder #420 und BL-004 noch die reguläre CI, das unabhängige Review, die Gesamtwiederherstellung und die Feldabnahme.
