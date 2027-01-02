# P06-02 / P06-05 / P06-12 — Offline-Auftragsdownload, Teilnachweis

[Issue #349](https://github.com/rygos/CraftOS/issues/349) ·
[Abnahme A/B #267](https://github.com/rygos/CraftOS/issues/267#issuecomment-7994163965) ·
[Büro-Publikation und persönliche Zuständigkeit](P06-02-BUERO-PUBLIKATION.md)

Dieser Teilnachweis liefert den internen, rein lesenden Dart-Kern
`apps/mobile/lib/offline/order_package.dart`. Er ist **kein produktiver
Download, kein verschlüsselter Speicher und keine Freigabe zur Unterschrift,
zum Pflichtabschluss oder zum Abgleich**. Die Online-Auftragsauswahl und
Checklistenbasis bleiben unverändert. Kein API-, Rollen-, Datenbank- oder
Profilzugriffswechsel. Kein zusätzlicher Host-Bestandteil für das Testlabor.

## Unveränderliche Generation

- Exakt gleicher vertrauenswürdiger HTTPS-Ursprung, Mandant, Gesellschaft,
  Person, Mitgliedschaft, Geräteprofil, Niederlassung, aktive Mitarbeiter-ID
  und Mitarbeitendenrevision. Termin, Zuteilung, optionales Team, explizite
  Auftragszuordnung, Kunde, Projekt, Aufgabe, Paket, Auftrag, Standort und
  zugehörige Revisionen werden vollständig gebunden; keine Ableitung aus
  einem Kalendertitel oder einer aktuellen Auftragsnummer.
- Eindeutige unveränderliche Downloadgeneration und damalige Freigaberevision;
  konkrete Checklisten-ID/-Revision sowie Vorlagen-ID/-Revision. Für
  Auftragsdetails, Checklistendefinition und **jede** erforderliche Unterlage
  werden unveränderliche Länge und SHA-256 angegeben. Jede Unterlage hat
  Dokument-ID, Dateiversions-ID und Versionsnummer. IDs sind kanonische,
  nichtleere UUIDs, Revisionen sind positive, exakt darstellbare Ganzzahlen.
  Dokument- und Versions-IDs dürfen nicht mehrfach vorkommen.
- Die Prüfsumme über eine fest strukturierte JSON-Liste bindet alle Werte,
  einschließlich der nach Dokument-ID kanonisch sortierten Pflichtunterlagen.
  Sie ist ein Identitätswert, **keine** Signatur oder Autorisierung. Der
  spätere vertrauenswürdige Adapter muss dieses Manifest aus der aktuell
  ausdrücklich erlaubten Zuordnung und der vollständigen autoritativen
  Checklisten-/Unterlagenfreigabe erstellen, insbesondere der exakten
  `SiteChecklist.Sheets`-Menge. Die Pufferevidenz alleine beweist nicht, dass
  die Fachliste vollständig aus dem Server bezogen oder korrekt geparst wurde.
- Begrenzung dieses ersten Kerns: höchstens 32 Pflichtunterlagen,
  mindestens eine, je 4 MiB (entsprechend bestehender DMS-Grenze), je 256 KiB
  für Auftrags-/Checklistenmetadaten und insgesamt 16 MiB. Das ist keine
  neue Produkt-Speicherkonfiguration; ein späterer Stream-/Speicheradapter
  muss diese Grenzen **vor** Puffern/Schreiben und eigene Profilquoten
  durchsetzen. Der Kern erzeugt keine beliebigen Pfade oder URLs.

## Zustände und Vertrauensgrenze

`inspectOfflinePackage` verlangt aktuelle ausdrückliche Leseberechtigung
für **genau** das Manifest samt Generation, gültigen Geräte-/Bootbezug,
noch nicht erreichten exklusiven Ablauf und keine veraltete
Freigaberevision. Vor jedem Lesen und nach dem begrenzten Rücklesen wird
die aktuelle Autorität und die vertrauenswürdige Zeit erneut geprüft.
Verlorene/wechselnde Autorität, ein anderer Freigabestand oder rückläufige
Zeit sperren die Ansicht. Eine frisch übermittelte höhere Grant-Revision
alleine begründet niemals die Freigabe eines früheren Stands. Die echte
Autorität muss vom zukünftigen geschützten ProfileStore-/DeviceQueue-Gate
unter bestehenden Sperren stammen; dieser reine Kern ist kein neuer
Uhr-/Bootnachweis, kein gespeichertes Zugangstoken und keine Serverberechtigung.

- **Nicht verfügbar (`unavailable`):** fehlende oder entzogene Autorität,
  nicht sicherer Bootbezug, Ablauf, fremder oder nicht belegter Stand. Es
  findet kein Rücklesen statt, wenn die erste Prüfung scheitert. Ein Entzug
  während der Prüfung verwirft auch ein positives Ergebnis.
- **Download unvollständig (`incomplete`):** kein exakter atomar dauerhaft
  festgeschriebener Commit derselben Generation oder kein vollständiges
  Rücklesen aller und ausschließlich der erwarteten Objekte mit den
  richtigen Längen, Digests und Generationsbindungen. Auch ein
  widersprüchlicher Commit, fremde/zusätzliche/doppelte Objekte, fehlende
  Pflichtunterlage oder beschädigte Bytes sind nicht bereit. Kein anderer
  Stand wird automatisch gewählt.
- **Vollständig (`complete`):** vertrauenswürdiger eigener dauerhafter
  Commit plus überprüfte exakte Rückleseevidenz sämtlicher erwarteter
  Objekte und aktuelle Leseberechtigung auch nach Prüfung. Nur diese
  Generation und Prüfsumme werden benannt. Der Status selbst enthält keine
  Inhalte und begründet keine Abschluss-/Signatur-/Schreibberechtigung.
  Eine ausdrücklich erlaubte ältere vollständige Generation muss separat
  mit ihrer eigenen aktuellen exakten Autorität und eigenem Commit geprüft
  und als genau dieser ältere Stand angezeigt werden; niemals als neuer
  unvollständiger Stand oder generelle Fallback-Freigabe.

Der Adapter hat spätere echte verschlüsselte atomare Persistenz, Commit-
Marker, Rücklesen und Auslieferung exakt derselben geprüften Bytes unter
sicherer Profile-/Auftragssperre zu implementieren; keine wiederverwendbare
ungebundene Datei oder unverschlüsselte Produktablage. Bei unvollständigem
Stand oder Entzug werden keinerlei Entwürfe oder ungesendete Queue-Einträge
verworfen. Die 72-Stunden-Regel, Boot-Kontinuität und vollständige
Online-Wiederanmeldung bleiben unverändert.

## Tagespakete und Nachlieferung

Zum [Drei-Tage-Fall P06-02/05/17](../project/P06-MEILENSTEIN.md#mehrtägiger-einsatz-mit-tagesbuchungen)
gilt die Entscheidung vom 01.01.2027 für mehrere vorab zugewiesene Tagesbuchungen.
Die folgenden Prüffälle beschreiben den Entwurf für [#267](https://github.com/rygos/CraftOS/issues/267).

- **Tage unterscheiden.** Der [Online-Vertrag](../api/MOBILE-AUFTRAEGE-V1.md)
  führt mehrere Einsätze zum selben Auftrag getrennt. Für den Prüffall
  gehören Projekt, Aufgabe, Arbeitspaket, Auftrag und Baustelle zusammen.
  Jeweils Termin, Person, Niederlassung, Besetzung, Zuordnung und Revisionen
  einzeln prüfen. Weder die Nummer `A-01` noch die Listenreihenfolge belegt
  den Buchungstag. Die [heutige Detailansicht](../../apps/mobile/lib/orders/assigned_orders_page.dart#L301-L305)
  zeigt keine Besuchszeit. Die eindeutige mobile Tagesauswahl ist offen.
- **Paket je Termin.** Die persönliche Zuordnung allein veröffentlicht keine
  [Unterlagen](P06-02-BUERO-PUBLIKATION.md). Jede Generation braucht einen
  eigenen vollständigen Rücklesenachweis und [lesbare Metadaten](P06-02-METADATEN-V1.md).
  Fehlt beim zweiten Download eine Pflichtdatei, kann kein anderer Tag sie
  ersetzen. Der [isolierte Speicher](../../apps/mobile/lib/offline/order_package_storage.dart#L406-L421)
  fasst je persönlicher Profildatenbank höchstens drei Generationen mit
  je maximal 16 MiB Paketinhalt und insgesamt höchstens 48 MiB. Eine vierte
  Generation wird abgewiesen. Ob drei Tagespakete auf dem Gerät tatsächlich
  gleichzeitig verfügbar sind, bleibt gesondert nachzuweisen.
- **Unterbrechung und Ende.** Die früheste Grenze aus Gerätefreigabe,
  Terminende und Paketfrist gilt [exklusiv](../../src/Modules/FieldService/Application/OfflineOrderPacket.cs#L108).
  Endet die Paketfrist um 14:00, ist das Paket schon ab 14:00 gesperrt.
  Liegen beide anderen Grenzen später, sperrt das Terminende um 16:00
  genau dieses Tagespaket. Eine Pause startet keine Frist neu. Eine Lücke zwischen Terminen
  erzeugt weder Arbeit noch automatisch Pause. Der [Auftragsindex](../../src/Modules/Scheduling/Infrastructure/MobileOrderIndex.cs#L54-L61)
  kann künftige Buchungen schon anzeigen. Daraus folgt keine Erlaubnis,
  vorab Arbeit für den Folgetag zu buchen.
- **Nachlieferung.** Die [Warteschlange](P06-05-OFFLINE-QUEUE.md) bewahrt
  offene Originale mit ihrer Vorgangs-ID. Abgelaufene Termine sind im
  aktuellen Auftragsindex nicht mehr sichtbar. Erneute Anmeldung macht sie
  nicht wieder aktuell. Vor Anwendung und Wiederholung sind die persönliche
  Berechtigung und der genaue ursprüngliche Zuordnungsstand erneut zu prüfen.
  Bei fehlendem Nachweis, Änderung oder Entzug bleibt der Vorgang geschützt
  zur Klärung offen. Kein Umschreiben auf den Folgetermin, kein Löschen und
  keine Erfolgsmeldung. Der heutige Online-Leseweg quittiert keine Arbeit.

**Reguläres Terminende und Entzug getrennt prüfen.** Ein planmäßig
beendeter Termin ist kein Widerruf. Der [Abgleich eigener Anwesenheit](P06-05-MOBILE-ABGLEICH-KERN.md#eng-begrenzte-serverseitige-anwendung)
prüft unter engen Voraussetzungen eine frühere Erfassung nach gewöhnlichem
Ablauf der Gerätefreigabe. Daraus folgt keine Erlaubnis, nach Terminende
auftragsbezogene Arbeit abzugeben. Auch eine neue Gerätefreigabe erteilt
diese Erlaubnis nicht. Bis zur gesonderten Entscheidung und zum tatsächlichen
Nachweis bleibt die Abgabe offen.

**Offene Fachfragen.** Darf das Büro innerhalb des ursprünglichen,
unveränderten Einsatzfensters erfasste Arbeit nach regulärem Terminende
entgegennehmen und unter welchen Voraussetzungen? Wie werden
Tagesbelege mit unterschiedlichen Zuordnungen einem gemeinsamen Abschluss
zugeordnet, insbesondere wenn ein Tag noch ungeklärt ist? Wer klärt einen
bei Terminende noch offenen Zeitabschnitt? Der Entwurf nimmt keine Antwort vorweg.

Gesamtspeicherbedarf auf dem Gerät, Aufbewahrung, Tagesauswahl, Nachlieferung und
Abschlussbindung brauchen einen gesondert geprüften technischen Entwurf.
Neue Zuordnungsregeln, Rechte, API-, Schema- oder Zugriffsänderungen und
operative Nutzung erfordern eine eigene Freigabe. Diese Entscheidung
ändert keinen bestehenden Vertrag und belegt keine Geräteabnahme.

## Prüfnachweis und offene Abnahme

`flutter test --no-pub test/order_package_test.dart` prüft sieben gezielte
Fälle: vollständige deterministische Generation; tatsächlich geschriebene,
synchronisierte und wieder geöffnete **synthetische** temporäre Dateien beim
Abbruch vor einer Pflichtunterlage, erneutes Lesen, fehlende/zerstörte
Unterlage trotz Commit; ausdrücklich erlaubte ältere Generation;
Profil-/Zuordnungs-/Boot-/Ablauf-Fehler ohne Datenlesen; Entzug, Wechsel
oder Ablauf während des Rücklesens; gemischte Generationen, Duplikate,
Manipulation und Ressourcen-/Revisionsgrenzen. Die Commit-Evidenz im
Test ist typisiert synthetisch und **kein tatsächlicher dauerhafter
Transaktionsbeleg**. Keine tatsächliche verschlüsselte Speicherung oder
App-Prozess-Wiederöffnung behauptet. Keine realen Auftrags-/Personendaten.

Noch offen: autorisierte serverseitige Manifest-/Download- und
Dokumentfreigabe, atomare verschlüsselte Persistenz derselben Generation,
Clocks/Witness und Secure-Gate über die tatsächliche Leseoperation,
App-Startseiten-A/B im realen Prozess, klare Anzeige des Downloadzustands,
keine Pflichtabschluss-/Signaturberechtigung bei fehlenden Unterlagen,
reale Netzwerkunterbrechung, Geräte-/Backup-/Recovery-Abnahme und
vollständiger P06-17-Drei-Tages-Test. Bestehende eigene Aufträge,
Zeitzustellung und Medienspool werden nicht verändert.

Konkreter lokaler Prüflauf auf `5e26f7a8` als Ausgangspunkt, Flutter
3.50.3 / Dart 3.14.3: Analyzer ohne Befund; sieben gezielte Tests,
112 bestandene Tests in der gesamten Flutter-Suite, zwei bestehende
Opt-in-Tests nicht aktiviert. Projektbaseline und 160 Projektprüfungen
mit Ruby/Psych bestanden. Exakte vier reguläre CI-Jobs und unabhängige
Integration-Prüfung bleiben ausstehend.


## Serverseitige reine Zusammenstellung – zweites Teilstück (#349)

Das vorhandene `IMobileOrderCapture.WithExactOwnAssignment` liefert intern
unter den echten Zuordnungs-/Projekt-/Personal-Sperren die vollständige
serverseitige Zuordnungsbasis, nicht die Geräte- oder Unterlagenberechtigung.
`FieldService/Application/OfflineOrderPacket.cs` fügt eine **reine**
Zusammenstellung derselben Manifestidentität hinzu; weder Host-Registrierung
noch API, neue Modulreferenz, Freigabe, Datenbank oder Veröffentlichung.
Die spätere autorisierte Adaptergrenze muss den exakten Capture-Wert
und tatsächlich autorisierte Geräte-/Datei-/Checklistenbelege in seine
neutralen Eingangswerte übersetzen. Boolesche Testevidenz ist kein
Anmelde- oder Berechtigungsnachweis. Ein Client darf diese Werte nicht
als vertrauenswürdige Quelle liefern.

Die vollständige `SiteChecklist.Sheets`-Menge und exakte
`ChecklistVersion.WorkContext` müssen zur erfassten Zuordnung passen.
Fehlende, zusätzliche, doppelte, fremde, nicht freigegebene oder nicht
lesbare Unterlagen werden abgewiesen. Vor dem Hashen werden Anzahl,
Version und Byte-Grenzen geprüft; die bestehende
`SiteChecklist.ReadSheet`-Prüfung verifiziert einmal die vollständige
exakte Unterlagenmenge mit den tatsächlichen SHA-256-Werten. Kein
„latest“, kein Titel-/Auftragsnummern-Rückschluss auf Berechtigungen.
`MayComplete` ist absichtlich unbenutzt, kein Abschluss oder
Signaturrecht entsteht.

Die Auftragsmetadaten enthalten nur die bereits ausgewählte Auftragsnummer
und ihre exakten Detailkennungen/Revisionen. Die Listendefinition enthält
die unveränderliche Listen-/Vorlagenfassung, Felder in Listenreihenfolge und
sortierte exakte Pflichtunterlagenreferenzen. Beide Metadaten sind interne
versionierte UTF-8-JSON-Arrays; ihre konkreten Bytefolgen und SHA-256
werden in die bestehende Dart-Manifestidentität v1 eingebunden.
Die Dokumente werden ordinal nach kanonischer UUID sortiert, die
unveränderlichen Bytes werden nicht als Pfad/URL interpretiert. Ein
gemeinsamer synthetischer .NET-/Dart-Golden-Vektor mit/ohne Team prüft
dieselben tatsächlichen Metadatenbytes und denselben Manifest-SHA.
Keine zusätzliche Kundendatei, Adresse, beliebige Dokumentliste oder
Rolle wird offengelegt. Im reinen Kern wird keine Produktdatei gelesen.

Vor der Zusammenstellung muss die tatsächliche vertrauenswürdige
Beobachtung mindestens so alt wie der aktuelle UTC-Prüfzeitpunkt sein.
Genau wie bei der vorhandenen Auftragsauswahl darf eine zukünftige,
bereits zugewiesene Buchung vor Beginn vorbereitet werden; das
Buchungsende darf nicht erreicht sein. Der exklusive Ablauf ist das
Minimum aus Buchungsende, dem tatsächlich mitgelieferten aktuellen
persönlichen Gerätefreigabe-Ende und separat ausdrücklich vorgegebener
Paketfrist. Keine neue Frist oder selbst erteilte Autorität. Zeitrücklauf,
fehlender/ungültiger UTC-Bezug, Ablauf oder unbekannter/fremder
Zugriff ergeben keine Zusammenstellung. Die Ablauf-Evidenz bleibt
**außerhalb** des bereits definierten Manifest-Digests und ist niemals
ein gespeicherter Berechtigungsnachweis. Der spätere Adapter muss
aktuelle Autorität/Zeiten nach der begrenzten Rücklesung nochmals
unter den realen Sperren prüfen, bevor er irgendwelche Daten liefert.

Die neuen `OfflineOrderPacketTests` und der ergänzte Dart-Golden-Vektor
decken die exakte Zuordnung und Byteidentität, unterschiedliche Teamwerte,
veränderte oder fehlende Freigaben, UTC-Tick-Grenzen und die
Ressourcengrenzen ab. Diese neuen Tests sind auf diesem Quellstand
**noch nicht ausgeführt**. Die oben dokumentierte tatsächliche frühere
Dart-Prüfung bleibt ein separater historischer Teilnachweis.

Offen bleiben insbesondere die ausdrücklich autorisierte
Checklisten-Publikation, die tatsächlichen Pflichtunterlagen-/
Dateiversions-Leseprüfungen im existierenden DMS-Rechtekontext, eine
gesonderte exakt zweckgebundene Geräte-/Paketfreigabe und sichere
serverseitige Komposition unter Sperren ohne wiedereintretende
Modultransaktionen. Kein allgemeiner DMS-Zugriff, keine implizite
Veröffentlichung/Übernahme und kein Produktivdownload. Verschlüsselte
atomare Persistenz, Prozess-/Offline-/Widerrufsabnahme und alle
P06-17-Fallprüfungen bleiben erforderlich.


## Isolierter SQLCipher-Staging-/Rücklesekern – drittes Teilstück (#349)

`order_package_storage.dart` ist ein **nicht registrierter interner
Speicherkern** für genau das bestehende unveränderliche Manifest v1. Er
öffnet keine Datei, nimmt keinen Schlüssel an, lädt nichts herunter und
liefert keine Nutzdaten, Berechtigung, Signatur oder Quittierung. Es gibt
keinen Aufruf aus der Produkt-App oder aus der bisherigen
`ProfileStore`-/`DeviceQueue`-Implementierung. Die bestehende pure
Manifestidentität bleibt bytegleich; die kanonische JSON-Liste wird
zusätzlich als gebundene Identität im Speicher verglichen.

Der spätere vertrauenswürdige Adapter muss eine bereits unter der realen
Profil- und Zuordnungssperre geöffnete SQLCipher-Schreibtransaktion
(`BEGIN IMMEDIATE`, kein Autocommit) und die tatsächlichen aktuellen
Berechtigungs-, Uhr- und nativen Boot-/Witness-Beobachtungen übergeben.
Die Speichergrenze prüft Cipher-Status, Fremdschlüssel, temporären
Speicher im RAM, DELETE-Journal, eine tatsächlich persistente
Hauptdatenbank (kein leerer Dateiname), keine fremden/temporären Schemas
oder erleichterte SQLite-Prüfungen. Vor und nach Staging/Rücklesen prüft sie
die bestehende exakte Manifestautorität und die tatsächlichen
`grant_state`-/`offline_binding`-Profil-, Ursprungs-, Mitgliedschaft-,
Sitzungs-, Request-, Revisions-, Epoch-, Boot-, Ablauf- und
Witness-Hash-Bindungen inklusive bereits erreichter Ausgabezeit und maximal
720 Stunden Grant-Gesamtdauer. Der Witness-Hash ist SHA-256 der kanonischen
ASCII-Hexdarstellung. Die bereitgestellten Beobachtungswerte sind allein
**kein** nativer Grantnachweis. Die Autocommit-Prüfung belegt nur eine
geöffnete Transaktion, nicht den ursprünglichen BEGIN-Modus. Die sichere Gate-Integration und ihre
abschließende Zeit-/Witness-/Autoritätsprüfung bleiben notwendige
Voraussetzungen; hier wird weder ein Grant verändert noch gespeichert.

- Das Staging verlangt aktuelle Freigaberevision gleich der
  Downloadrevision. Erst werden die erwartete vollständige Objektmenge,
  ihre jeweiligen Größen und SHA-256-Werte begrenzt und defensiv
  kopiert. In einem Savepoint werden exakte Manifestidentität,
  alle und ausschließlich erwarteten Objektbytes und Commit-Marker
  geschrieben, tatsächlich rückgelesen und nochmals geprüft.
  Unveränderliche Tabellen, Fremdschlüssel und Trigger verhindern
  Änderungen, Löschung, REPLACE-Ersetzungen selbst ohne rekursive SQLite-Trigger
  und nachträgliche Objektzugaben. Ein vorhandener
  identischer Stand wird nur gelesen und bytegenau bestätigt; dieselbe
  Generation mit anderer Identität oder ein beschädigter Stand wird
  nicht überschrieben oder repariert. Bei Entzug oder Fehler bleibt
  der neue Stand zurückgerollt. Der Aufrufer muss bei jedem Fehler
  auch die äußere Transaktion zurückrollen.
- Staging selbst liefert **keinen Vollständigkeitsstatus**. Erst der
  tatsächlich bestätigte äußere Commit und eine neue geschützte
  Verbindung/Transaktion bilden die Basis für die spätere Prüfung.
  Eine Verbindung, die ein Staging begonnen hat, ist für die
  Rückleseprüfung ausgeschlossen, auch nach ihrem Commit. Die neue
  Verbindung prüft strikte Tabellen-/Triggerdefinitionen und
  Fremdschlüssel, genau den erwarteten Marker und die kanonische
  Identität, die tatsächlichen Anzahl-, Größen- und Schlüsselwerte
  vor dem begrenzten BLOB-Rücklesen, die tatsächlichen Objektbytes
  und alle SHA-256-Werte. Nur der bestehende neutrale
  Vollständigkeitsstatus wird ausgegeben. Kein Rückgriff auf den
  neuesten oder einen älteren Stand, keine automatische Freigabe.
- Jedes gespeicherte Manifest belegt einen der drei Plätze. Für die
  Grenze von 48 MiB zählt der Kern die Bytes aller gespeicherten
  Paketobjekte. Auch ältere oder unvollständige Generationen und Pakete
  anderer Termine oder Aufträge zählen mit. Die Grenze gilt nur für den
  Paketinhalt. Der Platzbedarf der Datenbankstruktur kommt hinzu.
  Es gibt keine automatische Löschung, Verdrängung, Ersetzung oder
  Wiederverwendung einer Generation. Ein alter vollständiger Stand
  kann nur mit aktueller ausdrücklicher Autorität für genau seine
  Manifestidentität separat geprüft werden. Unabhängige Entwürfe,
  ungesendete Operationsdaten und bisherige Grant-/Queueschemata
  werden weder gelöscht noch verändert.

`flutter test --no-pub test/order_package_storage_test.dart` enthält
synthetische, echte SQLCipher-Datei-/Transaktionsprüfquellen:
wieder geöffnete verschlüsselte Datei nach äußerem Commit, kein
Vollständigkeitsstatus auf der Staging-Verbindung, unabhängiges
Standard-SQLite unter Linux und falscher Schlüssel, unverschlüsselter
oder durch TEMP-Schema verfälschter Anschluss, nichtpersistente
In-Memory-Verbindung, äußerer Rollback,
unvollständige, fremde, doppelte und manipulierte Objekte, exakte
Wiederholung, Generationskollision, Quoten und fehlender Fallback,
fremde/entzogene/stale Autorität und exakte Bindung (inklusive
zukünftiger Ausgabe, unerlaubt langer Gültigkeit und überlaufender
Ganzzahlspanne), Entzug nach
Staging mit Rollback und Ablauf nach Rücklesen, unveränderliche
Objekte/Marker sowie beschädigte Bytes und Schemaabweichung.
Ein unabhängiger synthetischer ungesendeter Datensatz bleibt erhalten.
Keine realen Personen-/Auftragsdaten, keine echte Schlüsselbereitstellung.

Diese neuen Speicherprüfungen sind **auf diesem Quellstand noch nicht
ausgeführt**. Die tatsächliche reguläre CI und der unabhängige
Quellreview sind vor Integration erforderlich. Die integrierte separate
Server-Komposition aus #401 ist bereits durch ihre exakte
[reguläre CI](https://github.com/rygos/CraftOS/actions/runs/51420484942)
geprüft, nicht durch diese Speicherprüfungen. Offen bleiben die
ausdrücklich autorisierte Publikation/Dateiauswahl, aktuelle
Geräte-/Paketfreigabe, Integration mit tatsächlicher nativer
Zeit-/Witness-Prüfung und Zuordnungssperre, tatsächlicher geschützter
Download/Rücklesen nach Prozessneustart, sichere Nutzdaten-Auslieferung,
App-Anzeige und alle vollständigen Feld-/Offline-/Widerrufsabnahmen.
