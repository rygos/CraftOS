# PostgreSQL-Migrationsverfahren

P00-05 · Konventionen; die heute ausführbare [SQL-Referenzprobe](../../tools/probes/p00-05/README.md) ist ausdrücklich kein Produktionsmigrator.

## Zuständigkeiten und Reihenfolge

1. Infrastruktur-Bootstrap verwaltet Datenbank, Rollen und Berechtigungen deklarativ. Ein Modul verwaltet sein Schema, sein EF-Modell, seine versionierten Migrationen und sein eigenes Migrationsjournal (z. B. `tenancy.__ef_migrations_history`). Modulfreier Testcode und Referenz-SQL werden nicht vom EF-Migrator eingelesen. Toolchain aus der [Technologiebaseline](../project/TECHNOLOGY-BASELINE.md) verwenden.
2. Ein Deployment-Schritt startet den dedizierten Migrationszugang, nicht den Web-/Worker-Prozess. Migration je Datenbank serialisieren: Orchestrierungslease oder PostgreSQL-Lock auf einer reservierten physischen Verbindung über die gesamte Laufzeit, auch über nichttransaktionale Schritte hinweg. Bei einem Lock-Verlust keine weiteren Änderungen ausführen. Runtime-Zugänge erhalten niemals einen Fallback auf Migrationsrechte. Limitierte Verbindungs-, Sperr- und Statement-Zeiten pro Schritt definieren. Keine Zugangsdaten in Artefakten oder Logs.
3. Release-Artefakt und Modul-Migrationsstände eindeutig identifizieren. Audit- oder Deployment-Log erfasst erwartete und tatsächlich angewendete Version, Identität, Zeitpunkt, Fehler und Freigabe. Bereits veröffentlichte Migrationen nicht umschreiben. Neustart erkennt den Journalstand und wiederholt keinen erfolgreich abgeschlossenen Schritt. Transaktionale DDL und der zugehörige Journaleintrag werden gemeinsam bestätigt, wenn technisch möglich. Bei Abweichung keine Historieneinträge manuell vortäuschen.
4. Zuerst additive Änderungen, dann idempotenter und messbarer Backfill, danach Constraints validieren und neue Runtime umschalten. Destruktive Änderungen in einem separaten, genehmigten Schritt nach Ablauf des Kompatibilitätsfensters und erprobtem Wiederherstellungsplan. Mischbetrieb alter/neuer API- und Worker-Versionen vor Rollout testen. Bei großen Tabellen PostgreSQL-Lockwirkungen und Dauer im produktionsnahen Abbild messen; `CREATE INDEX CONCURRENTLY` ist nicht innerhalb eines Transaktionsblocks zulässig und kann nach Fehler einen invaliden Index hinterlassen [1]. Solche Schritte brauchen eine explizite Vor-/Nachprüfung, Wiederanlaufregeln und ggf. kontrollierte Bereinigung.

## Minimaler Nachweis für neue Migrationen

| Szenario | Nachweis |
| --- | --- |
| Neuinstallation | Leere Datenbank mit den freigegebenen Rollen migrieren; Schemata, Versionen, Rechte und geschützte Tabellen prüfen. |
| Upgrade | Vorversion mit synthetischen Datensätzen befüllen; neuer Stand behält Daten, Scope, Eindeutigkeit und Lesbarkeit im Kompatibilitätsfenster. |
| Teilfehler | Transaktionale Migration hinterlässt weder DDL-Teile noch falschen Journalstand. Nichttransaktionale Schritte prüfen Restobjekte und Wiederanlauf explizit. |
| Wiederholung und Parallelität | Zweiter Migrator wartet oder bricht kontrolliert ab; Wiederanlauf übernimmt exakt bestätigte Schritte. |
| Sicherheits-Gate | Migration unter vorgesehenem Migrationszugang, anschließend RLS-/Grant-Negativtests unter echter eingeschränkter Runtime-Verbindung. |
| Wiederherstellung | Restore/PITR und Dateispeicher auf isoliertem Ziel üben, Integrität und Konsistenz prüfen. Keine ungeprüfte Rückmigration über `Down` nach Datenverlust. |

P00-05 deckt frische transaktionale SQL-Anwendung, Rechte/RLS sowie einen absichtlich fehlschlagenden transaktionalen DDL-Schritt ab. EF-Upgrade, Koordination, Application-Verbindungspool und Restore sind spätere Abnahmen in P00-07/P00-11/P01/P19 und nicht durch diese Probe erfüllt.

P00-07 setzt den separaten [Host-Migrator](LOCAL-BACKEND.md) mit erstem EF-Modell, Journal und einer PostgreSQL-Sessionsperre um. Die [Abnahme](../testing/P00-07-ACCEPTANCE.md) deckt Initialisierung, Wiederholung, belegte Sperre und einen DDL-Fehler ohne falschen Journaleintrag ab. Noch kein Nachweis für Produkt-Upgrades, eine Mandantenmigration oder Restore.

P01-01 ergänzt nach dem unveränderten Hostschritt `InitialTenancy` unter separater Owner-Rolle und eigenem Journal. Die Sperre gilt über beide Schritte, nicht aber eine Gesamttransaktion. Die [lokale Prüfung](../testing/P01-01-ACCEPTANCE.md) erzwingt einen DDL-Fehler im zweiten Schritt und prüft den Wiederanlauf. Kein Restore-, PITR- oder Mischbetriebsnachweis. [Befehle und Rollen](LOCAL-BACKEND.md).

