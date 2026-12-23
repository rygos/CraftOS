# P02-05 · Geschütztes Baugruppen-Nummernjournal (isolierte Quellstufe)

[Auftrag #368](https://github.com/rygos/CraftOS/issues/368), aufbauend auf der Fachprobe #393.
**Nicht zur Anwendung freigegeben.** Diese isolierte SQL-Quellstufe muss
gemeinsam mit dem geänderten Create-Pfad, Postgres-/Host-Integration,
Wiederanlauf und unabhängiger Prüfung integriert werden. Der bisherige
Create-Pfad setzt noch keine neue Kopf-Markierung und wäre nach vorzeitiger
Ausführung absichtlich nicht mehr schreibfähig. Keine Tests ausgeführt; keine
neue Laufzeitfunktion, API, Benutzerrolle oder geänderte Standardrechte.

## Unveränderliche Geschäftsobjekte und technische Quittierung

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

## Atomarer Floor unter RepeatableRead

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

## Isolierung und Wiederanlauf

Vier neue Tabellen haben FORCE RLS und eigene enge Operationen im vorhandenen
Runtime-SQL-Rollenmodell (keine neue Rolle, kein Sicherheitsdefiner). Die
künftige Konfiguration verlangt Eigentümer **und** beide gezielten
Bearbeitungsrechte, bleibt im bisherigen `assembly_scope=read`. Create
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

## Offene echte Prüfungen vor jeder Produktintegration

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
