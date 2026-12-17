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

## Gemeinsame Prüfung P01-15

Zwei unabhängige Konten legen je einen Betrieb mit derselben Anforderungskennung an. Im ersten Betrieb gibt es zwei Gesellschaften, im zweiten eine. Jede Gesellschaft verwendet den Namen „Montage“, die Niederlassung `HQ`, denselben Belegauftrag und die Nummer `MI-000017`. Sitz, Gesellschaftskennung, Briefkopf und Dateiinhalt unterscheiden sich. Die [Prüfung mehrerer Kanäle](../../tests/integration/isolation_smoke.py) wechselt zwischen den Betrieben und prüft anschließend eine vorübergehende Mitgliedschaft.

| Kanal | Serverseitige Grenze | Geprüftes Verhalten |
| --- | --- | --- |
| API und Profil | Konto, Mitgliedschaft, Gesellschaftsfreigabe, einzelne Felder | Fehlender Zugang und fremde Auswahl liefern keine Gesellschaftsdaten. Widerruf wirkt beim nächsten Aufruf. |
| Datenbank | Laufzeitrolle, lokale Einstellungen und erzwungene RLS | Eine Backend-PID für drei Gesellschaften. Nach Commit und Rollback ist keine Niederlassung sichtbar. Das gilt auch bei fehlender Gesellschaft und bei gemischten IDs. |
| Suche | Nur freigegebene Gesellschaften und Felder gehen in die Projektion ein | Namensgleichheit, fremder Sitz, ausgeblendetes Feld und Rechtewechsel ergeben keine fremden Treffer. |
| Auftrag | Der [Exportdienst](../../src/Modules/Tenancy/Infrastructure/CompanyFields.cs) liest erst unter der Mandantensperre. Der [Hintergrundprozess](../../src/Host/Web/CompanyExportWorker.cs) erhält ausschließlich die freigegebene Zeile mit Geltungsbereich. | Die Freigabe bleibt bis zum Abschluss der Anfrage unter derselben Lesesperre. Der Auftrag erhält weder einen Datenbankkontext noch ein Zugangsmittel. Leere IDs, abgebrochene Anfragen und eine volle Warteschlange liefern keine Datei. |
| Cache | [Prozesslokal](../../src/Modules/Tenancy/Infrastructure/CompanyExportQueue.cs), höchstens 64 Einträge, 15 Sekunden Gültigkeit. Schlüssel aus Mandant, Gesellschaft, Konto, Mitgliedschaft, Revision und exakter Projektion. | Der Cache wird erst nach der erneuten Berechtigungsprüfung befragt. Geänderte Feldsicht, Mitgliedschaft oder Revision erhalten keinen alten Treffer. Die Ausgabe ist eine eigene Kopie. |
| Zustellung | Eine lokale Abschlussmeldung pro Export bindet Auftrag und vollständigen Geltungsbereich. Nur die anfordernde Instanz hält den Empfänger. | Falsche Auftrags-ID, abweichende Freigabe, Wiederholung und verspätete Meldung nach Abbruch werden verworfen. Die [Tests](../../tests/unit/CraftOS.Host.Tests/ExportIsolationTests.cs) verwenden dieselbe Implementierung wie der Web-Host. |
| Export | JSON-Anhang mit serverseitig bestimmter Gesellschafts-ID und `Cache-Control: no-store` | 15 parallele Abrufe für drei Gesellschaften, zwei Sichtstufen und Entzug. Im Browser wird die tatsächliche Datei geprüft. |
| S3 und Wiederanlauf | Die Sicherungsrolle besitzt installationsweiten Zugriff. Für den ausdrücklich freigegebenen [Mandantenexport](../operations/RECOVERY.md#nur-einen-mandanten-bereitstellen) gilt die Bindung an Mandant, Gesellschaft und Beleg. | Drei gleichnamige Objekte mit unterschiedlichen Bytes. Nur die beiden zum gewählten Mandanten gehörenden Dateien gelangen durch die [Wiederherstellung](../../tests/integration/recovery_smoke.py). |
| Outbox | Die Laufzeitrolle darf Aktivierungen nur im passenden Mandantenkontext einfügen. Sie darf keine allgemeine Warteschlange auslesen. | Bei fehlendem Kontext und widersprüchlicher Hülle wird kein Ereignis eingetragen. |

Der auf die HTTP-Anfrage begrenzte Export überlebt keinen Prozessneustart. Bei Überlastung, Stillstand oder Überschreitung der Wartezeit von drei Sekunden scheitert die Ausgabe. Die Anmeldung und die Feldrechte sind für einen neuen Versuch erneut erforderlich. Der lokale Abschluss ist ein internes Ereignis, kein externer Integrationsvertrag. Für die spätere dauerhafte Zustellung aus der [Outbox](../architecture/EVENTS.md) sind insbesondere Wiederanlauf und Idempotenz je Abonnent gesondert nachzuweisen.

## Ausstehende Nachweise

Die kombinierte technische Abnahme gilt für die aktuell implementierten Kanäle und synthetischen Testdaten. Eigene Freigaben bleiben für Produktionsidentitäten, Betrieb mit mehreren Instanzen, produktive Aufbewahrung, weitere Fachmodule, verteilte Cache- und Suchsysteme, Benachrichtigungen, Webhooks, mobile Synchronisation, Echtzeitkommunikation, Plugins und KI erforderlich. Der Sicherungszugriff ist kein allgemeiner Dateizugriff der Anwendung. Die Vertragsentwürfe für spätere Module erweitern die heutigen Berechtigungen nicht.
