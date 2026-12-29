# Sicherung und Wiederanlauf

[Arbeitsauftrag § 10.3](../requirements/MASTER-PROMPT.md#103-datensicherung) · [Prüfprotokoll](../testing/P01-14-ACCEPTANCE.md) · [Bedienprogramm](../../tools/backup.py)

## Geltungsbereich und Rollen

Das lokale Profil gilt für eine kleine [Rootless-Podman-Installation](INSTALLATION.md) unter Linux mit synthetischen Daten. Der Betreiber braucht Zugriff auf die zum Checkout gehörenden Container, das [gebaute Release](LOCAL-BACKEND.md), Python ab 3.11 mit `cryptography`, curl mit AWS-Signatur und den Compose-Provider. Der Host muss mindestens einmal seinen Schlüsselbund angelegt haben. Vor dem ersten Lauf Anmeldungen, Schlüsselablage und Dateirechte kontrollieren. Die Befehle gehören einer vertrauten Betriebsidentität. Es gibt keinen HTTP-Endpunkt für die Sicherung.

- **Betrieb** pflegt Quellinstallation, Archivziel, SHA-256-Sollwerte für Belegdateien, Konfiguration und Überwachung. Veränderungen an Objekten, Konfiguration, Migrationen und externen Schreibern während einer Sicherung pausieren.
- **Schlüsselverantwortliche** halten den Sicherungsschlüssel zusätzlich an einem getrennten, unabhängigen Ort verfügbar. Wiederzugriff regelmäßig mit einem Probesatz prüfen. Schlüsselverlust bedeutet Datenverlust. Bei Rotation ein neues Ziel mit einem neuen Schlüssel verwenden. Altsätze mit ihrer bisherigen Zuordnung bis zum bestätigten Ende der Aufbewahrung erhalten.
- **Einsatzleitung** erfasst den tatsächlichen Ausfallzeitpunkt, genehmigt Ziel und Datenstand und entscheidet mit dem Fachverantwortlichen über eine Übernahme. Bis dahin bleibt das Ziel isoliert. Im lokalen Profil liegen Container und Schlüssel im Zugriff desselben Unix-Kontos. Eine Trennung der Betriebsrollen muss außerhalb dieses Rechners organisiert werden.

## Vorbereitung und Zeitsteuerung

Vom Repository-Root aus arbeiten. Die Beispielpfade sind voneinander getrennt. Das Archiv gehört auf ein unabhängig gesichertes, privates Dateisystem mit POSIX-Rechten, Sperren, Hardlinks und atomarem Umbenennen. Keine symbolischen Verknüpfungen verwenden. Ein Verzeichnis im selben Home allein schützt nicht vor Rechnerausfall.

```bash
umask 077
install -d -m 0700 "$HOME/craftos-vault" "$HOME/.config/craftos-keys" "$HOME/.config/craftos-backup"
key="$HOME/.config/craftos-keys/backup"
policy="$HOME/.config/craftos-backup/site.json"
vault="$HOME/craftos-vault"
python3 -B tools/backup.py keygen --key "$key"
backup() {
    python3 -B tools/backup.py "$@" --key "$key" --policy "$policy" --vault "$vault"
}
```

`keygen` legt einmalig 32 zufällige Bytes in einer Datei mit Modus 0600 an. Es ersetzt keine vorhandene Datei. Das folgende Profil als `site.json` mit Modus 0600 ablegen. Die Installation erhält eine eigene stabile UUID. Für `anchor` die ID eines tatsächlich vorhandenen Kontrollmandanten einsetzen. Keine Zugangsdaten ins Profil aufnehmen.

```json
{
  "installation": "09f34ea9-9508-45e8-946f-f5ffbf8f6df5",
  "anchor": "c3a6ede8-3d5a-45b7-80ca-4fdc8b248831",
  "intervalSeconds": 300,
  "rpoSeconds": 900,
  "rtoSeconds": 14400,
  "keep": 12,
  "configuration": [],
  "attachments": {}
}
```

`configuration` enthält die zusätzlichen Dateinamen aus `.craftos-dev/recovery-config/` (Verzeichnis 0700, Dateien 0600). Dort erforderliche Betreiberdateien wie Anbieter- oder Lizenzkonfiguration gepflegt bereitstellen. Keine automatische Übernahme von Prozessumgebung, Testkonten oder beliebigen Dateien. `attachments` ordnet jedem erwarteten Schlüssel `documents/<Mandant>/<Gesellschaft>/<Beleg>/<Dateiname>` den 64-stelligen SHA-256-Hexwert seiner Bytes zu. Jede Zuordnung wird gegen einen existierenden internen Beleg geprüft. Alle Objekte im Bucket werden gesichert. Bei neuen Pflichtdateien für interne Belege das Profil aktualisieren. Für die [Dokumentablage](DOCUMENT-STORAGE.md) ermittelt die Prüfung alle freigegebenen Versionen automatisch und prüft Vorhandensein und SHA-256 der erwarteten Objekte unter `library/<Mandant>/<Dokument>/<Version>`. Die vollständige Datenbanksicherung kann noch gesperrte Quarantäneinhalte enthalten. Diese nur in einer isolierten Umgebung wiederherstellen.

```bash
backup tick
backup status
```

Der [Beispieldienst](../../infrastructure/backup/craftos-backup.service) erwartet den Checkout unter `%h/CraftOS`. Vor einer Einrichtung Arbeitsverzeichnis, Python, PATH für dotnet und Podman, unabhängiges Archivziel und Zugriff auf die Benutzerumgebung prüfen. Der [Timer](../../infrastructure/backup/craftos-backup.timer) fragt eine Minute nach Benutzerstart und jeweils eine Minute nach dem letzten Dienstende nach Fälligkeit. Beide Dateien sind Vorlagen. Das Repository installiert und aktiviert keinen Dienst. Für unbeaufsichtigten Betrieb muss der Benutzer-Manager während des gesamten Zeitraums verfügbar sein. Die Laufzeit und den Sicherheitsabstand bis zum RPO bei der Intervallwahl berücksichtigen. Dienst-Timeout an das lokale Zeitbudget anpassen.

`tick` liefert bei einem noch aktuellen, bestätigten Satz `not-due`. Bei Fälligkeit führt es Sicherung und vollständige Wiederherstellungsprobe aus. Erst danach entfernt es ältere bestätigte Sätze über `keep` hinaus. Mindestens zwei und höchstens 1.000 Generationen sind zulässig. Unbestätigte, fremde oder beschädigte Bestände werden nicht automatisch verworfen. Ein Betriebsalarm muss jeden Exitcode ungleich null, ausbleibende Ausführungen und ein fehlgeschlagenes `status` erfassen. Ein gültiger alter Satz ersetzt keine fehlgeschlagene aktuelle Prüfung.

## Was tatsächlich geprüft wird

1. Im Archivverzeichnis schließt eine exklusive Sperre parallele Läufe aus. Ein verschlüsselter Zeiger markiert den begonnenen Versuch. Ein isoliertes `backup snapshot` endet stets mit `pending`.
2. Der Betreiberprozess sperrt die vorhandenen Tabellen der Schemata `craftos_host`, `tenancy`, `identity`, `crm`, `projects`, `communication`, `portal`, `catalog`, `documents`, `assets`, `sales`, `billing`, `inventory`, `personnel`, `scheduling`, `time_tracking`, `payroll` und `purchasing` mit [SHARE](https://www.postgresql.org/docs/18/explicit-locking.html). Er sichert Zeilenzahlen und geordnete SHA-256-Prüfsummen, einen [PostgreSQL-Dump](https://www.postgresql.org/docs/18/app-pgdump.html), den S3-Bestand, Host-Einstellungen, Schlüsselbund, Profil und deklarierte Dateien. Objektlisten, Bytes, Anwendungsversion und Konfiguration werden erneut verglichen. Sperrwartezeit fünf Sekunden. Lange Aufnahmen können Schreibzugriffe verzögern. Für große Datenmengen dieses Profil nicht verwenden.

   Der gesonderte Mandantenexport enthält Auftrags- und Nachrichtenoriginale, Notizen, Preise, Verkaufschancen sowie direkte Rückmeldungen. Behandeln Sie die Datei wegen privater Inhalte vertraulich. Portalfreigaben, daran gebundene Portalbewertungen und das Testprofil der Bonitätsprüfung liegen nur im vollständigen Sicherungssatz.

   Der Mandantenexport enthält auch Artikel, Varianten, Kennzeichnungen, Freigaben, Medien einschließlich zurückgezogener Inhalte sowie Anlagen und Einbauverlauf. Diese Daten stehen in den jeweiligen Tabellendateien. Die S3-Objekte bleiben getrennt. Er enthält zusätzlich die Preisbasis, Gebinde, Listenquittungen sowie vertrauliche Einkaufs- und Verkaufspreise mit ihrem vollständigen Verlauf. Stücklisten, Leistungen, Pakete, Zeitmessungen und die referenzierten Fassungen gehören gemeinsam in den Export.

Der Export der Dokumentablage umfasst freigegebene Versionen mit den verifizierten Objektbytes sowie zugehörige Dokumente, Projektverweise und Wiedervorlagen. Nicht freigegebene Versionen und die Quarantänetabelle sind ausgeschlossen. Bei Nachfolgern müssen die freigegebenen Vorgänger vorhanden sein. OCR-Ergebnisse werden anhand von Versions-ID und Originalprüfsumme verifiziert. Eine laufende Bearbeitungssperre aus der Quarantäne wird nur in der vollständigen Sicherung erhalten. Die [Suchabschnitte](../api/SEARCH-V1.md#index-und-betrieb) enthält nur die vollständige Sicherung. Der Mandantenexport enthält die Originale für den Neuaufbau.

Beim [Datenaustausch](../api/TRANSFERS-V1.md) gehören die CRM-Tabellen `customer_merge` und `import_link` zum Datenbankabzug und zum selektiven Mandantenexport. Nach einer Wiederherstellung eine frühere Akte öffnen und eine bekannte Importdatei ohne Übernahme erneut prüfen.

Für die [Kalkulation](../api/CALCULATIONS-V1.md) vor dem Wechsel den Rollenabgleich mit `craftos_sales_owner` durchführen. Die drei Kalkulationstabellen werden auch beim selektiven Mandantenexport erfasst. Nach der Wiederherstellung eine ältere Vorgabe, einen gesperrten Stand und eine bekannte PDF-Summe mit den ursprünglichen Daten vergleichen. Der Export enthält vertrauliche Kostenansätze.

Für [Angebote](../api/QUOTES-V1.md) die Zeilen von `sales.quote_revision` gemeinsam mit den Dokumentvorlagen einschließlich Logo wiederherstellen. Mit einer berechtigten Person eine bekannte Revision in beiden Sprachen ausgeben und Nettosumme, Textfelder und Firmenzeichen prüfen. Bei gesperrtem Vorlagenfeld muss die Ausgabe gesperrt bleiben. Auch die Vorgängerkette und mindestens zwei frühere [Fassungen](../api/QUOTES-V1.md#versionsverlauf) mit ihren Änderungsgründen prüfen. In der Übersicht muss jeder Vorgang genau einmal mit der höchsten Revision erscheinen.

Die [Freigaben und Entscheidungen](../api/QUOTES-V1.md#freigabe-und-annahme) in `sales.quote_release` und `sales.quote_decision` gehören zur selben Sicherung. Der Mandantenexport enthält veröffentlichte Anschriften, Begründungen, Kontobezüge und geschützte Nachweise. Die Entschlüsselung benötigt den zur Installation gehörenden [Data-Protection-Schlüsselbund](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0). Dieser gehört zur Gesamtsicherung. Das reine Kopieren der beiden Tabellen reicht für eine Wiederherstellung nicht aus. Nach einem Wiederanlauf mit einer berechtigten Person Nachweis-ID, Zeitpunkt, angenommene Variante, Betrag und Ausgabe prüfen. Keine echten Unterschriften in Testprotokolle übernehmen.

Für [übernommene Aufträge](../api/ORDERS-V1.md) `projects.customer_order` und `projects.order_origin` zusammen mit den Sales-Daten und dem Schlüsselbund wiederherstellen. Am bestehenden Auftrag Nummer, Konto, Zeitpunkt, Angebotsrevision, Annahme-ID, Variante und Betrag gegen die Annahme prüfen. Im Betrieb die Auftragsgrundlage erneut öffnen. Die Nummer muss erhalten bleiben. Eine Rückmigration würde die Zuordnungen entfernen.

Gesichert und im Mandantenexport enthalten sind alle Fassungen von Vorlagen und eigenen Vorlagenfeldern, auch frühere und gesperrte Werte. Den Export entsprechend geschützt behandeln. Heruntergeladene Briefe sind lokale Dateien. Die [Druckschriften](../api/TEMPLATES-V1.md#ausgabe-auf-linux) auf dem Zielhost separat bereitstellen.
3. Das Archiv enthält höchstens 10.000 Einträge und bleibt unter 256 MiB einschließlich Verzeichnis. Verarbeitung im Arbeitsspeicher, keine Größenfreigabe für große Installationen. Das Inhaltsverzeichnis enthält Länge und SHA-256 je Datei. [AES-256-GCM](https://cryptography.io/en/latest/hazmat/primitives/aead/) schützt den Satz, den Zeiger und jeden Prüfnachweis mit jeweils zufälliger 96-Bit-Nonce und bindet Format, Installations-ID, Kontrollmandant und Dateiname. Namen nicht ändern. Die Rückkehr zu einer vollständig älteren Kopie des Archivverzeichnisses lässt sich allein damit nicht ausschließen. Nachweise auch unabhängig überwachen.
4. `backup drill` prüft den letzten Versuch in einer neuen lokalen Umgebung. Der Wiederanlauf erzeugt neue Dienstzugänge, startet PostgreSQL, Valkey und S3 auf separaten Loopback-Ports und setzt die geprüfte [Datenbankwiederherstellung](https://www.postgresql.org/docs/18/app-pgrestore.html) in einer Transaktion um. Er vergleicht alle Tabellen und Objekte, prüft leere Sicht ohne Mandant und exakte Sicht je Mandant mit der Laufzeitrolle sowie den Live-Host über Readiness und System-API. Der Cache startet leer. Die Probe entfernt nur ihre eigenen temporären Volumes. Fehlende, alte oder nicht passende Nachweise bleiben gesperrt.
5. Nur `verified` mit Exitcode null ist ein positiver technischer Nachweis. `status` entschlüsselt und prüft das zugehörige Archiv erneut, kontrolliert Umfang, Alter und Laufzeit. Bei einer Wiederholungsprobe erlischt der vorherige Nachweis für denselben Satz. Jeder zusätzliche Datenbankkontext und jede neue Objektablage müssen vor ihrer Nutzung in Sicherung und Vergleich aufgenommen werden.

## Wiederanlauf im Störungsfall

1. Schreibwege anhalten, Vorfall und letzte erfolgreiche Kennung festhalten, Originale schützen. Archiv und Schlüssel getrennt auf den kontrollierten Ersatzrechner bringen. Den vertrauenswürdigen Build passend zum gesicherten Release bereitstellen. Nur eigene, vertrauenswürdige PostgreSQL-Sicherungen einspielen. Der Restore führt SQL mit Verwaltungsrechten aus.
2. `backup status` ausführen. Für einen konkreten älteren Satz den unveränderten Dateinamen aus dem Betriebsnachweis mit `--archive` verwenden. `backup drill --archive "$satz"` probt eine Rückkehr dorthin. Wenn die letzte Aufnahme scheiterte, den Fehler untersuchen und das ursprüngliche Profil des gewählten Satzes heranziehen. Bei Fristüberschreitung keine Freigabe und keine stillschweigende Lockerung der Ziele.
3. Mit `backup restore --archive "$satz" --destination "$HOME/craftos-recovered"` ausschließlich in ein neues, separates, geschütztes Verzeichnis wiederherstellen. Der Quellstack wird nicht benötigt. Der Zielpfad bestimmt die Namen des neuen Podman-Projekts. Nach der Prüfung bleiben seine Volumes gestoppt erhalten. Ein Fehler kann ein unvollständiges Ziel hinterlassen. Nur wenn Exitcode, Satzkennung und `verified.json` passen, mit der fachlichen Prüfung fortfahren. Ohne Freigabe das Projekt isoliert lassen und bei einem neuen Versuch einen neuen Pfad benutzen.
4. `ports.json` enthält die drei Portvariablen für einen kontrollierten erneuten Start von `tools/dev.py up` im Ziel. Vor jeder Freischaltung Berechtigungen, widerrufene Zugänge, Sperren, Löschanträge seit dem Sicherungszeitpunkt, Schlüssel und Anbieterzuordnungen abgleichen. Alte Sitzungen außer Betrieb nehmen und insbesondere keine alten Ereignisse ungeprüft erneut zustellen. Fachverantwortliche prüfen Stichproben je Mandant. Der Befehl übernimmt weder DNS noch Daten in die laufende Installation. Bei Abweichungen Ziel stoppen und bisherigen Stand unangetastet lassen.

`dataAgeSeconds` misst den Abstand vom Beginn der geschützten Aufnahme bis zum simulierten Ausfall beim Start der Probe. `recoverySeconds` misst die Dauer ab diesem Zeitpunkt einschließlich Entschlüsselung, Aufbau, Prüfung und Herunterfahren. `status` ergänzt das laufende Alter. Bei einer echten Störung sind die Zeit bis zur Entdeckung, Datentransport, Schlüsselbeschaffung, Fachprüfung und Umschaltung zusätzlich zu erfassen. Die vorläufigen 15 Minuten RPO und vier Stunden RTO für ausreichend ausgestattete Installationen sind kein zugesichertes Servicelevel.

## Nur einen Mandanten bereitstellen

Nur nach dokumentierter Freigabe für die konkrete Mandanten-ID. `export` verwendet einen bestätigten Satz, stellt ihn in einem kurzlebigen Projekt wieder her und erzeugt aus einer [Positivliste](../../tools/recovery/tenant.py) eine getrennt verschlüsselte Datei. Sie enthält Stammdaten einschließlich Kunden, Kontakten und Zuordnungen, Gesellschaftsstruktur, zugehörige Belege und Dateien, Mitgliedschaftskennungen, Rechte und ausgewählte Nachweise. Plattformkonten, Passwörter, Zugänge, Schlüssel, Entwürfe und Versandwarteschlangen bleiben ausgeschlossen.

```bash
install -d -m 0700 "$HOME/craftos-transfer"
transfer="$HOME/.config/craftos-keys/transfer"
python3 -B tools/backup.py keygen --key "$transfer"
backup export --archive "$satz" --tenant "$mandant" --transfer-key "$transfer" --destination "$HOME/craftos-transfer"
python3 -B tools/backup.py stage --vault "$HOME/craftos-transfer" --key "$transfer" \
  --installation "$installation" --tenant "$mandant" --destination "$HOME/craftos-staging"
```

Die Datei `tenant.cot` und der Exportschlüssel gehen über getrennte Wege. `stage` prüft Installations-ID, Mandanten-ID, Zeilen und Belegzuordnung vor der Ausgabe. Das neue Verzeichnis enthält **entschlüsselte** Dateien. `scope.json` wird zuletzt geschrieben. Nur im geschützten Prüfbereich verwenden. Die Zuordnung zu Konten und ein Rückimport in eine aktive Installation bedürfen einer eigenen Freigabe. Kein automatisches Überschreiben oder Vermischen zweier Mandanten.

Für Übergaben und Support den Vorgang **Mandantenexport geschützt prüfen
(`backup stage`)** nennen, nicht nur „Staging“. Das entschlüsselte Prüfverzeichnis
bleibt im freigegebenen geschützten Bereich und wird nicht als routinemäßiger
Supportanhang weitergegeben. Für eine neutrale Rückmeldung genügen Vorgang,
Exportprofil und Ergebnis, nicht `scope.json` oder Belegzeilen. Die separate
[Ablage eines Installationspakets (`install.sh stage`)](SELF-HOSTING-STAGING.md)
betrifft lediglich Kandidatenartefakte als Bytes.

**Versionierte Vergabehistorie.** Ein neuer Export trägt `format: tenant-2` und das explizite Profil `crm-assembly-m36-ledger-1`. Es enthält exakt 142 Tabellendateien, darunter die vier CRM-Geschäftsjournale und die drei Baugruppen-Geschäftsjournale für Editionen, Stand und Vergaben. Vor der ersten Ausgabe werden Mandant, exakte Dateimenge, eindeutige Schlüssel, CRM-Originale/Nummernansprüche/Editionen/Stand, die Baugruppen-Markierung ↔ Vergabe ↔ ursprüngliche Fassung sowie die vollständige Folge von Vergabe- und Konfigurationsgrenzen geprüft. Die privaten technischen Quittierungen und Digests der Wiederholung bleiben ausschließlich im vollständigen Backup; der neue Geschäftsexport entfernt auch die technischen Kundenfelder `request_id` und `request_digest` aus dem Kundenstamm. Die opake Antragskennung in einem Baugruppen-Vergabebeleg bleibt lediglich aufgezeichnete Provenienz, keine Wiederholungsbefugnis. Das CRM-Journal bindet automatische Nummern an ihre Edition und damit sicher an frühere Konfigurationsgrenzen; für manuelle und importierte CRM-Ansprüche fehlt dagegen ein vollständiges historisches Fence-Journal. Ihre nicht aufgezeichnete Reihenfolge oder frühere verlorene Aliase werden auch aus Zeitstempeln nicht abgeleitet. Der Export enthält nur die bis zum gesicherten Zeitpunkt tatsächlich aufgezeichnete Historie; fehlende frühere Aliasnummern oder später extern vergebene Nummern werden nicht rekonstruiert.

**Interne Rechenbelege (M36).** Vor dem Export prüft das Werkzeug Spalten, Typen und Nullbarkeit der beteiligten Mandanten-, Gesellschafts-, Modul-, Audit-, Briefkopf-, Kreis-, Editions- und Belegtabellen auch bei leeren Beständen. Beim Export und vor dem Anlegen des Staging-Ziels prüft es die tatsächlich gespeicherten Editionen und Belege in Mandantenrevisionsfolge. Dazu gehören Gesellschaft, Aktivierung zum Ausgabezeitpunkt, Präfix, Modus, Trennzeichen, Mindeststellen, Editionsstart, Änderungsgrund, Regelversion, Briefkopf, Belegnummer, Beträge und der gesonderte laufende Zähler. Der frühere Firmenname bleibt im Beleg erhalten. Ein fehlender Änderungsgrund ist nur für die bisherige Automatik mit Bindestrich und sechs Mindeststellen vor der ersten ausdrücklichen Konfiguration zulässig.

Die schon früher exportierte UUID `tenancy.company_document.request_id` dokumentiert die Herkunft der Anfrage. Sie berechtigt weder zur Wiederholung noch zum Import. Die Prüfung vergleicht Firmennamen innerhalb der aufgezeichneten Namensintervalle und den jüngsten Stand mit dem Gesellschaftsstamm. Frühere Namen lassen sich aus dem Änderungsprotokoll allein nicht unabhängig bestätigen.

Beispiel für zwei Sicherungsstände im selben Kreis

| Stand | gespeicherte Nummern | Start der neuen Edition | laufender Zähler |
| --- | --- | ---: | ---: |
| A nach bestätigtem Sprung, vor Ausgabe | PROBE-000040 | 100 | 100 |
| B nach manueller Ausgabe | PROBE-000040, PROBE.0100 | 100 | 101 |

Ein Vorwärtssprung erzeugt keine nachträglichen Belege. Nach Ausgabe von 999999999 bedeutet 1000000000 ausschließlich Erschöpfung. Die Prüfung vergleicht die erfassten Daten untereinander. Sie belegt weder eine außerhalb des Archivs lückenlose Vorgeschichte noch eine Berechtigung zur weiteren Vergabe. Die Prüfung betrifft ausschließlich interne Rechenbelege.

Das bisherige Profil `tenant-2` mit `crm-assembly-ledger-1` bleibt mit seiner alten neunteiligen Editionszeile lesbar. `stage` erhält das Profil unverändert. Es ergänzt keine Muster, Gründe oder Vergaben. Ältere profilprüfende Werkzeuge lehnen das neue Profil ab. Niemals umetikettieren. Für den Wechsel gilt weiterhin der [exklusive Migrationsablauf](../api/COMPANY-SETTINGS-V1.md) mit passender Vollsicherung, gestoppten alten Hosts und zusammengehörigem Migrator, Host und Exportwerkzeug. Das Vollsicherungsformat bleibt unverändert.

Für beide `tenant-1`-Varianten und das frühere `tenant-2`-Profil müssen vorhandene Rechenbelege zur aufgezeichneten Edition und zum alten Muster aus Präfix, Bindestrich und mindestens sechs Ziffern passen. Ein vollständig konsistent auf dieses Muster umgeschriebenes Archiv oder eine entfernte Konfiguration ohne neue Ausgabe ist von entsprechenden Altbeständen nicht zu unterscheiden. Die Prüfung bestätigt weder Ursprung noch Erzeugerversion oder Fortsetzungsrecht.

Für historische `tenant-1`-Pakete sind die beiden zuvor verwendeten vollständigen strukturellen Bestände mit 135 (ohne CRM-Geschäftsjournal) bzw. 139 Tabellendateien (mit CRM-Geschäftsjournal) ausschließlich zur **Einsicht** zugelassen. Die Dateimenge belegt keine ursprüngliche Anwendungsversion. Historische Pakete können frühere technische Kundenfelder enthalten; die private Inspektion prüft und belässt das verschlüsselte Original unverändert, materialisiert diese beiden technischen Felder aber nicht in der abgeleiteten Kundendatei. `scope.json` nennt die Auslassungen (`inspectionRedactions`); keine Umwandlung oder Wiederholung. `stage` liefert dann `inspected`; `scope.json` bewahrt das Originalformat, kennzeichnet `inspectionOnly: true` und den tatsächlich geprüften Struktur-/Historienumfang. Ein neues, unvollständiges oder manipuliertes Profil wird nicht als historisches Paket interpretiert. Ein zukünftiges privates Medienprofil erfordert zuvor seine eigene geprüfte Exportgrenze; ohne diese wird der Mandantenexport abgelehnt.

Auch beim neuen Profil gilt `continuationAuthorized: false`. Es gibt keinen Rückimport, keine automatische Fortsetzung oder Freigabe von Zählern. Vor tatsächlichem Wiederanlauf müssen letzte aktuelle Vergaben und alle seit dem Sicherungszeitpunkt extern verwendeten Nummern abgeglichen werden. Die Vollsicherung und ihre vollständige Wiederherstellung bleiben davon getrennt.

## Zeitpunktbezogene Datenbankwiederherstellung

Geeignete PostgreSQL-18-Installationen benötigen zusätzlich eine [physische Basissicherung](https://www.postgresql.org/docs/18/app-pgbasebackup.html) mit Manifest und eine lückenlose [WAL-Archivierung](https://www.postgresql.org/docs/18/continuous-archiving.html) auf demselben Zeitstrahl. Der lokale logische Dump allein liefert das nicht. Basis und WAL auf getrennten verschlüsselten Speichern sichern. Vor dem Start Quellen und Schlüsselfreigabe prüfen. Der [Wiederherstellungshelfer](../../infrastructure/backup/recover-point.sh) unterstützt das Plain-Format mit gestreamtem WAL, Standardtabellenbereiche und Standardparameter des Testclusters. Keine Standbys, fremden Konfigurationsdateien oder Verknüpfungen.

In einer isolierten Linux-Umgebung als `postgres` mit ausschließlich Loopback, schreibgeschützten Eingaben und leerem Ziel auf einem verschlüsselten Datenträger ausführen. Pfade müssen absolut und frei von Leerzeichen sein. Zeitangabe in UTC mit sechs Nachkommastellen.

```bash
bash /opt/craftos/recover-point.sh /restore/base /restore/wal '2026-12-17 01:23:45.123456+00' /restore/check "$mandant"
```

Der Helfer kopiert in ein neues Ziel, führt [pg_verifybackup](https://www.postgresql.org/docs/18/app-pgverifybackup.html) aus, startet den Wiederanlauf mit [Zeitgrenze](https://www.postgresql.org/docs/18/runtime-config-wal.html#RUNTIME-CONFIG-WAL-RECOVERY-TARGET), wartet ab Start höchstens 120 Sekunden auf das Entfernen von `recovery.signal` und die [Verbindungsbereitschaft](https://www.postgresql.org/docs/18/app-pg-isready.html) der Kopie. Die Startmeldung von [pg_ctl](https://www.postgresql.org/docs/18/app-pg-ctl.html) allein genügt nicht. Anschließend prüft der Helfer das Ende des Wiederanlaufs, den Zeitpunkt, den Kontrollmandanten und das Host-Grundschema per SQL und stoppt die Kopie. Bei einem Abbruch `recovery.log` im isolierten Ziel prüfen und ein neues leeres Ziel verwenden. Nur ein erfolgreicher Lauf mit `verified-point` bestätigt den Datenbankteil. Passende Objekt- und Konfigurationsversionen sowie vollständige Fach- und Hostprüfungen sind zusätzlich nötig. Der Helfer erteilt keine Übernahmefreigabe. Ein lokaler Einzelrechner ersetzt keinen Test in einem zweiten Rechenzentrum.

Für [Projektakten](../api/PROJECTS-V1.md) gehören `projects.project` und die lückenlose Folge in `projects.project_revision` zusammen. Zuständigkeiten und Sichtlisten mit den gesicherten Mitgliedschaften, Baustellen und Dokumenten abgleichen. Eine eingeschränkte Ansicht, die Summen sowie einen vorhandenen Abschluss mit Datenstand erneut prüfen. Für [Nummern und Bestätigungen](../api/ORDERS-V1.md) `projects.order_series`, `projects.number_assignment` und `projects.order_letter` zusammen mit den Aufträgen einspielen. Prüfen, ob seit dem Sicherungszeitpunkt Nummern vergeben oder Schreiben ausgestellt wurden. Vor erneuter Vergabe abgleichen. Der getrennte Mandantenexport enthält diese Projekt- und Auftragsdaten. `portal.order_confirmation` und die zugehörigen Freigaben gehören ausschließlich zur Vollsicherung. Zustellung und Entzug mit einem eigenen Testvorgang in der isolierten Umgebung prüfen. Eine Rückmigration würde diese Nachweise entfernen.

Seit `Schedules` gehören Phasen, Vorgänge, Verzögerungen und Fristentscheidungen zur selben Folge in `projects.project_revision`. Nach der Wiederherstellung Prognosen, offene Anträge und die zuletzt freigegebenen Fristen prüfen. `communication.internal_task` und `communication.task_completion` sind in Vollsicherung und Mandantenexport enthalten. Nachrichten vor den Aufgaben und diese vor ihren Abschlüssen einspielen. Bei der Abnahme Fälligkeit und Abschluss sowie die Sicht mit und ohne Nachrichtenrecht prüfen. Vor einem Rückfall neue Änderungen sichern und abgleichen. Eine ältere Anwendung kann die neuen Projektvorgänge nicht auswerten. Die Rückmigration der Aufgaben entfernt Zuweisungen und Abschlüsse. Bei Fehlern den vollständigen kompatiblen Sicherungssatz in ein getrenntes Ziel einspielen.

Seit `OrderContracts` nach dem Auftrag zuerst `projects.contract_entry`, danach `projects.order_deed` wiederherstellen. Beide Tabellen sind Teil der Vollsicherung und des Mandantenexports. Den Export wegen Kundenantworten und Urkundentexten nur im berechtigten Wiederherstellungskreis verarbeiten. Persönliche Portalzuordnungen sind nicht im Mandantenexport enthalten. Fremde oder neu erteilte Freigaben dürfen keine alten Vergleiche übernehmen. Im isolierten Ziel vor der Inbetriebnahme den alten und den letzten Vertragsstand, die jüngste Kundenentscheidung, die Summe der Einbehalte und Eingänge sowie den berechtigten Abruf einer Abschrift prüfen. Nach dem Sicherungszeitpunkt erfasste Entscheidungen und Zahlungen mit ihren Nachweisen abgleichen. Eine Rückmigration löscht Journal und Urkundentabelle. Bei einem Fehler die [passende Gesamtversion](LOCAL-BACKEND.md) in ein getrenntes Ziel einspielen.

## Rechnungsbelege kontrollieren

`billing.company_rule`, `recipient_route`, `invoice_step`, `issued_invoice`, `dispatch_attempt`, `test_envelope`, `payment_entry`, `electronic_copy`, `incoming_invoice`, `purchase_handoff` und `payment_activity` gehören zusammen in die Sicherung und den selektiven Mandantenexport. Originale und Empfangskopien liegen als Binärdaten direkt in den Tabellen. Berücksichtigen Sie den Platz für beide Kopien. Die Daten umfassen Adressen, Kontoverbindungen und interne Freigabevermerke.

Nach der Wiederherstellung eine bekannte [Rechnung](../user/RECHNUNGEN.md) öffnen. Vergleichen Sie Belegnummer, Gesellschaft, Freigabebezug, Datum, Prüfsumme, Kopie und Versandstatus mit dem Referenzstand. Prüfen Sie beim Plan die letzte verarbeitete Leistung und den nächsten Termin. Starten Sie dabei keine neue Ausstellung.

Die [Abrechnungsreihe](../api/PROGRESS-BILLING-V1.md) benötigt neben den Originalen die Eingänge derselben Gesellschaft. Nach Wiederherstellung Nummernfolge, ursprüngliche Zahlbeträge, Referenzen, abgelöste Anforderungen und den offenen Betrag jeder Teilrechnung mit dem Ausgangsstand vergleichen. Einen bestehenden Eingang bei unklarer Bestätigung zuerst nachlesen. Ein Rückfall auf einen älteren Entwicklungsstand erfordert die vollständige Sicherung vor der Migration. Das isolierte Zurücksetzen des Journals würde die Zahlungsgrundlage verändern.

Bei [Steuerregeln](../api/TAX-RULES-V1.md) eine berichtigte Fassung und eine noch mit ihrem Vorgänger ausgestellte Rechnung wählen. Vergleichen Sie Version, Geltung, die interne Entscheidung, die Gruppenbeträge und den Prüfwert des Originals vor und nach der Wiederherstellung. Es erfolgt keine Neuberechnung mit der aktuellen Regel.

Für [elektronische Belege](../user/E-RECHNUNGEN.md) die ZUGFeRD-Ausfertigung, den Hash der eingebetteten Daten und das gesicherte Eingangsoriginal vor und nach Wiederherstellung vergleichen. Je einen geprüften und gesperrten Eingang samt Regelstand prüfen. Übergebene Bestellbezüge müssen auf dieselbe Gesellschaft, Eingangs-ID und Prüfsumme verweisen. Die Originale liegen in PostgreSQL. Vor einem Rückfall auch die zwischenzeitlichen Eingänge separat sichern.

Nach einer [Rechnungskorrektur](../user/STORNO.md) die vollständige Akte einschließlich der Quelle in `billing.issued_invoice.source_id` wiederherstellen. Die Nummernfolge, ursprünglichen Dateiprüfwerte, Freigaben, Grund und Konto mit der gesicherten Kette vergleichen. Der Gegenbeleg muss den Belegsaldo auf null setzen. Nach Neuausstellung darf nur der Ersatz als aktuell gelten.

Für [Zahlungen und Mahnungen](../api/PAYMENTS-V1.md) das Journal `billing.payment_activity` nach den Ausgangsbelegen vollständig mit seinen Selbstbezügen wiederherstellen. Die selektive Übernahme muss auch für einen Vorgang mit Anfrage, Zwischenstand und Bestätigung gelingen. Referenzen und Zahlbeträge mit dem Zahlungsnachweis vergleichen. Rest, Skonto, Mahnsperren, zugestellte Stufen und Empfangskennungen der Testpostfächer prüfen. Vor einer weiteren Zahlung immer den letzten Stand abgleichen. Nur eine offene Testanfrage benötigt nach dem Neustart eine neue Antwort. Die Signaturschlüssel der Testanbieter werden nicht gesichert. Eine Rückmigration verwirft die zusätzliche Tabelle. Bei einer Störung eine vollständige kompatible Sicherung im getrennten Ziel prüfen.

Bei [Leistungsverzeichnissen](../api/GAEB-V1.md) gehört `sales.gaeb_draft` mit allen Vorgängerständen in die vollständige und die mandantenbezogene Sicherung. Nach dem Einspielen Standnummer, Quellprüfwert und Mengen vor und nach einer Änderung vergleichen und beide Stände erneut exportieren. Die ursprüngliche Austauschdatei liegt beim Einreicher. Eine Rückmigration würde die Stände löschen. Bei Störungen die kompatible Sicherung in ein getrenntes Ziel einspielen und neu hinzugekommene Aufmaße vor dem Wechsel abgleichen.

## Abnahmeprotokolle und Mängel

Die [Abnahmehistorie](../api/ABNAHMEN-V1.md) liegt in `projects.project_revision`. Für die Wiederherstellung alle referenzierten Fotoversionen im Objektbestand und die zum geschützten Unterschriftsnachweis gehörenden Data-Protection-Schlüssel erhalten. Nach dem Wiederanlauf in einer isolierten Umgebung Protokoll, berechtigten Nachweisabruf, Fotoversionen und die letzte Fristgrundlage vergleichen. Bei vorhandenen neuen Einträgen nicht die frühere Einschränkung der Eintragsarten erzwingen. Den aktuellen Stand sichern und eine Vorwärtskorrektur verwenden.

## Lieferanten

Die [Lieferantendaten](../api/PURCHASING-V1.md) enthalten in `purchasing.supplier` die festen Schlüssel. Nach diesen Schlüsseln die zugehörigen Tabellen `supplier_revision`, `supplier_review` und `supplier_contract` vollständig einspielen. Sie enthalten frühere Adressen, Bewertungen und Konditionen. Bei der Prüfung je Mandant die aktuelle Anschrift und je Gesellschaft einen Stichtag mit und ohne Vertrag vergleichen. Die Verbindung zum Katalog verwendet die Lieferantennummer. Die Wiederherstellung darf keine neue Nummer vergeben.

## Bestellungen

Zu den [Bestellungen](../api/BESTELLUNGEN-V1.md) gehören `purchasing.authority_level`, `purchase_demand`, `purchase_order`, `purchase_origin`, `purchase_step` und `purchase_envelope` im selben Schema. Grenzen, Bedarfe, Ursprungsbezüge, vollständigen Verlauf und Sendebelege zusammen mit den Lieferantendaten wiederherstellen. Gesellschaft und Mandant bei allen Zuordnungen berücksichtigen. Nach dem Wiederanlauf die letzte Fassung, die Ereignisfolge und die Referenz des Belegs mit der Bestellung vergleichen. Bei unklarem Eingang den vorhandenen Beleg abgleichen. Eine Wiederherstellung löst keinen erneuten Versand aus.

Beim [Rechnungsabgleich](../api/RECHNUNGSABGLEICH-V1.md) die Zuordnungen in `purchasing.invoice_match` nach den zugehörigen Bestellungen übernehmen. Zum gleichen Sicherungsstand gehören Rechnungseingang und Übergabe, Lieferungen, Reklamationen, Lagerbuchungen und die Projektakte. Vor der Freigabe den gespeicherten Abgleich mit den Quellen der Istwerte vergleichen. Bei einer offenen Übernahme die fehlenden Projektanteile über **Übernahme fortsetzen** nachholen. Bereits zugeordnete Mengen bleiben gebunden. Die Laufzeitrolle braucht die durch `purchasing.match_grants_ok()` geprüften Rechte.

## Bestand und Nachschub

Die Vollsicherung erfasst das Schema `inventory` einschließlich Migrationshistorie. Die Mandantenübernahme berücksichtigt `inventory.stock_account` vor `stock_policy` und `stock_entry`. Die Einkaufsseite nutzt zusätzlich berechnete Spalten aus dem unveränderten Inhalt von `purchasing.purchase_demand`. Für die Gegenprobe nach dem Wiederanlauf dieselbe Gesellschaft, Variante und dasselbe Lager öffnen. Prüfen Sie Bestand, letzte Schwellenbegründung, Buchungen und [Deckung im Einkauf](../user/BEDARFSERMITTLUNG.md). Ein neuer Abruf darf keine Buchung oder Bestellposition hinzufügen.

## Lagerplätze und Eigentumsstände

Die Sicherung und der mandantengebundene Export umfassen auch `inventory.warehouse`, `storage_location`, `storage_bin`, `warehouse_grant`, `bin_permit` und `material_safety`. Die Adressen und Lieferantenbezüge stehen in den Buchungen. Nach der Wiederherstellung ein Lager mit mehreren Plätzen öffnen. Vergleichen Sie pro Platz die Eigenmenge, die Fremdmengen und die Buchungen mit der Sicherungsreferenz. Bei gekennzeichneten Artikeln auch die Freigabestände der letzten Buchung prüfen. Prüfen Sie mit einem zweiten Testzugang, ob entzogene Zuordnungen gesperrt bleiben.

Vor der ersten Zuordnung eine vollständige Sicherung prüfen. Nach Platz- oder Konsignationsbuchungen darf kein älterer Stand die Bewegungen als einheitlichen Eigenbestand auswerten. Bei einem Rückwechsel Datenbank und Anwendung aus demselben geprüften Stand wiederherstellen.

## Bewegungen und Bewertung

Die fünf Tabellen `inventory.tracking_rule`, `entry_price`, `material_order`, `material_return` und `material_hold` gehören zusammen mit `stock_entry` zur vollständigen Sicherung und zum Mandantenexport. Nach der Wiederherstellung im [Bewegungsjournal](../user/BESTANDSBEWEGUNGEN.md) ein Umlagerungspaar, die Zugangsanteile, eine Auftragsausgabe und deren rücknehmbare Menge vergleichen. Anschließend den Stichtagswert einschließlich fehlender Preise und die Differenz zwischen Eigenbestand und verfügbarer Menge kontrollieren. Auch den eingeschränkten Lagerzugang prüfen. Fehlende Ursprungsbelege dürfen nicht durch neu eingebuchte Anfangsmengen ersetzt werden.

Nach der Migration `ReservationPicking` zusätzlich im [Reservierungsverlauf](../user/RESERVIERUNGEN.md) die Summe der noch reservierten Mengen und die davon bereitgestellten Teilmengen prüfen. Die Summen von `delta` und `picked_delta` in `inventory.material_hold` ergeben die beiden Stände je Reservierung. Jede Ausgabe muss genau einen Abgang am selben Lagerkonto mit derselben Vorgangskennung haben.

Zum [Wareneingang](../api/WARENEINGANG-V1.md) nach den Bestellbezügen `purchasing.delivery_promise` und `purchasing.goods_receipt`, dann `purchasing.goods_decision` übernehmen. Die Spalte `needed_by` wird aus dem Bedarfsinhalt berechnet. Die Buchungskennung eines Belegs muss zum wiederhergestellten `inventory.stock_entry.request_id` mit Herkunft `goods-receipt` passen, sofern der Zugang übernommen war. Bei einer offenen Übernahme gibt es noch keinen solchen Eintrag. Prüfen Sie offenen Rest, Prüfstatus und Bewegungsnummer zusammen. Bei einer Abweichung beide Module aus derselben Sicherung rekonstruieren.

Für die [Inventur](../api/INVENTUR-V1.md) `inventory.stock_count` nach Lagerplätzen und Bewegungen wiederherstellen. Bei freigegebenen Zählungen Kontokennung und Buchungsnummer im Bewegungsjournal abgleichen. Auch bei einer offenen Nachzählung müssen vorherige Schritte und die handelnden Personen erhalten bleiben. Eine Wiederherstellung erzeugt keine neue Korrekturbuchung.

Bei [Retouren](../api/RETOUREN-V1.md) nach dem Wareneingang `purchasing.supplier_claim` und dann `purchasing.claim_step` übernehmen. Für eingelagerte Ware den internen Buchungsschlüssel der Reklamation mit dem Abgang `goods-return` in Inventory abgleichen. Platz, Kennzeichen, Mengenanteil und Ursprungsbewegung müssen erhalten sein. Ohne Lagerzugang liegt der Rücksendenachweis nur als Schritt in Purchasing vor. Die Reihenfolge und Konten der Gutschriftentscheidungen mit prüfen. Keine Bewegung bei der Wiederherstellung erneut auslösen.

## P05-01

[Mitarbeiterstammdaten](../api/MITARBEITENDE-V1.md)

Zuerst Tenant, Gesellschaft, Niederlassungen, Teams und Mitgliedschaften desselben Sicherungsstands wiederherstellen. Im Schema `personnel` die Identitäten aus `employee` vor den Fassungen in `employee_revision` laden. Die Fach-ID und Personalnummer nie aus einem Kontonamen ableiten. Je Person auf lückenlose Revisionen ab 1 und pro Gesellschaft auf eindeutige Kontozuordnungen der letzten Fassungen prüfen. Sichtbarkeit mit lesendem Konto und Gesellschaftswechsel verifizieren.

## P05-02

[Kalender](../api/KALENDER-V1.md)

Im Gesamtsatz sind sämtliche Terminfassungen, persönliche Belegungen und lokale Testnachweise enthalten. Die verschlüsselte Mandantenübergabe schließt private Einträge aus. Beim Wiederanlauf keine Zustellnachweise erneut ausführen. Für die Funktionsprüfung Kalender einer Gesellschaft öffnen und Einzeltermin, Serie, Ausnahme und Kanalstatus vergleichen.

## P05-12 · Kalenderverbindungen

Eine isolierte Rückmigration ist nicht zulässig, weil verlorene Zustellschlüssel externe Doppelanlagen ermöglichen. Nur den vollständigen kompatiblen, abgeglichenen Gesamtstand wiederherstellen.

Die [Testeinrichtung](LOCAL-BACKEND.md#p05-12--dedizierte-testkalender) hat im Gesamtsatz zwei zusammengehörige Tabellen. `scheduling.calendar_link` hält die Bindung an das Testziel, den verschlüsselten Zugang, den letzten Abruf und die aktuelle Arbeitssperre. `scheduling.calendar_outbox` hält den freigegebenen Terminstand, Zustellschlüssel, Beleg und gegebenenfalls eine abweichende externe Beobachtung. Die separate Mandantenübergabe enthält keine dieser Tabellen. Die private Kalenderkonfiguration einschließlich der Schlüssel bleibt außerhalb des Sicherungssatzes.

1. Hosts stoppen. Die Wiederherstellung ohne private Kalenderdatei und ohne Zugang zu externen Diensten beginnen. Den vollständigen Stand einschließlich Terminjournal, Mitgliedschaften, Verbindungen und Zustellungen wiederherstellen.
2. Zeilenzahlen im Manifest, Rollenzuordnung, `scheduling.calendar_grants_ok()` und Bereitschaft prüfen. Die getrennte Schlüsselablage und den letzten nachweislich gültigen Freigabestand abgleichen. Eine zurückgespielte Einwilligung kann inzwischen widerrufen oder ein Erneuerungstoken ersetzt worden sein.
3. Vor einer erneuten Einrichtung **alle seit der Sicherung möglichen Zustellungen** mit dem freigegebenen Testziel abgleichen. Eine ältere Sicherung kann einen bereits übertragenen Termin als offen oder gar nicht enthalten. Bei einer Lücke die Verbindung deaktiviert lassen und die Zuordnung einzeln klären. Keine leere Ersatzverbindung anlegen, keine Aufträge erneut einspielen.
4. Nur nach Freigabe mit identischer Bindung und gegebenenfalls erneuter Einwilligung fortfahren. Einen ungeklärten Versand über **Zuordnung nachprüfen** untersuchen. Ohne eindeutigen Beleg bleibt dieser Status bestehen. Ein Start des Hosts allein sendet nichts. Externe Änderungen erfordern eine [manuelle Prüfung](../user/KALENDER.md#dedizierte-testkalender).

## P05-03

[Plantafel](../api/PLANTAFEL-V1.md)

Nach Wiederanlauf einen verschobenen Termin über die aktuelle Fassung nachschlagen. Tages-, Wochen- und Monatsansicht müssen Beginn, Heimatort und Einsatzort aus derselben belegten Fassung anzeigen. Die privaten Sichtregeln des Kalenders bleiben wirksam.

## P05-04

[Team- und Ressourcenplanung](../api/RESSOURCEN-V1.md)

Nach Wiederanlauf die aktuelle Terminrevision, die festgehaltene Besetzung und die Mengen je Einheit abgleichen. Auch im Bestand der verleihenden Gesellschaft die freie Kapazität kontrollieren. Private Einzeltermine bleiben vom Mandantentransfer ausgeschlossen.

## Offline-Geräte

Bei der [Gerätefreigabe](../api/OFFLINE-ACCESS-V1.md) gehört `identity.offline_revision` mit den persönlichen Sitzungen in die vollständige Datenbanksicherung. Der selektive Mandantenexport überträgt keine dieser Freigaben. Nach einem Restore vor dem Wiederanlauf mit regulärer Anmeldung Revisionen, Ablauf und Stilllegungen gegen den letzten bestätigten Stand abgleichen. Bei einem älteren Sicherungspunkt können zwischenzeitliche Widerrufe fehlen. Die betroffenen Zugänge bis zur Klärung gesperrt halten und fehlende Widerrufe nachvollziehen. Keine neue Laufzeit aus dem Wiederherstellungszeitpunkt ableiten.

Die [mobilen Anwesenheitsquittungen](../api/MOBILE-ATTENDANCE-V1.md) und ihre Konfliktreservierungen (`time_tracking.mobile_attendance_receipt`, `time_tracking.mobile_attendance_conflict_claim`) gehören zusammen mit den ursprünglichen Zeitbuchungen in das vollständige Backup. Beide internen Journale werden nicht im selektiven Mandantenexport übertragen. Restore muss ihre exakten Zeilen, scoped Constraints und erzwungenen Rechte erhalten; bei einem älteren Sicherungspunkt können bereits bestätigte mobile Vorgänge bzw. terminale Konflikte nach dem Sicherungszeitpunkt fehlen. Vor Freigabe des Wiederanlaufs ursprüngliche Serverquittungen und lokale geschützte Warteschlangen gegen den letzten bestätigten Stand abgleichen. Keine verlorene Quittung als neue automatische Buchung deuten, keine Konflikt-ID wieder freigeben, keine Gerätezulassung verlängern oder widerrufene Erfassung still wieder freischalten. Unklare Vorgänge bleiben zur ausdrücklichen Klärung gesperrt.

Lokale Geräteschlüssel und noch nicht übertragene Entwürfe sind in dieser Sicherung nicht enthalten. Siehe [Verlustfall](../user/OFFLINE-ZUGANG.md).

## P06-02 · Mobile Aufträge

Der Gesamtsatz umfasst `scheduling.mobile_order_assignment` mit sämtlichen Freigaben und Entzügen, die Besetzungs- und Terminfassungen, Personal- und Abwesenheitsstände, Konten, Mitgliedschaften, Rechte, CRM und Projektjournal. Die separate Mandantenübergabe überträgt diese persönlichen Freigaben nicht. Nach einem [isolierten Restore](../testing/P06-02-MOBILE-AUFTRAEGE.md) Prüfsummen, Bereitschaft und die persönliche Auswahl gegen den Sicherungsstand prüfen. Keine einzelne Freigabe zurückspielen. Vor erneuter Öffnung insbesondere nach der Sicherung erfasste Entzüge, Wechsel und Umbuchungen abgleichen. Bei ungeklärten Abweichungen den mobilen Zugriff gesperrt halten.

## P05-05

[Pflichtqualifikation](../testing/P05-05-QUALIFIKATION.md)

Im Gesamtsatz gehören `personnel.employee_qualification` und alle Fassungen aus `personnel.qualification_kind` und `personnel.qualification_assignment` zum selben Stand wie Personalidentitäten und Reservierungen. Die jüngste Fassung einschließlich eines Widerrufs bestimmt die Deckung. Den daraus berechneten Prüfhinweis nach Wiederherstellung im Kalender kontrollieren. Nach Wiederherstellung die Rechteprüfung und je einen abgedeckten und nicht abgedeckten Vorschlag im isolierten Testbestand prüfen. Die separate Mandantenübergabe enthält keine HR-Qualifikationszuordnungen. Eine gespeicherte Anforderung allein belegt keine Gültigkeit.

## P05-08 · Abwesenheiten

Zum gleichen Sicherungsstand gehören die Personalidentitäten, sämtliche Fassungen von `personnel.absence_period` und `personnel.absence_detail`, Kalender, Besetzungen und Berechtigungen. Beide Tabellen sind vertraulich und bleiben vom separaten Mandantentransfer ausgeschlossen. Die Zeitfenster und Prüfhinweise werden beim Lesen neu berechnet.

Beim isolierten Wiederanlauf Rolleninitialisierung, Bereitschaft, Versionsfolge und Buchungsrevision prüfen. Mit getrennter HR- und Dispositionssicht kontrollieren, dass wirksame Sperren weiter gelten und widerrufene Fassungen keinen Hinweis auslösen. Für den Rückbau einen konsistenten Gesamtstand verwenden.

## P05-06 · Eigene Zeiten

Der Gesamtsatz enthält `time_tracking.timesheet`, die zugehörigen Zeilen in `time_tracking.time_entry` und das Migrationsjournal. Mandanten, Gesellschaftsfreigaben, Mitgliedschaften, Rechte und Personalstände müssen demselben Sicherungszeitpunkt entstammen. Der einzelne Mandantentransfer enthält keine persönlichen Zeitaufzeichnungen.

Bei der Wiederanlaufprobe die Tabellenprüfsummen, die Bereitschaft des Hosts und den [eigenen Abruf](../api/EIGENERFASSUNG-V1.md) mit einer passenden synthetischen Zuordnung prüfen. Die Reihenfolge der Abschnitte, UTC-Ticks und vorhandenen Anfragekennungen bleiben erhalten. Eine unveränderte Wiederholung einer bereits bestätigten Anlage muss dieselbe ID liefern. Keine direkte Bearbeitung von Zeitzeilen zur Korrektur oder zum Rückbau verwenden.

## P05-06 · Wochenmodelle

Zum [Gesamtstand](#p05-06--eigene-zeiten) gehören auch `personnel.work_model` und `personnel.work_assignment` mit allen Revisionen, Widerrufen, dem HR-Journal und den dazugehörigen Personal- und Zeitständen. Beim Einzelmandantentransfer bleiben diese Tabellen außerhalb des freigegebenen Umfangs.

Den Abzug in einer leeren isolierten Datenbank mit den vorgesehenen Datenbank- und Rollenrechten wiederherstellen. Prüfsummen, Bootstrap, Migration und Bereitschaft prüfen. Mit getrennten synthetischen Konten die [Zuordnungshistorie und einen eigenen Tag](../user/WOCHENMODELLE.md) erneut öffnen. Modellversion, Zuordnungsstand, wirksame Zeiten und Warnungen müssen zum Sicherungsstand passen. Die Tabellen und verknüpften Zeilen immer gemeinsam wiederherstellen.

Auch `time_tracking.warning_acknowledgement` mit allen früheren Bestätigungen, Berechnungsgrundlagen, Prüferbindungen und Anfragekennungen gehört in den geschützten Gesamtabzug. Die Tabelle ist vom Einzelmandantentransfer ausgeschlossen. Nach dem Restore die [beiden Modulstände](LOCAL-BACKEND.md#p05-06--wochenmodelle) prüfen. Eine weiterhin gültige Bestätigung muss mit derselben Anfrage und demselben berechtigten Konto erneut 200 liefern. Eine später veränderte Grundlage muss offen bleiben. Für einen Rückbau den vollständigen früheren Sicherungsstand verwenden.

## P05-07 · Auftragszeiten

Zum [Gesamtsatz](#p05-06--eigene-zeiten) gehören auch `time_tracking.allocation` und die zugehörigen CRM- und Projektstände einschließlich Projektjournal. Der einzelne Mandantentransfer lässt die persönlichen Auftragszeiten wie die Aufzeichnungen aus. Bei der Wiederanlaufprobe Zeilenprüfsummen und Hostbereitschaft prüfen. Mit dem passenden synthetischen Konto die [Auftragszeiten](../api/AUFTRAGSZEITEN-V1.md) erneut lesen. Aufzeichnungs- und Zuordnungs-IDs, Projektstände, absolute Grenzen, Abrechenbarkeit und getrennte Summen müssen zum Sicherungsstand passen. Die Wiederholung einer bestätigten Anfrage muss dieselbe Zuordnung liefern. Keine einzelnen Journal- oder Zeitzeilen zurücksetzen.

## P05-09 · Zeitkorrekturen

Den [Gesamtsatz für Auftragszeiten](#p05-07--auftragszeiten) mit `time_tracking.correction`, `time_tracking.correction_decision`, `time_tracking.correction_conflict` und `time_tracking.correction_withdrawal` gemeinsam wiederherstellen. Der einzelne Mandantentransfer enthält diese persönlichen Daten nicht. Begründungen sind Teil des geschützten Verlaufs. Die Migration legt keine neue Löschfrist fest.

Nach der Wiederherstellung in eine leere isolierte Datenbank die Prüfsummen, den Rollenbootstrap und die Bereitschaft kontrollieren. Mit synthetischen Konten [Original, wirksame Version, Verlauf](../api/ZEITKORREKTUREN-V1.md), Zuordnungen und Konfliktvermerke abgleichen. Zurückgenommene Anträge behalten ihren Zeitpunkt und bleiben ohne Entscheidung. Sie dürfen weder als offen erscheinen noch eine erneute Antragstellung blockieren. Der Rückbau erfolgt über einen konsistenten, abgeglichenen Gesamtstand. Nach dem Sicherungszeitpunkt eingegangene Anträge, Rücknahmen und Entscheidungen vor einer Wiederöffnung berücksichtigen. Einzelne Zeitzeilen dürfen nicht zurückgesetzt werden.

## P05-09 · Monatszeiten

Den [Gesamtsatz mit Korrekturen](#p05-09--zeitkorrekturen) zusammen mit `time_tracking.period_submission`, `period_source`, `period_decision`, `period_conflict` und `period_withdrawal` aus demselben Sicherungszeitpunkt in eine leere isolierte Datenbank wiederherstellen. Alle fünf Tabellen gehören zum Schema `time_tracking`. Der Mandantentransfer enthält diese persönlichen Daten nicht.

Prüfsummen aller fünf Tabellen, Bootstrap, `time_tracking.period_grants_ok()`, `time_tracking.withdrawal_grants_ok()`, `time_tracking.correction_withdrawal_grants_ok()` und Bereitschaft prüfen. Eine zurückgenommene Einzelkorrektur darf keinen Monat mehr sperren. Vorhandene Konfliktvermerke bei überholten Monatsständen müssen erhalten bleiben. Mit synthetischen Konten [Verlauf, Freigabereferenz und Wiederholung](../api/MONATSZEITEN-V1.md) vergleichen. Zurückgenommene Anträge müssen im Verlauf ohne Entscheidung erhalten und aus der Prüfliste ausgeschlossen bleiben. Beim Rückbau keine einzelnen Anträge, Quellen, Rücknahmen oder Entscheidungen entfernen. Den abgestimmten Gesamtstand samt passender Hostversion wiederherstellen und spätere Änderungen vor der Wiederöffnung abgleichen.

## P05-09 · Interne Monatsübergabe

Der [Gesamtstand für Monatszeiten](#p05-09--monatszeiten) umfasst zusätzlich `time_tracking.period_projection`, `period_delivery`, `period_attempt`, `period_ack` und in `payroll` und `projects` jeweils `inbox_position`, `period_receipt` sowie das Migrationsjournal. Absender und beide Eingänge müssen gemeinsam mit Personen-, Konto-, CRM- und Projektständen denselben Sicherungszeitpunkt abbilden. Für die isolierte Bereitstellung eines einzelnen Mandanten bleiben die Übergabedaten ausgeschlossen.

Nach dem Wiederanlauf die [Rechteprüfungen](LOCAL-BACKEND.md#p05-09--interne-monatsübergabe), alle gesicherten Prüfsummen und die Bereitschaft prüfen. Mit den berechtigten Testkonten beide Belege vergleichen. Fehlte bei der Sicherung nur die Rückmeldung, dieselbe Nachricht nach Ablauf der Frist erneut übernehmen. Der Empfänger gibt denselben Beleg mit unveränderter Zeit zurück. Die jüngste bestätigte und empfangene Version muss weiterhin genau einmal maßgeblich sein. Einen fehlenden Vorgänger fachlich klären und keine Ersatzbuchung einspielen.

### Ausstehender Vorgänger nach einem Niederlassungswechsel

Fehlt beim jeweiligen Empfänger der Eingang des Vorgängers, bleibt die neue
Version mit `409` gesperrt. Die alte Freigabe kann durch den Wechsel außerhalb
des aktuellen Zugriffs liegen. Das Fehlen von `previousId` im sichtbaren
Eintrag beweist daher keinen Erststand.

1. Je Ziel den zuletzt bestätigten Stand, den Beleg und eine noch laufende
   Zustellfrist im berechtigten Umfang prüfen. Rechte und Personalzuordnung
   mit dem tatsächlichen Organisationsstand abgleichen.
2. Ist der ursprüngliche Eingang zulässig, diesen mit derselben Referenz
   übernehmen, den Beleg prüfen und anschließend die Folgeversion zustellen.
3. Fehlt die Berechtigung weiterhin, den Vorgang offen sichern und an die
   zuständige Fachstelle geben. Ein Übergang der Zuständigkeit ist noch nicht
   geregelt. Keine Rolle ausweiten, keine Zuordnung zurückdatieren und keine
   Belege oder Quittungen manuell ergänzen. Auch ein erneuter Restore kann
   die erforderliche fachliche Freigabe nicht ersetzen.

Vorhandene Belege des anderen Ziels bleiben erhalten. Die Sperre führt weder
zu einer Abrechnung noch zu einer Projekt-Istbuchung.
