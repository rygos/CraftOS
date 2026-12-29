# P05-09 · Inerte, exakte Identity-Nachweisbindung

Teil von #348. **Unregistrierter Quellzwischenstand**, keine Migration
in einem bestehenden System ausgeführt, keine Tests dieses Stands
ausgeführt. Die Quellstände der eigenen Sitzungs-Generationen
(`checkpoint/p05-09-own-session-generations`), der neutralen
Personalkopfprojektion (`checkpoint/p05-09-transfer-workplace-head`) und
des Stimmjournals sind notwendige, getrennte Vorarbeiten.

## Erlaubte Grenzen

Die freigegebene gezielte Nachweisprüfung betrifft nur eine tatsächliche,
bereits gespeicherte Stimme derselben Anfrage und desselben Empfängers,
durch die andere aktuell ausdrücklich berechtigte Seite. Sie ist keine
zweite Stimme, Freigabe, neue Empfängerquittung oder allgemeine Abfrage
fremder Sitzungen. Die nicht anmeldbare Identity-Schemaeigentümerrolle
erhält ausschließlich `USAGE` auf das vorhandene TimeTracking-Schema und
`REFERENCES` auf exakt zwölf bzw. sechzehn Spalten der beiden vorhandenen
nicht-null eindeutigen Kompositschlüssel. Keine Tabellen-REFERENCES,
SELECT-, Ausführungs-, Schreib-, Rollenmitgliedschafts- oder
Weitergabeberechtigung für diese Referenzbindung; insbesondere keine Runtime-Datenberechtigung.

Die noch nicht integrierte Migration des inerten TimeTracking-Journals
trennt ihre unverändert bei vertrauenswürdiger Migration erfassten
Struktur-Pins von der ACL-Prüfung. Die Folgemigration prüft den
ursprünglichen Guard vor dem exakt begrenzten Grant und ersetzt allein
dessen ACL-Erwartung. Keine erneute Erfassung der Struktur-Pins nach
dem Grant. Die am 24.12.2026 freigegebenen drei exakt begrenzten
katalogbasierten SECURITY INVOKER boolean-Prüffunktionen dürfen auch
durch die vorhandene Runtime-Rolle ohne Grant-Option ausgeführt werden.
Keine fachlichen Daten werden gelesen; für die fremde Identity-Rolle
besteht keine TimeTracking-Ausführungsberechtigung. Fehlende oder
weitere Ausführungs-/Spaltengrants und Grant-Optionen führen zum Fehler. Vor beiden Teilmigrationen darf noch kein externer
Fremdschlüssel diese Tabellen referenzieren. Die abschließende Identity-
Prüfung verlangt exakt beide nicht aufschiebbaren, validierten und
durchgesetzten Fremdschlüssel der eigenen Belegtabelle; auch ein
zusätzlicher Fremdschlüssel durch den berechtigten Eigentümer wird
verworfen. Die einzige bestehende Mitgliedschaft in der nicht
anmeldbaren Identity-Eigentümerrolle bleibt die bestehende
Migrator-SET-Mitgliedschaft ohne INHERIT oder ADMIN. Der vorbereitete
Host-Readiness-Pfad prüft ausschließlich die freigegebenen Booleans;
die tatsächliche Host-Prüfung bleibt offen.

## Getrennte Eigentümertransaktionen

Der vorhandene Migrator bearbeitet Identity vor TimeTracking. Ein
späterer koordinierter Integrationsschritt muss zuerst Identity bis
einschließlich `20261223161000_PersonalSessionGenerations`, dann die
TimeTracking-Journalmigration und `20261223210500_PeriodTransferProofReferences`,
danach in einem eigenen Identity-Kontext und einer eigenen Transaktion
`20261223211000_PeriodTransferVoteProof` ausführen. Datum allein
bestimmt diese modulübergreifende Reihenfolge nicht. Keine gemeinsame
Modultransaktion gemäß ADR-0003; keine Modulkopplung im Runtime-Pool.
Eine vorzeitig ausgeführte Identity-Migration scheitert an fehlenden
Voraussetzungen, statt einen Fremdschlüssel auszulassen.

