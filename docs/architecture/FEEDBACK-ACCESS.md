# Feedback zu einer Auftragsfreigabe · Datenbankstufe #431

Diese Stufe enthält die Migration `20261226013500_FeedbackAccess` und einen internen
Transaktionsadapter. Sie baut auf dem inaktiven Stand
`f730d29e5eb1f4dfdea452fbd9701d5fdf29b8de` auf. Der [Prozessschutz](FEEDBACK-PROCESS-VALIDITY.md)
stammt unverändert aus `1a67ec10ebf606e184e4e40554598a97a63a81b2`.

**Keine Produktfreigabe.** Der Host registriert keinen Einladungsdienst und stellt
keine neue Route bereit. Token-Erzeugung, Versand, öffentliche Antworten und
externe Dienste sind ausgeschlossen. Die vorhandenen Konto- und Widerrufswege
verwenden bereits dieselbe Sperre. Das inaktive Sicherungsprofil muss diesen
neuen Migrationsstand ablehnen. Bis zur abgestimmten Wiederherstellungsstufe
bleibt der Zweig getrennt.

## Wer auf welche Daten zugreifen darf

Der Server setzt alle Werte mit `set_config(..., true)` nur in der laufenden
Transaktion. Mandant, Freigabe, Gesellschaft, Kunde und Auftrag müssen exakt
übereinstimmen. Die beiden neuen Kontexte verwenden `READ COMMITTED`.

- `feedback-staff-v1` erfordert einen angemeldeten, aktiven Benutzer, seine
  aktuelle Mitgliedschaft, einen aktiven Mitarbeiter derselben Mitgliedschaft
  und genau die gewählte Gesellschaft. Mandantenersteller sind ausgeschlossen.
  Der [interne Mitarbeiteradapter](FEEDBACK-STAFF-ADAPTER-PLAN.md) hält die
  Prüfungen bis zum Portalcommit. Die effektiven Rechte müssen `portal.feedback.invite`,
  `crm.customers.read`, `projects.orders.read`, `crm.feedback.read` und
  `portal.cases.share` umfassen. Der Adapter prüft zusätzlich Sitzung,
  Auftragszuordnung, Kundenkontext und bestehende Freigabe. Für die
  Ausstellung muss der Kunde aktiv und die Freigabe noch unbewertet sein.
  Die Abfrage läuft dafür im vorhandenen autorisierten Modus `results`.
- `feedback-redeem-v1` erhält seine Bindung ausschließlich aus dem aktuellen
  Prozess. Das Register vergleicht den vorgelegten Digest mit der bestätigten
  Kopie. Weder Freigabe noch Einladungs-ID kommen aus einem öffentlichen
  Auftrag. Der Datenbankkontext enthält genau eine Einladung und keine
  Mitarbeiteridentität. PostgreSQL prüft das Zeitfenster zusätzlich.
- Die private Freigabeschranke liefert nur `active`. Der Mitarbeiterweg darf
  die fünf Schlüssel und `active=true` anlegen. Der Fremdschlüssel zum
  abgeleiteten Freigabestatus übernimmt die Rücknahme. Die Laufzeitrolle
  erhält kein Schreibrecht zum Ändern dieses Status.

| Private Tabelle | Lesbare Spalten der vorhandenen Laufzeitrolle |
| --- | --- |
| `feedback_release_gate` | `active` |
| `feedback_invitation` | `invitation_id`, `revision`, `issued_at`, `expires_at` |
| `feedback_terminal_claim` | `kind`, `request_id`, `terminal_at` |
| `feedback_receipt` | `request_id`, `fingerprint`, `recorded_at`, `outcome`, `score` |
| `feedback_revocation` | `revoked_at` |

Zusätzlich beschränken erzwungene Zeilenrichtlinien die Verwendung der Spalten.
Mitarbeiter dürfen nur im gewählten Vorgang den letzten Einladungsstand
ermitteln. Quittungen sind ausschließlich im exakten Einlösekontext lesbar.
Die Einfügespalten sind einzeln benannt. Der Digest ist nur beim Einfügen
zulässig. Auf den privaten Tabellen gibt es keine Rechte für Zeilensperren,
Änderungen, Löschungen, `TRUNCATE`, `REFERENCES` oder Rechteweitergabe.
Keine neue Rolle, Funktion oder Ausführungsberechtigung.

## Gemeinsame Sperre

Alle vier Wege nehmen vor ihren fachlichen Lesezugriffen als eigene Anweisung
`pg_catalog.pg_advisory_xact_lock(int, int)`. Der Eingabetext für SHA-256 ist
`craftos.portal.feedback-lock.v1:<tenant-N>:<grant-N>` in UTF-8. Die UUIDs
bestehen jeweils aus 32 kleinen Hexadezimalzeichen ohne Bindestriche. Die ersten
acht Bytes ergeben zwei vorzeichenbehaftete 32-Bit-Zahlen in Big-Endian-Reihenfolge.
Eine Kollision könnte weitere Zugriffe serialisieren. Jede Berechtigungsprüfung
verwendet weiterhin die vollständigen Schlüssel.

