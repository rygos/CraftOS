# P05-11 · Quellenprüfung zum RapidJSON-Backport (#420)

**Lokaler Prüfkandidat für Linux/amd64. Die CI-Sperre bleibt bestehen.** Das
[Labor](../../../test.sh), die [Containerrezepte](../../../infrastructure/routing/Containerfile),
die [Debian-Prüfung](../../ci_debian.py) und die Referenzwerte verwenden diese Probe nicht.
Ein erfolgreicher Lauf beantwortet nur die Frage, welche Quelldateien der Kandidat enthält
und ob er die hier beschriebenen Funktionstests besteht.

## Herkunft und Umfang

- [Debian-Snapshot vom 23.12.2026](https://snapshot.debian.org/archive/debian/20261223T060000Z/),
  Sid, `rapidjson-dev` 1.1.0+dfsg2-7.8, Architektur `all`. Die Probe prüft die
  Debian-13-Archivsignatur von InRelease und folgt den SHA-256-Verweisen über Packages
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

Nur mit vorhandenem Python 3, aktuellem Debian-Archivschlüsselbund, GnuPG, dpkg,
curl, tar, patch und C++20-Compiler auf einem vertrauenswürdigen Linux/amd64-Prüfrechner.
Leere private Zielpfade ohne Leerzeichen verwenden. Die Befehle installieren nichts.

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
Vollständigkeitsgarantie des Herausgebers. Die Zeitgrenze gilt für die lokale Probe.

`candidate/` erhält Kontrollfelder, Copyright und CMake-Dateien unverändert sowie
das ursprüngliche license.txt. `headers.cdx.json` trennt das Debian-Paket vom
eigenständigen `craftos-rapidjson-headers`-Stand `backport.1`, mit Einzelhashes
für beide Headerbäume. `source.json` ordnet Patches, Herkunft und Funktionstest zu.
Der Lizenztext erwähnt JSON_checker. Debian schließt dessen Dateien laut
`Files-Excluded: bin/jsonchecker/*` aus. Der Lizenzhinweis bleibt erhalten.
Die MIT- und BSD-3-Clause-Hinweise der Header gelten weiter.

## Vor einer Integration

1. Quelle, Korrektur, Lizenzen und Abdeckung unabhängig prüfen. Bei neuer
   oder zweifelhafter Meldung bleibt die Freigabe gesperrt. Sobald Debian eine
   offiziell korrigierte Version ausliefert, die neue signierte Paketkette und
   alle Fixstände prüfen und den lokalen Backport wieder entfernen.
2. Erst dann den exakten Baum separat im isolierten Build verankern, vor jeder
   Kartennutzung prüfen und die tatsächlich konsumierten Dateien, Originalkontrollen,
   eigene Komponente, Hinweise und SBOM mit dem getesteten Image verbinden.
   Eine unveränderte OSRM-Binärdatei allein kann den Austausch eines ungenutzten
   Headers nicht belegen. Der ursprüngliche Debian-Befund muss erhalten bleiben.
3. Docker und Podman aus sauberem Zustand, echte Laufzeit-, Regions-, Lizenz-,
   Geheimnis- und alle fünf Routing-Scans sowie die vollständige CI am geprüften
   Commit bleiben erforderlich. Bis dahin keine Änderung am Freigabepfad.
