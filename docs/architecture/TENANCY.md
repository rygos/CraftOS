# Fachliche Mandanten- und Gesellschaftsgrenzen

P00-04 · Zielarchitektur. P00-05 konkretisiert [Datenmodell und Constraints](DATA-MODEL.md) sowie [RLS-Rollen](../adr/0005-postgres-isolation.md). Die produktnahe Schutzprüfung mit echten Anwendungskontexten folgt in P01.

## Umsetzungsstand P01-15

Die [Mandanten-API](../api/TENANCY-V1.md) und die [Organisations-API](../api/ORGANIZATION-V1.md) verwenden den Tenancy-Kontext. [P01-01](../testing/P01-01-ACCEPTANCE.md) prüft Mitgliedschaften, [P01-02](../testing/P01-02-ACCEPTANCE.md) die Unternehmensstruktur mit getrennten Leserechten und [P01-03](../testing/P01-03-ACCEPTANCE.md) die Zuordnung der Abteilungen und Teams. Der Host prüft [Identität und Rechte](IDENTITY.md) über die Verträge der beteiligten Module. [P01-15](../testing/P01-15-ACCEPTANCE.md) führt die mandantenübergreifende Prüfung mit zwei unabhängigen Betrieben durch. Für weitere Fachmodule wird sie jeweils erweitert. [Umgesetzte Prüfungen und Einschränkungen](../security/TENANT-ISOLATION.md).

## Zuordnung

- Plattformbetrieb ist eine separate Zugriffsebene, kein allmächtiger Mandant. Betreiber-, Kundenportal- und Fachzugriff nutzen unterschiedliche Berechtigungsräume. Betreiberaktionen auf Kundendaten sind eng autorisiert, zweckgebunden und auditiert; kein Zugriff allein durch eine Betreiberrolle.
- `TenantId` ist die harte Mandantengrenze. Eine Unternehmensgruppe ist ein fachlicher Verbund im Mandanten; sie überschreibt keine Zugriffsschranke. `CompanyId` bezeichnet eine rechtlich eigenständige Gesellschaft. `BranchId` bezeichnet eine Niederlassung und ersetzt weder Mandant noch Gesellschaft. Benutzerkonto, Mitarbeiter, Kundenzugang und Kunde bleiben getrennt.
- Rechnungen, Bücher und Lohnabrechnungen haben genau eine Gesellschaft. Gesellschaftsübergreifende Auswertungen arbeiten mit einer expliziten Menge berechtigter Gesellschaften **innerhalb** desselben Mandanten. Mandantenstamm und freigegebene mandantenweite Kataloge benötigen eine explizite mandantenweite Ressourcendefinition; `companyId = null` ist kein Wildcard-Zugriff.
- Ein Unternehmen kann mehrere Niederlassungen haben. Ein Fachworkflow löst die Niederlassung nur im verifizierten Mandanten- und Gesellschaftskontext auf. Ein Wechsel der Niederlassung ändert nicht automatisch Buchhaltung, Briefkopf oder Nummernkreis.

## Bildung und Durchsetzung des Kontextes

Ein Client kann einen gewünschten Mandanten und eine Gesellschaft angeben; diese Angabe ist lediglich Auswahl. Der Host prüft Identität und Sitzung, löst die zulässige aktuelle Zugehörigkeit aus Tenancy auf und kombiniert sie mit serverseitigen Identity-Rechten. Der Host reicht einen unveränderlichen Aufrufkontext an den Fachanwendungsfall. Der prüft Aktion, Datensatz, Feld und erlaubte Gesellschaft; auf einen Kontext mit fehlender, widersprüchlicher oder entzogener Zuordnung folgt standardmäßig kein Zugriff. Kommerzielle Entitlements sind eine zusätzliche Policy, kein Fachrecht.

Ein Ereignis oder Job enthält einen serverseitig bestimmten Scope. Ein Handler prüft beim Wiederaufnehmen seine eigene Service-Fähigkeit, Mandant und Ressourcenrelation. Wenn anstelle einer technischen Fortsetzung konkrete Nutzerrechte erforderlich sind, muss der Fachworkflow deren Gültigkeit erneut prüfen. Die ursprüngliche Benutzerkennung für Audit ist nie ein Bearer-Token und keine heutige Autorisierung. Es gibt keinen impliziten „global Tenant“ und keinen clientseitigen Scope-Override.

| Oberfläche | Grenzregel | Spätere Negativabnahme |
| --- | --- | --- |
| API/Portal | Mandant und Gesellschaft aus Datenzuordnung prüfen; Projektionen erlauben Felder explizit | Kunde eines anderen Mandanten und anderer Gesellschaft, manipulierte Auswahl und Feldzugriff werden abgewiesen |
| PostgreSQL | Moduleigene Transaktion, Datenbankrollen und zusätzliche RLS, wo passend; Filter allein sind keine vollständige Schutzschicht | Rohzugriff unter eingeschränkter Rolle und Reuse einer Verbindung zwischen zwei Mandanten |
| Worker/Ereignisse | Scope mit Records und Service-Policy abgleichen; kein unkontrolliertes Replay | Fehlender Scope, Sendung zu falschem Mandanten oder zur falschen Gesellschaft, widerrufene nutzerdelegierte Aktion |
| Cache/Suche/Export | Tenant und – bei Gesellschaftsdaten – effektive Gesellschaft/Rechte einbeziehen; kontrollierte Ausgabe statt bloßer Schlüsselkonvention | Gecachter Treffer, Suchfacette oder Export aus fremdem oder inzwischen gesperrtem Scope erbringt keine Daten |
| Objektspeicher | Metadatenbindung an autorisierte Ressource; Zugriff per freigegebenem Schlüssel bzw. zeitlich begrenztem Link | Fremdes Objekt, abgelaufener Link und verschobene Zuordnung verwehren Zugriff |
| SignalR/Webhooks | Server bestimmt Gruppen und Ziele; keine Scope- oder Gruppenfreigabe aus Clientdaten | Zutritt zu fremder Gruppe und Zustellung an falsches Ziel werden verweigert; Sitzungswiderruf wird wirksam |
| KI/Plugins | Ausschließlich serverseitig erlaubte, gescopte Fähigkeiten; externe Übermittlung separat freigeben | Fremder Dokumenttreffer und ungenehmigter Aufruf werden abgewiesen |

Jede Abnahme nutzt mindestens zwei synthetische Mandanten, innerhalb eines davon zwei Gesellschaften sowie zulässige Kontrollfälle. Eine Prüfung des JSON-Scopes belegt nur Format und Konsistenz des Prüfarbeitsstands, nicht die tatsächliche Relation zu einem Mandanten in der Datenbank.
