# P05-11 · Fahrzeiten mit lokalem OpenStreetMap-Auszug und OSRM

[Issue #298](https://github.com/rygos/CraftOS/issues/298) · [REQ-M10-L599](../project/feature-backlog/M10.json#L54-L62) · [Bedienung](../user/PLANTAFEL.md#routenfolge-prüfen) · [API](../api/PLANTAFEL-V1.md#lokale-routenvorschau)

**P05-11 bleibt offen.** Die Probe nutzt einen historischen Straßenausschnitt mit drei eindeutigen öffentlichen Adressen in Monaco. Sie prüft den realen Datenweg unter Laborbedingungen. Sie ist weder eine aktuelle Verkehrsauskunft noch eine Freigabe für Kundendaten.

## Im Testlabor prüfen

Im Projektstamm `./test.sh --routing` starten. Für eine bestimmte lokale Engine `./test.sh --routing --engine podman` oder `./test.sh --routing --engine docker` verwenden. Die [Voraussetzungen des Testlabors](../operations/TESTLABOR.md) bleiben gleich. Für dieses optionale Profil ist Linux/amd64 geprüft. Beim ersten Start werden in einem Container öffentliche Quellarchive und Ubuntu-Pakete geladen und vier C++-Programme gebaut. Planen Sie dafür mehrere Minuten und Platz für die zwischengespeicherten Build-Layer ein. Die Fortschrittsanzeige nennt die Protokolldatei. Zur Laufzeit gibt es keine Kartenabfrage im Internet.

Mit dem ersten Testkonto **Nordhafen · Einsatzplanung → Plantafel → Routenfolge prüfen** öffnen. **Lokale Fahrzeiten für Monaco verwenden** auswählen und drei Stopps am 17.04.2031 mit jeweils 15 Minuten Dauer eintragen. Anzeige und Eingabe verwenden die Berliner Ortszeit.

| Stopp | Straße und Hausnummer, PLZ 98000 | Zeitfenster | OSM-Knoten |
| --- | --- | --- | --- |
| A | Place du Campanin 3 | 08:00–08:30 | [1704462960](https://www.openstreetmap.org/node/1704462960) |
| B | Avenue du Port 11 | 08:30–09:45 | [1866523017](https://www.openstreetmap.org/node/1866523017) |
| C | Route de la Piscine 54 | 08:30–09:45 | [10672624925](https://www.openstreetmap.org/node/10672624925) |

Die gerichtete Pkw-Matrix enthält Sekunden. Sie wurde mit OSRM 26.5.0, `car.lua` und dem nachstehenden Datenstand ermittelt. Es gibt keinen Verkehrszuschlag, keine Anfahrt zum ersten und keine Rückfahrt vom letzten Stopp.

| von / nach | A | B | C |
| --- | ---: | ---: | ---: |
| A | 0 | 195,1 | 116,6 |
| B | 159,7 | 0 | 44,8 |
| C | 229,9 | 121,2 | 0 |

**Vorschau berechnen** ergibt A → C → B in 237,8 Sekunden Fahrzeit mit 783,4 Sekunden Wartezeit. B beginnt um 08:47:01,2 Uhr. Bei Ende von B bis 09:00 Uhr bleibt A → B → C mit 239,9 Sekunden Fahrt und 704,9 Sekunden Wartezeit. Die Reihenfolge minimiert die Fahrzeit innerhalb der vorgegebenen Zeitfenster. Eine erneute Wahl desselben Ziels ist zulässig. Eine Nullzeit wird nur zwischen genau gleichen Koordinaten und bei tatsächlicher Nullantwort von OSRM anerkannt.

## Datenweg und Ausfall

- [OsmAddresses](../../src/Modules/Scheduling/Infrastructure/Routing/OsmAddresses.cs) prüft den eingebetteten, größenbegrenzten XML-Auszug per SHA-256 und löst die Kombination aus PLZ, Straße und Hausnummer im Prozess exakt auf. Kein Fuzzy-Matching, kein öffentlicher Nominatim-Dienst. Ein unbekanntes Ziel und die doppelte Adresse Avenue d’Ostende 12 (Knoten 1871995867 und 8185688354, ASCII-Apostroph im Datensatz) verhindern die Abfrage. Die Auswahlliste enthält nur eindeutige Treffer.
- Vor der Anfrage und vor der Ergebnisfreigabe prüft Scheduling Mitgliedschaft, Gesellschaft und `scheduling.dispatch.read`. [PlaceRouting](../../src/Modules/Scheduling/Infrastructure/PlaceRouting.cs) bindet Einsatz und Ortsreferenz an Mandant, Gesellschaft und einen neuen Planungsvorgang. Die kurzlebigen Schlüssel gelten nur für diesen Aufruf. Es werden keine Termine, Personen oder Kundendaten gelesen oder geschrieben.
- Nur das serverseitige Profil `Routing__Profile=monaco-2026-01` aktiviert die Quelle. Die [OSRM-Tabelle](../../src/Modules/Scheduling/Infrastructure/Routing/OsrmTable.cs) verwendet ausschließlich `127.0.0.1:5318`. Die URL enthält nur Koordinaten und feste Berechnungsparameter. Keine DNS-Auflösung, Cookies, Proxys, Umleitungen, Trace-Header oder übergebenen Zieladressen. Verbindungsfrist eine Sekunde, Gesamtfrist zwei Sekunden, höchstens 4 KiB Antwort. Ein Straßenabschnitt muss innerhalb von 60 Metern liegen.
- [OSRM Table](https://github.com/Project-OSRM/osrm-backend/blob/v26.5.0/docs/http.md#table-service) liefert je Richtung Sekunden oder `null` für unerreichbare Kanten. Ungültige, unvollständige und geschätzte Antworten ergeben keinen Vorschlag. Keine Schätzung aus Luftlinien, kein Rückgriff auf vorherige Ergebnisse. Die [Matrixprüfung](../../src/Modules/Scheduling/Infrastructure/MatrixRouting.cs) berücksichtigt nur vollständige Folgen.
- Das [Containerfile](../../infrastructure/routing/Containerfile) bereitet den Graphen ohne Build-Netz auf. Der separate Dienst läuft im gemeinsamen Netzwerk-Namensraum des Laborlaufs ausschließlich auf Loopback ohne Portveröffentlichung, als UID 65532 mit schreibgeschütztem Dateisystem und ohne zusätzliche Fähigkeiten oder HTTP-Zugriffsprotokoll. Kein extern erreichbarer Router. Der lokale Namensraum und die darin gestarteten Prozesse müssen vertrauenswürdig sein. Es gibt keine gegenseitige TLS-Authentisierung.
- Ein Konfigurations-Reload oder abgebrochener HTTP-Aufruf verwirft laufende Berechnungen. Bei Entzug des Leserechts wird das Ergebnis gesperrt. Zum Abschalten das Labor mit Strg+C beenden und ohne `--routing` starten. Nur die zum Lauf gehörenden Container und dessen Netz werden entfernt. Das reguläre Labor benötigt keinen OSRM-Dienst.

## Quelle und Lizenz

**Kartendaten © [OpenStreetMap-Mitwirkende](https://www.openstreetmap.org/copyright)**. Der [bearbeitete Datenauszug](../../src/Modules/Scheduling/Infrastructure/Routing/monaco.osm.gz) steht unter der [Open Database License 1.0](https://opendatacommons.org/licenses/odbl/1-0/). Die [Attributionsvorgaben](https://osmfoundation.org/wiki/Licence/Attribution_Guidelines) gelten auch für Ortsauflösung und Routing. Bei Weitergabe des Auszugs Lizenz und Herkunft beibehalten, bei öffentlicher Nutzung veränderter Datenbanken die ODbL-Pflichten beachten.

Quelle ist der [Geofabrik-Auszug Monaco](https://download.geofabrik.de/europe/monaco.html) vom 01.01.2026, [PBF](https://download.geofabrik.de/europe/monaco/monaco-260101.osm.pbf) und [veröffentlichte Prüfsumme](https://download.geofabrik.de/europe/monaco/monaco-260101.osm.pbf.md5). Der [Filter](../../infrastructure/routing/fixture.py) behält ausgewählte Straßenklassen, für Routing benötigte Tags und Knoten, vollständige Abbiegebeschränkungen und fünf Adresspunkte. Er entfernt Namen und Bearbeitungsmetadaten. Die abgeleitete Testkarte enthält 7.345 Knoten, 1.220 Wege und 44 Relationen. Sie ist absichtlich unvollständig.

| Artefakt | SHA-256 |
| --- | --- |
| Geofabrik-PBF | `2c0debd7676c0d0d80ec534251cb004a6797441d14512cb83d01fe1ad81363bf` |
| Gefiltertes OSM-XML | `b38a443edfbbb1c70f961ba03c0bb1b23794cbe0af8551816c2587558f2db9de` |
| Eingechecktes gzip-Archiv | `fd6ffdb9864af38dae1126246647f93716a7f013b1364186982b820600e12f62` |
| [PBF derselben gefilterten Daten](../../infrastructure/routing/monaco.osm.pbf) | `337f78a5e5192f58e87bdf2b80aa506e4e874ffe8455cb8bceff05aeadc41895` |
| [Ubuntu 26.04, runtime-deps 10.0.16](https://github.com/dotnet/dotnet-docker/blob/main/README.runtime-deps.md) · Build-Basis | `2b1fed5a2d335585554b335d47631beb36b5348c798f2b96c68a7d9035322385` |
| Ubuntu 26.04 Chiseled · Laufzeitbasis | `1228dfaa3b33fdf50312af13033c90ed3fc8fe26751d90528791a306d67911b5` |
| `osrm-routed` · lokaler Quellbuild für Linux/amd64 | `2c8f3cf3a6f48f6b07cf9b39d3a93e76a6c5721e0e5d61048b2a46eb149e6d6c` |

Nur zur Neuerstellung in einer getrennten Entwicklungsumgebung mit Python 3.12 und [PyOsmium 4.2.0](https://pypi.org/project/osmium/4.2.0/) (BSD-2-Clause) ausführen. Bei anderer gzip-Version den Hash des entpackten XML vergleichen. Für den Laborstart sind beide gefilterten Dateien eingecheckt. Der Ortsindex liest das XML. Der Kartenextraktor liest ausschließlich die daraus erzeugte PBF-Datei.

```sh
python3 -B infrastructure/routing/fixture.py monaco-260101.osm.pbf /tmp/monaco-rebuilt.osm.gz /tmp/monaco-rebuilt.osm.pbf
```

[OSRM 26.5.0](https://github.com/Project-OSRM/osrm-backend/releases/tag/v26.5.0) und das mitgelieferte Pkw-Profil stehen unter der [BSD-2-Clause-Lizenz](https://github.com/Project-OSRM/osrm-backend/blob/v26.5.0/LICENSE.TXT). Das [Original der Lizenz](../../infrastructure/routing/OSRM-LICENSE.txt) und die [Kartenhinweise](../../infrastructure/routing/NOTICE.txt) liegen im fertigen Image unter `/usr/share/doc/osrm/`. Für die Ubuntu-Pakete gelten die mitgelieferten Lizenztexte unter `/usr/share/doc/`. Bei Weitergabe eines gebauten Images müssen die jeweiligen Hinweise und Lizenztexte mitgeliefert werden. Das Repository liefert Build-Anweisungen und den offenen Kartenausschnitt.

## Image-Auswahl und Prüfung

Die [Buildanweisung](../../infrastructure/routing/Containerfile) verwendet zwei über den Index-Digest festgelegte Ubuntu-Images. Nur die [Paketbeschaffung](../../infrastructure/routing/prepare.sh) hat Netzwerkzugriff. APT prüft die Ubuntu-Signaturen am [Snapshot](https://snapshot.ubuntu.com/) vom 23.12.2026 um 06:00 UTC. [sources.lock](../../infrastructure/routing/sources.lock) legt die zusätzlichen Archive aus Ubuntu und dem [Debian-Snapshot](https://snapshot.debian.org/) mit SHA-256 fest. Die Karte wird erst in die anschließende netzlose Graphstufe kopiert.

Der [Quellbuild](../../infrastructure/routing/build.sh) verwendet [osrm-backend 26.5.0+dfsg1-3](https://launchpad.net/ubuntu/+source/osrm-backend/26.5.0+dfsg1-3) mit der Distributions-Patchserie und beschränkt die Eingabe auf PBF. Die Quellen verwenden die Bibliotheken der Distribution. Die vier Programme werden ohne Root-Rechte gebaut. Nur der Router und seine benötigten zusätzlichen Systembibliotheken gelangen mit Graph, Paketmetadaten, Lizenzen und Buildnachweisen auf die Chiseled-Basis.

| Eingaben in den Build | Versionen und Nachweis |
| --- | --- |
| OSRM-Archive, Startobjekte und statische Bibliotheken | Die Linkerkarten zeigen OSRM aus dem gepinnten Quellarchiv, GCC 15.2 und glibc 2.43. Die Archive `libgcc.a`, `libc_nonshared.a` und je nach Ziel `librt.a` erscheinen in der Linkereingabe. |
| C++-Header und Kartenverarbeitung | Boost 1.90.0, libosmium 2.23.1, vtzero 1.2.0, protozero 1.8.1, FlatBuffers 23.5.26, sol2 3.5.0 und [RapidJSON 1.1.0+dfsg2-7.8](https://security-tracker.debian.org/tracker/source-package/rapidjson). Im [Quellnachweis](../../tools/probes/p05-11/README.md) bleibt diese Version als Originaleingabe erhalten. Der Compiler verwendet den gesondert ausgewiesenen Headerbaum `craftos-rapidjson-headers` in Version `backport.1`. Die Dateiliste umfasst die Eingaben aller vier Programme gemeinsam. |
| Werkzeuge für den Graphen | `osrm-extract`, `osrm-partition` und `osrm-customize` laden TBB 2022.3.0. Der Extraktor lädt zusätzlich Lua 5.4.8 für das feste Pkw-Profil. |
| Router und indirekt geladene Bibliotheken | Boost.Program_options und Boost.Iostreams, zlib, LibArchive, die C- und C++-Laufzeit, der Loader sowie ACL, bzip2, LZ4, LZMA, Nettle, libxml2, xxHash und Zstandard. |

[package.sh](../../infrastructure/routing/package.sh) sichert im Image unter `/usr/share/doc/osrm/native-build/` die GNU-Linkerkarten, die mit `readelf -dW` ermittelten direkten Abhängigkeiten, die geladenen Bibliotheken mit SHA-256 und Paketbesitzer, die tatsächlichen Compilereingaben und die installierten Paketversionen. Die [CI](../operations/CI.md#sicherheits--und-lizenznachweise) gleicht 40 Copyright-Dateien der nativen Pakete sowie die Hinweise für OSRM und die Karte ab. Die zugehörigen Originaltexte stehen unter `/usr/share/doc/<Paket>/copyright` und `/usr/share/common-licenses/`. Die Debian-Paketierung und mitgelieferte Fremddateien können abweichenden Lizenzen unterliegen. Für eine Weitergabe des Images sind diese Texte und die Pflichten etwa zur Bereitstellung der jeweiligen Quellen gesondert zu prüfen. Das Labor veröffentlicht keine Images.

Die [CI](../operations/CI.md#sicherheits--und-lizenznachweise) prüft beide Basisimages und die getestete Image-ID. Sie vergleicht die geladenen Dateien des laufenden Routers rekursiv mit den ELF-Abhängigkeiten und mit den Hashes aus dem Build. Der ergänzende Abgleich der nativen Pakete verwendet die tatsächlichen Versionen getrennt nach Ursprungsdistribution. Der [Debian-Sicherheitstracker](https://security-tracker.debian.org/tracker/) meldet weiterhin eine offene Schwachstelle für die Originalversion. Die [getrennte Prüfung](../../tools/probes/p05-11/qualify.py) gilt ausschließlich für den nachweislich korrigierten Headerbaum dieses Builds. Fehlende Inventare, fremde Bibliotheken, Suchpfade und unklare Prüfergebnisse sperren den Nachweis. Referenzänderungen erfordern einen erneuten unabhängigen Abgleich einschließlich beider Engines.

Die Nachweise beziehen sich auf das Labor für Linux/amd64 und die erfassten Eingaben. Paketmeldungen sind keine vollständige Analyse von C++-Quelltext oder Laufzeitverhalten. Die Werkzeugliste enthält auch die [Linux-Schnittstellendefinitionen für Programme](https://www.kernel.org/doc/html/latest/kbuild/headers_install.html). Für die 35 verwendeten Dateien aus `linux-libc-dev` prüft die CI eine eigene Referenzliste aus dem signierten Paket und schreibt die Einzelhashes in die Stückliste. Bei Meldungen zum Quellpaket `linux` ist die Betroffenheit der verwendeten Schnittstellen getrennt zu prüfen. Es gelten die [Lizenzangaben des Kernels zu UAPI-Headern](https://docs.kernel.org/process/license-rules.html). Weder ein Linux-Kernel noch die gesamte Compilerumgebung sind Teil des Laufzeitimages. Deren Absicherung und Pflege bleiben eigene Betriebsaufgaben.

## Nachweise und Grenzen

Die [Modultests](../../tests/unit/CraftOS.Host.Tests/SelfHostedRoutingTests.cs) prüfen Rechte, Ortsauflösung, Abbruch, Widerruf, Protokoll und Ausfälle. Der erste [Labordurchlauf](../../tests/integration/local_lab_smoke.py) prüft den [lokalen Dienst](../../tests/integration/local_routing_smoke.py) einschließlich [Chromium](../../tests/e2e/lab-routing.ts) und unverändertem Terminkalender. Der zweite startet ohne Profil. Ein vollständiger Betriebsnachweis für weitere Gebiete, Kartenaktualisierung und Rücknahme, Datenschutz, Last, Verfügbarkeit, Paketpflege und die fachliche Qualität des Pkw-Profils steht aus. Die Probe wertet keine Verkehrs- oder Standortdaten aus.