Die Richtlinie prüft in [pg_locks](https://www.postgresql.org/docs/18/view-pg-locks.html)
Datenbank, eigenen Backendprozess, gewährte exklusive Sperre, beide Wortwerte und
`objsubid=2`. **Die Sicht unterscheidet Transaktions- und Sitzungssperren mit
demselben Schlüssel nicht.** Eine Sitzungssperre überlebt einen Rollback.
Auch die Kontextvariablen beweisen keine Benutzeridentität gegenüber einer
kompromittierten Serverrolle. Die Tests zeigen diese Grenze explizit, prüfen
die tatsächlich gesendeten SQL-Anweisungen und prüfen die Verbindung vor und
nach erneuter Entnahme aus dem Pool.

Die neuen Wege lesen nach dem Warten mit einer frischen Anweisung. Die
Kontobewertung behält `REPEATABLE READ` und die bestehende Freigabeprüfung mit
`FOR SHARE`. Die Freigaberücknahme behält `SERIALIZABLE`. Wird während ihrer
Wartezeit erstmals eine Schranke angelegt, kann PostgreSQL die Rücknahme mit
`40001` abbrechen. Der bestehende Konflikt bleibt sichtbar. Ein bewusster
erneuter Widerruf ist erforderlich. Ein bereits lokal gesperrter Link bleibt
auch bei fehlendem oder unsicherem Commit gesperrt.

## Unveränderliche Historie

Vor der ersten Schemaänderung sperrt die Eigentümertransaktion alle neun
Portaltabellen einschließlich des Migrationsjournals bis zum Commit. Sie
prüft die Rollen, alle fünf Migrationskennungen und den unveränderten
Katalogausdruck des inaktiven F2-Stands aus `feedback_current.py`. Der
Ausdruck liegt fest eingebettet in der Migration. Ein zusätzlicher Abgleich
umfasst sämtliche Portalrichtlinien, Rechte und Funktionsdefinitionen, bevor
die beiden vorhandenen Prüffunktionen aufgerufen werden. Die festen SHA-256-
Werte stammen vom geprüften PostgreSQL-18.7-Vorgänger. Der Abgleich verwendet
Objektnamen anstelle physischer OIDs, die Spaltenreihenfolge und die Bindung
der internen Trigger an den jeweiligen Fremdschlüssel.

Die erzwungene Zeilensicherheit kann Daten vor dem Eigentümer verbergen.
Deshalb prüfen danach validierte, vorübergehende `CHECK (false)`-Bedingungen
den physischen Leerstand jeder privaten Tabelle unter denselben Sperren.
Abweichungen brechen die Transaktion ab. Der Migrator übernimmt niemals
eine neue Referenz aus der zu prüfenden Installation. Bestehende
Kontobewertungen, ihr Primärschlüssel und ihre Leseregeln bleiben erhalten.

Die beiden verzögert geprüften Fremdschlüssel zwischen `case_rating` und
`feedback_receipt` verbinden Mandant, Freigabe, Herkunft, Zeitpunkt und
Sternezahl in beiden Richtungen. Bei `stars` sind genau 1 bis 5 Sterne und
ein kanonischer Satz mit Herkunft `feedback-link` und leerem Kommentar
(`NULL`) erforderlich. Der Adapter verwendet kein `RETURNING`. Die
Einladung erhält keine öffentliche Kennung. `skip` hat keine Sterne und
erzeugt keine Bewertung. Das Konto darf in diesem Fall weiterhin bewerten.
Nur bei der Kontobewertung bleiben die abgeleiteten Linkfelder leer.

Vor der ersten dauerhaften Änderung reserviert der Adapter die neue Bindung.
Er gibt die interne Kennung für spätere Mitarbeiteraktionen erst nach
bestätigtem Commit zurück. Ein Ersatz verlangt die exakte letzte, noch
unentschiedene Vorgängereinladung und eine neue Bindung. Eine im Prozess
noch gültige Einladung blockiert Ersatz. Sterne, Überspringen und Widerruf
lassen sich nicht durch eine neue Revision überschreiben.

Der Prozess verbraucht den ersten Einlöseversuch vor der dauerhaften Änderung.
Nur eine identische, aktuell nachgewiesene Quittung erlaubt eine neutrale
Wiederholung. Die Fremdschlüssel belegen bei Sternen die kanonische Zeile.
Keiner der neuen Modi kann diese Zeile oder den Freigabesatz lesen.
Eine nachträgliche Widerrufsnotiz ersetzt weder Entscheidung noch Quittung.

## Prüfung und offene Integration

Der bestehende Testeinstieg ist
`bash tests/integration/CraftOS.PostgreSql.Tests/run-podman.sh` nach gesperrter
Paketauflösung, vollständigem Audit und Release-Build. Die zusätzlichen
`ReferenceMigrationTests` verwenden dieselbe PostgreSQL-18.7-Referenz und
synthetische Berechtigungsdaten. Sie prüfen leeren und befüllten Vorgänger,
abweichende Rechte und Historie, die beiden Kontexte, die gegenseitigen
Fremdschlüssel, Uhren, unabhängige Verbindungen, Abbruch, unbekannten Commit
und Poolwiederverwendung. Die bestehenden historischen Tests behalten ihre
jeweiligen Migrationsziele.

Vor einer Aktivierung sind die echte [Personal- und Berechtigungsbindung](FEEDBACK-STAFF-ADAPTER-PLAN.md)
im Host, die geprüfte kanonische Quellenprojektion für Linkbewertungen und ein
eigenes [authentifiziertes Sicherungsprofil](FEEDBACK-ACTIVE-RECOVERY.md)
mit vollständiger privater Historie nötig. Der bestehende inaktive Prüfer darf dafür nicht gelockert werden.
Neustart, Update und Wiederherstellung erfordern einen leeren Prozessschutz.
Alte Schreiber müssen vorher beendet sein. Eine Datenbankkopie darf das
Register nie wiederherstellen. Derzeit ist nur ein einzelner Prozess vorgesehen.

Die Prüfung direkt mit PostgreSQL ersetzt keinen vollständigen Test des
CraftOS-Vollbackups. Der spätere Test muss insbesondere eine Sicherung vor
Verbrauch oder Widerruf wiederherstellen und die alten Links erneut ablehnen.
Öffentliche Einlösung, Protokollschutz, Ratenbegrenzung, TLS, Browser, unabhängige
Prüfung und reguläre CI bleiben eigene Schritte.
