# Änderungs- und Sicherheitsprotokoll

[P01-10](../project/BACKLOG.md#p01-10) · [HTTP-Adapter](../../src/Api/AuditEndpoints.cs) · [Bedienung](../user/PROTOKOLLE.md) · [Tests](../testing/P01-10-ACCEPTANCE.md)

## Lesezugriff

Alle Pfade beginnen mit `/api/v1`. Nur GET mit persönlichem Zugang. Jede Seite durchläuft die aktuelle Netz-, Konto- und Berechtigungsprüfung. Ein Mandantenrecht erlaubt keine Einsicht in Plattformereignisse. Die Plattformberechtigung allein gibt keinen fremden Mandanten frei. API-Zugänge zum Lesen des Mandantenstamms haben keinen Protokollzugriff.

| Pfad | Zuständigkeit | Kontext |
| --- | --- | --- |
| `/tenants/{tenantId}/audit/changes` | Mandantenverwaltung | Firmenstruktur, Mitgliedschaften und Feldfreigaben des gewählten Mandanten |
| `/tenants/{tenantId}/audit/permissions` | Mandantenverwaltung | Rollen und Ausnahmen pro Mitgliedschaft |
| `/audit/accounts` | Plattformverwaltung | Benutzerkonten |
| `/audit/access` | Plattformverwaltung | Zugang, Anmeldung und Ablehnungen |
| `/audit/network` | Plattformverwaltung | Änderungen der Netzregeln |

Die Antwort enthält `source`, `tenantId` (auf der Plattform null), `items` und `next`. Ein Eintrag enthält `occurredAt` in UTC, `actorId`, `action`, `outcome` und je nach Quelle `targetId`, `companyId`, `revision` sowie `rights`. Für Rollen bezeichnet `rights.allow` die Rollenrechte. Für Zuweisungen bezeichnen `roleIds` die Rollen und `allow` und `deny` die direkten Ausnahmen der angegebenen `membershipId`. Der Stand gilt jeweils für den Mandanten, dessen Berechtigungsmatrix, das betroffene Konto oder die Netzregeln. Es gibt keine übergreifende Versionsnummer.

Bis zu 25 Einträge pro Aufruf. Mandantenänderungen nach absteigender Revision, sonst nach absteigendem Zeitpunkt und eindeutigem Ereignisschlüssel. Ein weiteres Fenster mit `?cursor=` und dem URL-kodierten Wert von `next` anfordern. Bei null endet die Liste. Der geschützte Wert gilt 15 Minuten für Konto, Kontext und Quelle. Die Liste ist keine eingefrorene Momentaufnahme. Für neue Ereignisse die erste Seite erneut aufrufen. Antworten tragen `Cache-Control: no-store`. Ungültige Quelle oder Seite ergibt 400, fehlende Anmeldung 401, fehlende Berechtigung 403, fremder oder unbekannter Mandant bei einer gültigen Anfrage 404.

## Ereigniskatalog

| Quelle | Aktion | Ziel bzw. Bezug |
| --- | --- | --- |
| changes | `tenant.created`, `tenant.renamed`, `membership.added`, `membership.removed` | Mandant, bei Mitgliedschaft Konto |
| changes | `group.created`, `group.renamed`, `company.created`, `company.updated`, `branch.created`, `branch.updated` | Gruppe, Gesellschaft, Niederlassung |
| changes | `company.access.granted`, `company.access.revoked`, `company.fields.assigned`, `company.seat.updated`, `company.legal_form.updated` | Gesellschaft und gegebenenfalls Konto |
| changes | `department.created`, `department.updated`, `team.created`, `team.updated` | Gesellschaft und Einheit |
| changes | `module.M36.enabled`, `module.M36.disabled`, `module.M28.enabled`, `module.M28.disabled` | Gesellschaft und Modul |
| changes | `letterhead.created`, `series.created`, `series.updated`, `document.issued` | Gesellschaft und Briefkopf, Nummernkreis oder interner Beleg |
| changes | `setup.company`, `setup.branch`, `setup.completed` | Ablauf-ID und beim Abschluss die Gesellschaft, ohne Kopien der Eingabefelder |
| access | `privacy.disclosed`, `privacy.erased` | Bestätigtes eigenes Konto ohne Datenkopie oder Bestätigungsschlüssel |
| accounts | `account.privacy` | Konto und neue Profilrevision nach Rücksetzung |
| permissions | `role.created`, `role.updated`, `permissions.assigned` | Rolle oder Konto mit zugewiesenen Rechten |
| accounts | `account.created`, `account.renamed`, `account.profile`, `account.suspended`, `account.enabled` | Konto |
| access | `login.invited`, `login.activated`, `access.suspended`, `session.created`, `session.renewed`, `session.revoked` | Konto |
| access | `token.created`, `token.rotated`, `token.revoked`, `totp.enabled`, `totp.disabled`, `factors.recovered` | Konto |
| access | `passkey.registered`, `passkey.removed`, `passkey.used`, `external.oidc`, `external.saml`, `external.ldap`, `external.ad` | Konto |
| access | `access.forbidden`, `network.denied`, `token.denied` | Identifiziertes anfragendes Konto, Ergebnis `denied` |
| network | `network.updated` | Plattformweiter Regelstand |

## Integrität und Aufbewahrung

Erfolgreiche Änderungen (`succeeded`) schreiben ihren Eintrag in derselben Datenbanktransaktion. Nach einer Rücknahme gibt es keinen erfolgreichen Eintrag. Ablehnungen sind eigene Ereignisse nach der fachlichen Prüfung. Ist ihr Speicher nicht verfügbar, bleibt der Zugriff verwehrt und der Dienst antwortet mit 503. Eine Ablehnung enthält keine angefragten fremden IDs oder Adressen. Fehlende Anmeldung, unbekannte Objekte und fehlerhafte Eingaben werden keinem vermeintlichen Konto zugeschrieben. Das Protokoll ersetzt keine Überwachung des Anmeldeverkehrs.

Die Anwendung darf den Basistabellen Einträge hinzufügen und über getrennte Sichten nur die Auswahl oben lesen. Änderungen und Löschungen sind nicht freigegeben. Keine Ausgabe von Codes, Schlüsseln, Passwörtern, Gerätebezeichnungen, Netzlisten, Rollennamen oder Rohdaten aus Anfragen. Die Zugriffstrennung setzt einen vertrauenswürdigen Host für den Sitzungskontext und getrennt verwaltete Datenbankrollen voraus. Sie bietet keinen Schutz gegen Datenbankadministratoren. [Entscheidung zur Isolation](../adr/0005-postgres-isolation.md) · [Hinweise zur Datenauswahl von OWASP](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html).

Die isolierte Testdatenbank wird nach dem Prüflauf entfernt. In einer dauerhaft betriebenen Installation bleiben die Einträge bis zu einem gesondert freigegebenen Bereinigungsvorgang erhalten. P01-10 enthält keine automatische Löschung. Konto- und Objektkennungen sind schutzbedürftig. Vor dem Produktivbetrieb sind Zweck, Fristen je Ereignisart, Ausnahmen bei laufenden Prüfungen, Wiederherstellung und Löschung einschließlich Sicherungskopien fachlich zu bestätigen und technisch nachzuweisen. Keine rechtliche Frist wird aus der Dauer der Cursor abgeleitet.
