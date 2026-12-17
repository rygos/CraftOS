# Mandantentrennung – implementierter Umfang

P01-01 · [Zielbild](../architecture/TENANCY.md) · [ADR-0005](../adr/0005-postgres-isolation.md) · [Prüfprotokoll](../testing/P01-01-ACCEPTANCE.md)

## Identität und Rechte

Der [Hostadapter](../../src/Host/Web/LocalTenantAccess.cs) stellt `ITenantActor` je HTTP-Anfrage bereit. Für den gesonderten Testzugang sind `Development`, explizit konfiguriertes Manifest und Loopback gemeinsam erforderlich. Zwei zufällige Testzugänge sind jeweils eine Stunde gültig. Der Host liest bei jeder Anfrage das private Manifest mit IDs, Ablauf, Plattformberechtigung und SHA-256-Prüfwerten. Kein Standardkonto, kein Login über Nutzer-ID, kein Fallback bei fehlender Konfiguration. Das lokale Modell ist für einen vertrauenswürdigen Entwicklungsrechner ohne öffentliche Weiterleitung bestimmt: derselbe Unix-Benutzer kontrolliert beide Konten und die Datenbank. Es ersetzt keine sichere Identitätsverwaltung für Dritte.

Seit P01-04 prüft der Host zusätzlich den [Plattformstatus](../architecture/IDENTITY.md). Eine Kontosperre verhindert auch bei fortbestehenden Mitgliedschaften die nächste geschützte Anfrage. Die Benutzerverwaltung erhält keinen fachlichen Zugang zu Mandanten durch das Plattformrecht.

Bei [persönlichen Sitzungen und API-Zugängen](../api/ACCESS-V1.md) prüft Identity die gespeicherte Freigabe und das Konto neu. Der HTTP-Adapter begrenzt den API-Zugang auf die markierte Einzelroute und die freigegebene Mandanten-ID. Tenancy vergleicht unter der Mandantensperre zusätzlich die Kennung der aktuellen Mitgliedschaft. Beim Wiedereintritt entsteht eine neue Kennung. Der Zugriff auf Mitgliederlisten bleibt gesperrt.

| Aktion | Ohne Zugang | Konto ohne Zugehörigkeit | Mitglied | Anlegendes Mitglied |
| --- | --- | --- | --- | --- |
| Eigene Zuordnungen listen | nein | ja | ja | ja |
| Neuen Mandanten anlegen | nein | mit `CanCreate` | mit `CanCreate` | mit `CanCreate` |
| Gewählten Stamm lesen | nein | nein | ja | ja |
| Namen ändern, Gruppen pflegen | nein | nein | je nach [Recht](../user/RECHTE.md) | ja |
| Mitglieder sehen, Rechte vergeben, fremdes Mitglied hinzufügen/entfernen | nein | nein | nein | ja |
| Eigene Verwaltung entfernen oder übertragen | nein | nein | nein | nein |

## Datenzugriff

1. Der [Tenancy-Dienst](../../src/Modules/Tenancy/Infrastructure/TenantService.cs) öffnet eine Transaktion, setzt `craftos.actor_id` aus dem geprüften Konto und initialisiert `craftos.tenant_id` und `craftos.company_id` ausdrücklich leer. Nur die eigenen Mitgliedschaften sind zur Auswahl lesbar. Keine allgemeine Verzeichnisabfrage über Mandantenstämme.
2. Bei der Anlage erzeugt der Server die neue ID. Bei bestehenden Mandanten prüft er die Zugehörigkeit **vor** Auswahl des Scopes, sperrt den Stamm für Lesen bzw. Schreiben und prüft die Mitgliedschaft nach einer möglichen Wartezeit erneut. Änderungen an Mitgliedschaften nehmen dieselbe Schreibsperre. Der Standard `READ COMMITTED` liefert die neue Sicht je Statement. Keine aus einer früheren Anfrage übernommenen Rechte.
3. Die vier Tabellen `tenant`, `membership`, `audit` und `outbox` unterliegen erzwungener PostgreSQL-RLS. Die Laufzeitrolle darf keine DDL ausführen und keinen Owner annehmen. Die Datenbank beschränkt den Scope zusätzlich zur Anwendung. Sie authentifiziert aber keine Benutzer anhand der transaktionslokalen Settings. Nur der vertrauenswürdige Adapter darf SQL ausführen. Readiness ist ein Betriebsindikator, kein Ersatz für die Autorisierung.
4. Änderungen schreiben Aktion, Akteur, ggf. betroffenes Konto, Zeitpunkt und Revision in derselben Transaktion. Bei Anlage entsteht auch ein `tenancy.tenant-activated.v1`-Datensatz ohne Nutzdaten in der Outbox. Die Laufzeitrolle hat auf beide Tabellen nur Einfügerechte. Rücknahme bei Fehler, danach kein wiederverwendeter EF-Trackingzustand. Die Anwendung protokolliert weder Namen noch Zugangsmittel als Betriebsdaten.