P01-02 fügt die Migration `20261216224144_Organization` im bestehenden Tenancy-Journal hinzu. Sie legt fünf Tabellen und die Funktion `tenancy.organization_grants_ok()` an. Bestehende Audits erhalten ein optionales Gesellschaftsfeld. Bei einer Aktualisierung zuerst [Bootstrap und Migrator](LOCAL-BACKEND.md) ausführen. Die neue Readiness verlangt die Tabellen, ihre Owner, erzwungene RLS und passende Rechte. Tabellen und Spalten enthalten nach Nutzung Geschäftsdaten. Für eine Rückkehr zum vorherigen Stand eine geprüfte Sicherung verwenden. [Prüfung des Upgrades](../testing/P01-02-ACCEPTANCE.md).

P01-03 ergänzt `20261216230257_OrganizationUnits` im Tenancy-Journal. Die Tabellen `department` und `team` sind zunächst leer. Bootstrap und Readiness prüfen die Rechte über `tenancy.unit_grants_ok()`. Den Migrator vor dem neuen Host starten. Der bisherige Host bleibt mit der Erweiterung lauffähig. Eine Rücknahme der Tabellen würde neue Zuordnungen entfernen. Vor einer Wiederherstellung daher die seit der Sicherung erfassten Änderungen abgleichen. [Upgrade-Prüfung](../testing/P01-03-ACCEPTANCE.md).

P01-04 legt mit `20261216231632_InitialIdentity` ein eigenes Journal sowie die Tabellen `identity.account` und `identity.account_audit` an. Zuerst über [Bootstrap und Migrator](LOCAL-BACKEND.md) die neue Owner-Rolle, das Schema und die Rechte einrichten. Für den Wechsel die bisherigen Webprozesse beenden, denn diese berücksichtigen keine Kontosperren. Bei Fehlern den Zugang geschlossen halten, die Ursache klären und die Migration wiederholen. Eine Rückkehr zum vorherigen Host würde Kontosperren ignorieren. Vor einer Wiederherstellung Kontostand und seitdem erfasste Sperren abgleichen. [Upgrade-Prüfung](../testing/P01-04-ACCEPTANCE.md).

P01-05 ergänzt über `20261216233239_MembershipBinding` im Tenancy-Journal eine dauerhafte Kennung je bestehender Mitgliedschaft und über `20261216233236_LoginAccess` in Identity Zugangsdaten, Sitzungen, API-Zugänge und deren Audit. Vor dem Wechsel sichern, den Webhost stoppen, Rollen erneut bereitstellen, beide Journalstände und Readiness prüfen. Der Altbestand erhält weder Passwörter noch Freigaben. Bei Teilfehlern geschlossen halten und nach Korrektur den Migrator wiederholen. Keine Rückmigration mit laufenden Sitzungen. Bei Wiederherstellung vor Wiederöffnung seit der Sicherung erfasste Sperren abgleichen, offene Codes und Zugänge widerrufen. [Upgrade-Prüfung](../testing/P01-05-ACCEPTANCE.md).

P01-06 ergänzt `20261216235000_PermissionPolicies` im Identity-Journal. Die Rollen und persönlichen Rechte starten leer. Die Plattformregel mit Revision 0 lässt zunächst alle Netze zu. Vor dem Wechsel sichern, den bisherigen Host stoppen, Bootstrap und Migrator ausführen und Readiness prüfen. Danach den Verwaltungszugang und die [Netzregeln](NETWORK-POLICY.md) prüfen. Alte Webprozesse würden die neuen Sperren ignorieren. Bei Fehlern den Zugang geschlossen halten und vor Wiederöffnung den aktuellen Rechte- und Sperrstand abgleichen. [Upgrade-Prüfung](../testing/P01-06-ACCEPTANCE.md).

P01-07 ergänzt `20261217000858_CompanyFields` im Tenancy-Journal. Vorhandene Lesefreigaben erhalten für Rechtsform und Sitz jeweils `read`. Schreibrechte der Mandantenverwaltung werden weiterhin von der Anwendung geprüft. Vor der Migration sichern und bisherige Hosts beenden, Bootstrap und Migrator ausführen und Readiness prüfen. Altversionen berücksichtigen keine verborgenen Felder. Bei Fehlern den Zugang geschlossen halten und vor der Wiederöffnung Freigaben einschließlich der seit der Sicherung erfassten Entzüge abgleichen. [Upgrade-Prüfung](../testing/P01-07-ACCEPTANCE.md).

P01-08 ergänzt `20261217002441_LoginFactors` im Identity-Journal mit `second_factor`, `passkey`, `factor_use` und der Prüfung `factor_grants_ok()`. Bestehende Konten erhalten keine automatischen Faktoren. Vor dem Freischalten alle Webhosts ersetzen. Ein älterer Host kennt die zusätzliche Anmeldepflicht nicht und darf nach Einrichtung eines Faktors keine Anmeldungen mehr annehmen. Bei Fehlern Zugriff anhalten und vorwärts korrigieren. Ein Down entfernt die Faktoren unwiederbringlich. Für eine Wiederherstellung müssen die Datenbank und die passende [Schlüsselablage](LOCAL-BACKEND.md#anmeldesicherheit) verfügbar sein. [Upgrade-Nachweis](../testing/P01-08-ACCEPTANCE.md).

## Quellen

[1] PostgreSQL 18: [CREATE INDEX – Building Indexes Concurrently](https://www.postgresql.org/docs/18/sql-createindex.html#SQL-CREATEINDEX-CONCURRENTLY).