Die private Identity-Tabelle hat genau einen unveränderlichen
Belegschlüssel je tatsächlicher Stimme. Der Original-Fremdschlüssel
ist immer vollständig nicht-null. Bei `Direct` sind sämtliche
Intent-/Actor-Felder NULL; bei `Recheck` sind sie sämtlich nicht-null,
und der vollständige separate Fremdschlüssel bindet exakt denselben
alten Stimmen-/Empfänger-/Anfrageschlüssel sowie den anderen aktuellen
Actor und dessen Zweck-/Witness-Hash. Lokale Fremdschlüssel binden
Original und ggf. Actor an die jeweiligen exakten Identity-Generationen.
Unterschiedliche Accounts/Mitgliedschaften/Personen/Niederlassungen/
Sitzungen/Generationen, eindeutige Stimme und die zeitliche Reihenfolge
der Erfassung und Verifikation sind strukturell gesichert. Sitzung und
Generation bleiben ausschließlich in Identity. Der Witness-Hash bindet
die opake geschützte Nachweiszeichenfolge, niemals einen Credential-
Digest. Es gibt keine implizite Gültigkeitsfeststellung aus einem
Fremdschlüssel, keinen gespeicherten Freigabestatus und kein Runtime-
Lesen oder -Schreiben. FORCE RLS ohne Policies; selbst der Eigentümer
kann Anwendungszeilen nicht normal lesen oder einfügen.

## Spätere reine Belegverifikation und tatsächliche Laufzeit

Die bisherige V1-Purpose-Nachweisform ist keine vollständige
Stimmenjournalbindung. Ein neuer getrennt versionierter, interner
Data-Protection-Zweck muss den vollständigen kanonischen Purpose-Key
der tatsächlich gespeicherten Stimme einschließlich der exakten
Entscheidung, Zeitpunkt, neutralen Arbeitsstättenrevision und Team
binden. Recheck benötigt einen eigenständigen Zweck, seinen vollständigen
kanonischen Intent-Key und den exakten bereits gespeicherten Prior-Key.
Bei jeder späteren Verwendung den opaken Nachweis erneut öffnen,
Ciphertext-Hash und alle kanonischen Identitäten, erfasste Session/
Generation und Erfassungszeit mit dem geschützten Beleg vergleichen;
der gespeicherte Beleg ersetzt weder Keyring noch erneute aktuelle
Autoritätsprüfung. Keine Nutzung des alten V1-Nachweises als V2 und
kein Rückschluss aus fehlender oder fehlerhafter Evidenz. Unbestimmte
oder fehlende Nachweise bleiben unbestimmt/nicht zählbar.
Gültigkeit, widerrufener Zustand, gezielte Rechte und Arbeitsplatz
müssen getrennt unter der tatsächlichen Lock-Reihenfolge geprüft
werden. Ohne aktuelle Autorität keine Verarbeitung. Nicht Bestandteil
dieser Migration: Runtime-Zugriff, neue Policies, tatsächliche
Versiegelung/Verifikation, Receipt/DB-CAS, Reconciler oder Routing.

## Prüfgrenzen und Rückbau

