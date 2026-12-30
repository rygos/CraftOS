# ADR-0005: Modul-Schemas, expliziter Scope und PostgreSQL-RLS

- Status: Angenommen als Entwicklungsbaseline; Produktnachweis folgt in P01.
- Datum: 2026-12-15
- Arbeitspaket: P00-05

## Entscheidung

Eine PostgreSQL-Datenbank für den regulären Einzelbetrieb. Jedes Fachmodul besitzt sein Schema und seine Migrationen; private Tabellen anderer Module sind keine Schnittstelle. Mandanten- und Gesellschaftsdaten tragen den Scope physisch, werden durch passende Schlüssel/Constraints geschützt und erhalten `ENABLE` und `FORCE ROW LEVEL SECURITY`. SQL-Rollen sind nicht ERP-Rollen. Die Anwendung prüft weiterhin Identität, Aktion, Gesellschaft, Datensatz und Feld. Plattformregister und Betreiberzugänge werden gesondert behandelt, nie über eine NULL-Ausnahme in einer Gesellschaftspolicy.

1. Der Modul-Owner ist `NOLOGIN`; nur der getrennte, begrenzte Migrationszugang darf dessen DDL-Rechte gezielt annehmen. API und Worker haben keine Eigentümermitgliedschaft, keine DDL-Rechte, weder Superuser noch `BYPASSRLS`. Entziehe implizite `PUBLIC`-Rechte, vergib Schema-, Tabellen-, Spalten- und Funktionsrechte explizit. Für Querschnittsaufgaben zweckgebundene Schnittstellen bzw. separat autorisierte, protokollierte Betriebszugänge; kein globaler Routine-Bypass. `FORCE` betrifft normale Zugriffe des Owners; der Owner kann die Policy ändern, Superuser und `BYPASSRLS` umgehen sie [1].
2. Nach explizitem `BEGIN` und vor jeder geschützten Abfrage auf derselben physischen Verbindung setzt nur der vertrauenswürdige Anwendungsadapter `craftos.tenant_id` und `craftos.company_id` per parametrisiertem `pg_catalog.set_config(..., true)`. Die Werte stammen aus dem serverseitig autorisierten Kontext. Für reine Mandantenarbeit leere Gesellschaft explizit setzen. Leseregel und `WITH CHECK` verlangen bei Gesellschaftsdaten die Übereinstimmung beider IDs. Abwesende/leer gesetzte Werte ergeben keinen Treffer, ungültige Werte werden abgewiesen. Keine sessionweite Scope-Setzung und kein Rollenwechsel auf Pool-Verbindungen. Commit/Rollback und bestehender Pool-Reset gehören zum Pflichtpfad [2–3]. Berichte über mehrere Firmen verwenden explizit autorisierte Teilabfragen je Gesellschaft oder eine eigens abgesicherte Projektion.
3. Custom Settings sind keine Authentifizierung: Wer beliebiges SQL unter der Laufzeitrolle ausführen kann, kann auch den Scope ändern. RLS hilft gegen fehlende Anwendungsfilter, nicht gegen SQL-Injection oder kompromittierte DB-Anmeldedaten. Keine SQL-Funktion für Clients, Plugins, Formeln oder KI; parameterisierte Abfragen, minimaler Rollen-Scope, keine privilegierten Funktionen/Views als Ausweichpfad. Technische Constraint-Fehler, Details und Abfragekontext nicht offenlegen; PostgreSQLs Integritätsprüfungen können RLS umgehen und sonst Rückschlüsse ermöglichen [1].

## Abgewogene Optionen

- Nur ORM-Filter: einfach, aber vergessene Filter, Bulk-Operationen und Worker-Abfragen hätten keinen zusätzlichen Schutz im Datenbankpfad.
- Schema bzw. Datenbank pro Mandant: betrieblich aufwendiger bei Updates und gemeinsamen Auswertungen; dedizierte Installationen können dennoch separat betrieben werden. Kein transparenter Sharding-Mechanismus zugesagt.

## Terminkalender

