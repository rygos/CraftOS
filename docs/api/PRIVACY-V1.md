# Eigenauskunft v1

Basis `/api/v1/tenants/{tenantId}/privacy`. Nur persönliche Sitzungen über die geschützte Verbindung. Die lokale Entwicklung erlaubt weiterhin Loopback. API-Zugänge und lokale Testausweise reichen für die Datenschutzaktionen nicht. Alle Antworten verwenden `Cache-Control: no-store`. Keine personenbezogenen Angaben, Zugangsdaten oder Bestätigungen in Pfade oder Query-Parameter übernehmen.

## POST /disclose

`scope` ist entweder `tenant` oder `tenant-and-profile`. `password` ist das aktuelle lokale Passwort, `code` bei aktivierter App ein unverbrauchter TOTP-Code. Der Server leitet das Konto aus der Sitzung ab und weist zusätzliche Felder ab.

- `copy` enthält die eigene Mandantenzuordnung, Gesellschaftsfreigaben mit Feldrechten, Rollen und individuelle Rechte, API-Zugänge mit Sperrgrund und Prüftermin sowie optional das kontoweite Profil. Die Schlüssel `active-account`, `active-membership` und `audit-integrity` benennen die weiterhin erforderlichen Informationen.
- Nur `copy` darf als Datenkopie heruntergeladen werden. Die Antwort enthält außerdem `caseId`, `expiresAt` und eine vertrauliche Bestätigung `ticket`. Die Bestätigung ist fünf Minuten gültig. Die Anwendung erzeugt keine serverseitige Download-Datei und der Webclient widerruft die lokale Objekt-URL beim Verlassen der Ansicht.
- Die erneute Identitätsprüfung und das Erstellen des Auskunftsnachweises gehören zu einer Transaktion. Tenancy hält während der Bearbeitung eine gemeinsame Sperre auf dem Mandanten und liefert Daten über einen eigenen Vertrag. Identity prüft die Sitzung unter Kontosperre und ist alleiniger Schreiber.

## POST /erase

Erfordert denselben `scope`, das ursprüngliche `ticket` und `confirm=true`. Der geschützte Nachweis bindet Konto, Sitzung, aktuelle Zugangsrotation, Mandant, Mitgliedschaft, Umfang, App-Status und den bei der Auskunft geprüften Datenstand. Die Eingabe kann weder Kontokennungen noch einzelne Sperren vorgeben. Die Zeit und der zugehörige Auskunftsnachweis werden serverseitig kontrolliert.

Bei Erfolg werden alle ausgewählten API-Zugänge widerrufen und freigegebene Zeilen entfernt. Gesperrte Zeilen bleiben widerrufen. Nur bei `tenant-and-profile` werden der Anzeigename und die persönlichen Anzeigeoptionen zurückgesetzt. Antwortfelder sind `caseId`, `removed`, `blocked`, `profileReset` und `retained`. Die Bestätigung kann nur einmal wirksam werden. Die Datenbanktransaktion umfasst Änderungen, Quittung und Audit.

| HTTP | Behandlung |
| --- | --- |
| 400 | Umfang, Bestätigung oder Eingabeformat korrigieren. |
| 401, 403, 404 | Sitzung, Identitätsnachweis, Gültigkeitsdauer und Mitgliedschaft prüfen. Fremde Mandanten liefern keine Daten. |
| 409 | Erledigter Vorgang oder geänderter Stand. Neue Auskunft anfordern. |
| 429 | Anfragen für diesen Schritt gedrosselt. Verbleibendes Zeitfenster abwarten. |
| 503 | Datenbankvorgang fehlgeschlagen. Vor erneuter Bestätigung Auskunft neu laden und Zustand prüfen. |

[Aufbewahrung und Grenzen](../compliance/DATENSCHUTZVERFAHREN.md) · [Benutzeranleitung](../user/DATENSCHUTZ.md) · [Abnahmeprotokoll](../testing/P01-13-ACCEPTANCE.md).
