# P06 · Nachvollziehbare lokale Prüfungen für #425 und #359

Diese Nachweise stammen aus isolierten Cloud-Arbeitskopien mit temporären
Testdaten. Die Git-Bäume identifizieren die geprüften Dateien unabhängig
von den Commit-Metadaten der lokalen und auf GitHub gesicherten Stände.

| Quellstand | Git-Baum | Flutter lokal | HTTPS lokal | Mit `--walkthrough` lokal |
| --- | --- | --- | --- | --- |
| [#425](https://github.com/rygos/CraftOS/commit/762ce4d08dc28bce06320f863ad2549ea2a017f7) | `34c56e30767e400863c0eb341ca0d8f2e14782f2` | 226 bestanden, 5 optional übersprungen | 17 | 20 |
| [#359 auf #425](https://github.com/rygos/CraftOS/commit/d35fe074f5cc8155f47e74a9ee367d39a596c825) | `20dd877aa78dda21e837ffd57954bf7c3cc54577` | 257 bestanden, 5 optional übersprungen | 17 | 21 |

Die Zahlen unter HTTPS und `--walkthrough` zählen geordnete Prüfausgaben
je Lauf. [Die persönliche Flutter-Testdatei](../../apps/mobile/test/personal_session_live_test.dart)
führt standardmäßig einen Testfall aus. Mit `--walkthrough` läuft zusätzlich
der Widget-Test über `MainApp`, insgesamt also zwei Fälle. Der gesonderte
[gehostete Job 159830408437](https://github.com/rygos/CraftOS/actions/runs/51703540938/job/159830408437)
war erfolgreich. [Dokumentiert](https://github.com/rygos/CraftOS/issues/425#issuecomment-8053168780)
sind dort **17** Prüfausgaben und sieben verpflichtende Übergaben auf
`139f00bf8be21edc147de6272c51e9d3e56cc388`. Dieser frühere Nachweis deckt
die zusätzlichen Schritte der beiden obigen Bäume nicht ab. Keiner der
lokalen Läufe ersetzt die reguläre CI oder hebt #420 bzw. #338 auf.

Beim getrennten [Zeitprüfungsstand zu #359](https://github.com/rygos/CraftOS/commit/ac79da1bd27f95cb6985127f1c902bc71c03362d)
mit Baum `23ade105bea766a44205eba3b1ec85d75e56fc9a` bestanden lokal
262 Flutter-Tests bei fünf optionalen Auslassungen. Alle drei SQLCipher-
Prozesse und beide HTTPS-Läufe wurden erneut ausgeführt. Die 17 und 21
Ausgabezeilen waren jeweils bytegleich zu den #359-Ausgaben. Dafür
wurden die vorhandenen Release-Verzeichnisse des oben genannten
#359-Baums nach Prüfung des unveränderten Backend-Quellstands kopiert
und binär verglichen. Der Stand ist eine getrennte Fortsetzung von
`d35fe074`. Die Tests zum Erstregistrierungsmodell sind unabhängig davon.

## Voraussetzungen und Aufbau

Linux x64 ohne Root, privater Arbeitsbereich je Stand, Loopback-Ports,
vorab bereitgestellte Werkzeuge und gesperrte Paketstände. Verwendet wurden
.NET SDK 10.0.405, Laufzeit 10.0.16, Flutter 3.50.3, Dart 3.14.3,
Python 3.12.16, OpenSSL und PostgreSQL 18.7. Vorausgesetzt werden ein
vollständig zum Lockfile vorbefüllter privater `PUB_CACHE`, die Flutter-
Testartefakte und die für das Paket `sqlite3` konfigurierte native
SQLCipher-Laufzeit für Linux. Ein leerer Paketcache reicht bei `--offline`
nicht aus. Der [SQLCipher-Build-Hook](P06-04-SQLCIPHER.md) hält seinen
eigenen Cache in der Arbeitskopie. Ein leerer Hook-Cache kann trotz
`pub get --offline` einen separaten Download auslösen. Für einen lokalen
Lauf ohne diesen Download bezeichnet `SQLCIPHER_X64` den absoluten Pfad
zur bereits geprüften Linux-x64-Datei `libsqlcipher.so`. Der folgende
Schritt übernimmt nur diese einzelne Datei in eine private frische
Arbeitskopie und prüft sie gegen den in `sqlite3` 3.9.3 hinterlegten
SHA-256-Wert. Der unveränderte Hook prüft seinen Cache selbst erneut.
Bei fehlender Datei oder falscher Prüfsumme stoppen.

`QA` bezeichnet ein leeres privates Verzeichnis außerhalb des Repositories,
`PG_ROOT` den absoluten Pfad zum entpackten Linux-Paketbaum. Den gewählten
Stand mit `git rev-parse HEAD HEAD^{tree}` prüfen. Die Abschnitte starten
im Repository-Root. Arbeitsbereich und Caches auf den isolierten Lauf
beschränken, keine Systemkonfiguration ändern.

```bash
set -euo pipefail
umask 077
export DOTNET_PROCESSOR_COUNT=3 MSBUILDDISABLENODEREUSE=1
export CI=true FLUTTER_SUPPRESS_ANALYTICS=true
unset CRAFTOS_LIVE_MOBILE_FILE CRAFTOS_LIVE_VISITS CRAFTOS_LIVE_ATTENDANCE_FILE
unset CRAFTOS_LIVE_API CRAFTOS_LIVE_API_PORT
unset CRAFTOS_CONTINUITY_DIRECTORY CRAFTOS_CONTINUITY_PHASE
dotnet restore CraftOS.slnx --locked-mode -m:1 -nr:false \
  -p:NuGetAudit=true -p:NuGetAuditMode=all \
  -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905
for project in src/Host/Web/CraftOS.Host.csproj src/Host/Migrator/CraftOS.Host.Migrator.csproj
do
  dotnet package list --project "$project" --include-transitive --vulnerable \
    --format json --output-version 1 --no-restore | python3 tools/nuget_audit.py
done
dotnet build CraftOS.slnx --no-restore --configuration Release \
  -m:1 -nr:false -p:UseSharedCompilation=false
(
  cd apps/mobile
  flutter --suppress-analytics pub get --enforce-lockfile --offline
  # Ausschließlich sqlite3 3.9.3, SQLCipher für Linux x64.
  digest=6389fa5b97a158de4186c7cafeee12b256436e929f0a933e74bd6db9c100cc0c
  cache=.dart_tool/hooks_runner/shared/sqlite3/build/download-6389fa5b
  file="$cache/libsqlcipher.so"
  if [ ! -e "$file" ]; then
    test -f "$SQLCIPHER_X64"
    test "$(sha256sum -- "$SQLCIPHER_X64" | cut -d' ' -f1)" = "$digest"
    mkdir -p "$cache"
    cp --no-clobber -- "$SQLCIPHER_X64" "$file"
  fi
  test -f "$file"
  test ! -L "$file"
  test "$(sha256sum -- "$file" | cut -d' ' -f1)" = "$digest"
  flutter --suppress-analytics analyze --no-pub
  flutter --suppress-analytics test --no-pub --reporter expanded --concurrency=2
)
```

Der Restore benötigt gültige aktuelle Auditdaten. Bei fehlenden Daten
den Fehler bewahren. Die beiden lokalen NuGet-Prüfungen zu #359 meldeten
keine verwundbaren Pakete, der Release-Build keine Warnungen oder Fehler.
Die gesonderte externe Sicherheitsdatenprüfung aus #420 bleibt offen.

## Host-Tests auf dem #359-Baum

Der Standardstarter konnte seine lokale IPC-Verbindung in dieser Umgebung
nicht einrichten. Deshalb wurde die unveränderte gebaute xUnit-v3-Testanwendung
direkt und ohne Auswahlfilter ausgeführt. Die folgenden **beiden** Blöcke
in einer separaten Bash-Sitzung mit derselben privaten Ausgabeablage
ausführen. Der erste bewahrt den Status bis zur Auswertung im zweiten.

```bash
set -euo pipefail
umask 077
host_status=0
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll \
  -result-xml "$QA/359-direct.xml" || host_status=$?
printf 'Host exit %s\n' "$host_status"
```

Dieser Befehl lieferte einen Fehlerstatus. Das private XML enthält
**1049 von 1053 bestanden, vier fehlgeschlagen, null übersprungen**.
Alle 15 Fälle aus `MobileOrderIndexTests` bestanden. Die vier Fehler in
[RegionalIpcTests](../../tests/unit/CraftOS.Host.Tests/RegionalIpcTests.cs)
waren `System.Net.Sockets.SocketException` mit `Permission denied` beim
Unix-Socket-Zugriff in `Exchange` bzw. direkt im Abbruchtest.

- `SharedWireVectorsRoundTripThroughRealUnixStreams`
- `ExtraFrameAndMissingEofFailClosed`
- `MalformedTransportFramesAndSlowDripFailClosed`
- `CancellationIsNotAUsableReply`

SHA-256 des damaligen lokalen XML
`54fffde96456afc5cdacece77255123a8fa19659135c5e97cc8b76129014333f`.
Laufzeit- und Pfadangaben ändern den Hash bei einer Wiederholung.
Die Testergebnisse lassen sich getrennt auch nach einem Fehler auswerten.

```bash
python3 -B - "$QA/359-direct.xml" <<'PY'
from collections import Counter
from sys import argv
from xml.etree.ElementTree import parse
rows = parse(argv[1]).findall(".//test")
print(len(rows), Counter(row.get("result") for row in rows))
print(Counter(row.get("result") for row in rows if "MobileOrderIndexTests" in row.get("name", "")))
for row in rows:
    if row.get("result") == "Fail":
        print(row.get("method"), row.find("failure").get("exception-type"))
PY
exit "$host_status"
```

## Drei unabhängige Flutter-Prozesse für SQLCipher

[continuity_restart_test.dart](../../apps/mobile/test/continuity_restart_test.dart)
benötigt für die drei Prozesse **dasselbe** private temporäre Verzeichnis.
Die lokale Ausführung ergab je 1/1 ohne Überspringen. Das native Gerät und
sein Startzustand werden simuliert. Die verschlüsselte Datenbank ist echt.

```bash
python3 -B - <<'PY'
import os,subprocess,tempfile
with tempfile.TemporaryDirectory(prefix="qa-three-process-359-") as directory:
    env={k: os.environ[k] for k in ("PATH","HOME","PUB_CACHE","TMPDIR","CI","FLUTTER_SUPPRESS_ANALYTICS") if k in os.environ}
    env["CRAFTOS_CONTINUITY_DIRECTORY"]=directory
    for phase in ("prepare","seal","verify"):
        run=subprocess.run(["flutter","--suppress-analytics","test","--no-pub","--reporter","expanded","test/continuity_restart_test.dart"],
            cwd="apps/mobile", env={**env,"CRAFTOS_CONTINUITY_PHASE":phase}, timeout=110,
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        if run.returncode or "+1: All tests passed!" not in run.stdout or " ~" in run.stdout:
            raise SystemExit(phase+" failed or skipped")
        print(phase,"1/1",flush=True)
PY
```

`prepare` legt das synthetisch gebundene Profil und den offenen Eintrag an.
`seal` liest beim simulierten gleichen Systemstart den Eintrag, entzieht die
Kontinuität ohne erneuten Schlüsselzugriff und kontrolliert das noch positive
lokale Budget. `verify` verweigert die Wiederöffnung, setzt das Restbudget
auf null und erhält den identischen ausstehenden Eintrag. In den letzten
beiden Prozessen läuft kein Server. Die temporären Testdateien enthalten
synthetisches Schlüsselmaterial und dürfen weder veröffentlicht noch als
Modell für einen produktiven Gerätespeicher verwendet werden.

## Kestrel, PostgreSQL und der persönliche App-Einstieg

Der [bestehende Treiber](../../tests/integration/mobile_personal_https_smoke.py)
besitzt seine eigene lokale PostgreSQL-Instanz mit kurzlebigen Zugangsdaten,
führt Migrationen aus, richtet synthetische Konten ein und startet danach
den Kestrel-Host im Produktionsmodus auf Loopback. Das Zertifikat bleibt
auf den Test beschränkt. Es gibt keine Systemvertrauensänderung, keinen
physischen Gerätekanal und keine Verbindung zu produktiven Daten.

```bash
set -euo pipefail
umask 077
for mode in default walkthrough
do
  options=()
  if [ "$mode" = walkthrough ]; then options+=(--walkthrough); fi
  out="$QA/$mode-tls"
  python3 -B tests/integration/mobile_personal_https_smoke.py \
    --pg-bin "$PG_ROOT/usr/lib/postgresql/18/bin" \
    --pg-share "$PG_ROOT/usr/share/postgresql/18" \
    --pg-lib "$PG_ROOT/usr/lib/x86_64-linux-gnu" "${options[@]}" > "$out" 2>&1
  grep -c '^ok - ' "$out"
  sha256sum "$out"
done
```

Auf den angegebenen Linux-Bäumen lauteten die SHA-256-Werte der reinen
Prüfausgaben mit LF-Zeilenenden wie folgt. Lauf und Bereinigung müssen
erfolgreich enden. Eine bloße Zeilenanzahl reicht für den Nachweis nicht.

| Ausgabe | SHA-256 |
| --- | --- |
| 17 · beide Standardläufe | `2faae62aa94b440be799554b7b6f7f710cdf2e98c70917cac7c295ff4b24cf09` |
| 20 · Folgebesuche #425 | `d8f8feedab1f7356955b5566c19476b11102422a63bf66ba3de08b31be0a403c` |
| 21 · Folgebesuche und Geräteverzeichnis #359 | `248af8cbf6c77bdc0dc41ef120476245fc1a604a507dfd5813b9fa62354099e1` |

Der Standardlauf prüft beide persönlichen Bereiche, fremde und entzogene
Zuordnung, Namen, zweiten Faktor, serverseitige Abmeldung, simulierten
Sitzungsablauf und die Kontrolle auf bekannte synthetische Geheimnisse.
Im Durchlauf über `MainApp` erzeugt die Python-Testdisposition eine
zusätzliche ausdrückliche Zuordnung. Der Widget-Test öffnet beide
gleich aussehenden Besuche. Dann entzieht die Testdisposition einen davon.
Die App prüft den verbleibenden Besuch und meldet sich ab. Auf #359 kommt der bewusste Abruf
des **leeren** persönlichen Geräteverzeichnisses hinzu. PostgreSQL bestätigt
dabei, dass es keine neue Gerätefreigabe und keine Anwesenheitsquittung
oder Konfliktanforderung gab. Nichtleere Geräteantworten stammen in den
Widget-Tests aus einer isolierten TLS-Fixture. Für eine tatsächliche
Erstregistrierung, reale Android-/iOS-Prozessneustarts oder einen
72-Stunden-Abgleich ist damit keine Abnahme erfolgt.

## Unabhängiger lokaler Abgleich der beiden #359-Zweige

Zum [Zeitprüfungsstand](https://github.com/rygos/CraftOS/commit/ac79da1bd27f95cb6985127f1c902bc71c03362d)
wurden in einem frischen, privaten Testverzeichnis ausschließlich
`apps/mobile/test/fixtures/first_use_trace.dart` und
`apps/mobile/test/first_use_trace_test.dart` aus dem
[separaten Testmodell](https://github.com/rygos/CraftOS/commit/5d8ffb8df28e172b8191bc8b44a33a7a6579ac16)
ergänzt. Die Quellbäume bleiben getrennt. Für die Wiederholung
`apps/mobile` aus dem ersten Baum und ausschließlich diese beiden Dateien
aus dem zweiten Baum mit `git archive` in ein neues, leeres temporäres
Verzeichnis entpacken. Dort den obigen Flutter-Aufbau bis zum
geprüften SQLCipher-Cache verwenden und in `apps/mobile` gezielt starten.

```bash
flutter --suppress-analytics test --no-pub --reporter expanded --concurrency=2 \
  test/first_use_trace_test.dart test/own_device_observation_time_test.dart \
  test/own_device_profiles_page_test.dart test/personal_session_test.dart \
  test/attendance_delivery_attempt_test.dart
```

Die unabhängige QA bestätigte **84 von 84**, ohne Auslassung.
Davon entfielen zehn auf das Modell, drei auf die Zeitprüfung, acht auf
die Geräteansicht, 24 auf Sitzung und Navigation sowie 39 auf Zustellung
und Warteschlange. Alle 154 Quelldateien und der SQLCipher-Prüfwert
blieben unverändert. Die private Testkopie wurde entfernt. Dieser Lauf
verwendete die synthetische TLS-Fixture und SQLCipher. Der echte
Kestrel-Lauf steht getrennt im vorherigen Abschnitt.

## Zusätzlicher isolierter HTTP-Abgleich

Auf dem Zeitprüfungsstand lief außerdem der bestehende
[`verify_mobile_orders`-Abschnitt](../../tests/integration/mobile_orders_smoke.py)
mit der Prüfreihenfolge aus [host_smoke.py](../../tests/integration/host_smoke.py)
über einen lokalen, temporären Treiber. Verwendet wurden der unveränderte
Release-Build, ein isolierter Kestrel-Host im Development-Modus mit
synthetischen Testkonten und eine frische PostgreSQL-18.7-Datenbank.
Der Treiber prüfte die 82 erwarteten Aussagen einzeln in der festgelegten
Reihenfolge, vier dauerhafte Entzüge, die Bereitschaft nach der Prüfung,
bekannte synthetische Geheimnisse in den Protokollen und die Bereinigung.

Im getrennten Lauf bestanden 56 bestehende Auftragsprüfungen und 26
Prüfungen der Online-Bezeichnungen. Nach der Terminverschiebung waren
alte Zuordnung, Detail, Bezeichnungen und Cursor gesperrt. Erst die
ausdrückliche neue Verknüpfung stellte die Sicht wieder her. Die
anschließende Stornierung entfernte sie. Ein früherer Parallelversuch
erreichte bei der Einrichtung der synthetischen Personaldaten die
HTTP-Zeitgrenze vor der ersten fachlichen Prüfung. Für den erfolgreichen
separaten Lauf wurde das lokale Prozessorlimit auch an den Host und
Migrator weitergegeben. Die Fristen und die fachlichen Prüfungen
blieben unverändert. Der vollständige Host-Smoke-Lauf und die Prüfung
eines zusätzlichen Besuchszeitfelds sind davon nicht abgedeckt.

## Ergänzender Durchlauf über die 390-Pixel-Ansicht

In einer separaten, anschließend entfernten Kopie des Zeitprüfungsstands
wurde nur der erste Fall aus
[own_device_profiles_page_test.dart](../../apps/mobile/test/own_device_profiles_page_test.dart)
vorübergehend erweitert. Die persönliche Anmeldung, Auswahl von Mandant,
Gesellschaft, Auftrag und Geräteprofil sowie das verspätete erste
Ladeergebnis blieben erhalten. Die Systembereitschaft kam wie bisher aus
der Fixture. Die persönliche HTTPS-Kommunikation nutzte deren lokalen
TLS-Server. Es wurde kein zusätzlicher Produktcode geladen.

Direkt nach der Auswahl des zweiten Testprofils wurde nochmals geladen.
Die zweite Zeile der neuen Seite meldete bei `expiresAt == serverTime`
fälschlich `active`. Die Ansicht zeigte „Geräteprofile nicht verfügbar.“
und weder Zeilen noch Auswahl oder bisherigen Serverstand. Die nächste
ausdrückliche Abfrage meldete `reauthorization-required` bei einer
Serverzeit eine Mikrosekunde vor `recordedAt`. Die App zeigte den
Hinweis zur erneuten Freigabe und übernahm keine alte Auswahl. Eine
bewusste Auswahl meldete weiterhin fehlende Offline-Freigabe.
Mandantenwechsel und Abmeldung gelangen. Genau vier Geräte-GETs ohne
Query, keine zusätzliche Netzoperation. Dieser ergänzende Einzelfall
bestand lokal. Er zählt weder zur eingecheckten Suite noch zur
unabhängigen 84er-Prüfung.
