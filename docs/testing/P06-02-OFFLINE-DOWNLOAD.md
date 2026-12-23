# P06-02 / P06-05 / P06-12 — Offline-Auftragsdownload, Teilnachweis

[Issue #349](https://github.com/rygos/CraftOS/issues/349) ·
[Abnahme A/B #267](https://github.com/rygos/CraftOS/issues/267#issuecomment-7994163965)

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
