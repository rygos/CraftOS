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


## Isolierte tatsächliche Web-Artefakt-QA (Quellvorbereitung)

Für die spätere isolierte QA ist ein echter Linux-x86_64-Runner vorgesehen,
kein Host-/Kundeninstallationslauf. Es gibt noch keinen registrierten oder
gestarteten Workflow in diesem Quellstand. Die QA soll einen festen,
genehmigten Testbranch und exakte Commit-/Parent-Prüfung haben;
`contents: read`, gepinnte Checkout/Setup-Actions und
`persist-credentials: false`, keine Secrets, keine Uploads, keine
zusätzlichen Container-/DB-/Routing-/Host-Starts. Normale Haupt-CI bleibt
ein eigenes Prüftor.

1. Exaktes Checkout; Node 24.24.0 und .NET-SDK 10.0.405 aus dem bestehenden
   Workflow/global.json; kein Versionsfallback. Web-Kommandos im vorhandenen
   `apps/web`: `npm ci --ignore-scripts --engine-strict --registry=https://registry.npmjs.org`,
   `npm test`, `npm run typecheck`, `npm run build`,
   `npm audit --registry=https://registry.npmjs.org --audit-level=moderate`;
   bestehender Web-Trivy-Scan über `tools/ci_install.sh trivy` und
   `tools/ci_scan.sh web` mit privater temporärer Ausgabe, tatsächlicher
   Scan-/Audit-Erfolg erforderlich.
2. `umask 077`. Neu anlegen (nicht vorhandenen Pfad übernehmen):
   `$RUNNER_TEMP/craftos-installer-web-qa` als 0700 und zwei 0700-Kinder
   `original` und `staged`. Ausschließlich
   `bash tools/ci_bundle.sh web "$RUNNER_TEMP/craftos-installer-web-qa/original"`
   verwenden: originales Vite-`dist`, GNU USTAR + gzip -n, tatsächlicher
   Python-Validator. Kein generiertes Ersatzartefakt. Vor dem Kopieren
   Revision = vollständiges `git rev-parse HEAD` = `GITHUB_SHA` prüfen;
   exakten Dateinamen, Länge, SHA256, BUILD-INFO und SHA256SUMS des
   Originalbundles prüfen und unabhängig vom nachfolgenden staged Reader
   die drei Werte fixieren. Nur Archivbytes in den festen staged-Pfad
   `craftos-web-<revision>.tar.gz` kopieren, Datei 0600; Besitzer, Typ,
   Linkzahl und Modus des privaten Bereichs prüfen. Bei bestehendem oder
   falschem Ziel sicher abbrechen. Keine Digest-Ermittlung aus dem
   staged Kandidaten für seine eigene Erwartung. Das ist ein
   Integritätsnachweis zwischen zwei Testschritten, keine Release-Signatur.
3. Das Host-Testprojekt allein mit den bestehenden Vorgaben wiederherstellen
   (`dotnet restore tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905`),
   bauen und die Vulnerability-Liste über `tools/nuget_audit.py` prüfen.
   Synthetische `VerifiedWebArchiveTests` und `StaticWebCandidateTests`
   laufen ohne Opt-in; die beiden tatsächlichen Benchmark-Facts werden
   dabei explizit übersprungen (keine Änderung der normalen Testumgebung).
4. Für den tatsächlichen Lauf nur die QA-Umgebung setzen:
   `CRAFTOS_QA_WEB_ARCHIVE=1`,
   `CRAFTOS_QA_WEB_REVISION`,
   `CRAFTOS_QA_WEB_LENGTH`,
   `CRAFTOS_QA_WEB_SHA256` aus Schritt 2; Standardrunner-
   `RUNNER_TEMP` und `GITHUB_SHA` sind zwingend. Keine frei wählbare
   Archivpfadvariable. Die zwei exakten Facts sind
   `CraftOS.Host.Tests.VerifiedWebArchiveArtifactTests.OriginalViteArchiveLoadsAndServesVerifiedEntrypoints`
   und `CraftOS.Host.Tests.VerifiedWebArchiveArtifactTests.BoundedEightMiBIncompressibleFixtureStillLoads`.
   Empfehlenswert: je Fact ein separater .NET-MTP-Prozess
   (`dotnet test --project tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj --configuration Release --no-build --filter-method <vollständiger Name> --report-xunit-xml --report-xunit-xml-filename <fester Dateiname> --results-directory <privater Ordner>`);
   eine vollständige exakte Pass-Prüfung des privaten XML-Berichts ist
   Pflicht: je Aufruf genau ein erwarteter Test, Pass=1, zero fail,
   skip, error, not-run. Keine Ausgabe des rohen Berichts oder der
   unbekannten Diagnostik; fehlender Report, Null Tests, Skip oder
   falscher Testname sind ein Fehlschlag. Gleiches exaktes
   Vollständigkeitsprinzip für die synthetischen Testklassen.
5. Die beiden Facts berichten jeweils nur `WEB_QA original` bzw.
   `WEB_QA synthetic8MiB` mit compressed_bytes, wall_ms, cpu_ms und
   process_peak_rss_bytes. Die 8-MiB-Fixture ist begrenzt, deterministisch
   pseudorandom und rein synthetisch; `.js` wird nur als Byteinhalt im
   Responder geprüft, niemals ausgeführt. Die Größe des komprimierten
   Stressarchivs wird auf 8–9 MiB begrenzt. Die gemeldete Peak-RSS
   ist der Höchstwert des Testprozesses, einschließlich vorbereitender
   Allokationen und Testframework; keine reine Loader-Messung, kein
   Durchsatzversprechen und keine Produktionskapazität.
   Die 128/256-MiB-Maximalgrenzen und Containerkapazität bleiben ein
   späteres echtes Prüftor, nicht Bestandteil dieses 8-MiB-Smoketests.
6. Job- und Testzeitlimits, Cleanup nur des von diesem Job neu angelegten
   privaten QA-Bereichs, kein persistenter Testzustand. Normale CI,
   Browser-/TLS-Abnahme, IDS-Entscheidung und Installation sind weiterhin
   getrennt. Es wurden noch keine dieser .NET- oder Vite-Prüfungen
   ausgeführt.