## Unternehmensstruktur ab P01-02

Seit P01-03 gelten die Gesellschaftsgrenzen auch für Abteilungen und Teams. Jeder Eintrag verweist auf seine Gesellschaft. Optionale Elternschlüssel enthalten zusätzlich Mandant und Gesellschaft. Bei einem Wechsel prüft der Dienst beide Objekte innerhalb derselben Freigabe und derselben Transaktion. Eine organisatorische Zuordnung erteilt keine Rechte. [Prüfung](../testing/P01-03-ACCEPTANCE.md).

Die [Organisations-API](../api/ORGANIZATION-V1.md) prüft nach derselben Zeilensperre zuerst die Mandantenmitgliedschaft. Gruppen sind ein mandantenweites Verzeichnis. Gesellschaftsnamen und Zuordnungen liefert die API nur nach Abgleich mit den Lesefreigaben des Kontos in `company_access`. Beim Anlegen einer Gesellschaft erhält die Verwaltung den ersten Eintrag. Keine Leseberechtigung durch die Gruppenzuordnung. Der Austritt aus dem Mandanten entfernt alle Gesellschaftsfreigaben desselben Kontos in derselben Transaktion.

`company_group`, `company` und `company_access` sind mandantengebunden. Erst nach geprüfter Freigabe oder bei neuer serverseitiger ID setzt die Anwendung den Gesellschaftskontext. `company_profile` und `branch` verlangen per erzwungener RLS beide IDs. Zusammengesetzte Fremdschlüssel binden die Verweise an ihren Geltungsbereich. Das Audit verknüpft die Revision mit Aktion, Gesellschaft und Zielobjekt. Eine zusätzliche Einfügeprüfung bindet die Gesellschaft an den aktuellen Kontext.

## Gesellschaftsfelder

Die [Feldprüfung](../../src/Modules/Tenancy/Infrastructure/CompanyFields.cs) liegt bei Tenancy. Der bestehende Datensatzzugriff bestimmt, welche Gesellschaften überhaupt auswählbar sind. Rechtsform und Sitz werden nur gemäß den individuell freigegebenen Stufen ausgegeben. Verborgene Eigenschaften fehlen in der JSON-Ausgabe. Gesamtbearbeitung und Freigabe bleiben der Verwaltung vorbehalten. Die Einzelbearbeitung prüft das angeforderte Feld unter der Mandantensperre vor der Revisionsänderung. Änderungen an Freigaben und Stammdaten schreiben in derselben Transaktion einen gesellschaftsbezogenen Audit-Eintrag.

Die Suche prüft seitenweise nur Gesellschaften mit aktuellem Zugriff und setzt für jedes gelesene Profil den jeweiligen RLS-Kontext. Detailansicht, Suchvergleich, Ergebnis und Export verwenden dieselbe Projektion. Ein nicht ausgegebenes Feld kann dadurch keinen Treffer auslösen. Der Export liest frisch vom Server. Bereits angezeigte Angaben und gespeicherte Dateien werden nicht fernverwaltet. Die Tests beziehen sich auf die [Gesellschaftsansicht](../testing/P01-07-ACCEPTANCE.md).

## Ausstehende Nachweise

Keine Freigabe für echte Betriebsdaten. Produktionsidentitäten, Datensatz- und Feldrechte weiterer Module und übergreifendes Audit einschließlich abgewiesener Aktionen sind getrennte Arbeitspakete. Auch Retention, Rechte bei Hintergrundarbeit, Cache, globale Suche und weitere Exporte, Dateiablage, Benachrichtigungen, Echtzeitkommunikation, Plugins und KI müssen bei ihrer Einführung separat geprüft werden. Keine Zusage einer Ereigniszustellung oder Lizenzvergabe. P01-15 prüft die kombinierte Isolation; Wiederherstellung und Produktivbetrieb brauchen eigene Nachweise.
