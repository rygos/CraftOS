# P02-05 · Geschütztes Baugruppen-Nummernjournal

## Einbindung und Prüfstand in [PR #413](https://github.com/rygos/CraftOS/pull/413)

Der Host registriert `IAssemblyNumberSeries` und die Routen für Lesen, Vorschau und
Speichern. Die Datenbankprüfung umfasst `catalog.assembly_number_ledger_ok()`.
Der reguläre Host-Test bindet Migration, Vergabe, Konfiguration, Rückmigration,
Browser und Wiederherstellung ein.

Im [Lauf 51647603858 für `2560ebb5`](https://github.com/rygos/CraftOS/actions/runs/51647603858/job/159645678586)
bestanden die PostgreSQL-, Chromium- und Restore-Prüfungen. Nach der Wiederherstellung
stimmten die vier gefüllten Journaltabellen einschließlich der privaten Quittungen
überein. Der [Mandantenexport](../operations/RECOVERY.md) bleibt davon getrennt.
Der Lauf scheiterte anschließend bei der Sicherheitsprüfung.

Anschließend bestanden für den [PR-Stand `78bccb14`](https://github.com/rygos/CraftOS/actions/runs/52435776787)
und den [integrierten Stand `22fe7126`](https://github.com/rygos/CraftOS/actions/runs/52441636334)
jeweils alle vier Jobs `source`, `backend`, `web` und `flutter`.
Diese Läufe belegen weder eine Produktivfreigabe noch das vollständige Vollbackup-Format 2.
Für die drei weiteren [Katalognummernkreise](../project/NUMBER-SERIES-INVENTORY.md#katalogstand-zu-368)
steht die gemeinsame Prüfung noch aus.

## Historischer Zwischenstand der isolierten Quellstufe

Die folgenden Abschnitte dokumentieren den [Stand `5aab9051`](https://github.com/rygos/CraftOS/blob/5aab905128b53cdc97721b817c0dab8086115e68/docs/testing/P02-05-ASSEMBLY-NUMBER-LEDGER.md).
Aussagen über fehlende Einbindung und ausstehende Tests beziehen sich auf diese frühere Stufe.

[Auftrag #368](https://github.com/rygos/CraftOS/issues/368), aufbauend auf der Fachprobe #393.
**Nicht zur Anwendung freigegeben.** Die gepaarte modul-lokale Quellstufe enthält den geschützten Create-Pfad,
aber ist noch nicht mit Host-/Recovery-Inventar, tatsächlicher Migration oder
Testumgebung integriert. Die Migration darf nicht allein auf einen älteren
Host angewendet werden: dessen Create-Pfad setzt die notwendige Kopf-
Markierung nicht. Die fachliche Konfigurationsberechtigung folgt dem bestehenden Modell der
Mandantenerstellung: nur der aktuelle Creator/Eigentümer. Dessen bestehenden
effektiven Katalogrechte sind inhärent, ihm können über die normale
Mitglieder-/Rechteverwaltung ausdrücklich keine getrennten Mitgliedsrechte
zugeteilt werden. Keine zusätzliche Rolle, registrierte API-Route oder geänderte
Standardrechte, keine Tests ausgeführt.

### Unveränderliche Geschäftsobjekte und technische Quittierung

- Mandant ist der bestehende gemeinsame Nummernraum von Service, Kit und Paket.
  Alte Köpfe bleiben ohne neue Marker und weiterhin durch ihre unveränderliche
  Nummer reserviert. Kein Backfill erfundener Vergaben. Jeder neue Kopf, auch
  manuell ohne Konfiguration, braucht seine neue unveränderliche Vergabe.
- Exakte beidseitige Fremdschlüssel binden Kopf-ID, Marker, Nummer, Kind und
  ursprünglichen Akteur an die Vergabe. Die Erstversion ist exakt auf
  Mandant, Version-ID, Kopf, Revision 1 und Akteur gebunden. Ein historischer
  unmarkierter Kopf lässt sich nicht nachträglich als neue Vergabe ausweisen.
- Einstellungseditionen und Vergaben sind ausschließlich append-only. Ein
  eigener privater Anforderungsbeleg bindet Mandant, Akteur, Mitgliedschaft,
  Request-ID, 32-Byte-Eingabedigest, Vergabe und ursprünglichen Kopf/Edition.
  Auto benötigt zwingend diesen Beleg. Manueller Altclient ohne Request-ID
  darf weiter manuell anlegen. Bei angegebener ID ist der Beleg ebenfalls
  zwingend. Keine Freigabe durch bloß vorhandene Kopfnummer.
- Ein Auto-Sequenzwert ist mandantenweit auch über Einstellungsrevisionen hinweg
  eindeutig; manuelle Werte bleiben durch exakte Nummerneindeutigkeit
  geschützt. Keine Überschreibung, Wiederbelegung, Ersatz eines Lieferanten-
  oder Herstellercodes. Die bestehende Fachprobe und die SQL-Funktionen
  müssen dieselbe katalogeigene kanonische Formatierung verwenden.

### Atomarer Floor unter RepeatableRead

Jede neue Vergabe einschließlich nicht passender manueller Nummer und jede
neue Einstellungsedition enthält die exakte erwartete alte Floor-/Fence-
Revision und den neuen Wert. Das AFTER INSERT der unveränderlichen Zeile
prüft den vorhandenen Floor mit `FOR UPDATE`, oder führt den eindeutigen
Erstinsert aus. Ein getrennter direkter Floor-Schreibvorgang wird vom
BEFORE-Trigger abgewiesen. Der einzige erlaubte verschachtelte Aufruf muss
genau einen neuen, im aktuellen Akteur-/Mitgliedschaftskontext passenden
Quellübergang mit alten und neuen Werten vorweisen. Kein GUC allein erlaubt
eine Floor-Änderung; der vorhandene SQL-Role-/GUC-Kontext bleibt allerdings
ein vertrauenswürdiger Host-Baustein, kein Schutz gegen einen vollständig
kompromittierten Datenbankeigentümer.

- Die SQL-Funktion berechnet die neue manuelle/automatische Floor-Änderung
  aus bestehendem Wert und exakter Vergabe neu; kein beliebiger Sprung.
  Konfiguration prüft das tatsächliche Bestandsmaximum im neuen Muster
  set-basiert an allen vorhandenen Köpfen im Mandanten. Der explizite
  Startwert und das Bestandsmaximum dürfen nur vorwärts führen.
- Der Floor-/Fence-Schreibvorgang erfolgt in derselben Transaktion wie Kopf,
  Erstversion, Teile/Ansätze, Vergabe und Quittierung. Fehlende Quittierung
  oder fehlender Kopf führen am Transaktionsende zur Rücknahme aller
  neuen Daten. Die neue Floor-Revision verhindert auch bei altem
  RepeatableRead-Snapshot eine unbemerkt veraltete Vergabe. Ein wartender
  Aufruf darf mit dem vorhandenen Konfliktstatus scheitern, danach neu
  autorisiert mit identischer Request-ID wiederholen.
- Der künftige App-Adapter muss Mandanten-/Typsperre vor Einstellungs-
  und Bestandsprüfung führen, alte Graph-/Variantenprüfung beibehalten,
  niemals die bisherige Isolation stillschweigend ändern. Replay zuerst
  nach aktueller exakter Subtypberechtigung und Belegabgleich, noch vor
  Vergabe neuer Nummern; unverändert ursprüngliche Edition, nicht neueste.

### Isolierung und Wiederanlauf

Vier neue Tabellen haben FORCE RLS und eigene enge Operationen im vorhandenen
Runtime-SQL-Rollenmodell (keine neue Rolle, kein Sicherheitsdefiner). Die
Konfiguration verlangt den bestehenden Mandanten-Creator (dessen aktuelle
effektive Katalogrechte aus dem Owner-Modell folgen), bleibt im bisherigen
`assembly_scope=read`. Mitglieder mit beiden Bearbeitungsrechten erhalten
hierdurch kein Konfigurationsrecht. Create
verwendet unverändert den jeweiligen `compose`-/`measure`-Subtyp.
Nur Floor-Werte und Fence/Edition-Referenz sind technisch änderbar, und nur
aus dem exakt gebundenen Triggerübergang. Quittierungen bleiben auf eigenen
Akteur, Mitgliedschaft und zugelassenen Subtyp begrenzt. Keine generische
Quittierungs-/Digestanzeige. Die metadatenbasierte Readiness pinnt
Rollen-/Grants, RLS-Ausdrücke, Constraints, Spalten, Indizes und Invoker-
Trigger/Funktionsdefinitionen; tatsächlicher Dump/Restore und
Driftprüfungen müssen den Fingerprint bestätigen.

Der vollständige Wiederanlauf muss alle vier Tabellen und genaue Marker
enthalten. Selektive Mandantenpakete sind nur geschützte Inspektion:
Geschäftsnummern und gebundene Vergaben/Editionen/Floor müssen geschlossen
bleiben; private Request-Digests werden nicht zum selektiven Importmaterial.
Keine Markerentfernung, kein stilles Anlegen neuer Zähler in fremden
Mandanten. Diese gemeinsam zu prüfende Recovery-Integration ist noch offen.

Down ist ausschließlich für nachweislich leere neue technische Tabellen
und unveränderte unmarkierte Köpfe vorgesehen: exklusiv gesperrte Tabellen,
temporäre nur für den NOLOGIN-Migrationseigentümer gültige Lesepolitik
gegen FORCE-RLS-Unsichtbarkeit, sonst Abbruch vor jeder Entfernung. Keine
Löschung vorhandener Daten und keine destruktive Rückmigration belegter
Historie. Normale Altbestandsköpfe bleiben unverändert.

### Offene echte Prüfungen vor jeder Produktintegration

Das isolierte `assembly_number_ledger_smoke.py` beschreibt reproduzierbare
synthetische Schritte: Altbestand vor Migration, unverändert danach,
SQL-/C#-Grammatikparität, exaktes Bestandsmaximum, direkter Floor-/Marker-
Missbrauch, fehlender Beleg, atomare Vergabe/Erstversion, spätere Revision
ohne neue Nummer, fremde Mitgliedschaft/Mandant und SQL-Policy-Drift.
Noch nicht ausgeführt oder mit dem normalen Host-Smoke registriert.

Zusätzlich erforderlich: echte parallele RR-Transaktionen mit gehaltenem
altem Snapshot (erste Floor-Anlage, bestehende Floor-Zeile, gleichzeitig
Create/config, manuell nicht passendes Format), Nachweis konfliktbedingter
vollständiger Rollbacks und anschließender Wiederholung; fehlerhafte
Erstversions-/Claim-/Receipt-Kombinationen und Subtyp-/Rollenrechte, Down
bei leerem und belegtem Zustand, tatsächliche Migration alt→neu→idempotent
und frische Installation, echte logische Sicherung/Wiederherstellung
inklusive Fingerprint und unveränderlicher Daten. Erst danach
Writer-/HTTP-/Browser-Integration und vollständige reguläre CI.


### Gepaarter Create-Quellpfad und Quittierungsregeln

Der vorhandene Create-Weg verwendet nach der unveränderten exakten
Subtypberechtigung die Mandanten-/Nummernkreissperre sowie ein kanonisches,
begrenztes Eingabemodell. `Number` bleibt ohne Konfiguration manuell
erforderlich; optionale `RequestId` und `NumberSeriesRevision` sind
abwärtskompatibel. Automatisch nur bei explizit fehlender Nummer,
nichtleerer Request-ID und aktueller Einstellungsrevision. Der neue
Kopf-Marker bleibt außerhalb des alten EF-Snapshots; der exakt markierte
Kopf wird vor der vorhandenen Erstversions-/Graphveröffentlichung
eingefügt. Keine Änderung des Revise-Pfades (außer intern optionalem
Datumsparameter, nur für ersten Create benutzt). Kopf und Erstversion
verwenden dieselbe vom Datenbankserver bestimmte Zeit. Nur der
verschachtelte Ledger-Trigger schreibt den Floor.

Der interne SHA-256-Beleg codiert in einer benannten Version die tatsächlich
normalisierten Eingabewerte (explizite Optional-Felder, geordnete Teile/
Ansätze, exakte IDs) inklusive Mandant, Akteur, Mitgliedschaft, Request-ID
und erwarteter Einstellungsrevision. Er ist kein Berechtigungsnachweis.
Der Vergleich findet nach erneuter aktueller Subtypberechtigung, vor
Einstellungs-/Nummernvergabe statt. Zusätzlich wird die nachweislich
gebundene Erstversion samt unveränderlichen Positions-/Mengen-/Inhalts-
feldern geprüft. Aktuelle Präsentationsnamen und Retired-Flags sind nicht
Teil eines unveränderlichen Request-Pins; eine inzwischen zurückgezogene
Materialvariante macht die historische Ausgabe nicht zu einer neuen
Veröffentlichung. Ein abweichender Scope oder Inhalt erhält keinen
historischen Beleg und erzeugt keine zweite Vergabe. Die Originalversion
kann nach Einstellungswechsel und späterer Revision weiterhin zurückgegeben
werden, wenn die ursprüngliche Identität und aktuelle Subtypberechtigung
bestehen. Kein Erfolg ohne vollständig committete Transaktion.

Neue isolierte Quellenprüfungen: `AssemblyCreationIntentTests` für
kanonische Scope-/Version-/Request-/Positionsidentität und Originalinhalt;
`assembly_number_writer_smoke.py` für tatsächliche bestehende HTTP-
Create-/Revise-Routen einschließlich manueller Altclient, Originalbeleg,
falscher Inhalt, synthetisch direkt eingerichteter Auto-Modus, Subtyp-
Berechtigungen, fehlgeschlagener Graph, konkurrierende und frische
Wiederholungen. Die synthetische direkte SQL-Konfiguration ist keine
Produktfreigabe. Die erweiterte Ledger-Fixture verlangt zwei wirklich
getrennte Runtime-PostgreSQL-Verbindungen mit altem RepeatableRead-Snapshot,
konkurrierendem neuen Einstellungsübergang und exakt erwarteter Rücknahme
(erste Floor-Zeile und vorhandener Floor), sowie Readback einer **wirklich**
neu wiederhergestellten Testdatenbank. Keine dieser Prüfungen ist in dieser
Quellstufe bereits ausgeführt.


### Creator-Konfiguration und unverbindliche Vorschau

Die separate Modul-Schnittstelle für den späteren zentralen Nummernkreis
`IAssemblyNumberSeries` und der isolierte `AssemblyNumberEndpoints`-Mapper
besitzen in dieser Quellstufe noch keine Host-Registrierung. Nummernkreis-Read zeigt regulären bisherigen Baugruppen-
Lesern nur Modus, Revision und fehlendes Konfigurationsrecht; Muster,
Padding, tatsächlicher Floor und Beispiel sind nur für den Creator nötig.
Unkonfiguriert bleibt manuell, die gezeigten Muster-Defaults sind keine
gespeicherten Einstellungen und keine Nummernreservierung.

Preview und Configure prüfen den tatsächlichen Creator unabhängig vom
Vorschautoken in der vorhandenen gesperrten Mandantenbindung. Selbst ein
Mitglied mit beiden bisherigen Subtyp-Bearbeitungsrechten erhält keine
Konfigurationsbefugnis. Keine delegierte Konfiguration und keine Änderung
der grundlegenden Rechteverwaltung; ein späterer Wunsch nach Delegation
erfordert eine neue Entscheidung. Die bestehenden Subtyprechte zum Anlegen
oder Ändern der eigentlichen Baugruppen bleiben unverändert.

Der serverseitige historische Maximalwert für das vorgeschlagene Muster
wird unter der Mandanten-/Typsperre set-basiert ermittelt, mit einem lokalen
15-s-SQL-Timeout, ohne die Köpfe in den Host zu laden. Das versionierte
Vorschautoken bindet Mandant, Konto, Mitgliedschaft, beobachtete
Einstellungsrevision/Fence/Floor, exaktes Bestandsmaximum und vorgeschlagene
kanonische Einstellungen. Es ist nur ein Gleichheitsabgleich, keine
Berechtigung und keine Nummernreservierung. Unverwandte manuelle Vergabe
kann die Fence-Revision ändern, obwohl der Floor gleich bleibt: alte
Vorschau führt dann zum Konflikt, nicht zu still verschobener Konfiguration.
Auch ein vor der Typsperre entstandener alter RepeatableRead-Snapshot
unterliegt weiter dem geschützten Ledger-Schreibkonflikt. Der Creator
bestätigt eine frische exakte Vorschau plus Pflicht-Begründung. Der
Config-Writer legt nur die unveränderliche Einstellungsedition ab; der
geprüfte Datenbanktrigger aktualisiert den Floor. Erschöpfte Automatik
wird nicht aktiviert, alter Floor wird bei Wechsel nie zurückgesetzt.

`AssemblyNumberConfigurationTests` und die noch nicht eingebundene
`assembly_number_configuration_smoke.py` prüfen gezielten Creator-Scope
gegen Mitglied mit beiden alten Rechten, fremden Mandanten, minimale
Statusdaten, unverbindliche Vorschau, Tokenbindung und stale Fence,
abweichende Einstellungen, Pflicht-Begründung, echten Create nach
Moduswechsel und monotone Historie. Die isolierte Routendefinition (`/catalog/number-series/assembly` und
`/preview`) nutzt die bestehende AccountAccess-Middleware, strikte UTF-8-
JSON-Felder und eine tatsächliche 16-KiB-Lesegrenze auch bei chunked Bodies.
Die neuen Roh-HTTP-Prüffälle erwarten 401 ohne Sitzung, 415 bei falschem
Medientyp/Charset, 400 bei doppelten/fremden/fehlenden Feldern und 413 bei
zu großem deklarierter/chunked Body. Host-Registrierung sowie die vollständige
Host-/Recovery- und Browserabnahme sind noch separat zu integrieren.
