# P06-08 — DMS-Scan- und Objektnachweis, geplante Empfängertransaktion

## PostgreSQL 18.7 · Wiederherstellung von Policies und Markerspalte

**Die isolierten Katalog- und Wiederherstellungsprüfungen bestehen. Die Integration bleibt gesperrt.**
Für [#344](https://github.com/rygos/CraftOS/issues/344) gelten die
[engen Rechte der Runtime](https://github.com/rygos/CraftOS/issues/344#issuecomment-8042875776).
Die Korrektur betrifft nur die noch nicht integrierte siebte Documents-Migration.
Eine bereits angewandte alte Testmigration ersetzt sich beim erneuten Start nicht.

### Ursache und Referenz

Der unveränderte [Prüfstand 922cb92f](https://github.com/rygos/CraftOS/commit/922cb92ffbe0ea453e91b4ec95d47fafd117951d)
lieferte nach beiden logischen Wiederherstellungen beim Upgrade aus sechs Migrationen
`P0001` und bei sieben Migrationen jeweils `false` für Eigentümer und Runtime.
Auch die unveränderte Upgrade-SQL direkt nach dem Restore des Vorgängers scheiterte
vor jeder Testmutation. Die Referenzen stammen aus den unveränderten Migrationen
dieses Prüfstands und deren separatem Doppel-Restore auf PostgreSQL 18.7.

Verglichen wurden die `CREATE POLICY`-Anweisungen aus dem Post-Data-Teil von
`pg_dump -Fc`, die beiden `pg_get_expr`-Aufrufe mit festem Suchpfad `pg_catalog`
und die Katalogbindungen. Die 25 Policies der sieben betroffenen Tabellen sind
in der Variante mit 26 Policies jeweils identisch enthalten. Hinzu kommt ausschließlich
`document_record.mobile_origin_hidden`. Beim ersten Restore ändern sich 14 Ausdrücke
von zwölf Policies. Beim zweiten bleibt die ausgegebene Policy-DDL bytegleich.

| Tabelle | Geändertes USING | Geändertes WITH CHECK | Gebundene Vergleiche im Unterselect |
| --- | --- | --- | --- |
| `file_version` | `document_read`, `document_update` | `document_insert`, `document_update` | Mandant, Dokument und Eigentümer in `document_record` |
| `file_index` | `document_read` | `document_insert` | Mandant, Version und Status in `file_version` |
| `quarantine` | `document_read`, `document_update` | `document_insert`, `document_update` | Mandant, Version und Akteur in `file_version` |
| `review_notice` | — | `document_insert` | Mandant, Dokument, Revision, Verantwortlicher, Fälligkeit und Eigentümer in `document_record` |
| `recognized_text` | `recognition_scope` | `recognition_add` | Mandant, Version, Digest, Status und Format bzw. Join mit Dokument und Eigentümer |
| `search_segment` | `segment_scope` | — | Mandant, Version, Digest, Status und Format in `file_version` |

- Die [Dump-Quelle](https://github.com/postgres/postgres/blob/REL_18_7/src/bin/pg_dump/pg_dump.c#L3963-L3964)
  verwendet `pg_get_expr`. PostgreSQL übersetzt [Zeilengleichheit](https://github.com/postgres/postgres/blob/REL_18_7/src/backend/parser/parse_expr.c#L2800-L2807)
  in einzelne Vergleiche. So liefert der erste Dump etwa
  `((v.tenant_id = file_index.tenant_id) AND (v.id = file_index.version_id)) AND ((v.state)::text = 'ready'::text)`.
  Beim erneuten Parsen wird das linke [AND zusammengefasst](https://github.com/postgres/postgres/blob/REL_18_7/src/backend/parser/gram.y#L18139-L18168).
  Die Reihenfolge der Operanden, die Korrelation und die NULL-Semantik bleiben erhalten.
- Bei `file_version.document_update` sind es zwei bzw. drei feste Statuswerte,
  bei `recognized_text.recognition_scope` zwei Formatwerte. Der erste Dump schreibt
  `(ARRAY['pdf'::character varying, 'png'::character varying])::text[]`.
  Danach steht dort `ARRAY[('pdf'::character varying)::text, ('png'::character varying)::text]`.
  Alle sieben Konstanten sind unverändert und nicht NULL. Der Katalog bestätigt
  für `varchar` → `text` eine binäre Umtypisierung ohne Funktionsaufruf.
  `ANY` verwendet weiterhin `pg_catalog.=(text,text)` mit `texteq` und der Standardkollation.
- Der getrennte Diagnosevergleich bestätigte 136 bzw. 138 ausgewertete
  Spaltenverweise, 16 Unterabfragen, 17 Berechtigungsbindungen, 284 Konstanten,
  103 binäre Vergleiche und elf Arrayvergleiche. Die übrigen Gleichheiten
  verwenden `uuid_eq`, `int8eq`, `int84eq` und `date_eq` aus `pg_catalog`.
  Die 76 Aufrufe von `current_setting(text,boolean)`, 46 `NULLIF`-Vergleiche
  und 46 Umwandlungen nach UUID bleiben gleich. Später angelegte Spalten
  wie `incoming`, `parent_id`, `reason` und `mobile_reservation_id` erscheinen
  nach Neuerstellung in Aliaslisten. Bei `recognition_add` wächst die Join-Ausgabeliste
  um die Markerspalte. Weder das Bitmap der verwendeten Spalten noch die
  Abhängigkeiten dieser Policy enthalten einen neuen Lesezugriff.

### Exakter Vergleich

Die [Migration](../../src/Modules/Documents/Infrastructure/Migrations/20261223161000_MobileMediaPrivateLedger.cs)
erzeugt unter exklusiver Sperre ausschließlich vorübergehende Vergleichspolicies
aus festem Quelltext. Für die zweite Darstellung ändert sie nur die zwölf
betroffenen Vergleichspolicies. Der Bestand liefert keine Sollwerte und keinen
ausführbaren SQL-Text. Die beiden vollständigen Referenzen sind zusätzlich
durch die unabhängig ermittelten SHA-256-Werte des UTF-8-JSONB-Textes gebunden.

| Stand | Policies / Abhängigkeiten | Direkt | Nach erstem und zweitem Restore |
| --- | --- | --- | --- |
| Vorgänger | 25 / 151 | `b818a4eead9d73c2abd580cd51c6a9e73258c9bd5320ebb5591edc9d76a3e426` | `22d6953a1cd57c0a73bf40458b1c4d257f3a6a96eeff6c3963ec3299beacb285` |
| Mit neuem Marker | 26 / 154 | `b00a102a9ce7279b002e49f1383f500c32d21c9d565cd1bf57f6e627e6da8888` | `4d107ca7eba5630be1d57c5fdaf6f81d5837622d37afcff39efdaae3494e1515` |

Beim Upgrade ergänzt die Transaktion den festen Marker. Danach vergleichen
die Upgradeprüfung und der Laufzeitprüfer das vollständige sortierte 26er-Profil
mit den für den jeweiligen Aufbau zulässigen Referenzen. Zum Tupel gehören Tabelle, Name, Rollen,
Modus, Befehl, `USING` und `WITH CHECK` einschließlich NULL sowie die geordneten
Abhängigkeiten mit Art, Objektidentität, Spaltentyp samt Typmodifikator und Kollation.
Die Identität kommt aus `pg_identify_object`. Lokale OIDs und interne Parsebäume
sind keine dauerhaften Vergleichswerte. Ein gemischtes Profil bleibt gesperrt.

### Leerer Rückbau und Wiederherstellung

Beim unveränderten [Stand c4172554](https://github.com/rygos/CraftOS/commit/c4172554f67861b0dd7b54a5cc3fede7bbb38d84)
lieferten Eigentümer und Runtime nach 6 → 7 → 6 → 7 zunächst `true`,
nach der ersten und zweiten logischen Wiederherstellung jeweils `false`.
PostgreSQL behält beim Löschen einen anonymen Platz in `pg_attribute`.
Er hat dann `attisdropped=true`, Typ-OID 0, Länge 16 und Ausrichtung `c`.
Der Dump schreibt nur die sichtbaren Spalten in ihrer bisherigen Reihenfolge.
Drei aufeinanderfolgende leere Rücknahmen mit erneutem Aufbau ergaben am
Quellstand die Positionen 20, 21 und 22. Alle sechs logischen Kopien hatten
wieder die Position 19 für `document_record.mobile_reservation_id`.

| Bindung an den Marker | Nach einem leeren Rückbau | Nach logischem Restore |
| --- | --- | --- |
| `ak_document_mobile_origin`, lokaler Schlüssel und eindeutiger Index | 1, 2, 20 | 1, 2, 19 |
| `ck_document_mobile_origin`, lokaler Schlüssel | 20, 4, 5, 6, 9, 12, 18, 13, 14, 15, 16, 17 | 19, 4, 5, 6, 9, 12, 18, 13, 14, 15, 16, 17 |
| `fk_document_mobile_reservation`, lokaler Schlüssel | 1, 20, 2, 7, 8, 3, 4, 5 | 1, 19, 2, 7, 8, 3, 4, 5 |
| `fk_mobile_media_root`, referenzierter Schlüssel | 1, 2, 20 | 1, 2, 19 |

Die Migration behält die vollständigen physischen Vergleiche für 42 Spalten,
60 Constraints und neun Indizes. Sie bildet beim Anlegen eine zweite Referenz
mit Position 19. Nur der Marker und die drei genannten lokalen Schlüssellisten
können darin abweichen. Der feste SHA-256-Wert der frischen Installation von
`c4172554` ist `4ffffcb1731d2f697abc9f88efabe622a54f0b59af90c92773116a49cb4758b3`.
Er bindet den UTF-8-JSONB-Text der drei vollständigen Inventare und der
geordneten Spalten- und Schlüsselbindungen unter `search_path=pg_catalog`.
Die sieben Bindungen umfassen die lokalen Schlüssel der vier Constraints,
die beiden Fremdschlüsselziele und den Index. Jede Position wird über die
jeweilige Relation und ihre aktive Spalte aufgelöst. Typ, Typmodifikator,
Kollation, NULL-Eigenschaft, Operatoren und Indexklasse werden mitgeprüft.

Der Prüfer vergleicht zur Laufzeit nur vollständige Kombinationen.

- Auf der ursprünglichen Datenbank und ihrer physischen Kopie müssen die bei
  der Installation geprüften Positionen und Policies stimmen. Beide privaten
  Tabellen haben durch `REVOKE` die explizite Eigentümer-ACL `acldefault('r',relowner)`.
- Nach logischem Restore müssen Position 19, das vollständige Restore-Policyprofil
  und zwei implizite Eigentümer-ACLs (`relacl IS NULL`) zusammenpassen.
  PostgreSQL 18.7 gibt für diese beiden Standard-ACLs keine Tabellen-Grants aus.
  Die wirksamen Rechte bleiben gleich. Ein gemischtes Paar sperrt die Prüfung.
  Das gilt auch nach dem Upgrade eines bereits wiederhergestellten Vorgängers,
  dessen Policyprofil allein eine nachträglich neu angelegte Spalte an Position 20
  nicht vom ursprünglichen Stand unterscheiden könnte.

Die 18 ursprünglichen Felder bleiben an ihren Positionen. Hinter ihnen sind bis
zum abschließenden Marker nur zusammenhängende Löschplätze ohne Spaltenrechte
und mit dem geprüften physischen Aufbau zulässig. Ein später hinzugefügter
und wieder gelöschter Platz hinter dem Marker scheitert ebenfalls.
Der Katalog belegt den aktuellen Aufbau. Den früheren Namen und Ursprung einer
bereits vor dem Upgrade anonymisierten Spalte kann er nicht belegen.

### Wiederholung im isolierten Entwicklerprüfstand

Voraussetzungen sind ein Release-Build mit dem gepinnten SDK und die lokalen
PostgreSQL-18.7-Werkzeuge einschließlich `pg_dump`, `pg_restore`, `pg_basebackup`,
`pg_verifybackup` und `pg_waldump`. Aus dem Repository-Root mit `PG_BIN`
und `PG_SHARE` als Verzeichnissen der Testinstallation ausführen.

```sh
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx --configuration Release --no-restore
python3 -B tests/integration/mobile_media_restore_smoke.py --pg-bin "$PG_BIN" --pg-share "$PG_SHARE"
```

Bei separat entpackten Bibliotheken zusätzlich `--pg-lib "$PG_LIB"` verwenden.
Der [Prüflauf](../../tests/integration/mobile_media_restore_smoke.py) erzeugt
einen eigenen Loopback-Cluster mit SCRAM und synthetischen Daten. Für die
physische Kopie startet er kurz einen zweiten eigenen Cluster. Er akzeptiert
ausschließlich selbst angelegte Datenbanken und eigene temporäre Sicherungen.

| Geprüfter Weg | Beobachtung |
| --- | --- |
| Sechs Migrationen, zwei aufeinanderfolgende logische Restores | Beide Kopien lassen sich mit EF auf sieben Migrationen aktualisieren. |
| Aktualisierte zweite Kopie sowie frischer Aufbau | Je zwei erneute logische Kopien mit befüllten privaten Tabellen bleiben lesegeschützt. |
| Aktualisierte erste Kopie sowie direkter Vorgänger, je ein leerer Rückbau mit erneutem Upgrade | Physisch 20, in je zwei logischen Kopien 19. Erneutes Anlegen des Markers nach dem Restore wird auch mit den richtigen Constraints abgewiesen. |
| Weiterer leerer Rückbau im direkten Aufbau, danach synthetische Reservierung und Quittung | Physisch 21, in beiden logischen Kopien 19. Befüllter Rückbau scheitert vor und nach beiden Restores. |
| `pg_basebackup` und `pg_verifybackup` mit Start der Kopie | Position 21 und alle neun Tabellenfingerabdrücke bleiben erhalten. |

Der isolierte Lauf bestand mit 304 Prüfpunkten, zwölf logischen Restores
(`pg_restore --single-transaction --exit-on-error`) und 22 expliziten EF-Phasen.
Geprüft wurden die Fingerabdrücke der sieben bzw. neun Tabellen und beide
Rollen vor erneutem Migratorlauf. Der Runtime-Login benötigt keinen
Geschäftskontext und liest keine Nutzertabellen. Die Triggerfunktion bleibt
dem NOLOGIN-Eigentümer vorbehalten.

Die [EF-Gegenproben](../../tests/unit/CraftOS.Host.Tests/MobileMediaMigrationRollbackTests.cs)
behalten die 21 bisherigen Abweichungen und 13 Policy-Fälle bei. Hinzu kommen
neun Markerfälle, fünf gezielte Umbauten bei leeren privaten Tabellen sowie
die NOT-NULL-Prüfung beim Neuaufbau und gemischte Tabellen-ACLs nach Restore.
Der Kontrollfall baut dieselben Constraints und die Policy am unveränderten
Marker wieder auf. Die Gegenproben verändern einzeln Position, Typ, Typmodifikator,
Vorgabe, Check, Spaltenrecht, Zielrelation oder Spaltenreihenfolge im Fremdschlüssel.
Der Upgradeversuch scheitert bei 14 Policy- und drei Layoutabweichungen
jeweils mit `P0001`. Die Testtransaktionen werden zurückgerollt.

Separat bestanden die 167 Prüfungen der bestehenden Rückbau-Fixture.
Der gebaute Host-Migrator wurde mit den 18 Schemas der Projektsicherung
zwischen zwei frischen Clustern mit unterschiedlichen Rollen-IDs und
`en_US.UTF-8` → `C` → `en_US.UTF-8` geprüft. Sowohl beim direkten Aufbau
als auch nach zwei leeren Rücknahmen blieben bei beiden logischen Kopien
die neun Fingerabdrücke, die Trennung der Sichtbarkeit und die Prüfung
vor und nach dem erneuten Migratorlauf erhalten.

Die gemeinsamen Host- und Recovery-Pfade warten auf Abstimmung mit
[#413](https://github.com/rygos/CraftOS/pull/413) und [#348](https://github.com/rygos/CraftOS/issues/348).
HTTP-Readiness, privater Ausschluss im portablen Export, Wiederherstellung
mit Objektspeicher und operative Medienzuordnung bleiben offen.
[Die reguläre CI-Sperre](https://github.com/rygos/CraftOS/issues/420) gilt weiter.
Diese Prüfung ist keine P06-08- oder Feldfreigabe.

## Früherer Prüfstand 922cb92f · Privater Medienkatalog

Auf dem damaligen Stand war die Integration gesperrt. Die lokale Prüfung auf PostgreSQL 18.7 bestätigt die direkte
Neuinstallation und das Upgrade aus den sechs unveränderten EF-Migrationen.
Die damalige Fassung scheiterte nach dem logischen Restore an den Policy-Definitionen.
Die nachfolgenden früheren Teilberichte beschreiben den jeweiligen damaligen Stand.
Für das Ausführungsrecht gilt die [enge Freigabe zu #344](https://github.com/rygos/CraftOS/issues/344#issuecomment-8042875776).

Ausgangspunkt war der [isolierte Quellstand dd14b4e8](https://github.com/rygos/CraftOS/commit/dd14b4e82a595b03074a1fa6cbeef7d7aad8c0ab).
Beim Upgrade brach PostgreSQL dort mit SQLSTATE `22023` ab. Für eine fehlende
Spalten-ACL liefert die strikte Funktion `aclexplode` bei NULL bereits keine Zeilen.
Die [Migration](../../src/Modules/Documents/Infrastructure/Migrations/20261223161000_MobileMediaPrivateLedger.cs)
übergibt den Katalogwert direkt. Sie vergleicht außerdem beide festgelegten
Suchpfade NULL-sicher, damit ein fehlender Pfad bei der Aggregation nicht entfällt.
Die gespeicherten Strukturvergleiche und die erteilten Rechte bleiben unverändert.

- `craftos_host_runtime` darf von den zwei neuen Funktionen ausschließlich
  `documents.mobile_media_private_ok()` ohne Weitergaberecht ausführen.
  Der skalare SQL-Prüfer ist `STABLE SECURITY INVOKER` mit Suchpfad `pg_catalog`.
  Der echte Runtime-Login meldete ohne Geschäftskontext in einer lesenden
  Transaktion bei aktiver Statistik keine Scans von Nutzertabellen.
  `documents.check_mobile_media_receipt()` bleibt dem Eigentümer vorbehalten.
- Der gebaute Migrator, sein zweiter Aufruf und das erneute Rollen-Bootstrap
  bestanden in einem isolierten lokalen Cluster mit synthetischen Daten.
  Der [explizite EF-Test](../../tests/unit/CraftOS.Host.Tests/MobileMediaMigrationRollbackTests.cs)
  lief über [verify_media_rollback](../../tests/integration/mobile_media_private_smoke.py)
  mit zwei privaten Testdatenbanken. Alle vier Phasen bestanden.
  `legacy` legt sechs Migrationen an. `empty` prüft Ablehnung einer abweichenden
  Alt-Policy, Upgrade, leeren Rückbau und erneutes Upgrade. `nonempty` weist den
  Rückbau bei vorhandener Historie zurück und erhält alle Zeilen.
  `fresh` prüft sieben Migrationen, Wiederholung, Modellabgleich und 21 einzeln
  zurückgerollte Abweichungen einschließlich FORCE RLS, Trigger, NOT NULL,
  Fremdschlüssel, Index, Suchpfade und Berechtigungen.
- Alle 167 Prüfungen der isolierten Python-Fixture bestanden, darunter 126
  Kombinationen aus privatem Beispiel, Operation und Person bzw. Mandant.
  Eine physische Sicherung mit `pg_basebackup`, `pg_verifybackup` und separatem
  Neustart bestätigte dieselben neun Tabellenprüfsummen, die Katalogprüfung
  beider Rollen sowie die Trennung gewöhnlicher und privater Dokumente.

### Früherer Restore-Befund vor der Policy-Korrektur

`pg_dump -Fc` und `pg_restore --single-transaction --exit-on-error` liefen
in getrennten Datenbanken sowohl für `documents` als auch für die 18 Schemas
der Projektsicherung durch. Neun DMS-Tabellenprüfsummen, 42 Spaltenmerkmale,
60 Constraints und neun Indexdefinitionen stimmten überein. Bei zwölf der
26 Policies unterschied sich die von `pg_get_expr` ausgegebene Klammerung
oder Typumwandlung. Eigentümer und Runtime meldeten danach jeweils `false`.
Auch ein logisch wiederhergestellter Altstand scheiterte beim Upgrade mit
`P0001`. Alle sechs Migrationseinträge und sieben bisherigen Tabellenprüfsummen
blieben erhalten. Es wurde kein neuer Sollstand aus dem Restore übernommen.

Vor einer Integration die exakte Wiederherstellung unabhängig prüfen.
Nach Abstimmung der gemeinsamen Dateien muss der Host-Test den Entzug
des genehmigten EXECUTE oder eine unzulässige Weitergabe als Abweichung
prüfen. Die erneute Erteilung des schon erlaubten Rechts ist kein Driftfall.
HTTP-Readiness, vollständiger Anwendungs-Restore mit Objektspeicher,
privater Markerausschluss im portablen Export und reale Medienzuordnung
bleiben offen. Aus diesem Prüfstand wurden keine privaten Medien portabel
exportiert. Die [CI-Sperre #420](https://github.com/rygos/CraftOS/issues/420)
bleibt bestehen.

## Frühere Teilstände

Fortführung von #344 auf dem integrierten Medienannahmekern (#351),
Übertragungsvertrag (#312), verschlüsselter Ablage (#314), aktueller
Auftragszuweisung und Gerätefreigabe. **Dieser Teil implementiert die
interne Scanner-/Objektvorbereitung, noch nicht die Laufzeittransaktion,
Migration, API, mobile Synchronisation oder produktive Fotoabnahme.**
Keine echte Medienaufnahme, kein neuer Scanneranbieter, keine neue Rolle.

## Implementierter interner Arbeitsschritt

`MediaDocumentReview.Prepare` erhält den bereits geprüften, exklusiv
reservierten Originalstand und die konkreten, aktuell berechtigten
DMS-Quarantänezeilen. Der bestehende `MediaAcceptance`-Kern prüft alle
Zuordnungs-, Reservierungs-, Geräte- und Dateiversionsbindungen. Nur
`pending` oder `unavailable` mit exakt verifizierbaren Originalbytes
dürfen den Arbeitsschritt vorbereiten. Eine defensive Kopie verhindert
Veränderung durch den Aufrufer während der späteren I/O.

`Inspect` verwendet ausschließlich die bestehenden DMS-Ports
`IUploadScanner` und `IDocumentObjects`. Keine frei wählbare Adresse,
kein URL-Parameter und kein beliebiger Datei-/Objektpfad. Scan-Ablehnung
oder Scan-Nichtverfügbarkeit schreiben kein Objekt. Bei positivem
Scanergebnis werden ausschließlich die unveränderlichen Bytes unter dem
reservierten Tenant-/Dokument-/Versionsschlüssel geschrieben und
tatsächlich über den Objekt-Port zurückgelesen. Falsche Länge, Prüfsumme
oder Bildsignatur, fehlende Objektdaten und Speicher-Nichtverfügbarkeit
sind kein positiver Nachweis. Die Bytes des Aufrufers bleiben
unverändert; unerwartete Änderungen durch einen Adapter werden abgewiesen.
Abbruch wird nicht in Erfolg verwandelt.

Die I/O muss außerhalb lang gehaltener Datenbank-/Identitäts-/Auftragssperren
laufen. Ein bereits vorbereiteter Scan darf nicht die neue Berechtigung
ersetzen: Das Ergebnis ist nur ein internes Arbeitsergebnis, kein
Berechtigungsnachweis, kein dauerhaft gespeicherter DMS-Status und kein
Empfangsbeleg. Der spätere Adapter muss die ursprüngliche Reservation
erneut laden, die aktuelle persönliche Berechtigung und exakt
unveränderten Quarantänestand prüfen und erst dann eine DMS-Freigabe
festschreiben. Ein zwischenzeitlicher Widerruf darf weder den Link noch
eine erfolgreiche Quittierung erzeugen. Das bestehende
`MediaAcceptance.ProposeLink` / `ConfirmCommittedLink` setzt darüber
hinaus echte festgeschriebene Zuordnung voraus.

## Geplanter Datenbankvertrag (vor Migration separat prüfen)

Die heutigen allgemeinen DMS-Operationen verwenden Besitzer-Mitgliedschaft,
Team-/Verantwortungsrechte und CRM-/Projektziele. Das ist **nicht** der
gleiche aktuelle Auftragsscope (Gesellschaft, Niederlassung, Arbeitsplatz,
Gerät und Zuordnungsrevisionen). Ein mobiles Dokument darf deshalb
nicht stillschweigend wie ein generisches DMS-Dokument gelistet, geöffnet,
klassifiziert, heruntergeladen, erneut hochgeladen oder freigegeben werden.
Keine Änderung an der Sichtbarkeit vorhandener allgemeiner DMS-Dokumente.
Auch ein bereits positiv gescanntes mobiles Dokument bleibt getrennt.

Vorgesehen sind additive, nicht überschreibbare fachliche Daten:

1. Eine private Reservation mit serverseitig reservierten IDs für Dokument,
   Version und expliziten Link. Ein eindeutiger Schlüssel umfasst Mandant,
   Gesellschaft, Mitgliedschaft, Gerät, Medien-ID und Originalrevision.
   Derselbe Schlüssel mit geändertem Original, Hash, Zuordnungs-,
   Geräte-, Erfassungs- oder Versionsbezug ist ein neutraler Konflikt,
   nie eine zweite Reservation. Vollständige typisierte `MediaOrder`-
   Bindung, Erfassungsfreigabe-Revision, tatsächlicher Erfassungszeitpunkt,
   Größe, Format und Prüfsumme sind unveränderlich. Keine Signaturschlüssel,
   Sitzungs-Token oder Rohbildbytes im Empfangsbeleg.
2. Exaktes serverseitig reserviertes DMS-Dokument mit unveränderlichem
   mobilem Ursprungsmerkmal (bei bestehenden generischen Dokumenten
   leer). Ausschließlich die passende Reservation und Nicht-Team-
   Originalversion dürfen dieses Merkmal verwenden. Strenge eigene
   Scope-Prädikate für Reservation, Zuordnung und Beleg: Mandant,
   Gesellschaft, Niederlassung, aktueller Actor/Member, Gerät und exakte
   Reservation, kein pauschaler Besitzer-/Team-/Firmenzugriff. Bestehende
   DMS-Abhängigkeiten für Version, Quarantäne, Index und Suche müssen die
   zusätzliche Einschränkung tatsächlich erben. Kein `SECURITY DEFINER`,
   keine alte Niederlassung als impersonierter GUC, keine breite
   Rohbild-/Historienberechtigung und keine zusätzlichen generischen
   Rollen-Grants. Die tatsächlich geprüfte persönliche Autorität bleibt
   erforderlich; transaktionslokale Scope-GUCs sind kein Ersatz.
3. Expliziter unveränderlicher Link/Empfangsbeleg mit eindeutiger
   Reservation sowie exakter gebundener freigegebener Version und SHA-256,
   atomar festgeschrieben. Composite FK/Constraints müssen den echten
   Dokument-/Versions-/Linkbezug einschließlich des kanonischen privaten
   Objektpfads `library/{tenant}/{document}/{version}` binden und den ursprünglichen Empfänger
   vor doppelter oder veränderter Zuordnung schützen. Die Eigenschaft
   `ready` alleine darf kein Linkrecht begründen. Keine Update/Delete-
   Freigabe am unveränderlichen Ledger. Erzwungene RLS, minimale
   Spaltenrechte, konkrete Migration-/Readiness-Prüfung aller Rollen,
   Policies, Constraints und Indizes; keine destruktive Rückmigration.

Die Bereichsgrenzen müssen vor der eigentlichen Migration unabhängig
reviewt und in echten Rollen-/DB-Tests nachvollzogen werden. Insbesondere
müssen allgemeiner DMS-Read/Retry/Suche/Download und direkte RLS-Negativen
nachweisen, dass mobile Originale nicht sichtbar werden und bestehende
generische DMS-Dokumente unverändert funktionieren.

## Geplanter Ablauf und Sicherheitsgrenzen

- Die bestehende Infrastruktur für die persönliche Gerätefreigabe bedarf
  einer **eigenen, typisierten und domain-separierten** Media-Capture-
  Signatur (P-256, kanonischer Hash aller Medien-/Auftrags-/Geräte-/Versions-
  Pins und des Erfassungszeitpunkts, aktueller Session-/Grantbezug). Die
  Anwesenheits-Signatur aus #346 darf nicht als Medien-Proof verwendet
  werden. Der tatsächliche Erfassungszeitpunkt und originale Erfassungsgrant
  müssen innerhalb ihrer unveränderten Freigabe liegen. Neuer Login ist
  kein Ersatz für eine explizit widerrufene Erfassung oder einen geänderten
  Arbeitsplatz-/Gerätebezug. Lokale Altzeilen ohne echte Grant-/Capture-
  Evidenz bleiben offen, nicht mit heutigen Daten nachsignieren.
- Vor Reserve/Link/Replay derselbe exakte aktuelle Auftrag, aktive Person,
  Mitgliedschaft, gleiches Unternehmen **und** Niederlassung, gebuchte
  Teamzuordnung nur wenn explizit zugewiesen, aktuelle Projekt-, Termin-,
  Allocation-/Assignment- und Arbeitsplatzrevision sowie bestehende
  gezielte Auftrags- und DMS-Rechte. Bestehende Sperrreihenfolge
  Mandant → CRM/Projekt → Disposition → HR → Identity → DMS/Reservation.
  Ein öffentlicher Read/List-Aufruf ist kein Lock- oder Schreibnachweis.
  Der zukünftige Adapter muss eine gezielte interne Callback-/Guard-
  Schnittstelle schaffen, die den Ziel-Commit innerhalb des aktuellen
  persönlichen Autoritätsbereichs trägt. Keine allgemeine Proof- oder
  Rollenvergabe-Schnittstelle.
- Die abgeschlossene, exklusiv bereitgestellte Übertragung muss den
  vorhandenen `MediaTransfer`-Vertrag tatsächlich erfüllen (Originalformat,
  Länge, SHA-256 und vollständige Bytes); der serverseitige dauerhafte
  resumable Transport-Adapter bleibt eigene Integrationsarbeit.
  Reservation, passende DMS-Pending-Zeilen und Quarantäne sind in der
  ersten autorisierten Transaktion atomar anzulegen. Wiederholung liest
  nur den exakt gebundenen vorhandenen Stand.
- Neuen autorisierten Quarantänestand laden; reale lokale Scan- und
  Objekt-I/O außerhalb der Locks, danach erneut exakte Persona/Zuordnung/
  Grant/Bytes prüfen. Ein dauerhaft abgelehntes Original bleibt abgelehnt.
  Unverfügbarkeit ist kein positiver Scan. Ein Objekt, das vor einem
  abgebrochenen Commit geschrieben wurde, bleibt am reservierten privaten
  Schlüssel; keine eigenmächtige Löschung oder öffentliche Freigabe und
  kein neuer Schlüssel/Bytewechsel während Wiederholung.
- Vor Link/Replay tatsächlich verifiziertes, exakt gebundenes Original
  zurücklesen und danach erneut aktuelle Autorität und freigegebenen
  DMS-Stand prüfen. Nur dann den einen unveränderlichen Beleg/Link
  festschreiben bzw. die bereits festgeschriebene Referenz wiedergeben.
  Keine Auskunft aus fremder oder später entzogener Zuordnung.
  Bei Antwortverlust keine zweite Verknüpfung. Nach autorisiertem
  Datenbank-Commit und noch aktueller Berechtigung darf die Quittung
  ausgegeben werden; die lokale verschlüsselte Warteschlange bleibt bis
  zu genau dieser Quittierung erhalten.
- Der vollständige Installations-Backup/Restore muss originale
  Reservationen, Quarantäne, Objektbytes, Status und Belege einschließlich
  noch nicht fertig zugestellter Arbeit exakt erhalten. Die aktuelle
  portierbare Mandanten-Ausleitung exportiert alle generisch
  freigegebenen DMS-Dateien. Mobile-origin-Dokumente dürfen dort nicht
  stillschweigend mit exportiert werden; ohne definierten separaten
  Transfer-/Rebind-Prozess ausdrücklich aus der portierbaren Ausleitung
  (Dokument, Version, Index, Bearbeitung, Link und Objekt) ausschließen.
  Vollständiges Installationsbackup ist davon zu unterscheiden.
  Recovery-/Bootstrap-/Host-Dateien werden später koordiniert integriert.
- Ein Büro-/Berichtsleserecht nach exaktem Auftrag muss gesondert aus
  der bestehenden Produktregel hergeleitet und geprüft werden. Keine
  automatische Sichtbarkeit im generischen DMS, kein Team-/Auftrags-
  Freigabe-Fallback und keine automatische Rapportfreigabe oder Unterschrift.

## Tatsächliche Prüfungen / offene Abnahme

Sechs neue xUnit-Fälle (`MediaDocumentReviewTests`) verwenden synthetische
PNG-Bytes und einen **tatsächlich** schreibenden/lesenden privaten
temporären Objekt-Dateiadapter am bestehenden Interface. Ein synthetischer
Scanner-Ausgang (kein tatsächlicher Malware-Scan) ermöglicht die
kontrollierte Prüfung von Clean/Rejected/Unavailable, Mutationsversuchen,
falschem/fehlendem zurückgelesenen Objekt, fehlender aktueller Autorität
und Abbruch. Ein positiver Readback ohne erneute Berechtigung liefert
keine DMS-Freigabe und selbst mit erneuter Berechtigung nur einen
Linkvorschlag, keinen Empfangsbeleg. 20 gezielte xUnit-Tests einschließlich
der 14 bisherigen Transfer-/Annahmetests bestanden auf einem tatsächlich
kompilierten Release-Modul (SDK 10.0.405, gelockter Modul-Restore,
keine Warnungen/Fehler). 44 Architektur- und 168 Projektprüfungen
(mit Ruby/Psych), Baseline, Tracked-Secret und Diff-Prüfung bestanden.
Keine reale S3-, ClamAV-, PostgreSQL-, HTTP- oder
Geräteabnahme in diesem Teil. Die vorgeschlagenen RLS/DB-Transaktionen,
Crash-/Race-/Restore-Tests und native Verbindung bleiben erforderlich.

Die interne Linkproposal-/Committed-Link-/Receipt-Version enthält zusätzlich
den kanonischen Objektpfad, der ausschließlich aus den reservierten typisierten
IDs abgeleitet wird. Die bestehende Host-Objektpfadbildung verwendet dieselbe
UUID-Darstellung. Gleiche IDs und SHA-256 bei abweichendem gespeicherten Pfad
sind kein gültiger Empfangsbeleg; falsche Readback-Adresse und falscher
Beleg-Pfad werden vor Link, wiederholter Quittung und Recovery abgewiesen.
Die fokussierte tatsächliche Release-Kompilierung und alle 20 xUnit-Fälle
(einschließlich dieser negativen Fälle) bestanden. Noch kein DB-FK,
Host-Adapter oder produktiver Pfad aktiviert.

## Zweites Teilstück: bewusst inaktives, privates Datenbankfundament

Die additive, SQL-only Documents-Migration `20261223161000_MobileMediaPrivateLedger`
enthält die exakte, unveränderliche Medienreservation und einen getrennten
Linkbeleg. Der private Marker am Dokument ist ausschließlich für reservierte
persönliche Originale gedacht; reguläre Altzeilen behalten `NULL`. Der explizite
restriktive `mobile_origin_hidden`-Guard schließt alle markierten Dokumente
und über vorhandene Wurzellese-Policies auch deren Versionen, Quarantäne,
Index, Wiedervorlagen, OCR und Suchsegmente aus **jedem** generischen DMS-Scope
(einschließlich des Kontos, dem der private Datensatz gehört). Generische
Anlage muss den Marker `NULL` belassen, der bestehende Runtime-UPDATE-Grant
enthält ihn nicht. Beide neuen Ledgers haben FORCE RLS, keine Runtime-
Les-/Schreibberechtigungen oder Policies, explizit entfernte PUBLIC-Grants;
kein neuer öffentlicher Endpunkt, kein SQL-Recht und keine Office-Freigabe.
Die interne Eigentümer-Readiness prüft den inaktiven Zustand direkt am Ende
der Migration, ist nicht Teil einer Host-Freigabe und erhält selbst keinen
Runtime-EXECUTE-Grant.

Die Reservation bindet die vollständige Company/Branch/Actor/Membership/
Employee/Assignment/Allocation/Project/Order/Site/Device/Capture-Revisionslage,
Erfassungszeitpunkt, Originalformat, Länge, SHA-256 und serverreservierte IDs
mit kanonischem Objektpfad. Eindeutige Originalkennung, Dokument und Version;
zusammengesetzte deferred Rückbindungen verhindern halbe oder fremde Wurzeln
sowie unpassendes Original. Der unveränderliche Linkbeleg bindet Reservation,
Version, Digest und Pfad. Ein Invoker-Trigger setzt reale Ready-Version,
geprüften und freigegebenen Index, geleerte Quarantäne und genaue chronologische
Bezugswerte voraus. Das ist eine DB-Struktur, **kein Nachweis** einer aktuellen
persönlichen Berechtigung, eines tatsächlichen Malware-Scans oder einer
Objektspeicher-Rücklesung. Runtime-Zugriffe werden erst mit den separat
überprüften Authority-/Transfer-/Export-Guards angelegt. Eine Rückmigration
ist nur zulässig, wenn beide neuen Ledgers und sämtliche privaten Marker
nachweislich leer sind. Sperren und ausschließlich transaktionslokale
NOLOGIN-Eigentümer-Lesepolicies prüfen dies unter fortbestehender FORCE RLS;
ein tatsächlicher privater Datensatz bricht die Rückmigration vollständig ab.

**Tatsächlich geprüft:** isolierte PostgreSQL 18.7 (echte EF-Migrationen unter
der bestehenden eingeschränkten Migrator-Rolle, kein produktiver Datenbestand),
162 Prüfaussagen. Bestehende sechs Documents-Migrationen → genau sieben,
wiederholte Migration, leerer Rollback mit unverändertem generischem
Altdokument und erneutem Upgrade; nichtleerer Rollback explizit P0001 und
keine temporären Policies oder Zeilen verloren; frische sieben Migrationen,
kein EF-Modell-Drift. Physisch vorhandene synthetische private Ready-/Pending-
und unlinked-Originale sowie administrativ nur für das Testlabor eingelegte
OCR-/Such-/Wiedervorlagen-Zeilen bleiben über gewöhnliche Eigentümer-/Team-/
Fremdmandanten- und nicht aktivierte Mobile-Operationen unsichtbar; generische
Anlage/Änderung kann keinen Marker setzen, normale allgemeine DMS-Daten
bleiben lesbar. Fehlende Wurzel/Version, pending und doppelter Link,
Original- und Belegpfad mit falscher gleichlanger UUID werden abgelehnt.
Echter PostgreSQL `pg_dump`/`pg_restore` in neue Datenbank: exakt gleiche
private Reservationen, Linkbeleg und anhängige Quarantänebytes; generische
Sichtbarkeit/Isolation und private Readiness bleiben gleich. Release-Build
0 Warnungen/0 Fehler; 44 Architektur-Unit- und 168 Python-Projektprüfungen
(mit Ruby/Psych) bestanden. Der vollständige kompilierte Lösungs-Architekturcheck
ist hier nicht belegt (isolierter Modulbuild, fehlendes API-Release-Artefakt);
er bleibt Teil der normalen integrierten CI. Testfixture `mobile_media_private_smoke.py`, unabhängig
vom gemeinsamen Host-Smoke derzeit direkt im isolierten Modulversuch ausgeführt.

**Noch ausstehend:** echter Host-/Bootstrap-/Recovery-Katalog und vollständige
CraftOS-Installationswiederherstellung einschließlich Objektspeicher; echte
portable Mandanten-Ausleitung **und Import-Validierung**, die private Marker,
alle Nachfahren, Objektmanifest und Ledgers ausschließen und keine stillschweigende
Markerentfernung erlauben. Vorher kein Runtime-Zugriff, keine neue Rollen- oder
API-Freigabe. Danach erst spezifischer Authority-/Transport-/Objektadapter,
aktuelle persönliche Geräte-/Auftragsberechtigung bis Commit/Replay,
Scan/Readback und echte End-to-End-/Race-/Wiederaufnahme-/Widerrufsabnahme.
Die hier simulierten Admin-Inserts sind keine vorgesehene Produktoperation.


## Drittes Teilstück: privates Readback unmittelbar vor Link oder Wiederholung

`MediaLinkReadback` ergänzt den zuvor getrennten Quarantäne-/Scanner-
Arbeitsschritt. Es wird **kein** neues Objekt geschrieben, kein Scanner
aufgerufen, keine öffentliche Datei geöffnet, kein Link festgeschrieben
und kein neuer Empfangsbeleg erstellt. Der kleine interne Arbeitsschritt
ist noch nicht in Host, Migration, Runtime-Policies oder Recovery
registriert; die inerte Ledger-Version bleibt unverändert.

Vor jeder Objektlesung sind die exakt reservierten IDs und das
bereits freigegebene Original, der konkrete aktuelle persönliche
Link-/Replay-Zugriff, exklusiver UTC-Ablauf, das exakte freigegebene
DMS-Dokument samt Version, Index und geleerter Quarantäne erforderlich.
Die getrennte reine Metadatenprüfung selbst gibt keinen Ready-Status
zurück. Replay verlangt vor jeder I/O den **tatsächlich unabhängig
gelesenen** unveränderlichen Linkbeleg mit derselben Reservation,
Dateiversion, SHA-256, kanonischem Objektpfad und UTC-Commitzeit.
Link-Vorbereitung verlangt dagegen einen noch nicht vorhandenen
Linkbeleg. Keine aus einem Scan oder einer Ready-Datei konstruierte
Wiederholungsquittung.

Der Arbeitsschritt ruft ausschließlich `IDocumentObjects.Get` am
kanonischen typisierten Schlüssel `library/{tenant}/{document}/{version}`
mit der reservierten exakten Größe (maximal 4 MiB) auf. Ein fehlendes,
abgeschnittenes, überschüssiges, manipuliertes oder inhaltlich nicht
passendes PNG wird abgewiesen; erst nach Längenprüfung wird eine
private defensive Kopie erstellt und mit tatsächlicher SHA-256 und
Formatprüfung verglichen. Abbruch vor, während oder nach dem Lesen
ergibt keinen erfolgreichen Nachweis. Die Bytes verlassen den internen
Arbeitsschritt nie; es gibt keine beliebige URL, keinen Pfadparameter
und kein eigenes Dateileserecht.

Nach der I/O muss der zukünftige vertrauenswürdige Adapter erneut
dieselbe exakte persönliche Berechtigung unter den tatsächlichen
Zuordnungs-/Geräte-/DMS-Sperren und den aktuell unveränderten
privaten Ledger-/Metadaten-/Belegstand feststellen. Bekannter Verlust,
anderer Grant-Stand, Ablauf, Uhr-Rücklauf oder Änderung verweigert
jedes Ergebnis. Auch wenn der neue Stand für sich gültig wäre, ist
hier eine neue tatsächlich gelesene Arbeit erforderlich. Der
verifizierte private Arbeitsschritt kann innerhalb des Prozesses nur
einmal abgeschlossen werden (auch bei verweigertem oder abgebrochenem
Abschluss); bei erneuter Antwortanforderung wird das Original nochmals
tatsächlich gelesen. Nur der reine `MediaLinkProposal` oder die exakte
Wiedergabe eines vorhandenen `MediaCommittedLink` ist möglich, kein
Erzeugen eines dauerhaften Links. Eine gespeicherte Freigabe/Receipt
muss später unter den realen Sperren atomar mit der aktuellen
gezielten Berechtigung festgestellt werden.

Die neue Testquelle `MediaLinkReadbackTests` benutzt ein wirklich
beschriebenes privates temporäres **synthetisches** PNG über den
bestehenden schmalen Objekt-Port, aber keine produktive S3-Instanz,
keine Medienaufnahme und keinen externen Scanner. Geprüft werden
exakter Schlüssel und Größe, tatsächliches Wiederlesen beim Replay,
fehlendes Objekt, verkürzte/überschüssige/beschädigte Bytes, passender
Digest aber falsches PNG-Format, Provider-Mutation, fehlender/fremder/
widersprüchlicher Beleg und vorherige oder zwischenzeitliche Entziehung,
metadatenveränderter Stand, exakte Uhrgrenzen und Abbruch. Die Testquelle
behauptet **keine ausgeführte neue Testprüfung**. Die oben dokumentierten
20 fokussierten Tests und 162 echten vorherigen PostgreSQL-Prüfungen
bleiben eigenständige historische Nachweise. Für eine spätere produktive
Zusammenführung sind weiterhin tatsächliche Tests, Host-/Backup-/
Restore- und private Exportgrenzen, aktueller zweckgebundener
Geräte-/Auftragsnachweis und echtes erneutes S3-Readback erforderlich.


## Viertes Teilstück: vorbereitete Integrationsgrenzen, nicht ausgeführt

Dieser Quellstand verbindet die neun bereits getrennt geprüften privaten
Medienbausteine exakt mit dem aktuellen Hauptstand. Er erweitert **keine**
Runtime- oder Office-Berechtigung, keinen Endpunkt, keine UI und keine
Autoritäts- oder Signaturvergabe. Keine neue Migration oder
Installationsprüfung dieses kombinierten Standes wurde ausgeführt.

Der inerte, noch nicht im Hauptbranch ausgeführte Migrationsstand prüft
zuerst die vorhandenen DMS-Grants und die tatsächlichen bisherigen
Wurzel-/Versions-/Quarantäne-/Index-/Wiedervorlagen-/OCR-/Such-Policies.
Die Vergleichsdefinitionen sind exakt aus den bisherigen drei
Migrationen übernommen und existieren ausschließlich transaktionslokal
unter exklusiver Sperre zur semantischen Prüfung. Sie werden vor Commit
wieder entfernt; keine alte Policy wird ersetzt. Erst nach positivem
Vergleich wird der unveränderliche Katalogabdruck erzeugt, einschließlich
aller privaten Spalten, Constraints und Indizes, Marker- und
Rückbindungsregeln, der bestehenden RLS-Prädikate, der exakten
Trigger-Funktion sowie der Eigentümer-/ACL-/Rollenbindung. Eine später
veränderte Definition wird nicht erneut als Sollzustand gespeichert.
Migrator, Bootstrap und vollständige Sicherung prüfen diesen Vertrag
als bestehenden NOLOGIN Documents-Eigentümer; der Runtime wird **kein**
EXECUTE erteilt. Der zusätzliche Runtime-Readiness-Entscheid bleibt
offen, bevor diese Grundlage aktiv integriert werden darf.

Die vorbereitete echte EF-Prüfquelle verwendet je zwei ausdrücklich
isolierte, synthetische Datenbanken der vorhandenen Host-Smoke-Umgebung,
mit überprüftem Namen, Kommentar, Loopback und bestehender eingeschränkter
Migrator-Rolle. Geplant sind genau sechs alte Migrationen mit einem
gewöhnlichen DMS-Datensatz, Ablehnung einer absichtlich veränderten alten
Policy, unveränderte Altzeilen beim Upgrade, leere Rückmigration und
Wiederanwendung, ein frischer Stand mit sieben Migrationen und wiederholte
Migration. Unter dem vorhandenen Eigentümer werden im frischen Stand
einzelne Katalog-/ACL-Abweichungen in zurückgerollten Transaktionen
eingelegt. Der befüllte Stand enthält ausschließlich synthetische private
Originale; dessen Rückmigration muss wegen bestehender Historie
scheitern und alle Zeilen/Hashes, Policies und Migrationseinträge exakt
erhalten. Keine produktive Rückmigration.

Die vollständige Sicherung verlangt beide privaten Ledgers und prüft
unter dem vorhandenen Eigentümer ihren Katalogvertrag. Original- und
Quarantäne-Hashes werden nicht über eine neue Runtime-Funktion
offengelegt. Bereits freigegebene private Versionen verlangen exakte
Objektbytes und geleerte Quarantäne; ausstehende oder unverfügbare
Originale verlangen exakte Quarantänebytes. Ein bereits geschriebenes,
noch nicht verknüpftes privates Objekt kann existieren und muss dann
exakt zum reservierten Original passen. Ein noch nicht geschriebener
Objektpfad ist bei ausstehenden Originalen legitim. Bei abgelehnter
Quarantäne kann der bereits bestehende, tatsächlich gespeicherte
Cleared-Zustand oder der exakt erhaltene Originalinhalt belegt werden;
es wird nichts wiederhergestellt, erfunden, veröffentlicht oder
gelöscht. Der bestehende vollständige Restore prüft alle Tabellen-Hashes
und alle tatsächlich erhaltenen Objekte erneut. Eine zusätzliche
isolierte full-backup/drill-Quelle soll nach den bisherigen portablen
Testfällen echte synthetische private Ready-/Pending-/Unavailable-/
Rejected-/Unlinked-Originale, noch nicht geschriebene und bereits
vorab geschriebene Objekte sowie manipulierte Quarantäne-/Objektbytes
prüfen. Die tatsächlich vorhandenen privaten Bytes bleiben vollständig
erhalten.

**Sperre vor aktiver Integration:** Der bisherige portable Mandantenexport
ist absichtlich noch unverändert und genügt dem privaten Marker-Vertrag
nicht. Er muss zuerst die exakte Herkunftsmarkierung beachten, alle
privaten Wurzeln und Nachfahren aus Dokumenten-, Versions-, Index-,
Wiedervorlage-, OCR- und Objektmanifest-Export ausschließen und bei
Import/Stage fremde, private oder verwaiste Marker/Metadaten/Objekte
ablehnen. Die bestehende Entscheidung zum versionierten Exportformat
bleibt zu beachten. Aus dem befüllten privaten Sicherungssatz wird in
diesem Quellstand **kein** portabler Export getestet oder aktiviert.
Die private Ready-Readback-Vorbereitung bleibt ohne Runtime-Adapter,
Link-Erstellung oder Office-Freigabe. Kein aktiver PR oder CI bis diese
Gates entschieden und vollständig geprüft sind.
