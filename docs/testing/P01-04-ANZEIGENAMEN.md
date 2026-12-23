# P01-04 — globaler Anzeigename nur über Plattformverwaltung

[#363](https://github.com/rygos/CraftOS/issues/363), genehmigte Pilotregel.
Die persönliche Profiloberfläche bleibt für Farbschema und Abstände
zuständig; Anzeigename ist lesbar, Benutzername bleibt unveränderlich.
Alte Clients dürfen bei passender Revision den unveränderten Namen
mitsenden; neue Clients lassen ihn weg. Ein tatsächlicher anderer Name
im persönlichen Profil ergibt HTTP 403 (auch für Plattformadministratoren).
Die explizite Plattformverwaltung mit `CanManageUsers` bleibt der
einzige Weg zur individuellen Namensänderung, mit bestehendem Audit,
Versionskonflikt und Schutz vor eigener Kontosperre. Mandantenbesitz
oder Mandantenadministration sind keine globale Berechtigung.

## Datenbankschutz, unveränderte Datenschutz-Zurücksetzung

Die bisherige gemeinsame Runtime-Rolle hat wegen beider bisherigen
Wege UPDATE auf `account.display_name`; die bestehende RLS unterscheidet
den aktuellen eigenen Actor und die vertrauenswürdig gesetzte
Plattformadministrator-Session. Reine UI-/API-Einschränkung ist daher
nicht die vollständige Datenbankabsicherung.

Die bestehende ausdrücklich bestätigte Datenschutz-Zurücksetzung des
Kontoprofils ist **keine frei wählbare Namensänderung**: Nach
Passwort/TOTP, überprüftem und einmalig wirksamem Ticket/Scope und
Bestätigung setzt sie den festen neutralen Anzeigenamen „Persönliches
Konto“, Farbschema und Abstände zurück, mit genau einem bestehenden
`account.privacy`-Audit und Revision +1. Diese Funktion und alle
bisherigen Datenschutz-Negativprüfungen müssen erhalten bleiben.

Vorgesehene reversible SQL-only Migration ohne Änderung bestehender fachlicher Daten:

- Vier nullable DB-interne Metadatenspalten an bestehendem, eng
  gescoptem Datenschutzbeleg: `receipt_transaction xid8`,
  `receipt_postmaster_started`, `receipt_database_oid` und
  `receipt_system_identifier`. Ein BEFORE INSERT invoker Trigger
  überschreibt jeden gelieferten Wert stets mit der tatsächlich
  zugeteilten vollständigen Top-Level-ID `pg_current_xact_id()`, dem
  aktuellen Postmaster-Start, der aktuellen Datenbank-OID und der
  Systemkennung (`pg_control_system()`, bestehende öffentliche
  Ausführungsberechtigung, keine neue Grant-Anweisung). Keine fachlichen
  Nutzdaten oder neue App-/Export-DTO. Bereits vorhandene Belege
  bleiben unverändert (NULL); noch offene ältere Disclosure-Tickets
  erfordern eine neue Disclosure. Dies verhindert auch eine lediglich
  in SAVEPOINT/RELEASE eingefügte Disclosure: Zeilen-xmin können
  verschieden sein, aber die Top-Level-ID ist dieselbe. Nur ein
  früherer, passender Disclosure-Beleg mit anderer Top-Level-ID,
  derselben aktuellen Instanz und `pg_xact_status(...)='committed'`
  ist zulässig; unbekannter/NULL Status scheitert geschlossen. Auf dem
  unterstützten Restore in eine frische DB/Server oder nach normalem
  Postmaster-Neustart ist eine neue Disclosure erforderlich. Die
  Systemkennung plus Datenbank-OID/Postmasterzeit sind keine
  kryptografisch eindeutige Zusage gegen beliebige nicht unterstützte
  physischen Klone oder manipulierte Systemuhren. Kein 32-Bit-xmin-/
  Epoch-Raten. Der Dienst verweigert solche alten Bestätigungen mit 409
  bereits vor Löschung, Trigger prüft erneut in der Belegtransaktion.
- Vor tatsächlichem UPDATE von display_name ein invoker Trigger. Zulässig
  ist die bestehende Plattformadministration oder ausschließlich der
  verschachtelte feste Privatprofil-Reset aus dem aktuellen bestätigten
  Erase-Beleg, gleicher eigener Actor/Mandant/Mitgliedschaft, exakte
  zuvor festgeschriebene passende Disclosure (bisherige 5-Minuten-Regel),
  aktueller Erase-Beleg mit genau dieser gestempelten Top-Level-ID sowie fester Name,
  system/standard und Revision +1, kein Handle-/Status-/ID-Wechsel.
  Direkte UPDATE-Anweisungen mit beliebigem oder neutralem Namen werden
  auch bei gefälschtem Scope-Marker nicht zugelassen (nur echter
  verschachtelter Triggerkontext kann Ausnahme bilden).
- Der eng begrenzte invoker AFTER INSERT Trigger des bestehenden
  `privacy_receipt` führt nur bei `erase` + `tenant-and-profile`
  die ursprüngliche Änderung und ihr ursprüngliches Audit aus.
  `PrivacyService` prüft weiterhin die vorhandenen Passwort-, TOTP-,
  Ticket-, Scope-, Versions-, Sitzungs-, Beleg- und Löschregeln; nur die
  atomare Profilmutation/Audit wandert zur Belegtransaktion. Kein
  zusätzlicher Beleg, keine doppelte Revision, keine weitere Rolle
  oder SELECT/UPDATE-Berechtigung. Verwendete Erase-Belege können nicht
  erneut angelegt werden (bestehende PK); gefälschte/missing/fremde/
  nicht passende oder in derselben Transaktion erst erzeugte Disclosure
  darf nicht zur Ausnahme führen. Das transaktionslokale exakte
  Belegmerkmal wird bei Erfolg sofort geleert; fehlgeschlagene Anweisung
  wird zurückgerollt. Keine `SECURITY DEFINER`-Ausweitung.
- Die bisherige `identity.runtime_grants_ok()`-Prüfung bleibt vollständig
  erhalten und prüft zusätzlich Metadatentypen, Eigentümer/erzwungene RLS/enge Rechte der Datenschutzbelege, Existenz, Aktivierung, Funktion,
  invoker-Attribut, Owner, Rechte und exakten Funktionskörper der drei
  Trigger. Bereits bestehende Bootstrap-/Host-Readiness verwenden diese
  Prüfung. Trigger und Funktionen sind nicht für den Runtime-Aufrufer
  direkt ausführbar. Rollback entfernt ausschließlich die neu angelegten
  Trigger/Funktionen sowie die neue ausschließlich technischen Transaktionsmetadaten-Spalten und stellt die bisherige Readiness-Prüfung her;
  keine fachliche Tabellen-, Datenschutzbeleg- oder Auditlöschung. Nur gemeinsam mit dem
  passenden vorherigen Anwendungsstand zurückrollen.

**Vertrauensgrenze:** Die bestehende Runtime-Verbindung ist kein
beliebiger Benutzer-SQL-Zugang. Sie setzt vertrauenswürdig die
Actor-/Admin-GUCs und darf bereits eigene Datenschutzbelege schreiben.
Die DB kann die Anwendungssignatur bzw. Passwort-/TOTP-Prüfung nicht
unabhängig kryptografisch nachweisen. Ein vollständig kompromittierter
vertrauenswürdiger SQL-Runtime-Prozess könnte wie bisher seine eigene
Disclosure-/Erase-Belegfolge in getrennten Transaktionen fälschen; die
Privatprofil-Ausnahme autorisiert selbst dann ausschließlich den festen
neutralen Reset, keinen beliebigen Namen. Die normale API autorisiert
keinen solchen Zugriff und prüft weiterhin die echte Bestätigung.

## Akzeptanz und Regressionen

- Persönlicher Name nicht editierbar, normale und platform-Admin-
  `/me`-Namensänderung 403 ohne Revision/Audit/Wertänderung. Präferenzen
  mit unverändert mitgesendetem bzw. fehlendem Namen erfolgreich,
  veraltete Revision 409. Normale Nutzer und Mandantenbesitzer können
  sich über die globale Verwaltungsroute nicht umbenennen.
- Plattformadministration benennt exaktes Konto mit unverändertem Handle
  und exakt einem zugehörigen Audit/Revision um; gültige Namen, Suche,
  Revision/Konkurrenz und eigene Sperre weiterhin geprüft.
- Tatsächlich migrierte PostgreSQL-Runtime-Rollenverbindung: gewöhnlicher
  direkter UPDATE eines anderen oder neutralen Namens verweigert,
  ohne/mit gefälschtem Marker, fehlender/fremder/veralteter Disclosure,
  falschem Scope, bereits verbrauchtem oder im gleichen Tx erfundenem
  Erase-Beleg. Kein zweiter Reset, keine Daten-/Auditänderung bei Fehler.
  Deaktivierter/abweichender Trigger oder erweiterte Funktionenrechte
  werden von tatsächlicher Readiness erkannt.
- Bestehendes tatsächliches Privacy-HTTP-Szenario mit Passwort/TOTP,
  falschen/veralteten/fremden Tickets, Auditfehler-Rollback, paralleler
  einmaliger Erasure, ausgewählter Mandant, neutralem festen Namen,
  Präferenzen und genauer Audit-/Revisionserhaltung. Vollständige
  Wiederherstellung bewahrt Trigger und sämtliche Belege; kein breiter
  historischer Benutzerzugriff.
- Chromium prüft schreibgeschützten Namen, gespeicherte Präferenzen,
  Plattformverwaltung, unveränderlichen Handle und eigene Sperrsperre.
  Keine neue UI-Freigabe an normale Konten/Mandantenbesitzer.

Tatsächliche separate PostgreSQL-18.7-Entwurfsprobe mit einer
ausschließlich synthetischen Testtabelle: gelieferter XID-Wert wurde
überschrieben; separate frühere bestätigte Transaktion als committed
erkannt; gleiche Transaktion und zwei SAVEPOINT/RELEASE mit
unterschiedlichen Zeilen-xmin, aber gleicher Top-Level-ID, als
unzulässige gleiche Transaktion erkannt. Eine tatsächlich bestätigte
frühere Savepoint-Zeile wurde als committed erkannt. In einer zweiten
synthetischen Probe: Laufzeitrolle ohne neue Rechte konnte die
Instanzinformationen lesen, echtes pg_dump/pg_restore in neue DB und
echter Postmaster-Neustart verwarfen ursprüngliche Instanzstempel;
neue Disclosure akzeptiert. Kein CraftOS-
Migrations-/Runtime-DB-Test dieses Entwurfsstands behauptet. Unabhängige Prüfung und reguläre exakte CI
bleiben notwendig.

## Tatsächlicher Implementierungsnachweis

Auf dem isolierten Ausgangsstand `fe1f6c282c66917001e0f432d91198cee4122879`
wurden die reversible SQL-Only-Migration, die unveränderten persönlichen
Proof-/Ticketregeln und die neue Nur-Lese-Profilansicht eingeführt.
Tatsächlich ausgeführt:

- Gelockter .NET SDK 10.0.405 Restore, Release-Builds von Host/Migrator
  und vollständiger Host-xUnit-Testassembly ohne Warnungen/Fehler,
  **971/971** .NET-Tests erfolgreich; EF Identity-Modell ohne ausstehende
  Änderungen. TypeScript, Vite Release, 160/160 Web-Tests und
  E2E-TypeScript-Prüfung bestanden. 44/44 Architektur- und 168/168
  Projekt-Python-Prüfungen mit Ruby/Psych bestanden.
- Frische tatsächlich migrierte private PostgreSQL 18.7 und echter
  Kestrel-Host mit bestehendem Runtime- und Migrator-Rollenmodell:
  normale und Admin-`/me`-Namensänderung 403, Admin-Verwaltungsrename
  mit genau einem Audit/Revision, unveränderlicher Benutzername, alte
  und neue Profil-Clients, veraltete Revision und parallele Updates,
  keine globale Berechtigung als Mandantenbesitzer. Direkte gewöhnliche
  SQL-Namensänderungen mit und ohne fingierten Privacy-Marker
  verweigert; Profil und Revision bleiben gleich.
- Echter bisheriger Datenschutz-HTTP-Ablauf mit tatsächlichem
  persönlichen Passwort-/Ticket-Proof, falschem/verbrauchtem Proof,
  konkurrierender Erasure, ausgewähltem Mandanten und Auditfehler-
  Rollback. Genau der feste neutrale Name, system/standard, Revision
  +1 und ein passendes `account.privacy`-Audit. Tatsächliche
  Runtime-Rollen-SQL-Proben verweigerten fehlende, falsche Scope-/
  Actor-/Tenant-/Mitgliedschaftsbelege, Zukunft/Verfall,
  gleichzeitige Disclosure einschließlich SAVEPOINT/RELEASE sowie
  bereits verbrauchte Belege. Ein verbrauchter Belegmarker konnte einen
  später administrativ geänderten Namen nicht überschreiben.
  Vorgeschobene Provenienzwerte wurden wirklich überschrieben.
- Tatsächlicher Upgrade von der vorherigen siebenstufigen Identity-
  Historie auf die achte Migration, bestehender real erzeugter
  Disclosure-Beleg und Konto/Audit byteinhaltlich unverändert,
  ausschließlich neue technische Provenienz leer; Wiederanmigration
  idempotent. Vorher tatsächlich ausgestelltes Bestätigungsticket 409 ohne
  Profiländerung. Deaktivierte Guard/Stamp/Reset-Trigger, erweitert
  erteilte Beleg-DELETE- und Guard-EXECUTE-Rechte führten am echten Host
  zu 503, Rücknahme jeweils zu Healthy. Echter pg_dump/pg_restore
  in neue DB unter demselben Postmaster erhielt Konto, Audit,
  Datenschutzbelege und Provenienz exakt. Altes Ticket danach 409,
  frisches Ticket führte einmalig zum neutralen Reset. Auch echter
  Postmaster-Neustart verweigerte das alte Ticket ohne Profiländerung,
  neue Disclosure/Erasure wieder erfolgreich.
- Die zwei vorgesehenen tatsächlichen Chromium-Profile-/Admin-
  Browserfälle wurden lokal mit dem verfügbaren geprüften Chromium
  156 gestartet, brachen jedoch **vor einem Seitenaufruf** wegen der
  äußeren Umgebung ab (`process_singleton_posix.cc: socket() failed:
  Operation not permitted`). Kein Browser-Pass behauptet. Das
  reguläre GitHub-Backend-CI muss die eingecheckten Browserfälle mit
  dem vorgesehenen Browser tatsächlich ausführen; keine Testwaiver
  oder geänderte Sandbox-Berechtigungen.

Keine Änderung außerhalb des Projekts, keine Produktivdatenbank,
keine echten personenbezogenen Daten. Unabhängige exakte
Integrationsprüfung und vier reguläre erfolgreiche CI-Jobs bleiben
erforderlich.
