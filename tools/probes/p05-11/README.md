# P05-11 · Quellenprüfung zum RapidJSON-Backport (#420)

**Messkandidat für Linux/amd64. Die CI-Sperre bleibt bestehen.** Der [Laborbau](../../../test.sh)
verwendet die abgeleiteten Header nur bei `--routing`. Der ursprüngliche
[Debian-Prüfer](../../ci_debian.py) läuft weiterhin auf dem unveränderten
Debsecan-Datenstrom. Mit dem offenen Befund scheitert der Lauf auch dann,
wenn die Messung der separaten Komponente vollständig ist. Die vorhandenen
Referenzen für die vier Programme und zehn Builddateien gelten unverändert.

## Herkunft und Umfang

- [Debian-Snapshot vom 23.12.2026](https://snapshot.debian.org/archive/debian/20261223T060000Z/),
  Sid, `rapidjson-dev` 1.1.0+dfsg2-7.8, Architektur `all`. Die Probe prüft die
  beiden Debian-Archivsignaturen (12 und 13) von InRelease und folgt den SHA-256-Verweisen über Packages
  und Sources zu Binär- und Quellarchiven. Das ist ein historischer Herkunftsnachweis.
  Die vollständige Debian-Patchfolge auf der Originalquelle muss dieselben 35 Header
  wie das [festgelegte Eingabepaket](../../../infrastructure/routing/sources.lock) liefern.
- [NixOS #604580](https://github.com/NixOS/nixpkgs/pull/604580) wurde in Staging
  integriert. Seine [Patchdatei](https://github.com/NixOS/nixpkgs/blob/d2c2109b97bcbec90bdfc4a7bbc3e7d14d549147/pkgs/by-name/ra/rapidjson/CVE-2026-151564.patch)
  muss auf der neueren Tencent-Basis `297637bc` die exakte Datei von
  [PR #2432](https://github.com/Tencent/rapidjson/pull/2432) bei `1e180061` ergeben.
  Upstream und [NixOS #607586](https://github.com/NixOS/nixpkgs/pull/607586) waren am
  27.12.2026 noch offen. Die Debian-Quelle hat anderen Kontext beim Objekthash.
  [Der lokale Patch](rapidjson.patch) übernimmt ausschließlich dieselben zwei
  Zeilenersetzungen in `schema.h`. Exakte Vorher-/Nachher-Hashes, eine unabhängige
  Anwendung der Zeilenersetzungen und das vollständige Headerinventar sichern den Vergleich.
- Die beiden Multiplikationen erfolgen nach der Erweiterung auf `size_t`. Bei
  unverändertem 32-Bit-`SizeType` und LP64 passen beide rechnerischen Obergrenzen
  in `size_t` und `ptrdiff_t`. Ein maskierter UTF-8-Pfadbestandteil umfasst höchstens
  8 589 934 591 Bytes, die 64-Bit-Hashpaare höchstens 68 719 476 720 Bytes. [check.cpp](check.cpp) prüft diese
  Ausdrucksgrenzen zur Übersetzungszeit. Die Laufzeitfälle verwenden nur kleine,
  synthetische Dokumente. Es gibt keine Aussage über tatsächlich verfügbaren Speicher
  oder andere Architekturen.
- Der unveränderte [Debian-Tracker](https://security-tracker.debian.org/tracker/CVE-2026-151564)
  führt die Eingabe weiter als betroffen. Für die übrigen fünf Einträge müssen
  Debian-Fixversion, Quellpatch und zugehörige unveränderte Header zusammenpassen.

| Debian-Eintrag | Erste korrigierte Revision laut Sid | Unveränderte Header in der Patchserie |
| --- | --- | --- |
| CVE-2024-38517 | 7.4 | reader.h |
| CVE-2024-39684 | 7.7 | reader.h |
| CVE-2026-116620 | 7.7 | encodings.h |
| CVE-2026-124586 | 7.8 | internal/diyfp.h und internal/strtod.h |
| CVE-2026-137415 | 7.8 | writer.h |

## Wiederholung im isolierten Prüfstand

Nur mit vorhandenem Python 3, GnuPG, dpkg,
curl, tar, patch und C++20-Compiler auf einem vertrauenswürdigen Linux/amd64-Prüfrechner.
Die beiden festgelegten Archivschlüssel stammen von Debian. GnuPG verwendet dafür
ein leeres privates Verzeichnis. Die Befehle installieren nichts.

```sh
probe=tools/probes/p05-11
work=$(mktemp -d)
python3 -B "$probe/preflight.py" "$work/run"
python3 -B "$probe/negative.py" "$work/run"
```

Für den optionalen Komplettbau der vier lokalen Programme ersetzt
`python3 -B "$probe/native.py" "$work/run" "$archives" "$prefix"` den ersten Python-Aufruf.
`archives` enthält die vier Ubuntu-Dateien aus sources.lock. `prefix` bezeichnet den
privaten Compiler-/Bibliothekspräfix mit den Entwicklungsabhängigkeiten aus prepare.sh.
Compiler, CMake, Ninja, Systemheader, Linker und Bibliothekspfade müssen im Prüfstand
bereitstehen. Das Skript prüft die Archivbytes, übersetzt in einem neuen Verzeichnis,
vergleicht Compilerabhängigkeiten und Linkerkarten und misst die vier Programme.
Die gemessenen lokalen Hashes dürfen niemals OCI-Referenzen ersetzen.

Unter `inputs/` bleiben Originale und der neu per HTTPS geladene Debsecan-Datenstrom
erhalten. `vendor.json` enthält seine Prüfsumme, Last-Modified und alle sechs Rohzeilen.
Der vollständige Transfer, die Struktur und das bekannte RapidJSON-Profil müssen stimmen.
Eine fehlende Zeitangabe, mehr als sechs Stunden Alter, geänderte oder zusätzliche
Zuordnungen oder Meldungen erfordern neue Prüfung. Der Feed ist keine signierte
Vollständigkeitsgarantie des Herausgebers. Auch der Imageabgleich verlangt frische Daten.

`candidate/` erhält Kontrollfelder, Copyright und CMake-Dateien unverändert sowie
das ursprüngliche license.txt. `headers.cdx.json` trennt das Debian-Paket vom
eigenständigen `craftos-rapidjson-headers`-Stand `backport.1`, mit Einzelhashes
für beide Headerbäume. `source.json` ordnet Patches, Herkunft und Funktionstest zu.
Der Lizenztext erwähnt JSON_checker. Debian schließt dessen Dateien laut
`Files-Excluded: bin/jsonchecker/*` aus. Der Lizenzhinweis bleibt erhalten.
Die MIT- und BSD-3-Clause-Hinweise der Header gelten weiter.

## Getrennte Prüfung der Images

1. Im [Containerbau](../../../infrastructure/routing/Containerfile) wird ausschließlich die
   Compilerkopie geändert. [rapidjson.sh](../../../infrastructure/routing/rapidjson.sh)
   vergleicht beide Headerbäume und führt vor dem Kartenimport den Schema- und
   Schreibtest netzlos aus. Die drei betroffenen OSRM-Übersetzungseinheiten
   verwenden zusammen 20 unveränderte Header. Der Schematest benötigt 25 einschließlich
   `schema.h`, die regionale Prüfung 18. Nur der vollständige Abgleich kann die
   Korrektur am ungenutzten Header für dieses Image belegen.
2. Zwei getrennte, frische Linux/amd64-Runner bauen jeweils das Ziel `build`
   ohne Cache. [stage.py](stage.py) liest direkt aus dieser Image-ID die beiden
   Headerbäume, das Eingabepaket, die CMake-Dateien, den Compiler einschließlich
   C++-Frontend und alle vier Programme. Die beiden Compilerhashes stammen aus dem
   signierten Ubuntu-Snapshot vom 23.12.2026, `resolute/main`,
   `g++-15-x86-64-linux-gnu` 15.2.0-16ubuntu1. Kopierte Programme werden auf dem
   Runner ausschließlich als Dateien untersucht. Anschließend startet der
   [reguläre Labortest](../../../tests/integration/local_lab_smoke.py) die
   Anwendung mit und ohne Routing. Das Laufzeitimage wird über die tatsächlich
   gestartete ID identifiziert. Die Beobachtung verknüpft Graphnachweis,
   Dateinamen, Prüfsummen, geladene Bibliotheken und Schichten.
3. [ci_scan.sh](../../ci_scan.sh) prüft die beiden Basisimages, das gestartete
   Image und beide nativen Paketkataloge. [verify_image.py](verify_image.py)
   rekonstruiert die Header unabhängig, prüft die echte Compilerbelegung und
   erstellt die getrennten Komponenten im CycloneDX-Bericht. Zusätzlich prüft
   [reconcile.py](reconcile.py) den [Tracker-Export](https://security-tracker.debian.org/tracker/data/json)
   und Debsecan. Beide Veröffentlichungen stammen von Debian. Bei fehlenden,
   veralteten, zusätzlichen, umbenannten oder geänderten RapidJSON-Einträgen ist
   eine neue Prüfung nötig, auch bei einem neu als behoben gemeldeten Eintrag.
4. [receipt.py](receipt.py) schreibt erst nach den fünf Scans, Bestands- und
   Schwellenprüfungen eine vorläufige `routing-measurement.json`. Dabei muss die
   Trivy-Datenbank höchstens 24 Stunden alt und vor höchstens sechs Stunden
   geladen sein. `UpdatedAt` darf nicht nach `DownloadedAt` liegen, `NextUpdate`
   muss noch ausstehen. Der anschließende ursprüngliche Paketabgleich bleibt
   verbindlich. Ein Teilbericht oder eine Messdatei erteilt keine Freigabe.

Nach Prüfung der Herkunft und Prüfsummen der zwei QA-Archive im exakt gemessenen
Checkout die entpackten Berichte in der Reihenfolge Docker, Rootless Podman vergleichen.

```sh
python3 -B tools/probes/p05-11/stage.py compare "$docker_reports" "$podman_reports"
```

Der Vergleich verlangt erneut die vollständigen Messdaten und identische native
Ergebnisse. Die Image-IDs und Schichten werden je Engine getrennt geprüft.
Vor einer Freigabe bleiben die unabhängige Nachprüfung, die Entscheidung über
die gemessenen Referenzen und der vollständige grüne reguläre CI-Lauf erforderlich.
Sobald Debian eine korrigierte Version ausliefert, die neue signierte Paketkette
mit allen Fixständen prüfen, den Backport entfernen und beide Builds wiederholen.
