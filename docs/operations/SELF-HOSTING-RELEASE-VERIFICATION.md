# Signierte synthetische Installationspakete offline prüfen

[#411](https://github.com/rygos/CraftOS/issues/411) · [#414](https://github.com/rygos/CraftOS/pull/414) · M35 · P19-13, P19-14, P19-17

**Nur für isolierte Tests.** `./install.sh verify-release` prüft die
Signaturen für Herkunft und gesonderte Zustimmung zu **genau einem**
synthetischen Release-/Installer-Paar. Ein Erfolg erlaubt weder Installation
noch Versionswechsel, Wiederherstellung, Feldtest oder Produktivbetrieb.
Der Befehl erzeugt keine Schlüssel, veröffentlicht nichts und lädt oder startet
keine Paketimages. Reale Signaturen und Schlüssel sind nicht freigegeben.

Die [private Ablage](SELF-HOSTING-STAGING.md) und ihr
[Kandidatenindex](SELF-HOSTING-BUNDLE.md) behalten das Profil
`candidate-only`. [`verify-pair`](SELF-HOSTING-PAIRING.md) vergleicht weiterhin
eine externe Bestandskarte samt Sicherungskopie. Es nimmt keine Signaturprüfung
vor. `verify-release` öffnet weder Bestandskarte noch Sicherung.

## Getrennter Prüfcontainer für den synthetischen Entwurf

Für [#411](https://github.com/rygos/CraftOS/issues/411) ist die getrennte
Vorabbereitstellung gewählt. Der [Identitätsvergleich](../../tools/installer_verifier.py)
läuft ausschließlich im Entwicklungsprüfstand. Er ist noch nicht an
`install.sh` angeschlossen. Auf dem Zielhost entsteht keine Python-Abhängigkeit.

Der Betreiber legt die Prüferidentität vor Erhalt des Pakets fest und
bezieht die aktuellen Sollwerte für den Vorgang unabhängig von der Lieferung.
Dazu gehören lokale Engine, SHA-256 von
Startskript, Prüferquelle, Laufzeitschicht, OCI-Konfiguration, einzelnem
Plattformmanifest und Herkunftsbeleg sowie die sieben Argumente des Prüfers.
Die Konfigurations-ID ist das erste dieser Argumente. Der Herkunftsbeleg
bindet die geprüften Komponenten an die Prüfsumme des getrennten Baunachweises.
Keinen Sollwert aus dem Paket oder dem beobachteten Iststand ableiten.

Das synthetische Profil vergleicht kanonische JSON-Bytes für Linux/amd64,
eine undurchsichtige unkomprimierte Testschicht und eine exakt rekonstruierte
USTAR-Schicht für `/opt/craftos/verify.py`. Die Testschicht und der Baunachweis
dürfen je höchstens 1 MiB umfassen. Die normalisierte Beobachtung vor dem
Start muss zu den effektiven lokalen Identitäten, Schutzvorgaben und allen
Argumenten passen. Die [Tests](../../tests/project/test_installer_verifier.py)
verwenden ausschließlich synthetische Beobachtungen.

Der Vergleich führt nichts aus. Er belegt weder die Herkunft des Nachweises
noch die tatsächliche Engine-Konfiguration, die Laufzeitpakete oder die
Aktualität des externen Kontrollstands. Er ersetzt keine der nachfolgenden
Prüfungen. Vor einem Einsatz fehlen eine unabhängig geprüfte Erhebung am
konkreten lokalen Image und am erzeugten Container, der sichere Übergang
zum Start sowie Widerruf, Ersatz und die Betriebsnachweise.

## Was unabhängig vorliegen muss

1. Separat geprüfte [install.sh](../../install.sh), vertrauenswürdige lokale
   Systemwerkzeuge, Uhr und Engine. Nur Linux x86_64, normaler Benutzer,
   Bash, GNU/Linux-Werkzeuge einschließlich `flock`, `find`, `dd` und
   `timeout`. Lokale Docker Engine ab 28 oder lokales Rootless-Podman.
   Keine Python-, OpenSSL-, .NET- oder SDK-Installation auf dem Zielhost.
2. **Vor** Erhalt des Pakets einen unabhängig geprüften, bereits lokal
   verfügbaren Prüfcontainer und dessen vollständige Konfigurations-ID
   festlegen. Weder Installer noch Verifikationscode noch ID aus der
   Lieferung verwenden. Kein Tag, Registry-Abruf, Download oder Fallback.
3. Über einen getrennt geschützten Weg den öffentlichen Testanker und
   seinen SHA-256, den zugehörigen signierten Schlüsselstatus, den
   **aktuellen** externen Prüfstand und dessen SHA-256 erhalten.
   Die unabhängige Kontrollstelle muss den bisher akzeptierten Stand
   einschließlich aller Schlüsselgenerationen monoton und gegen Zurücksetzen
   geschützt führen. Keine Sollwerte aus einer Kopie auf dem Paketmedium
   ableiten. Die Dateirechte allein garantieren keine unabhängige Herkunft.
4. Installations-ID, Engine, HTTPS-Port, beide vollständigen Git-Revisionen
   und Index-Digest aus den unabhängigen Sollunterlagen übernehmen. Die
   Ablage muss bereits vollständig sein. Bei fehlendem oder zweifelhaftem
   Prüfstand, Uhrzeit, Verifikationswerkzeug oder Widerrufswissen anhalten.

Fünf getrennte, private, unveränderliche Verzeichnisse verwenden. Alle Pfade
absolut und kanonisch ohne Links, Verzeichnisse 0700 und einfach verknüpfte
reguläre Dateien 0600, jeweils im eigenen Besitz. Keine leeren Dateien,
versteckten Zusätze, fremden Schreiber oder parallelen Änderungen.

| Ordner | Genau diese Eingaben |
| --- | --- |
| `STATE` | Vollständiges [Stage-Format](SELF-HOSTING-STAGING.md) mit acht Dateien in `candidate/` und dessen Unterordnern |
| `MEDIA` | `release.bundle`, `installer.bundle`, `release.manifest`, `provenance.bundle`, `approval.bundle` |
| `PROOF` | `release.v1`, `tests.evidence`, `scan.evidence`, `sbom.evidence`, `licences.evidence` |
| `TRUST` | Unabhängig hinterlegter `anchor.pub`, `status.v1`, `status.sig` |
| `CHECKPOINT` | Nur der unabhängig geschützte aktuelle Prüfstand `current.v1` |

```bash
./install.sh verify-release --engine "$ENGINE" --state-dir "$STATE" \
  --installation "$INSTALLATION_ID" --https-port "$HTTPS_PORT" \
  --revision "$EXPECTED_REVISION" --expected-index-sha256 "$EXPECTED_INDEX_SHA256" \
  --installer-revision "$EXPECTED_INSTALLER_REVISION" \
  --media-dir "$MEDIA" --proof-dir "$PROOF" --trust-dir "$TRUST" \
  --checkpoint-dir "$CHECKPOINT" --expected-checkpoint-sha256 "$EXPECTED_CHECKPOINT_SHA256" \
  --expected-anchor-sha256 "$EXPECTED_ANCHOR_SHA256" --verifier-sha256 "$VERIFIER_CONFIG_SHA256"
```

Alle SHA-256-Argumente enthalten genau 64 kleine Hex-Zeichen ohne Präfix.
Exitcode 0 bestätigt den Vergleich zum Prüfzeitpunkt. Bei Fehler die
Bestände isoliert halten und die Ursache anhand der unabhängigen Unterlagen
klären. Keine Prüfung deaktivieren oder durch einen schwächeren Befehl
ersetzen. Keine privaten Pfade, Rohdaten oder Schlüssel weitergeben.

## Sicherheitsgrenze der Ausführung

Der Aufruf sperrt den Zustandsordner für kooperierende Aufrufe, prüft
Dateigrenzen und die Bindung der Prüfprogramm-ID an den separat gepinnten
Prüfstand vor der Ausführung. Er prüft die vollständige Ablage einschließlich
der sechs Dateien, beider Build-Metadatenpaare, Index und Installationsbeleg
erneut. Die abschließende Identitätskontrolle erkennt beobachtbare Änderungen.
Sie bietet keinen atomaren Schutz gegen böswillige gleichzeitige Hostzugriffe
oder einen späteren Austausch. Vor einer späteren Verwendung erneut geschützt
prüfen.

Nur der vorab festgelegte Hilfscontainer darf laufen. Ein leeres privates
Clientprofil und feste lokale Endpunkte verhindern die Übernahme eines
Remote-Kontexts. Ausschließlich dieser Prüfmodus akzeptiert zusätzlich den
systemverwalteten Docker-Socket über den Standardlink auf
`/run/<Anbieter>/docker.sock` unter nicht beschreibbaren Systemverzeichnissen.
Die effektive Image-ID, die eigene Markierung und das Fehlen von
Daten-Mounts werden am angelegten Container **vor** dem Start kontrolliert.
Keine Hostverzeichnisse oder Engine-Sockets im Container. Kein Pull, kein
Netzwerk, keine zusätzlichen Capabilities, keine Privilegienerhöhung,
schreibgeschütztes Root-Dateisystem, UID/GID 1654, höchstens 64 Prozesse,
kein Containerlog. Die Paketbytes gehen über die Standardeingabe.
Nur die feste Antwort mit Exitcode 0 und bestätigtem Containerende zählt.
Nur den selbst angelegten und markierten Container entfernen. Bei unklarer
Bereinigung den privaten Prüfstand prüfen und niemals pauschal aufräumen.

## Festes synthetisches Prüfprofil

Die [Testdaten](../../tests/integration/test_installer_release.py) zeigen
die vollständige Feldreihenfolge. Der [Prüfer](../../tools/installer_release.py)
verlangt bytegenaue ASCII-Zeilen mit LF einschließlich des letzten LF.
Keine doppelten, unbekannten oder umsortierten Felder. Fester Geltungsbereich
`synthetic-only`, `rygos/CraftOS`, Kanal `synthetic`, `linux/amd64`.
Git-Revisionen haben 40 kleine Hex-Zeichen, keine Null-Revisionen, Refs oder
Tags. Versionen sind drei numerisch verglichene Dezimalteile von 0 bis 999999
ohne führende Nullen. Sequenz, Generation und UTC-Sekunden sind positive
Dezimalzahlen bis zehn Stellen ohne führende Nullen. Nur die ausdrücklich
leere Historie enthält `last_sequence=0`.

- `current.v1` bindet Prüfprogramm, Installations-ID, Anker, Ankerstatus und
  Gültigkeit, Beobachtungs- und Ablaufzeit, SHA-256 des Schlüsselstatus,
  vollständige Historie beider Signiererrollen, Versionshistorie
  und exakt die drei SHA-256 von `release.v1`, Herkunfts- und Zustimmungsbeleg.
  Der Prüfstand gilt höchstens 24 Stunden ab Beobachtung. Das ist eine
  synthetische Testgrenze. Anfang eingeschlossen, Ablauf ausgeschlossen.
  Sowohl zu Beginn als auch nach dem letzten Byte muss die Zeit zulässig sein.
  Eine beobachtete Rückwärtsbewegung währenddessen sperrt die Prüfung.
- Der 32-Byte-Testanker verifiziert die [Ed25519-Signatur](https://cryptography.io/en/latest/hazmat/primitives/asymmetric/ed25519/)
  `status.sig` über die exakten Bytes von `status.v1`. Dieser Status legt
  Anker-ID, Generation, gemeinsamen Gültigkeitsbereich, zwei getrennte
  öffentliche Ed25519-Schlüssel und ihren jeweiligen Status fest.
  Vor jeder Verwendung eines der drei öffentlichen Schlüssel verlangt der
  Prüfer die [Punktprüfung von libsodium](https://doc.libsodium.org/advanced/point-arithmetic).
  Nur kanonische Punkte der Hauptuntergruppe sind zulässig. Identität und
  Punkte kleiner Ordnung sind gesperrt. Fehlt die Bibliothek, die Funktion
  oder eine erfolgreiche Initialisierung, scheitert die Prüfung.
  Nur `active` ist zulässig. Keine Rollengleichheit oder Wiederverwendung
  des Ankers als Signierer. Schlüssel-IDs sind SHA-256 der öffentlichen
  Rohbytes. Ein Schlüsselwechsel erfordert den genau nächsten Generationsstand,
  einen neu signierten und separat bestätigten Status sowie die passende
  Paketsignatur. Kein Rollentausch, kein Ankerwechsel durch das Paket und
  kein Ausweichen auf alte Schlüssel.
- `release.v1` bindet beide Signierer, Generation, Sequenz, Gültigkeit,
  Release- und Installer-Versionen, beide Commits sowie SHA-256 des Indexes,
  des [Medienmanifests](SELF-HOSTING-PAIRING.md), beider Pakete und aller
  vier Nachweisdateien. Die Versionsfelder des unveränderten Medienmanifests
  bleiben die vollen Revisionen. Der Prüfstand wählt über den Digest des
  signierten Dokuments genau dieses Versionspaar aus. Andere gültig signierte
  Lieferungen genügen nicht.
- Ein Block `F(x)` besteht aus der positiven dezimalen Bytezahl ohne führende
  Nullen, LF und genau den unveränderten Bytes von `x`. Auf die ASCII-Zeile
  `craftos-origin-v1` samt LF folgen `F(release.v1)` und `F(release.manifest)`.
  Die Ed25519-Signatur darüber ist `provenance.bundle`. Für `approval.bundle`
  folgt auf die ASCII-Zeile `craftos-approval-v1` samt LF dieselbe Blockfolge
  und unmittelbar die rohe Herkunftssignatur. Alle Signaturen sind genau
  64 Bytes. Es gibt keine Algorithmusauswahl oder eingebettete Vertrauenskette.
- `release.bundle` enthält nach der ASCII-Zeile
  `format=craftos-synthetic-images-v1` nacheinander die Rollen
  `backend`, `cache`, `maintenance`, `objects`, `postgres`, `scanner`.
  Pro Rolle folgen die Zeile `role=<Rolle>`, dann `F(Layer)`,
  `F(Konfiguration)`, `F(Manifest)`. Der Prüfer bildet die kanonischen
  JSON-Bytes für die Testkonfiguration und das OCI-Plattformmanifest aus
  Rolle, Revision, Linux/amd64 und den tatsächlichen Layerbytes neu. Er prüft
  Größen, Layerdigest, Konfigurations-ID, Manifestdigest und alle Einträge
  in `release.manifest`. Er entpackt kein Archiv und interpretiert keine
  fremden JSON-Pfade. Das ist ein enges Metadatenprofil für inerte Tests.
  Es prüft weder die innere Struktur des separat gehashten Backend-OCI-Archivs
  noch geladene Engine-IDs, einen lauffähigen Installer oder die fachliche
  Aussage der Scan-, Test-, SBOM- und Lizenzberichte.

Dokumente und Medienmanifest sind auf je 4096 Bytes, Nachweise und einzelne
Testlayer auf je 1 MiB, Testkonfiguration und Plattformmanifest auf je
4096 Bytes, das synthetische Release-Bundle auf 8 MiB und das unverändert
gehashte Installer-Bundle auf 8 GiB begrenzt. Es gelten weiterhin die
[Grenzen der Ablage](SELF-HOSTING-STAGING.md). Der Containerstart mit
Datenübertragung hat ein Zeitlimit von 180 Sekunden. Diese Prüflimits
sagen nichts über zulässige Betriebsgrößen aus.

### Schlüsselwechsel und Stilllegung

Nach `status_sha256` enthält der unabhängige Prüfstand zwingend
`key_history=all-from-1-v1`, `previous_epoch=N` und genau die aufsteigenden
Zeilen `signers_1` bis `signers_N`. In jeder Zeile stehen nach dem
Gleichheitszeichen die zwei SHA-256-IDs für Herkunft und Zustimmung in
dieser Reihenfolge, getrennt durch ein einzelnes Komma. Die erste Zeile
belegt die anfänglich unabhängig bestätigte Rollenverteilung. Auch bei
leerer Installationshistorie ist die gesamte Schlüsselhistorie erforderlich.
Frühere Testprüfstände mit nur dem letzten Schlüsselpaar werden abgewiesen.

Ein unverändertes Rollenpaar behält seine Generation. Ein Wechsel einer
oder beider Rollen erhöht sie genau um eins. Jeder Schlüssel darf nur
ununterbrochen in derselben Rolle verbleiben. Sobald er abgelöst wurde,
ist er für **beide** Rollen in allen späteren Generationen gesperrt.
Der Prüfer wendet diese Regeln auf alle historischen Übergänge und auf
das aktuell vorgeschlagene Paar an. Die vorherige externe Historie und
der separat bestätigte neue Status müssen gemeinsam vorliegen.

Das synthetische Format erlaubt höchstens 16 Generationen innerhalb der
4096 Bytes. Ein weiterer Wechsel sperrt die Prüfung. Die Historie darf
weder abgeschnitten noch neu begonnen werden. Längere Historien und
Ankerwechsel erfordern jeweils eine gesonderte Entwurfsentscheidung.
Die externe Stelle muss Vollständigkeit und Aktualität der
Historie sichern. Einen vollständig ersetzten oder zurückgesetzten
Prüfstand samt unabhängigem Sollwert kann die Offline-Prüfung nicht erkennen.

### Wiederholung und Rückfall

Bei `history=empty` muss der unabhängige Prüfstand eine leere Historie
ausdrücklich bestätigen. Nur Sequenz 1 ist dann zulässig. Bei
`history=installed` gelten die vollständigen bisherigen Versionsangaben,
Release-Commit und Index sowie Installer-Commit und Artefakt-Digest. Der
Prüfer verlangt exakt die nächste Sequenz, eine größere Release-Version,
geänderten Release-Commit und Index und keinen Installer-Downgrade.
Dieselbe Installer-Version erfordert unveränderten Commit und unveränderte
Bytes. Eine höhere Installer-Version erfordert beides geändert.

Eine erneut vorgelegte bereits akzeptierte Sequenz wird am aktuellen
externen Stand abgewiesen. Die rein lesende Prüfung desselben noch
ausstehenden Vorgangs ist wiederholbar. **Sie verbraucht keine Freigabe und
schreibt keine Historie fort.** Wer auch die unabhängig geschützten
Sollwerte oder die Uhr zurücksetzen kann, liegt außerhalb dieser Kontrolle.
Eine Offline-Prüfung kennt keinen nach der Beobachtung neu ausgesprochenen
Widerruf. Ohne gesicherte aktuelle Kontrollkopie anhalten. Die dauerhafte,
gegen Rücksetzen geschützte Fortschreibung bei Aktivierung und Schlüsselwechsel,
eine belastbare Zeitquelle, echte Schlüsselverwahrung und Verteilung,
Widerrufsdienst, Ankerrotation und eine explizite Ausnahmeentscheidung
für isoliertes Restore eines älteren Pakets bleiben offen. Niemals für ein
Restore die Historie zurücksetzen.

## Synthetische Prüfung und offene Entscheidungen

Nur im isolierten Entwicklungs- oder CI-Prüfstand mit `python3-cryptography`
und Sicherheitsupdates für `libsodium23` ausführen. Im Prüfimage muss
`/usr/lib/x86_64-linux-gnu/libsodium.so.23` aus der unabhängig geprüften
Laufzeit stammen. Vor Bereitstellung die Korrektur für CVE-2025-69277
anhand des vollständigen Paketstands prüfen. Mindeststand für
[Ubuntu 24.04](https://ubuntu.com/security/CVE-2025-69277) ist
`1.0.18-1ubuntu0.24.04.1`, für
[Debian 13](https://security-tracker.debian.org/tracker/CVE-2025-69277)
`1.0.18-1+deb13u1`. Die Bibliotheksversionsnummer allein belegt das
Distributionsupdate nicht. Auf dem Zielhost wird nichts installiert.
Die Tests erzeugen flüchtige Ed25519-Schlüssel im Prozess, speichern keine
privaten Schlüssel und entfernen die eigenen temporären Dateien.
Die erste Suite nutzt echte
Kryptografie und einen Engine-Ersatz. Der zweite Aufruf verlangt die
tatsächliche lokale Engine und ein zuvor geprüftes Testimage.

```bash
/usr/bin/python3 -I -B tests/integration/test_installer_release.py -v
/usr/bin/python3 -I -B tests/integration/installer_release_verification.py \
  --engine "$ENGINE" --verifier-sha256 "$VERIFIER_CONFIG_SHA256"
```

Der [Engine-Test](../../tests/integration/installer_release_verification.py)
modelliert eine übertragene Ablage mit dem echten Indexgenerator. Er ruft
`install.sh verify-release` auf und prüft Rückgabewert sowie unveränderte
Eingaben auch bei Fehlern. Der Aufruf setzt im isolierten Testimage
`/usr/bin/python3 -I -B /opt/craftos/verify.py` voraus. Dort muss exakt der
separat geprüfte [Quellstand](../../tools/installer_release.py) mit einer
unabhängig geprüften Laufzeit samt `cryptography`, `ctypes` und dem
aktualisierten `libsodium23` liegen. Das Image darf
keine impliziten Volumes benötigen. Weder Prüfimage noch Schlüssel oder
Sollwerte sind im Projekt voreingestellt. Die normale CI führt die erste
Suite im Backend-Job mit unverändertem `contents: read` aus. Sie signiert
keine echten Artefakte und veröffentlicht keine Attestierungen.

Für einen [einmaligen lokalen Lauf mit Rootless-Podman](../testing/P19-14-OFFLINE-VERIFICATION.md)
gibt es einen separaten, an den geprüften Quellstand gebundenen QA-Aufruf.
Das dort kurzzeitig erzeugte Testimage darf nicht für den Betrieb verwendet werden.

**Vor einer betrieblichen Nutzung gesondert entscheiden und prüfen**

1. Ein kleines, getrennt gebautes, geprüftes und freigegebenes
   Verifikationsimage auf einem unabhängigen Weg vorinstallieren. Vertrauensanker,
   Image-Plattformmanifest, Konfigurations-ID, Produktionsprüfer und
   Startskript außerhalb der Paketlieferung verankern. Erneuerung und
   Widerruf des Prüfers selbst sowie Offline-Wiederbereitstellung auf
   einem leeren Ersatzsystem testen.
2. Als zurückgestellte Alternative ein separat verwahrtes und verifiziertes
   schreibgeschütztes Prüfmedium mit eigener Laufzeit und Prüfer verwenden. Die Lieferung
   nur lesend zuführen. Die Übergabe des Ergebnisses an die Installation
   an genau dieselben Bytes und den aktuellen Prüfstand binden. Auch hier
   bleiben Aktualisierung und Widerruf des Prüfmediums erforderlich.

Beide Wege benötigen gesonderte Festlegungen zu Verantwortlichen,
Schlüsselverwahrung, Rollentrennung, Freigabe und unabhängiger Kontrolle.
Die aktuelle Versuchsanordnung trifft keine Entscheidung für den Betrieb.
[BL-004](../project/BLOCKERS.md#bl-004--container-images-produktionssperre-bleibt-bestehen),
[#420](https://github.com/rygos/CraftOS/issues/420), die vier regulären
[CI-Jobs](CI.md), unabhängiges Review, reale Tests beider Engines und der
vollständige [Offline-Wiederanlauf](SELF-HOSTING-PAIRING.md) mit einem
aufbewahrten, lauffähigen und tatsächlich freigegebenen Release bleiben
verbindliche offene Prüftore.