Die private Fixture `PeriodTransferProofBridgeChecks` erwartet
dieselbe isolierte Datenbank mit tatsächlichen synthetischen
TimeTracking-Pins und zwei tatsächlichen persönlichen Identity-
Generationen. Sie führt zunächst die vorherige Journal-Fixure aus,
danach beide getrennten Eigentümermigrationen, eine leere Rückkehr
in umgekehrter Reihenfolge und erneute Migration. Geprüft werden
exakte FK-Kollisionen, fehlende/abweichende Schlüssel und Generationen,
NULL-Teilbindung, Zeitfolge, doppelte Stimme, ACL-/Grant-Option-Drift,
zusätzliche externe FK-/Rollenmitgliedschaftsdrift, fehlender Runtime-/Eigentümer-Zugriff und Rückbauverweigerung bei
gespeicherten Belegen. SQL-Testzeilen sind allein strukturelle
synthetische Prüfobjekte, keine wirksamen Stimmen oder
gültigen Data-Protection-Nachweise. Die Fixture ist noch nicht
registriert; kein Test-/Betriebsnachweis dieses Stands.

Tatsächliche spätere kombinierte Migrations-/Upgrade- und
Populated-PG-Dump/Restore-Abnahme (exakte Snapshot-Hashes beider Module
inklusive der bereits vorhandenen Generationen, unveränderte
Struktur-Pins, FK-/ACL-Drift), echte Freigabe-/Abbruch-/Crash-/Race-Tests
und die gesamte normale CI sind zwingend. Keine pauschale
Wiederherstellungsfreigabe. Down entfernt die Identity-Tabelle nur
nach exklusiv gesicherter Leerprüfung, dann darf TimeTracking seine
exakten technischen Referenzrechte zurücknehmen, wenn kein externer
Fremdschlüssel mehr besteht. Kein CASCADE und keine Entfernung
gespeicherter Historie; alte Journal- und Generationsguard-Regeln
bleiben erhalten.

## Vorbereitete gemeinsame Integrationsprüfung (Quellstand, nicht ausgeführt)

Der bestehende Migrator behält seine sitzungsgebundene Sperre und die getrennten
Modul-Rollen bei. Identity führt zunächst ausschließlich bis zu
`PersonalSessionGenerations` aus, danach HR und TimeTracking einschließlich
vorheriger Projektionsnachholung, Stimmenjournal und gezieltem REFERENCES.
Erst anschließend setzt der Migrator unter Identity-Owner den exakten
Proof-Fremdschlüsselstand fort; eine erneute Migration darf diesen nicht
zurückstufen. Bootstrap erhält die jeweiligen Eigentümerprüfungen einschließlich der
Eigentümer-lesbaren Migrationshistorie. Die vollständig vorbereitete
Host-Readiness und Sicherung prüfen zusätzlich genau die drei genehmigten
Runtime-Booleans. Die bisherige Migration ist nicht in einem bestehenden
System ausgeführt. Kein Runtime-SELECT auf Journale/Proof, kein neuer
Benutzerzugriff oder aktivierter Übernahmepfad.

Die bestehenden isolierten PG-Lebenszyklusprüfungen behalten ihre exakten
historischen Zielstände; der neue gemeinsame private Test verwendet die
tatsächliche period_delivery-Fixture im gleichen Testcontainer, zwei tatsächlich
aktivierte synthetische persönliche Konten und die exakten Journal-/Bridge-
Prüfquellen. Ein privates separates pg_dump/restore vergleicht die sieben
dauerhaften Nachweistabellen (HR separat mit realen Originalrevisionen):
`identity.personal_session_generation`, `identity.period_transfer_vote_proof`,
`personnel.transfer_workplace_head` und die vier
`time_tracking.period_transfer_{id,request,vote,recheck_intent}`.
Die temporäre HR-Quellenvergleichstabelle wird nicht gesichert, da sie im
Migrationsschritt wieder entfernt wird. Der Mandantenexport bleibt unverändert
eng und enthält keine dieser privaten Tabellen. Die normale Host-Recovery
prüft tatsächliche Generationen und HR-Köpfe sowie die noch leeren
Journal-/Proof-Tabellen; der private PG-Test soll befüllte synthetische
Bindungen wiederherstellen, nicht tatsächliche Autorisierung vortäuschen.
Keine dieser neuen gemeinsamen Prüfungen ist bislang tatsächlich ausgeführt.