`scheduling` speichert Termin und Kanalnachweis in einer Transaktion. Nach der Sperre für den Mandanten wird der Personalstand der Gesellschaft gegen gleichzeitige Änderungen gesichert. Neueste Fassungen sind für die Konfliktprüfung maßgeblich. Eine private Fassung bleibt an die ursprüngliche Mitgliedschaft und die aktive Personalzuordnung gebunden.

Für die [dedizierten Testkalender](../api/KALENDER-V1.md#dedizierte-testkalender) bindet erzwungene Zeilensicherheit die Verbindung und jeden Zustellbeleg an Mandant, Gesellschaft, Konto, Mitgliedschaft und Verbindung. Zusätzlich verlangt sie einen eigenen Lese- oder Schreibkontext. Die Laufzeit darf nur den aktuellen verschlüsselten Zugang, den Verbindungsstand und den Zustellstand ändern. Sie kann weder das Ziel umhängen noch einen Beleg löschen. Ein eindeutiger Zielabdruck verhindert eine zweite Verbindung zum selben Kalender. Je Gesellschaft und Anbieter besteht höchstens eine Bindung.

Schreibvorgänge verwenden die vorhandene Terminsperre je Mandant. Während HTTPS bleibt keine SQL-Transaktion offen. Eine befristete Arbeitssperre und die Generation der Einwilligung knüpfen jede Antwort an den aktuellen Stand. Vor einer externen Anlage speichert CraftOS die ungewisse Zustellung. Ein verlorener Beleg erlaubt danach nur die Suche nach der ersten Anlage. Die [Migration](../../src/Modules/Scheduling/Infrastructure/Migrations/20261223071500_DedicatedCalendars.cs) erweitert die bisherige Bereitschaftsprüfung um beide Tabellen.

## Mobile Aufträge

Bei der [mobilen Zuordnung](../api/MOBILE-AUFTRAEGE-V1.md) hält der Host den Mandantenkontext und bei Freigabe oder Abruf die bestehenden CRM- und Projektlesesperren. Scheduling sperrt anschließend `craftos.schedule` je Mandant zum Lesen gemeinsam und zum Ändern exklusiv, danach `craftos.personnel` gemeinsam je Gesellschaft. Nach Wartezeiten werden Sitzung, Personalstand und Buchung erneut geprüft. Die Lesesperren der äußeren Module bestehen bis zum einzigen schreibenden Commit in Scheduling. Der Entzug setzt keine aktive Projektakte voraus.

Die [Migration](../../src/Modules/Scheduling/Infrastructure/Migrations/20261223062602_MobileOrderAssignments.cs) bindet jeden Stand von `scheduling.mobile_order_assignment` an die konkrete Besetzung und Folgestände an die Vorgängerrevision. Der bestehende Kontext `scheduling.read` braucht zusätzlich eine eigene transaktionslokale Aktion, Niederlassung und Person. Die Eigenansicht verlangt Konto, Mitgliedschaft und Personalrevision. Die Disposition prüft genau einen Termin. RLS prüft beim Einfügen Zielbindung und Besetzung oder beim Entzug die unveränderten Bezüge des Vorgängers. Die Laufzeit darf diese Zeilen weder ändern noch löschen oder die Aussteller- und Zeitfelder lesen. `scheduling.mobile_orders_grants_ok()` prüft die Rollen, Spaltenrechte und Richtlinienstruktur.

Die [Dispositionsvorschau](../../src/Modules/Scheduling/Infrastructure/Migrations/20261230010000_DispatchPreview.cs) für #486 liest in derselben Sperrreihenfolge. Die Aktion `dispatch-preview` erhält keine Journalrichtlinie für die Runtime. Nur der vorhandene Scheduling-Eigentümer ohne Login und RLS-Umgehung darf für diese Aktion unter erzwungener RLS den exakt eingegrenzten Verlauf zur Berechnung lesen. Die reguläre Sicht `scheduling.mobile_dispatch_head` verwendet dessen Rechte mit `security_invoker=false` und `security_barrier=true`. Sie wiederholt den Filter und wählt zuerst die höchste Revision. Erst danach vergleicht sie die Zielbindung. Die Runtime erhält nur die drei nicht weitergebbaren Spaltenleserechte für `revision`, `withdrawn` und `matches_selected`. Die vier bisherigen Richtlinien bleiben unverändert.

Unter `READ COMMITTED` prüft jede Kopfabfrage den Katalog im selben SQL-Statement, das die Sicht liest. Ein `LEFT JOIN` erhält das Prüfergebnis auch bei leerer Sicht. Nur bei intaktem Vertrag und vollständig fehlender Kopfzeile ergibt sich Revision 0. Die Prüfung schließt den wirksamen Primärschlüssel aus Mandant, Gesellschaft, Niederlassung, Termin, Person und Revision ein. Er macht die höchste Revision je Verlauf eindeutig. Es gelten die regulären PostgreSQL-Relationssperren der Abfrage.

Der Host setzt die transaktionslokalen Parameter aus den geprüften Quellen. Die Datenbank kann keine persönliche Sitzung aus selbst gesetzten Parametern beweisen. Ein kompromittierter Host oder eine übernommene Datenbankrolle liegt außerhalb dieser Grenze. Die Katalogprüfung vergleicht die durch PostgreSQL 18.7 mit Suchpfad `pg_catalog` ausgegebenen Definitionen von Sicht und Richtlinien mit festen SHA-256-Werten. Für die bestehende Richtlinie `mobile_append` sind zwei exakte Darstellungen berücksichtigt. PostgreSQL 18.7 entfernt beim Dump und Restore die überzähligen Klammern der verschachtelten ODER-Vergleiche für den Zeilenvergleich. Bei einer weiteren Änderung der PostgreSQL-Ausgabe ist ein überprüfter Migrationsschritt erforderlich. Beim Start werden keine Referenzwerte neu gelernt.

## Folgen und Nachweis

Die [Referenzprobe](../../tools/probes/p00-05/README.md) übt Schema- und Rollenregeln sowie RLS an synthetischen Organisationen auf PostgreSQL aus. Die Probe belegt weder die Autorisierung des ERP noch tatsächliches Npgsql-Pooling. P00-07/P00-11 integrieren und testen diesen Pfad; P01 prüft API, Worker, Pooling, Datensatz-/Feldrechte und Mandantenwechsel mit echten Anwendungskontexten. Weitere Betriebsregeln siehe [Migrationsverfahren](../operations/DATABASE-MIGRATIONS.md).

### Konkretisierung P01-01

Für die erste Auswahl darf der Adapter im leeren Mandantenkontext ausschließlich eigene Mitgliedschaften über `craftos.actor_id` ermitteln. Erst die geprüfte Auswahl setzt `craftos.tenant_id`; der leere Gesellschaftswert bleibt ohne Zugriffsrecht auf Gesellschaftsdaten. Die Anlage erhält einen neuen serverseitigen Scope und eigene Erstellberechtigung. Der [Anwendungsnachweis](../testing/P01-01-ACCEPTANCE.md) nutzt lokale Testidentitäten, einen eigenen Tenancy-Owner und einen gemeinsamen Runtime-Zugang ohne Owner-Mitgliedschaft. [Grenzen und Folgeprüfungen](../security/TENANT-ISOLATION.md).

### Leserechte für Ereignisse in P01-10

Je Modul stellt eine [PostgreSQL-Sicht mit Sicherheitsbarriere](https://www.postgresql.org/docs/18/sql-createview.html) eine feste Auswahl für das [Protokoll](../api/AUDIT-V1.md) bereit. Die Basisdaten bleiben für die Hostrolle ausschließlich beschreibbar durch Einfügen. Die Lesepolicies gelten für den jeweiligen Moduleigentümer mit erzwungener Zeilensicherheit [1]. Ohne transaktionslokale Leserauswahl und Akteur bleiben die Sichten leer. Für Rechteänderungen werden zusätzlich der Mandant und das Recht zur Rollenverwaltung verlangt. Die Anwendung prüft den Inhaber vor der Auswahl. Hoststart und Bootstrap ändern keine fachlichen Grants.

## Quellen

## Personalverzeichnis

Das Schema `personnel` trennt die mandantenweit eindeutige Personalnummer von den Fassungen in der Stammgesellschaft. Die Laufzeit liest oder ergänzt im berechtigten Mandanten- und Gesellschaftskontext. Änderungen werden je Gesellschaft mit einer transaktionsgebundenen Sperre und unter Read Committed serialisiert. Nach dem Warten werden die aktuelle Revision und die Eindeutigkeit der optionalen Mitgliedschaft erneut geprüft. Die Nummer ist zusätzlich im gesamten Mandanten durch den eindeutigen Index geschützt.

`personnel.employee_qualification` bindet jedes Zeitfenster per Fremdschlüssel an Mandant, Gesellschaft und Personalidentität. Die Laufzeit erhält nur Spaltenleserechte. Erzwungene RLS verlangt den Transaktionskontext für Mandant, Gesellschaft, Akteur und Mitgliedschaft sowie die Operation `personnel.qualification.check` mit genau einer Person und Qualifikation. Die HR-Abfrage für Schreibvorgänge liegt innerhalb der bestehenden Sperrfolge von Scheduling für Mandant und Personalstand. Für diese bisherigen Zeitfenster bleibt der Laufzeitzugriff rein lesend.

`personnel.qualification_kind` versioniert Arten je Mandant. `personnel.qualification_assignment` bindet die Fassung per Fremdschlüssel an die Personalidentität der Gesellschaft und die konkrete Katalogfassung. Für beide Tabellen gelten erzwungene RLS und reine Spaltenrechte zum Lesen und Anfügen. Die Laufzeit darf keine Fassung aktualisieren oder löschen. Die Historie der Zuordnung nennt die bearbeitende Mitgliedschaft. Die gespeicherte Konto-ID ist für die Laufzeit nicht lesbar.

Der Kontext enthält Mandant, Gesellschaft, Akteur und Mitgliedschaft. Die Operationen `personnel.qualification.read`, `.edit` und `.manage` trennen Lesen, Zuordnen und Artenverwaltung. Nur `.manage` darf Katalogfassungen anfügen. Für Zuordnungen ist zusätzlich die gewählte Person verpflichtend. Nur `.edit` darf deren Fassungen anfügen. Der Dispositionsweg trennt `.select` für den Katalog von `.check` für die gewählte Person und Art. Prüfungen verwenden nur die jeweils jüngste Zuordnungsfassung. Datums- und Widerrufsfilter folgen erst danach.

HR-Schreibvorgänge sperren wie die Buchung zuerst den Mandanten in `craftos.schedule`, dann die Gesellschaft in `craftos.personnel`. Unter Read Committed wird die Revision nach dem Sperren geprüft. Ein vor der Buchung abgeschlossener Widerruf geht in die Buchungsprüfung ein. Bei umgekehrter Reihenfolge erscheint eine entstandene Lücke beim nächsten Lesen.

## Abwesenheiten

`personnel.absence_period` bindet Intervall, Widerruf und Revision an die Personalidentität der Gesellschaft. Die zugehörige Fassung in `personnel.absence_detail` enthält ausschließlich für HR die feste Art, Ganztagskennzeichnung und Bearbeitungsdaten. Beide Tabellen verwenden erzwungene RLS mit Mandant, Gesellschaft, Akteur und Mitgliedschaft. Die Laufzeit darf nur die benötigten Spalten lesen und neue Zeilen anfügen. Die Konto-ID ist für sie nicht lesbar.

`personnel.absence.read` und `personnel.absence.edit` sind auf die gewählte Person beschränkt. Nur die zweite Operation schreibt beide Zeilen in derselben Transaktion. Sie nimmt die Sperren für `craftos.schedule` und `craftos.personnel` in der Reihenfolge der Buchung. Eine spätere Meldung verändert die Buchung nicht.

Die Operation `personnel.availability` darf ausschließlich Zeitfassungen für die serverseitig ermittelte Schnittmenge aus angefragten und sichtbaren Personen lesen. Sie hat keinen Zugriff auf die Detailtabelle. Vor dem Filtern nach Widerruf und Überlappung bestimmt HR die höchste Revision je Eintrag. Nur die neutralen, zusammengefassten Zeitfenster verlassen das Modul. Der belegte Zeitraum im privaten Kalender bleibt davon unabhängig.

## Wochenmodelle

HR führt `personnel.work_model` und `personnel.work_assignment` als unveränderliche Revisionen mit erzwungener RLS. Nur die benötigten Spalten sind zum Lesen und Anfügen freigegeben. Die Konto-ID darf nur beim Anfügen gesetzt werden. Zwei zusammengesetzte Fremdschlüssel binden eine Zuordnung innerhalb von Mandant und Gesellschaft an eine Person und die exakte Profilversion. Nur `personnel.workmodel.edit` darf Revisionen ergänzen. HR sperrt vor jeder Änderung `craftos.personnel` exklusiv für Mandant und Gesellschaft und prüft unter Read Committed danach den aktuellen Stand einschließlich Aktivität, Revision und Überschneidung.

Die [eigene Auswertung](../api/WOCHENMODELLE-V1.md#persönlicher-tag) hält zuerst die gemeinsame Personalsperre und danach die gemeinsame Zeitsperre der eigenen Person. HR prüft unter dieser Sperre die aktive Mitgliedschaftsbindung erneut. Für `personnel.workmodel.self` sind nur die eigenen Zuordnungen und die durch deren jüngste wirksame Version referenzierten Profile erreichbar. Die Projektion an TimeTracking umfasst für die vollständigen Schichten nur die zugehörigen Regeln und den Sollwert des Berichtstags. Die HR-Historien und Bearbeiter bleiben in HR.

Die [Warnungsprüfung](../api/WOCHENMODELLE-V1.md#warnungen-prüfen) behält Konto und Mitgliedschaft der prüfenden Person im Transaktionskontext. Unter Mandanten- und Personalsperre bestimmt HR die eindeutigen aktiven Personen derselben Gesellschaft und Niederlassung. Die Prüfung berücksichtigt aktuelle Gesellschaftszugriffe und aktive Konten. `personnel.workmodel.warning` liest die fest zugeordneten Regeln für die einzeln ausgewählte andere Person. `time_tracking.warning_evaluate` ermittelt deren wirksame Schichten mit den genehmigten Korrekturen. Die Bestätigung nimmt die exklusive Zeitsperre der betroffenen Person und prüft nach dem Warten die Bindungen und die Warnung erneut.

Nur `time_tracking.warning_acknowledge` darf unter erzwungener RLS eine Zeile in `time_tracking.warning_acknowledgement` anfügen. Die Protokollzeile speichert die vollständige versionierte Grundlage, beide Bindungen, die Niederlassung, den Berichtstag, die Anfrage und den UTC-Zeitpunkt. Laufzeitleserechte beschränken sich auf Mandant, Gesellschaft, Person und Referenz. Für eine Wiederholung müssen auch die in der Richtlinie gebundenen Anfrage- und Prüferdaten übereinstimmen. Ein zweiter eindeutiger Schlüssel schützt die Anfrage-ID pro Mandant, Gesellschaft und prüfendem Konto. Die Laufzeit darf weder ändern noch löschen.

## Eigene Zeitaufzeichnungen

Im Schema `time_tracking` erzwingen `timesheet` und `time_entry` RLS. Die Laufzeit darf die notwendigen Spalten lesen und einfügen. Beide Tabellen binden die Zeilen an Mandant, Gesellschaft und die von HR ermittelte Person und verlangen Akteur und Mitgliedschaft im Transaktionskontext. `time_tracking.read` und `time_tracking.record` erlauben den Lesezugriff, nur die zweite Operation darf neue Zeilen ergänzen. Neue Aufzeichnungen benötigen eine Anfragekennung.

[TimeTracking](../api/EIGENERFASSUNG-V1.md) hält vor der HR-Abfrage die gemeinsame Transaktionssperre auf `craftos.personnel` für Mandant und Gesellschaft bis zum Commit. Änderungen der Personalzuordnung verwenden dort die exklusive Sperre. Für eine Anlage folgt eine exklusive Sperre in `craftos.time_tracking` für Mandant, Gesellschaft und Person. Unter Read Committed prüfen die folgenden Abfragen Wiederholung und Überschneidung gegen den vorherigen bestätigten Stand.

Für eine neue [Auftragszeit](../api/AUFTRAGSZEITEN-V1.md) sperrt CRM zuerst den aktiven Kunden zum Lesen und hält `craftos.active_sites` gemeinsam pro Mandant und Kunde. Archivierung und Wiederherstellung von Baustellen verwenden dafür die exklusive Sperre. Projects hält anschließend `craftos.project_plan` gemeinsam pro Mandant und Projekt, Änderungen der Projektakte exklusiv. Die Abfrage des Projektstands folgt unter Read Committed nach der Sperre. Erst danach folgen die beschriebenen Personal- und Zeitsperren. Die äußeren Lesevorgänge halten ihre Sperren bis nach dem einzigen schreibenden Commit in TimeTracking.

`time_tracking.allocation` ergänzt den eigenen Bereich mit erzwungener RLS. `time_tracking.allocations` liest nur die geöffnete Aufzeichnung. `time_tracking.allocate` prüft Anfragekennung und Überschneidungen im gesamten eigenen Personenbereich, darf aber nur an die geöffnete Aufzeichnung mit passendem Akteur und passender Mitgliedschaft anfügen. Ein zusammengesetzter Fremdschlüssel bindet den Bezug zur Aufzeichnung. Die Laufzeit hat nur Spaltenrechte für Lesen und Einfügen. Akteur, Mitgliedschaft und Erfassungszeit sind ausschließlich beim Einfügen zugänglich. `time_tracking.allocation_grants_ok()` prüft die Berechtigungen und die RLS-Struktur.

Für die [Rücknahme eines Korrekturantrags](../api/ZEITKORREKTUREN-V1.md) gilt dieselbe exklusive Personensperre wie für die Entscheidung. `time_tracking.correction_withdrawal` erzwingt RLS. Der zusammengesetzte Fremdschlüssel und die restriktive Richtlinie binden jeden Eintrag an den bereits sichtbaren Antrag in Mandant und Gesellschaft. Nur die ursprüngliche aktive Zuordnung darf eine Zeile anfügen. Im Vorgang `time_tracking.record` müssen Konto, Mitgliedschaft, Person, Aufzeichnung, Antrag und Rücknahmekennung passen. Die Niederlassung gehört nur zur Prüfung. Die beiden Einfügerichtlinien schließen den jeweils anderen Abschluss aus. Die Laufzeit darf fünf Spalten lesen und sechs einfügen. `actor_id` darf sie nur schreiben. `time_tracking.correction_withdrawal_grants_ok()` prüft die Rechte und die RLS-Struktur.

## Monatszeiten

Die [Monatsfreigabe](../api/MONATSZEITEN-V1.md) verbleibt in TimeTracking. Unter derselben Personensperre wie bei Erfassung, Korrektur und Zuordnung legt die Einreichung in einer Transaktion Antrag, Quelle und zwei getrennte Projektionen an. `period_submission` trägt Monatsgrenzen, Version, Vorgänger, interne Vergleichswerte und die auf tatsächliche Zeiten beschränkte Ansicht. `period_source` hält die vollständigen, zeitlich geschnittenen Quellen. Für diese Tabelle hat die Laufzeit ausschließlich Spaltenrechte zum Einfügen.

Anträge, Quellen, Entscheidungen und Konfliktvermerke werden nur angefügt. Die [Migration](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222190159_MonthlyPeriods.cs) erzwingt RLS auf allen vier Tabellen. Der Prüfvorgang bindet fremde Anträge an die aktuelle Niederlassung und trennt Konto, Mitgliedschaft und Person. Der Host prüft die aktuelle beidseitige Zuordnung zur Gesellschaft und Niederlassung. Die Entscheidung sperrt die antragstellende Person und ist auf die gewählte Einreichung begrenzt.

Die [Rücknahme](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222195005_PeriodWithdrawal.cs) ergänzt `period_withdrawal` mit erzwungener RLS und Spaltenrechten. Nur das ursprüngliche Konto mit gleicher Mitgliedschaft und aktiver Person derselben Gesellschaft darf eine Zeile zu seinem offenen Antrag anfügen. Die aktuelle Niederlassung muss eindeutig sein und darf sich geändert haben. Der getrennte Abschluss bewahrt die historische Zuordnung und lässt die Entscheidung leer. Unter derselben Personensperre schließen sich Rücknahme und Entscheidung gegenseitig aus. Die Prüfliste enthält nur offene Versionen.

Spätere Erfassungen, Zuordnungen und Korrekturanträge vermerken im selben Commit unter derselben Sperre jeden betroffenen offenen Stand in `period_conflict`. Die Entscheidung liest den Vermerk nach Wartezeiten erneut. Damit kann der Prüfvorgang eine veraltete Genehmigung ablehnen, ohne fremde Zeitquellen oder Projektakten lesen zu dürfen. Der App-Zugang erhält keine Änderungs- oder Löschrechte.

## Interne Monatsübergabe

Die [Übergabe](../api/MONATSUEBERGABE-V1.md) verwendet dieselben geprüften Quellen im Arbeitsspeicher. Unter der Personensperre liest der Dienst je Aufzeichnung nur die zur Zuordnung erforderlichen unveränderlichen Spalten. Die Laufzeit behält ausschließlich ihre bisherigen Einfügeprivilegien auf `period_source`. Das [Upgrade](../../src/Modules/TimeTracking/Infrastructure/PeriodProjectionUpgrade.cs) öffnet, prüft und schließt jeweils einen historischen Antrag im Scope des Schemaeigentümers. Seine temporären Richtlinien werden in derselben Transaktion wieder entfernt.

Nur die positive Entscheidung erzeugt die beiden unveränderlichen `period_delivery`-Zeilen. Eine `period_projection` ist für die Laufzeit erst mit passender Freigabe und passendem Ziel, Mandanten, Betrieb, Niederlassung und Antrag lesbar. Jeder Versuch und jede Empfangsbestätigung sind daran gebunden. Der Dienst prüft die aktive Zuordnung beider Personen unter gemeinsamer Mandanten- und Personalsperre vor der Übernahme und vor jeder Wiederholung.

Die Empfänger speichern `inbox_position` und `period_receipt` in jeweils einer eigenen Transaktion. Der technische Index bindet eine Folge von Nachrichten an ihre erste Bestätigung. Er führt keine Personendaten im Klartext und enthält keine Zeitwerte. Die Belege erfordern zusätzlich eine genaue Niederlassung und Nachricht. Der projektbezogene Empfang sperrt aktive Kunden und Einsatzorte in stabiler Reihenfolge, anschließend die Projektakten. Nach jeder Wartezeit prüft er den aktuellen Projektstand. Alle acht Tabellen erzwingen RLS. Die Laufzeit erhält nur erforderliche Spaltenrechte für Lesen und Einfügen.

[1] PostgreSQL 18: [Row Security Policies](https://www.postgresql.org/docs/18/ddl-rowsecurity.html).

[2] PostgreSQL 18: [SET](https://www.postgresql.org/docs/18/sql-set.html), Transaktionsgrenzen.

[3] PostgreSQL 18: [Server Administration Functions](https://www.postgresql.org/docs/18/functions-admin.html), Konfiguration über `set_config` und `current_setting`.

## Persönliche Gerätefreigaben

`identity.offline_revision` erlaubt der Hostrolle nur spaltengebundenes Lesen und Anfügen. Erzwungene RLS bindet jede Zeile an Konto, Mandant, Mitgliedschaft und Gesellschaft. Das Anfügen verlangt zusätzlich die aktuelle gültige persönliche Sitzung und den zugehörigen opaken Personalprüfwert. Beide Richtlinien werden einschließlich Rollen, Kommandos und Ausdrücken auf Abweichungen geprüft. Ein Schema-Rückbau darf Freigaben und Widerrufe nicht löschen. `identity.offline_grants_ok()` prüft die Rechte bei der Rollenwiederholung und vor der Hostbereitschaft. Der Host prüft den aktuellen [Zugang](../api/OFFLINE-ACCESS-V1.md) unter Mandanten- und Personalsperre vor der Kontosperre. Stilllegung fügt eine unveränderliche Schlussrevision hinzu.
