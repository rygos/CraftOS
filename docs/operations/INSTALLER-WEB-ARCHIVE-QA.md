# Installer: isolierter Web-Archivleser (Entwicklungsstand, nicht aktiviert)

Der interne `VerifiedWebArchive` verbindet ausschließlich einen bereits privaten,
stabilen .tar.gz-Snapshot mit `StaticWebCandidate`. Er verwendet keinen
Dateipfad, keinen Containerzugriff, keine Datenbank und keinen Request-Kontext.
Er wird **nicht** im Host registriert. Die Produktionsinstallation und neue
Authentifizierungswege sind nicht Bestandteil dieses Bausteins.

## Erwartung und Grenzen

* Der Aufrufer muss die vollständige Revision, exakte Archivlänge und SHA-256 des
  Web-Mitglieds aus dem unabhängig erhaltenen, authentifizierten Kandidatenindex
  derselben Backend-/Web-Revision auswählen. Die Revision im Leser wird formal
  geprüft; das Web-Tar enthält selbst keinen Revisionsbeleg. Der Aufrufer muss
  diese Bindung herstellen. Ein Digest allein ist weder Signatur noch Freigabe.
  Ein vertrauenswürdiger Release-Signaturweg und die endgültige
  Betreiber-/Schlüsselverwaltung fehlen hier.
* Spätere Staging-Implementierung: neu angelegter privater, kontrollierter
  Bereich; fester Archivname, reguläre Datei mit genau einem Link, keine
  fremdschreibbaren Verzeichnisse, keine symbolischen Links oder Austausch
  während der Öffnung. Nur dieselben privat kopierten Bytes werden gehasht
  und verarbeitet. Die Eigentums-/Dateisystemkontrolle ist nicht Aufgabe
  dieses pfadlosen Lesers.
* Das buildseitige Profil nach `tools/web_candidate.py` und dem Web-Zweig von
  `tools/ci_bundle.sh` (Checkpoint 80f8acc1a2aeba04a83e1a15c73ff4ff3240dabe)
  ist GNU USTAR, gzip -n, uid/gid 0, kanonische relative Namen. Der Leser
  beschränkt sich zusätzlich auf genau den gzip-Header des Standard-Linux-
  Builds und das bekannte Vite-Index-Template. Abweichende Formate fallen
  sicher aus; kein allgemeiner HTML-Parser und kein Sanitisierer.
* Grenzen: 128 MiB komprimiert, 256 MiB expandiert einschließlich Header und
  Padding, 64 MiB je Datei, 128 KiB Index, maximal 4096 Tar-Mitglieder und
  maximal 10 KiB Null-Padding nach zwei Nullblöcken. Keine Extraktion,
  keine Links/Spezialdateien, GNU/PAX-Erweiterungen, alternativen Pfade,
  doppelten Namen (auch Schreibweise), zusätzlichen gzip-Streams oder
  zusätzlichen nichtleeren Tar-Daten. Erforderliche Dateien und feste
  MIME-Zuordnung bleiben beim unveränderten Responder.
* Der rohe .NET-DeflateStream bekommt das begrenzte Payload ohne gzip-Header
  und Footer. Die Eingabe liefert jeweils genau ein Byte und wirft bei einem
  nichtleeren Leseversuch hinter dem Payload. Damit darf nur das eigene
  Deflate-Ende erfolgreich sein; jeder Payload-Rest wird abgelehnt. Länge
  und CRC32 im Footer müssen zusätzlich stimmen. Keine globale .NET-
  Einstellung, kein Austausch/nativer Zusatz zur Kompressionsbibliothek.
  Dies stützt sich auf die tatsächliche Leseimplementierung des gepinnten
  Runtimes: [DeflateStream .NET 10.0.16](https://github.com/dotnet/runtime/blob/v10.0.16/src/libraries/System.IO.Compression/src/System/IO/Compression/DeflateZLib/DeflateStream.cs).
  Das Einzelbyteverfahren ist absichtlich einmaliger, begrenzter Aufwand
  beim Laden eines vertrauenswürdigen Kandidaten, nicht ein Request-Pfad.
  Eingabekopie und zweite unveränderliche Datei-Kopie können den
  maximalen Speicheraufwand deutlich erhöhen; die Obergrenzen sind
  **keine** Kapazitäts- oder Laufzeitgarantie.
* Persistente Datenbank, Objektspeicher, TLS- und Identitätsschlüssel sind
  getrennte private Serverzustände. Eine spätere Mount-/Prozessstrategie
  muss diese vom öffentlichen Web-Archiv isolieren. Kein Migrationsgeheimnis
  in den Laufzeit-Host und niemals Zustandsdateien an den Responder geben.

## Offene Prüftore vor Host-Registrierung

1. Tatsächlich gepinnter .NET-Build und neue Unit-Tests; GNU-Ustar/gzip-
   Positivtest mit dem **originalen Vite-Artefakt aus dem geprüften
   Build-Zweig**, nicht nur synthetischen Test-Headern. Header, Index-
   Grammatik, Abbruch beim exakten Deflate-Ende und sämtliche Negativfälle
   müssen in der echten Runtime bestätigt werden.
2. Grenz- und Laufzeittest im echten Zielcontainer: Originalartefakt,
   maximale komprimierte und expandierte Grenzen, absichtlich übergroße
   Eingaben, CPU-Zeit/Peak-RSS beim Einzelbyteverfahren und gleichzeitiger
   Test eines normalen Host-Starts. Bei untragbarem Aufwand zuerst einen
   geprüften alternativen Parser/Verifikationsweg festlegen, nicht
   Sicherheitsprüfungen umgehen. Keine Leistungszusage vor Messung.
3. Separater geprüfter Installations-/Release-Provenienzpfad mit privatem
   Staging und unveränderlichem Read-only-Mount, persistenter Zustands-
   isolation, Backup/Restore, Upgrade, Betriebssystemberechtigungen und
   direktem TLS ohne Vertrauen in weitergeleitete Header.
4. Normale exakte CI und unabhängiges Review; echten Browser-Abnahmelauf
   für die vorhandenen Web-Funktionen. Die jetzige CSP bleibt strikt.
   Insbesondere externe IDS-Formularübermittlung erfordert eine separat
   genehmigte, eng begrenzte Lösung. Keine stillschweigende Lockerung,
   kein neuer Rechte- oder Navigationspfad durch diesen Baustein.

Der Quellstand allein behauptet weder einen erfolgreichen .NET-Test noch
eine echte Artefaktabnahme, Kundeninstallation oder Produktionsfreigabe.
