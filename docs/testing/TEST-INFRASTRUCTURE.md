# Testinfrastruktur

P00-11 verbindet die vorhandenen Anwendungen mit wiederholbaren Prüfungen für den Projektstand. Es wird keine vorhandene Entwicklungsdatenbank verwendet. Fachfunktionen, die noch nicht implementiert sind, werden weder fingiert noch als abgenommen geführt. Maßgeblich sind [§ 12](../requirements/MASTER-PROMPT.md#L2244) und [§ 14.2](../requirements/MASTER-PROMPT.md#L2358) des Auftrags.

## Prüftypen

| Ebene | Nachweis in P00 | Bewusste Grenze |
| --- | --- | --- |
| Unit und Vertrag | xUnit/Microsoft.Testing.Platform, Vitest, Flutter-Unit-/Widgettests, Ereignisschemas und System-API v1 | Ereignisverträge belegen keine Zustellung und die System-API ist keine Mandanten-API. |
| HTTP, Migration und DB-Rollen | `tests/integration/host_smoke.py`: echter ASP.NET-Core-Host, separater Migrator und PostgreSQL; Rollback, Idempotenz, Sperre und Rollen-Negativfälle | Der P00-05-RLS-Test ist ein SQL-Referenzfall, kein Nachweis echter ERP-Mandantentrennung. |
| Isolierter Datenbanktest | Zwei xUnit-/Testcontainers-Tests gegen gepinntes PostgreSQL 18.7: P00-05-RLS und transaktionaler DDL-Rollback, pro Test ein eigener Container | SQL-Referenz, keine EF-Upgrade-, Pooling- oder Produkt-Autorisierungsabnahme. |
| .NET-Architektur | Effektive `ProjectReference`-Kanten via MSBuild, `AssemblyRef`-Kanten aus gebauten DLLs, verbotene Datenbankabhängigkeiten der API sowie EF-Migrationszuständigkeit | Keine dynamisch geladenen Abhängigkeiten und kein Ersatz für DB-Rollen- oder Laufzeittests. |
| Browser | Playwright und Chromium Headless, gebauter React-Bundle über den Vite-Preview-Proxy; tatsächliche Antworten des ASP.NET-Core-Hosts vor und nach der Migration | Kein Mock der HTTP-Antworten, aber auch kein Fach-End-to-End-Prozess oder vollständiger Barrierefreiheitsnachweis. |
| Mobiler Client | Flutter-Client gegen den gleichen kurzlebigen realen Host (`--flutter`); ohne Flag bleibt der Live-Test sichtbar übersprungen | Linux-Entwicklungssystem, kein Android-/iOS-Gerät, keine Offline- oder Synchronisationsfreigabe. |

P01-01 erweitert den Host-Smoke um [Mandanten- und Mitgliedschaftstests](../../tests/integration/tenancy_smoke.py) im selben Wegwerfstack. Mit `--browser` läuft nach der Migration zusätzlich der [Zwei-Konten-Fall](../../tests/e2e/tenancy.spec.ts). Temporäre Testzugänge bleiben außerhalb der Berichtsverzeichnisse. [Prüfprotokoll](P01-01-ACCEPTANCE.md).

Die [Organisationsfälle](../../tests/integration/organization_smoke.py) verwenden denselben Wegwerfstack. Mit `--browser` prüfen [drei Chromium-Fälle](../../tests/e2e/organization.spec.ts) außerdem die Zuordnung und Lesefreigaben. [Prüfprotokoll P01-02](P01-02-ACCEPTANCE.md). [Abteilungen und Teams](../../tests/integration/units_smoke.py) prüfen auch Fremdschlüssel und RLS. [Prüfprotokoll P01-03](P01-03-ACCEPTANCE.md).

Der Hostlauf prüft außerdem [Benutzerkonten und Sperrstatus](../../tests/integration/identity_smoke.py), der Browserlauf [Kontoverwaltung und Anzeigeoptionen](../../tests/e2e/users.spec.ts). [Prüfprotokoll P01-04](P01-04-ACCEPTANCE.md).

[Zugangstests](../../tests/integration/access_smoke.py) und [Gerätewechsel im Browser](../../tests/e2e/access.spec.ts) erzeugen kurzlebige Testdaten. Die Logkontrolle umfasst die im HTTP-Test ausgegebenen Werte. Keine Playwright-Traces oder Screenshots von angezeigten Codes aufnehmen. [Prüfprotokoll P01-05](P01-05-ACCEPTANCE.md).

[Rechte- und Netztests](../../tests/integration/permissions_smoke.py) verwenden mehrere direkte Loopback-Adressen. Der [Browserablauf](../../tests/e2e/permissions.spec.ts) prüft Zuweisung und Entzug mit zwei Profilen und die Darstellung der Konto-ID. Für den Browserlauf eine andere Vite-Vorschau desselben Checkouts zuvor beenden. [Prüfprotokoll P01-06](P01-06-ACCEPTANCE.md).

[Datensatz- und Feldprüfungen](../../tests/integration/fields_smoke.py) enthalten eine zweite Suchseite. Der [Browserablauf](../../tests/e2e/organization.spec.ts) öffnet zwei Profile und vergleicht den tatsächlichen Inhalt zweier JSON-Downloads vor und nach einem Rechtewechsel. [Prüfprotokoll P01-07](P01-07-ACCEPTANCE.md).

[Anmeldefaktoren](../../tests/integration/factors_smoke.py) verwenden nur kurzlebige Testkonten. Der [WebAuthn-Test](../../tests/e2e/factors.spec.ts) öffnet dieselbe Vorschau über `localhost` und richtet in Chromium einen virtuellen CTAP2-Authentifikator mit Benutzerverifikation ein. Schlüssel und Wiederherstellungscodes nicht aufzeichnen. [Prüfprotokoll P01-08](P01-08-ACCEPTANCE.md).

Für [P01-09](P01-09-ACCEPTANCE.md) zusätzlich `python3 -B tests/integration/host_smoke.py --browser --providers` ausführen. Die Backend-CI verwendet das System-Python mit cryptography und lxml sowie `slapadd`, `slapd` und den OpenLDAP-Schemata core, cosine und inetorgperson. Unter Ubuntu 24.04 stammen sie aus python3-cryptography, python3-lxml und slapd. Im Runner wird kein Systemverzeichnis konfiguriert. Die Testprozesse nutzen eine private Datenbank und freie Loopback-Ports. Der separate Prüflauf schreibt `tests/e2e/test-results/browser-providers.xml`.

Bei aktivem Ubuntu-Profil für `slapd` muss der Verzeichnisdienst seine private Datenbank einschließlich Sperrdateien im zugelassenen Pfad anlegen können. Auf dem einmaligen CI-Runner erhält der Testbenutzer ausschließlich Durchgang durch das leere `/var/lib/ldap` und einen eigenen Ordner `craftos-tests` mit Modus 0700. `CRAFTOS_TEST_PROVIDER_DIR` benennt den Elternordner für die temporären Anbieterdaten. Ohne diese Variable gilt der System-Temporärpfad. Keine bestehenden LDAP-Verzeichnisse als Testumgebung verwenden.

Ab [P02-08](P02-08-ACCEPTANCE.md) setzt der Hosttest außerdem `clamd` und `bubblewrap` mit Benutzer-Namensräumen voraus. Die [isolierte Testinstanz](../operations/DOCUMENT-STORAGE.md#testbetrieb) verwendet ausschließlich eine synthetische Signatur und einen privaten Socket.

Für [P02-09](P02-09-ACCEPTANCE.md) startet der Hosttest zusätzlich den [Verarbeitungsdienst](../operations/DOCUMENT-PROCESSING.md). Ghostscript erzeugt synthetische Belege. Die Prüfung umfasst echte PNG- und PDF-Erkennung mit Tesseract, die Rückgabe von ODT-Dateien und einen Dienststillstand.

Für [P02-10](P02-10-ACCEPTANCE.md) DejaVu Sans und Poppler installieren. Der Hosttest prüft reale PDF-Anhänge zweier Gesellschaften mit `pdfinfo`, `pdffonts` und `pdftotext`.

Für [P02-11](P02-11-ACCEPTANCE.md) prüft der Hosttest die Berechtigungen und die Trefferzahlen nach dem Einlesen und Ersetzen von Text- und Scandokumenten. Der Browser öffnet Kunden und Dokumente in derselben Suche.

Für [P02-12](P02-12-ACCEPTANCE.md) prüft der Hosttest Zusammenführung und Übernahme in allen drei Formaten einschließlich Wiederholung. Das [Mehrmillionenprofil](../../tests/performance/catalog_duplicates.sql) ist ein eigener Test auf einer entbehrlichen Datenbank und gehört nicht zur kurzen CI-Reihe.

Für [P03-01](P03-01-ACCEPTANCE.md) vergleichen Engine- und HTTP-Proben dieselbe unabhängige Sollrechnung. Die Prüfung umfasst das Auslesen des erzeugten PDF-Dokuments mit `pdftotext -layout`, den Schutz der internen Ansätze und die Wiederherstellung des Schemas `sales`.

Für [P03-02](P03-02-ACCEPTANCE.md) prüft `quotes_smoke.py` die variantenspezifischen Beträge, deutsche und englische PDF-Texte, eingebettete Logos, die letzte Seite langer Angebote und den Entzug eines verwendeten Vorlagenfelds. Die Browserprobe erstellt eine eigene kleine PNG-Grafik lokal.

Für [P03-04](P03-04-ACCEPTANCE.md) zusätzlich `qpdf` installieren. Die HTTP-Probe prüft den Annahmenachweis auch bei eingebettetem Firmenlogo mit `qpdf --check` und vergleicht den mit Poppler ausgelesenen Inhalt beider Zugänge. Die Browserprobe verwendet zwei getrennte Anmeldungen, eine aktuelle Angebotsfrist und Testkonten.

Für [P03-03](P03-03-ACCEPTANCE.md) vergleicht `quote_history_smoke.py` nach einer konkurrierenden Änderung aus zwei verschiedenen Konten die eindeutige Folgefassung und die unveränderten früheren Dokumente.

Die serielle Browserreihe nach der Migration hat insgesamt vier Minuten Zeit. Die kurzen Läufe vor der Migration und mit Anbieterkonfiguration haben je eine Minute. Der aufrufende Prozess erlaubt zusätzlich 30 Sekunden zum Abschließen und Aufräumen. Das Zeitlimit eines einzelnen Tests bleibt unverändert. Kein automatischer Wiederholungsversuch. Die Browsertests nach der Migration verwenden einen eigenen Hostprozess mit demselben Artefakt, derselben Datenbank, derselben Anmeldebegrenzung und gemeinsamer Logprüfung. So hängt ihr Anmeldekontingent nicht davon ab, wie schnell die HTTP-Tests zuvor durchlaufen.

[P01-10](P01-10-ACCEPTANCE.md) läuft in derselben Umgebung. Die [Protokollprüfungen](../../tests/integration/audit_smoke.py) verwenden zuvor erzeugte Anmeldeereignisse, legen eigene Mandanten an und erzwingen im Wegwerfschema eine fehlgeschlagene Rechteänderung. Der [Chromium-Fall](../../tests/e2e/audit.spec.ts) prüft Konto- und Mandantenwechsel, Seitenwechsel, leere Trefferliste und Bedienung bei 320 CSS-Pixeln.

[P01-11](P01-11-ACCEPTANCE.md) startet im [Integrationstest](../../tests/integration/settings_smoke.py) einen zusätzlichen temporären Host mit expliziten Firmenzuordnungen gegen den isolierten Testbestand. Der [Browserfall](../../tests/e2e/settings.spec.ts) prüft die Bedienung bis zur erneuten Einsicht nach einem Modulwechsel. Die Regression verwendet feste Kalenderdaten.

[P01-12](P01-12-ACCEPTANCE.md) prüft in [setup_smoke.py](../../tests/integration/setup_smoke.py) den Abbruch vor dem Abschluss, das Wiederaufnehmen und die Rücknahme nach erzwungenem Audit-Fehler. Der bereits gestartete zweite Host simuliert den Wegfall der Lizenz vor dem Abschluss. Der [Browserfall](../../tests/e2e/setup.spec.ts) meldet das Konto zwischen zwei Schritten ab und verifiziert nach der erneuten Anmeldung auch Korrektur und Zielgesellschaft.

[P01-13](P01-13-ACCEPTANCE.md) verwendet [privacy_smoke.py](../../tests/integration/privacy_smoke.py) mit zwei Mandanten, einem fremden Mandanten und zwei Geräten. Sperre und Fehler beim Audit werden ausschließlich in der temporären Datenbank eingerichtet. Der [Browserfall](../../tests/e2e/privacy.spec.ts) prüft die heruntergeladene JSON-Datei, die Bestätigung und das Ergebnis im Profil.

[P01-14](P01-14-ACCEPTANCE.md) ergänzt mit `--recovery` eine [Wiederherstellungsübung](../../tests/integration/recovery_smoke.py) im Host-Test. Sie benötigt Python mit `cryptography`, curl mit AWS-Signatur, Rootless Podman und ausreichend Platz für kurzlebige Kopien. `bash tests/integration/pitr_smoke.sh` prüft zusätzlich die zeitbezogene PostgreSQL-Wiederherstellung ohne Netzwerkzugriff. Beide Prüfungen laufen im Backend-Job.

[P01-15](P01-15-ACCEPTANCE.md) prüft in [isolation_smoke.py](../../tests/integration/isolation_smoke.py) gleiche Geschäftsschlüssel, eine wiederverwendete PostgreSQL-Verbindung, parallele Exporte und Rechtewechsel. Mit `--recovery` wird zusätzlich die Auswahl der zugehörigen Objekte geprüft. Die [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/ExportIsolationTests.cs) prüfen den Cache, den Empfänger der Fertigmeldung und Kapazitätsgrenzen.

## Browser und Flutter lokal ausführen

1. Den .NET-Release-Build und die Rootless-Podman-Werkzeuge gemäß [Backend-Anleitung](../operations/LOCAL-BACKEND.md) bereitstellen. Den persönlichen Entwicklungstack nicht für den Test starten.
2. Mit Node `24.24.0` und npm `11.21.3` im Repository-Root:

```sh
npm --prefix apps/web ci --ignore-scripts --engine-strict --registry=https://registry.npmjs.org
VITE_API_BASE= npm --prefix apps/web run build
npm --prefix tests/e2e ci --ignore-scripts --engine-strict --registry=https://registry.npmjs.org
npm --prefix tests/e2e run typecheck
npm --prefix tests/e2e exec --no -- playwright install --only-shell chromium
python3 tests/integration/host_smoke.py --browser
```

Das Testskript erstellt einen temporären Compose-Stack mit synthetischen Daten und vergibt unterschiedliche Loopback-Ports. Chromium lädt das gebaute Web-Frontend und prüft Darstellung, API-Vertrag und HTTP-Status. Vor der Migration muss der Browser `503` als „erreichbar, nicht bereit“ anzeigen. Nach der Migration muss derselbe Host `200` liefern und die Seite „bereit“ anzeigen. Das Verfahren registriert keine echten Kunden oder Benutzer. Aufruf ohne `--browser` erhält den bisherigen Backend-Smoke-Test. Die CI hinterlegt die JUnit-Berichte `browser-before.xml` und `browser-after.xml` im Backend-Artefakt `backend-reports`; lokal liegen sie unter `tests/e2e/test-results/`. Keine Playwright-Traces oder Datenbanklogs werden hierfür hochgeladen.

Für zusätzliche lokale Flutter-Live-Integration das [Flutter-SDK](../operations/LOCAL-MOBILE.md) bereitstellen und `flutter --suppress-analytics pub get --enforce-lockfile` in `apps/mobile` ausführen. Obigen Test mit `--browser --flutter` starten (oder `--flutter` allein). Der Live-Test erhält ausschließlich den Port der temporären API; die Test-Clients erhalten keine Datenbankdateien oder Verbindungsparameter. Der gehostete Flutter-Job führt die regulären Tests aus und überspringt diesen lokalen Live-Fall bewusst.

## .NET-Architektur und isolierte Datenbanktests

Nach `dotnet build CraftOS.slnx --configuration Release --no-restore` aus einem frischen Checkout: `python3 tests/architecture/check_dotnet_boundaries.py`. Ab P01-01 gelten acht Kanten: Web → API, Host.Persistence, Tenancy und Tenancy.Contracts; Migrator → Host.Persistence und Tenancy; API und Tenancy jeweils → Tenancy.Contracts. API und Contracts bleiben ohne direkte Datenbankabhängigkeiten. Host.Persistence und Tenancy besitzen jeweils EF-Kontext, Migrationen und Snapshot. Nur der Migrator darf Migrationen anwenden. Neue Produktionsprojekte brauchen eine explizite Regel. Die Architektursuite prüft die Richtlinie unabhängig vom SDK. Der Backend-Job führt die Metadatenprüfung nach dem Build aus und prüft mit `python3 -B tests/architecture/compiled_dotnet_boundaries.py` auch eigens kompilierte Negativfälle.

Die [Testcontainers-Tests](../../tests/integration/CraftOS.PostgreSql.Tests/README.md) werden mit Locked Restore, eigenem Release-Build und einem kurzlebigen Unix-Socket der rootlosen Podman-API ausgeführt. Sie sind bewusst nicht in der Default-Solution. Keine TCP-API, kein bestehender Docker-Socket und keine produktiven DB-Zugänge. Jeder Container bindet den dynamischen Datenbankport auf `127.0.0.1`; die Tests prüfen das per Inspect. Der Runner prüft das Entfernen der Ressourcen auch dann, wenn der Test fehlschlägt.

## Ausbau und Abnahmegrenzen

§ 12 gilt fortlaufend. [P00-17](REFERENCE-DATA.md) stellt synthetische Demoexporte und fünf Lastprofile bereit. Die Projekttests prüfen die Exporte und die Logauswertung; der isolierte PostgreSQL-Lauf wird separat gestartet. Anwendungsautorisierung, Mandanten-/Gesellschaftstrennung, Offline, Geräte, regulierte Berechnungen, Backup-Restore und die verbindlichen Fach-End-to-End-Prozesse werden erst gegen die jeweilige lauffähige Implementierung abgenommen. Ein grüner Smoke-Test ersetzt keine dieser Abnahmen.

[P03-05](P03-05-ACCEPTANCE.md) prüft über denselben Host die [Übernahme der angenommenen Fassung](../../tests/integration/order_conversion_smoke.py), den gleichzeitigen Zugriff und die Rechte nach einem Entzug. Im Browser wird ein teurerer interner Entwurf gespeichert und anschließend der frühere angenommene Preis bis in die Kundenhistorie verfolgt.

[P03-06](P03-06-ACCEPTANCE.md) prüft im Host [Auftragsnummern und Bestätigungen](../../tests/integration/order_document_smoke.py) und [Projektakten und Abschluss](../../tests/integration/project_work_smoke.py). Die Tests verwenden zwei Konten, eine zweite Gesellschaft, getrennte Mandanten und konkurrierende Schreibvorgänge. Der Browser prüft den persönlichen PDF-Abruf und eine Projektanlage mit schmaler Ansicht. Nach einem Wechsel des Profilschemas stellt die Projektprüfung den vorherigen Wert wieder her.

[P03-07](P03-07-ACCEPTANCE.md) verbindet [Terminplanung](../../tests/integration/schedule_smoke.py), [interne Aufgaben](../../tests/integration/internal_task_smoke.py) und Wiederherstellung im Hosttest. Die Prüfung umfasst zwei Konten, eine eingeschränkte Baustelle, parallele Revisionen und die Sicht nach Rechteentzug. Der Browser prüft unter anderem die Frist nach einer Verschiebung, die Erledigung aus der Kundenhistorie und die feststehende Navigation bei schmalen, langen Tabellen.

Die [Vertragsprüfung](P03-08-ACCEPTANCE.md) verwendet für Angebot und Nachtrag dieselben zwei aktivierten synthetischen Konten in verschiedenen Mandanten. Dadurch bleibt das Anmeldelimit im vollständigen HTTP-Lauf unverändert. Der Browser prüft den Nachtrag mit demselben Portalvorgang wie Bestätigung und Bewertung. Urkundenwortlaut und Auszahlungsbelege gehören ausschließlich in die isolierte Testdatenbank.

## Lokale Rechnungsprüfung

Das Programm `zbarimg` muss für die unabhängige QR-Prüfung erreichbar sein. Unter Debian und Ubuntu liefert es das Paket `zbar-tools`. Der [Rechnungstest](../../tests/integration/billing_smoke.py) verwendet temporäre Gesellschaften, getrennte Konten und synthetische Empfänger. Der erste Entwicklungshost des HTTP-Laufs simuliert eine Störung vor dem Empfang und eine unterbrochene Bestätigung danach. Der zweite Host für Chromium verwendet die normale Zustellung. Die Standardeinstellung bleibt in beiden Fällen rein lokal.

Mit den Voraussetzungen für den Release-Build und den isolierten HTTP-Test kann man die 16 bisherigen synthetischen Belegdateien, 14 ZUGFeRD-PDFs und 14 ausgelesenen CII-Anlagen zusätzlich ausgeben. Das Zielverzeichnis darf noch nicht existieren. Es wird mit privaten Zugriffsrechten angelegt. Der Test läuft auch ohne diese Option.

```bash
work=$(mktemp -d)
python3 -B tests/integration/host_smoke.py --invoice-samples "$work/muster"
qpdf --check "$work/muster/privat.pdf"
pdftotext -layout "$work/muster/privat.pdf" -
qpdf --check "$work/muster/schlussrechnung.pdf"
pdftotext -layout "$work/muster/schlussrechnung.pdf" -
qpdf --check "$work/muster/arbeitskosten.pdf"
pdftotext -layout "$work/muster/arbeitskosten.pdf" -
```

Für den separaten Formattest das [KoSIT-Bundle 3.0.2 vom 31. August 2026](https://xeinkauf.de/xrechnung/versionen-und-bundles/) in einem lokalen Arbeitsverzeichnis entpacken. Die Version der Prüfszenarien steht in `scenarios.xml`. Verwenden Sie für `-r` den absoluten Pfad zum entpackten Konfigurationsverzeichnis mit dem Unterordner `resources`. Die folgenden Befehle setzen das zuvor angelegte `work` und das Arbeitsverzeichnis mit den beiden genannten Dateien voraus.

```bash
mkdir "$work/konfiguration" "$work/protokolle"
unzip -q xrechnung-3.0.2-validator-configuration-2026-08-31.zip -d "$work/konfiguration"
mapfile -t ubl < <(find "$work/muster" -maxdepth 1 -name '*.xml' ! -name '*-cii.xml' -print | sort)
java -jar validator-1.6.3-standalone.jar -s "$work/konfiguration/scenarios.xml" \
  -r "$work/konfiguration" -o "$work/protokolle" -h "${ubl[@]}"
```

Für `betrieb.xml`, `bund.xml`, `plan-1.xml`, `plan-2.xml`, `anzahlung.xml`, `abschlag.xml`, `teilrechnung.xml` und `schlussrechnung.xml` die Einstufung je Datei, die Schema- und Schematronspalten sowie Fehler und Warnungen in den Einzelberichten prüfen. Der [lokale Nachweis](P03-09-ACCEPTANCE.md) hält die geprüften Versionen fest. Der reguläre CI-Lauf lädt kein externes Prüfwerkzeug für diese Formate herunter.

Die [Ergänzung für Abrechnungsreihen](P03-10-ACCEPTANCE.md) prüft zusätzlich die Vorbelege, Netto- und Steueranteile, fälligen Beträge und die Trennung von internen Zahlungsreferenzen. Die PDF- und XML-Beispiele stammen aus unterschiedlichen Aufträgen.

Der [Steuervergleich](P03-11-ACCEPTANCE.md) ergänzt `mischsatz.xml`, `befreiung.xml`, `kleinbetrieb.xml`, `construction.xml` und `cleaning.xml` sowie `arbeitskosten.pdf`. Prüfen Sie diese XML-Dateien im selben Validatorlauf. Für das PDF die Positionsnummer und die getrennten Arbeitskosten mit den Sollbeträgen vergleichen. Die [HTTP-Probe](../../tests/integration/tax_smoke.py) kontrolliert zusätzlich den internen Verlauf und die Regelgrenzen.

Für die [Korrekturkette](P03-13-ACCEPTANCE.md) zusätzlich `ursprung.xml`, `storno.xml` und `korrektur.xml` prüfen. Die Stornodatei enthält eine UBL-CreditNote. Alle drei Nummern, die Daten der Vorbelege, die Werte und die Steuerbeträge abgleichen. `storno.pdf` und `korrektur.pdf` mit `qpdf --check` und `pdftotext -layout` kontrollieren.

## ZUGFeRD und Eingang

Die [E-Rechnungsprüfung](P03-12-ACCEPTANCE.md) erzeugt zusätzlich 14 ZUGFeRD-Dateien und liest die 14 CII-Anlagen separat aus. Im HTTP-Lauf ohne Musterausgabe werden ein Hybridbeleg, zwei getrennte Empfänger, der Abruf gesperrter und freigegebener Originale, die Übergabe an den Einkauf und die Zugriffstrennung geprüft. Für die unabhängige lokale Wiederholung die [Prüfkonfiguration](https://github.com/LandrixSoftware/validator-configuration-zugferd/tree/8399f5459df34b2af9cae0d613870649b3f17a58) außerhalb des Checkout vorbereiten und `cii` auf deren absoluten Pfad setzen. [veraPDF](https://docs.verapdf.org/cli/validation/) und Poppler müssen im Suchpfad liegen.

```bash
mkdir "$work/cii-berichte"
java -jar validator-1.6.3-standalone.jar -s "$cii/scenarios.xml" \
  -r "$cii" -o "$work/cii-berichte" -h "$work/muster/"*-cii.xml
verapdf --format text --flavour 3b "$work/muster/"hybrid-*.pdf "$work/muster/zugferd.pdf"
for xml in "$work/muster/"*-cii.xml; do
  pdf="${xml%-cii.xml}.pdf"
  qpdf --check "$pdf" || exit 1
  pdfdetach -savefile factur-x.xml -o "$xml.ausgelesen" "$pdf" || exit 1
  cmp "$xml" "$xml.ausgelesen" || exit 1
done
```

Alle Berichte einschließlich Warnungen einzeln prüfen. Das [Abnahmeprotokoll](P03-12-ACCEPTANCE.md) dokumentiert die zwei Hinweise für Anzahlungen. Für Gegenproben in getrennten Kopien von `mischsatz.xml` die Käuferreferenz entfernen und in `zugferd-cii.xml` den Zahlbetrag allein um einen Euro erhöhen. Jede Kopie mit ihrem jeweiligen Prüfer auf Ablehnung testen. Die formalen Vergleichsläufe gehören zur lokalen Abnahme.

Für [Zahlungen und Mahnwesen](P03-14-ACCEPTANCE.md) erzeugt dieselbe Probe `skonto.xml`, `raten.xml`, `skonto.pdf`, `hybrid-skonto.pdf` und `hybrid-skonto-cii.xml`. Verwenden Sie die obigen Prüfläufe für UBL, CII und PDF/A-3b. Mit `pdftotext -layout` den Abzug und das Datum beider Skonto-PDFs prüfen. Der [HTTP-Test](../../tests/integration/payment_smoke.py) dekodiert die QR-Codes ohne das Erzeugerpaket. Ein [Browsertest](../../tests/e2e/billing.spec.ts) vergleicht auch einen Absender mit Umlaut, die IBAN, den reduzierten Zahlbetrag und die sichtbare Rechnungsnummer.

## GAEB lokal gegenprüfen

Der [HTTP-Test](../../tests/integration/gaeb_smoke.py) verarbeitet das [Leistungsverzeichnis Lesegarten](../user/beispiele/Lesegarten.x83) in der isolierten Testumgebung. Nach dem Release-Build wie oben aus dem Repository-Stamm ausführen. Für die zusätzliche Prüfung mit `xmllint` die [offiziellen Pakete](https://www.gaeb.de/de/service/downloads/gaeb-datenaustausch/) außerhalb des Repository entpacken und die beiden Verzeichnisse mit den jeweiligen LV-Schemata als `lv33` und `lv34` setzen.

```sh
set -eu
belege=$(mktemp -d)
python3 -B tests/integration/host_smoke.py --gaeb-samples "$belege/gaeb"
for phase in 81 83; do
  xmllint --nonet --noout --schema "$lv33/GAEB_DA_XML_${phase}_3.3_2021-05.xsd" "$belege/gaeb/lesegarten-33.x$phase"
  xmllint --nonet --noout --schema "$lv34/GAEB_DA_XML_${phase}_3.4_2026-09.xsd" "$belege/gaeb/lesegarten-34.x$phase"
done
xmllint --nonet --noout --schema "$lv34/GAEB_DA_XML_83_3.4_2026-09.xsd" \
  docs/user/beispiele/Lesegarten.x83 "$belege/gaeb/aufmass-34.x83"
```

Der Server verwendet keine Netzwerkauflösung und lädt keine Schemata aus Eingabedateien. Die GitHub-Prüfung benötigt weder Netzabruf noch ein zusätzliches Prüfpaket für den [fachlichen Vergleich](P03-15-ACCEPTANCE.md). Der unabhängige XSD-Lauf bleibt Teil der lokalen Abnahme.

## Abnahmen und Phasenprüfung P03

Der Hosttest ruft [inspections_smoke.py](../../tests/integration/inspections_smoke.py) mit zwei lokalen Testkonten auf. Er benötigt den isolierten Testscanner, den Objektspeicher und die vorhandene Ghostscript-Testbildvorlage. Der Browser erzeugt lokal ein JPEG zur Prüfung der Verkleinerung und der erneuten Anzeige aus der Projektakte. Der [Phasentest](P03-ACCEPTANCE.md) führt eine angenommene Angebotsvariante bis zum XML-Download fort. Mit `--invoice-samples` enthält das neue Ausgabeverzeichnis auch `angebot-auftrag.xml` zur separaten KoSIT-Prüfung.

## Einkauf

Der Hostlauf führt [Lieferanten](../../tests/integration/suppliers_smoke.py) mit zwei Konten, verschiedenen Mandanten und zwei Gesellschaften durch. Er prüft echte Katalogauflösung, Datumsgrenzen, Rechteentzug und konkurrierende Änderungen. Die [Browserprobe](../../tests/e2e/purchasing.spec.ts) legt einen Lieferanten an, bewertet ihn und prüft Rabatt, Ablauf, Aufhebung und Wiederaufruf. Der Wiederanlauf umfasst auch die vier Lieferantentabellen im Schema `purchasing`.

Der [Bestelltest](../../tests/integration/purchase_orders_smoke.py) kombiniert echte Lager- und Projektbedarfe aus Testdaten. Er prüft Grenzen, Planübernahme, konkurrierende Buchungen, geänderte Konditionen, Übermittlung, Zuordnung der Testantwort und Rechteentzug. Die [Browserprobe](../../tests/e2e/purchase-orders.spec.ts) verbindet Katalog und Lieferant mit zwei offenen Bedarfen und prüft auf schmalem Bildschirm genau einen Versand trotz fehlender Bestätigung. Sechs weitere Einkaufstabellen gehen in die Wiederherstellung ein.

## Bedarfsermittlung

Die [Prüfung mit PostgreSQL](../../tests/integration/inventory_smoke.py) führt konkurrierende Entnahmen und Übernahmen am migrierten Host aus. Sie prüft auch den Wechsel von vorgemerkt zu im Zulauf und die Ablehnung durch den Testlieferanten. Der [Browserablauf](../../tests/e2e/inventory.spec.ts) beginnt im leeren Mandanten und endet mit einem einzelnen Lagerbedarf ohne Bestellentwurf. Das Skript `python3 -B tests/integration/host_smoke.py --browser --providers --recovery --flutter` erfasst beide und prüft die Sicherung der drei Lagertabellen.

## Lagerstruktur

Der [Lagertest](../../tests/integration/warehouse_smoke.py) baut einen Altbestand auf und ordnet ihn einem Lager zu. Er prüft drei weitere Lagertypen, fremde Plätze und Gesellschaften, getrennte Freigaben, zwei konkurrierende Eigentumswechsel und die Sichtbarkeit unter der Laufzeitrolle nach Rechteentzug. Der [Browsertest](../../tests/e2e/warehouses.spec.ts) legt Niederlassung und Lager an, unterbricht einen Buchungsaufruf und kontrolliert Eigentum, Gefahrstoffstatus und Bedarfsermittlung bis zur Ansicht mit 320 Pixeln. Beide laufen über `python3 -B tests/integration/host_smoke.py --browser --providers --recovery --flutter`.

Der [Bewegungstest](../../tests/integration/movement_smoke.py) bucht Eigenbestand in zwei Lagern und prüft die lückenlose Herkunft über Lagergrenzen. Er prüft identische und abweichende Wiederholungen, konkurrierende Reservierungen und Rücknahmen, Zugriffsgrenzen, Überträge, Preisfassungen, Kennzeichen und Gegenbuchungen. Die [Testdaten](../../tests/integration/movement_fixture.py) verwenden echte Lagerplätze und Aufträge. Der [Browserablauf](../../tests/e2e/movements.spec.ts) liest einen Barcode, überträgt sechs von zehn Stück auf einen zweiten Platz, gibt vier aus, nimmt zwei zurück und kontrolliert den Wert der acht verbliebenen Stück bei 320 Pixeln. Er läuft im selben Hostlauf wie der Lagertest.

Der [Reservierungstest](../../tests/integration/picking_smoke.py) prüft konkurrierende Ausgaben, getrennte Buchungsrechte, Auftrags- und Platzbindung, unteilbare Seriennummern, Lagerwert, Rücknahmen und die Fortsetzung von Listen und Verlauf. Die [Browserprüfung](../../tests/e2e/reservations.spec.ts) durchläuft Reservierung, Teilkommissionierung, Zurücklegen, Ausgabe und Freigabe. Sie prüft auch die Tastaturbedienung und die Rückkehr zum Journal auf 320 Pixeln.

Der [Wareneingangstest](../../tests/integration/goods_smoke.py) erzeugt eine versandte Bestellung an zwei Zielorten. Er prüft Terminhistorie, Rückstand, Platzrechte, erneute Prüfung nach Sperre, parallele Anlieferung und die einmalige Übernahme ins Bestandsjournal. Der [Browserablauf](../../tests/e2e/goods.spec.ts) führt vom Bedarf bis zum Lagerbestand und prüft nach einer Überlieferung am Handy, dass die Meldung sichtbar bleibt und die Eingaben erhalten bleiben.

Der [Inventurtest](../../tests/integration/count_smoke.py) trennt zwei Personen und mehrere Plätze. Er prüft Nachzählung nach einem Zugang, parallele Freigabe, Reservierungen, Kennzeichen und ältere Schritte. Im [Browserablauf](../../tests/e2e/counts.spec.ts) stammt das Bild eines EAN-13 aus einem im Test erzeugten Videostream. Der Test prüft die tatsächliche Dekodierung, das Beenden der Videospur, Tastaturfokus, Fehlversuch und ausstehende Differenz ohne Zugriff auf eine physische Kamera.

Der [Retourentest](../../tests/integration/claim_smoke.py) trennt zwei Zugänge derselben Charge anhand ihres Lagerwerts. Er prüft Teilrücksendung, FIFO danach, Übermenge, fehlende Ursprungsmenge, Reservierung, Geräte, wiederholte Übermittlung, gleichzeitiges Zurückziehen und getrennte Gutschriftfreigabe. Der [Browserablauf](../../tests/e2e/goods.spec.ts) folgt der Lieferscheinzeile bis zur Gutschrift und kontrolliert danach den verbliebenen Lagerbestand.

## Fahrzeug- und Baustellenlager

Der [Hosttest](../../tests/integration/refill_smoke.py) prüft den Abstand zum Zielbestand oberhalb des Meldebestands, Lese- und Buchungsrechte an beiden Lagern, den Entzug einer Freigabe, Reservierungen, Teilmengen, Kennzeichen, abweichende Einheiten, eine Baustelle mit zwei möglichen Quellen und konkurrierende Buchungen. Der [Browserfall](../../tests/e2e/refills.spec.ts) bucht sieben und anschließend fünf Ventile mit der bestehenden Umlagerung. Er prüft Abbruch, Übermenge, Tastatur, 320 Pixel Breite, den Abgang in der Quelle und die Anzeige des Journals.

Die [Zeitpunktprüfung](../../tests/integration/pitr_smoke.sh) kann in einer langsamen Umgebung den Übergang zwischen Start und abgeschlossener Wiederherstellung treffen. Der Helfer prüft Signaldatei, Bereitschaft und SQL-Ergebnis im isolierten Ziel vor dem Nachweis. Die Fehlerfälle mit fehlendem WAL, falschem Kontrollmandanten und beschädigter Basis müssen weiter scheitern.

## DATANORM 4 und 5

Die [Parserfälle](../../tests/unit/CraftOS.Host.Tests/DatanormFileTests.cs) verwenden künstliche Preislisten. Der [Hosttest](../../tests/integration/datanorm_smoke.py) verarbeitet die beiden Vorlagen unter `apps/web/public/vorlagen`, prüft Fremdmandanten, Dateigrenzen, fehlende Rabatte, Änderungen zwischen Vorschau und Bestätigung sowie zwei gleichzeitige Bestätigungen. Der [Browserfall](../../tests/e2e/datanorm.spec.ts) lädt die Version 5 herunter, korrigiert eine ungültige Version, setzt zwei Rabatte und vergleicht den Einzelpreis nach der Übernahme im Artikelstamm. Die Prüfung benötigt keine externen Herstellerdateien.

## IDS Connect

Die [Parser- und Sitzungstests](../../tests/unit/CraftOS.Host.Tests/IdsBasketTests.cs) verwenden eine steuerbare Uhr und synthetische XML-Daten. Der [Hosttest](../../tests/integration/ids_smoke.py) erzeugt eine eigene Gesellschaft mit zwei Artikeln und prüft unter anderem die einmalige Rückgabe, einen unvollständigen Formularteil, Änderungen des Lieferanten und die wiederholte Übernahme. Der [Browserfall](../../tests/e2e/ids-connect.spec.ts) prüft die Sperren, beide Positionspreise, das Fortsetzen und die sichtbare Trennung von Bedarf und Bestellung. Der lokale Testshop braucht keine Internetverbindung. Der zusätzliche Test mit getrenntem Shop-Tab ist im [Prüfprotokoll](P04-12-ACCEPTANCE.md) beschrieben.

## Preis und Verfügbarkeit

Die [Vergleichstests](../../tests/unit/CraftOS.Host.Tests/InquiryTests.cs) verwenden einen festen Zeitpunkt und prüfen die Umrechnung von Gebinden, die Rundung und die Gültigkeitsgrenze. Die [Adaptertests](../../tests/unit/CraftOS.Host.Tests/WholesalePricesTests.cs) untersuchen die gesendeten Felder und die Zuordnung der Antwort mit einem lokalen HTTP-Handler.

Der [Hosttest](../../tests/integration/inquiry_smoke.py) legt die [Prüfdaten](../../tests/integration/inquiry_fixture.py) selbst an. Das umfasst einen Artikel mit drei Bezugsnummern und verschiedene Rechte. Der [Browserfall](../../tests/e2e/price-inquiries.spec.ts) prüft den Vergleich, neue Preise, Abbruch, Zeitlimit, fehlenden Bezug, Artikelwahl und gesperrten Zugang. Die Tests verwenden Entwicklungskonten ohne eingerichtete Partnerverbindung. Der zusätzliche lokale HTTPS-Versuch ist im [Prüfprotokoll](P04-14-ACCEPTANCE.md) beschrieben.

## Lieferantendienste

Die [Profiltests](../../tests/unit/CraftOS.Host.Tests/TradeAdaptersTests.cs) prüfen Nachrichtenarten, Grenzen, Versionen, Gegenkonten und Dokumente. Der [Hostlauf](../../tests/integration/host_smoke.py) führt [trade_smoke.py](../../tests/integration/trade_smoke.py) mit [synthetischen Einkaufsdaten](../../tests/integration/trade_fixture.py) und einem zweiten Mandanten aus. Er prüft beide Katalogimporte, konkurrierende Übernahmen derselben Rückgabe, Fremdbezüge, Zugriffsrechte, Bestellereignisse und Protokollierung. Die lokale Simulation setzt einen Host ohne `TradeAdapters`-Einträge voraus.

Der [Browserfall](../../tests/e2e/trade-adapters.spec.ts) verarbeitet die heruntergeladenen Beispiele über die echte Vorschau. Danach folgen Artikelansicht, Dokumentabruf, Konfiguration, erneute Prüfung mit unverändertem Lager und Termin, Übernahme, Bestellfreigabe, Testversand, Klärung und Antwort. Den zusätzlichen Versuch mit einer separaten HTTPS-Gegenstelle und die Grenzen der geprüften Dateiformate beschreibt das [Prüfprotokoll](P04-13-ACCEPTANCE.md).
