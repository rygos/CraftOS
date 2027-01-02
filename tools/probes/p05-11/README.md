# P05-11 · Quellenprüfung zum RapidJSON-Backport (#420)

**Prüfkandidat für Linux/amd64. Die reguläre CI und die unabhängige Prüfung stehen aus.**
Der [Laborbau](../../../test.sh) verwendet den abgeleiteten Headerbaum nur bei
`--routing`. Der [Debian-Prüfer](../../ci_debian.py) weist das Originalpaket
weiterhin zurück. Nur die getrennte Komponente `craftos-rapidjson-headers`
in Version `backport.1` hat einen eigenen [Quellnachweis](qualify.py).
Die Referenzen für die vier Programme und zehn Builddateien bleiben unverändert.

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
2. Die [reguläre CI](../../../.github/workflows/ci.yml) baut das Ziel `build`
   mit [Rootless Podman ohne Cache](build_stage.sh). Der
   [Labortest](../../../tests/integration/local_lab_smoke.py) startet die Anwendung
   mit und ohne Routing. Für den Vergleich liest [stage.py](stage.py) aus der
   separaten Build-ID die beiden Headerbäume, das Eingabepaket, die CMake-Dateien,
   den Compiler einschließlich C++-Frontend und alle vier Programme. Die beiden
   Compilerhashes stammen aus dem signierten Ubuntu-Snapshot vom 23.12.2026,
   `resolute/main`, `g++-15-x86-64-linux-gnu` 15.2.0-16ubuntu1. Kopierte Programme
   werden auf dem Runner ausschließlich als Dateien untersucht. Maßgeblich für
   das Laufzeitimage ist die im Browser- und HTTP-Test gestartete ID.
3. [ci_scan.sh](../../ci_scan.sh) prüft die beiden Basisimages, das gestartete
   Image und beide nativen Paketkataloge. [verify_image.py](verify_image.py)
   rekonstruiert die Header unabhängig, prüft die echte Compilerbelegung und
   erstellt die getrennten Komponenten im CycloneDX-Bericht. Zusätzlich prüft
   [reconcile.py](reconcile.py) den [Tracker-Export](https://security-tracker.debian.org/tracker/data/json)
   und Debsecan. Beide Veröffentlichungen stammen von Debian. Bei fehlenden,
   veralteten, zusätzlichen, umbenannten oder geänderten RapidJSON-Einträgen ist
   eine neue Prüfung nötig, auch bei einem neu als behoben gemeldeten Eintrag.
4. Die [reguläre CI](../../../docs/operations/CI.md#datenstand-der-regulären-trivy-scans)
   bindet alle fünf Scans an denselben vor höchstens sechs Stunden geladenen
   Herausgeberstand. Nur mit diesem aktuellen Nachweis führt ein überschrittener
   Veröffentlichungstermin oder ein Alter über 24 Stunden zur Warnung.
   Ohne diesen Nachweis verlangt [receipt.py](receipt.py) weiterhin höchstens
   24 Stunden seit `UpdatedAt` und einen noch ausstehenden Termin `NextUpdate`.
   [qualify.py](qualify.py) gleicht die Scans mit den Stücklisten,
   dem realen Prozess, den ELF-Abhängigkeiten und den Buildbelegen ab. Ausschließlich
   die konkret erwartete Zurückweisung der Debian-Originalquelle ist mit diesem
   Profil vereinbar. Diese Zurückweisung bleibt im Bericht als `blocked` sichtbar.
   Die abgeleitete Komponente erfordert zusätzlich die vollständige Beweiskette
   für alle sechs Befunde am aktuellen Image.

## Debian-Bugverweis vom 28.12.2026 (#420)

Der [Debian-Diff vom 28.12.2026, 16:24 UTC](https://salsa.debian.org/security-tracker-team/security-tracker/-/commit/f0fea6a1ec7aa4d1ec8eaf38e51f9910245b51d8)
ergänzt bei `CVE-2026-151564` den [Bug #1159518](https://bugs.debian.org/1159518).
Im vollständigen `rapidjson`-Objekt ist ausschließlich das ganzzahlige Feld
`debianbug` mit dem Wert `1159518` hinzugekommen. Alle sechs Meldungen behalten
ihre Einstufungen. Sid führt weiterhin `1.1.0+dfsg2-7.8` mit fünf behobenen
Meldungen und dieser offenen Meldung. Das Original bleibt gesperrt.

| Last-Modified des Tracker-Exports (28.12.2026 UTC) | SHA-256 des gesamten Exports | SHA-256 des kanonischen `rapidjson`-Objekts |
| --- | --- | --- |
| 01:12:39 | `3b6cf1d5449a43495897217a9f1ef10574ef5574a55da48ee4d01341319bfa96` | `bfcb3761549accad887dc92d6ba0f638d5c6ee266e5079ef4da22ed295973401` |
| 16:45:28 | `c5f778628db40bd8ad955a1da1e99f425d0939fea8a1c342d3929e7dbfe2abcf` | `579383e0bed2acbf674516fc4b4757218fee17d06a0e7c084e8fedf43d48fed4` |

Die Export-Hashes dokumentieren die beiden Beobachtungen. [reconcile.py](reconcile.py)
akzeptiert nur das zweite vollständige Objekt einschließlich aller Suites.
Auch eine ältere Cache-Antwort ohne Bugverweis sperrt die Prüfung. Die neue
Referenz allein qualifiziert kein Image. Dafür bleibt der vollständige Nachweis
in der regulären CI erforderlich.

## Nachvollziehen und Ablösen der Referenzen

Die [einmalige Doppelmessung](https://github.com/rygos/CraftOS/actions/runs/52198928597)
für `4e0345fdced371bc0c7ebb851d67d92d129efc88` blieb am ursprünglichen
Debian-Abgleich rot. Die beiden unabhängigen Builds lieferten übereinstimmende
Messwerte. Die SHA-256-Werte der geprüften `measurement.json` waren
`e3eb645682f4344765f792711320ea79a9ab9d791a6cd13938a8c31aad012c0c` (Docker) und
`a2887e8351e82c7d4cf55fc2358f41021f609ad2a8f3e3619c7ba9bae7597528` (Rootless Podman).

[Die Zusatzreferenzen](qualify.py) verwenden SHA-256 über [encode](preflight.py)
für `common.source`, für das übrige Objekt `common` ohne `source` und für die
Zuordnung jedes Scannamens zu `inventorySha256`. Die vierte Referenz ist der
Dateihash der kombinierten Stückliste (`records["build.cdx"]`). Die reguläre
Prüfung berechnet diese Werte neu. Sie liest keine QA-Archive ein.

Im [regulären Bericht](../../../docs/operations/CI.md#sicherheits--und-lizenznachweise)
stehen die entsprechenden Objekte unter `source`, `build` und `scans`.
Die Originalmeldungen und Versionsstände aus beiden Debian-Veröffentlichungen
bleiben den einzelnen Patch- und Dateihashes zugeordnet. Bei einer Änderung
an Quellen, Meldungen oder Referenzen ist eine neue unabhängige Prüfung nötig.
Sobald Debian einen korrigierten Stand anbietet, sperrt dieses Profil die
weitere Nutzung. Dann die neue signierte Paketkette mit allen Fixständen prüfen,
den Backport entfernen, wieder die reguläre Debian-Quelle verwenden und beide
Builds sowie die vollständige CI wiederholen.
