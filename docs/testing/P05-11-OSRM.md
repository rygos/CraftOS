# P05-11 · Fahrzeiten mit lokalem OpenStreetMap-Auszug und OSRM

[Issue #298](https://github.com/rygos/CraftOS/issues/298) · [REQ-M10-L599](../project/feature-backlog/M10.json#L54-L62) · [Bedienung](../user/PLANTAFEL.md#routenfolge-prüfen) · [API](../api/PLANTAFEL-V1.md#lokale-routenvorschau)

**P05-11 bleibt offen.** Die Probe nutzt einen historischen Straßenausschnitt mit drei eindeutigen öffentlichen Adressen in Monaco. Sie prüft den realen Datenweg unter Laborbedingungen. Sie ist weder eine aktuelle Verkehrsauskunft noch eine Freigabe für Kundendaten.

## Im Testlabor prüfen

Im Projektstamm `./test.sh --routing` starten. Für eine bestimmte lokale Engine `./test.sh --routing --engine podman` oder `./test.sh --routing --engine docker` verwenden. Die [Voraussetzungen des Testlabors](../operations/TESTLABOR.md) bleiben gleich. Beim ersten Build werden zusätzlich die festgelegten öffentlichen OSRM-Image-Layer geladen. Zur Laufzeit gibt es keine Kartenabfrage im Internet.

Mit dem ersten Testkonto **Nordhafen · Einsatzplanung → Plantafel → Routenfolge prüfen** öffnen. **Lokale Fahrzeiten für Monaco verwenden** auswählen und drei Stopps am 17.04.2031 mit jeweils 15 Minuten Dauer eintragen. Anzeige und Eingabe verwenden die Berliner Ortszeit.

| Stopp | Straße und Hausnummer, PLZ 98000 | Zeitfenster | OSM-Knoten |
| --- | --- | --- | --- |
| A | Place du Campanin 3 | 08:00–08:30 | [1704462960](https://www.openstreetmap.org/node/1704462960) |
| B | Avenue du Port 11 | 08:30–09:45 | [1866523017](https://www.openstreetmap.org/node/1866523017) |
| C | Route de la Piscine 54 | 08:30–09:45 | [10672624925](https://www.openstreetmap.org/node/10672624925) |

Die gerichtete Pkw-Matrix enthält Sekunden. Sie wurde mit OSRM 26.11.0, `car.lua` und dem nachstehenden Datenstand ermittelt. Es gibt keinen Verkehrszuschlag, keine Anfahrt zum ersten und keine Rückfahrt vom letzten Stopp.

| von / nach | A | B | C |
| --- | ---: | ---: | ---: |
| A | 0 | 204,6 | 119,7 |
| B | 161,4 | 0 | 46,4 |
| C | 233,1 | 127 | 0 |

**Vorschau berechnen** ergibt A → C → B in 246,7 Sekunden Fahrzeit mit 780,3 Sekunden Wartezeit. B beginnt um 08:47:07 Uhr. Bei Ende von B bis 09:00 Uhr bleibt A → B → C mit 251 Sekunden Fahrt und 695,4 Sekunden Wartezeit. Die Reihenfolge minimiert die Fahrzeit innerhalb der vorgegebenen Zeitfenster. Eine erneute Wahl desselben Ziels ist zulässig. Eine Nullzeit wird nur zwischen genau gleichen Koordinaten und bei tatsächlicher Nullantwort von OSRM anerkannt.

## Datenweg und Ausfall

- [OsmAddresses](../../src/Modules/Scheduling/Infrastructure/Routing/OsmAddresses.cs) prüft den eingebetteten, größenbegrenzten XML-Auszug per SHA-256 und löst die Kombination aus PLZ, Straße und Hausnummer im Prozess exakt auf. Kein Fuzzy-Matching, kein öffentlicher Nominatim-Dienst. Ein unbekanntes Ziel und die doppelte Adresse Avenue d’Ostende 12 (Knoten 1871995867 und 8185688354, ASCII-Apostroph im Datensatz) verhindern die Abfrage. Die Auswahlliste enthält nur eindeutige Treffer.
- Vor der Anfrage und vor der Ergebnisfreigabe prüft Scheduling Mitgliedschaft, Gesellschaft und `scheduling.dispatch.read`. [PlaceRouting](../../src/Modules/Scheduling/Infrastructure/PlaceRouting.cs) bindet Einsatz und Ortsreferenz an Mandant, Gesellschaft und einen neuen Planungsvorgang. Die kurzlebigen Schlüssel gelten nur für diesen Aufruf. Es werden keine Termine, Personen oder Kundendaten gelesen oder geschrieben.
- Nur das serverseitige Profil `Routing__Profile=monaco-2026-01` aktiviert die Quelle. Die [OSRM-Tabelle](../../src/Modules/Scheduling/Infrastructure/Routing/OsrmTable.cs) verwendet ausschließlich `127.0.0.1:5318`. Die URL enthält nur Koordinaten und feste Berechnungsparameter. Keine DNS-Auflösung, Cookies, Proxys, Umleitungen, Trace-Header oder übergebenen Zieladressen. Verbindungsfrist eine Sekunde, Gesamtfrist zwei Sekunden, höchstens 4 KiB Antwort. Ein Straßenabschnitt muss innerhalb von 60 Metern liegen.
- [OSRM Table](https://github.com/Project-OSRM/osrm-backend/blob/v26.11.0/docs/http.md#table-service) liefert je Richtung Sekunden oder `null` für unerreichbare Kanten. Ungültige, unvollständige und geschätzte Antworten ergeben keinen Vorschlag. Keine Schätzung aus Luftlinien, kein Rückgriff auf vorherige Ergebnisse. Die [Matrixprüfung](../../src/Modules/Scheduling/Infrastructure/MatrixRouting.cs) berücksichtigt nur vollständige Folgen.
- Das [Containerfile](../../infrastructure/routing/Containerfile) bereitet den Graphen ohne Build-Netz auf. Der separate Dienst läuft im gemeinsamen Netzwerk-Namensraum des Laborlaufs ausschließlich auf Loopback ohne Portveröffentlichung, als UID 65532 mit schreibgeschütztem Dateisystem und ohne zusätzliche Fähigkeiten oder HTTP-Zugriffsprotokoll. Kein extern erreichbarer Router. Der lokale Namensraum und die darin gestarteten Prozesse müssen vertrauenswürdig sein. Es gibt keine gegenseitige TLS-Authentisierung.
- Ein Konfigurations-Reload oder abgebrochener HTTP-Aufruf verwirft laufende Berechnungen. Bei Entzug des Leserechts wird das Ergebnis gesperrt. Zum Abschalten das Labor mit Strg+C beenden und ohne `--routing` starten. Nur die zum Lauf gehörenden Container und dessen Netz werden entfernt. Das reguläre Labor benötigt keinen OSRM-Dienst.

## Quelle und Lizenz

**Kartendaten © [OpenStreetMap-Mitwirkende](https://www.openstreetmap.org/copyright)**. Der [bearbeitete Datenauszug](../../src/Modules/Scheduling/Infrastructure/Routing/monaco.osm.gz) steht unter der [Open Database License 1.0](https://opendatacommons.org/licenses/odbl/1-0/). Die [Attributionsvorgaben](https://osmfoundation.org/wiki/Licence/Attribution_Guidelines) gelten auch für Ortsauflösung und Routing. Bei Weitergabe des Auszugs Lizenz und Herkunft beibehalten, bei öffentlicher Nutzung veränderter Datenbanken die ODbL-Pflichten beachten.

Quelle ist der [Geofabrik-Auszug Monaco](https://download.geofabrik.de/europe/monaco.html) vom 01.01.2026, [PBF](https://download.geofabrik.de/europe/monaco/monaco-260101.osm.pbf) und [veröffentlichte Prüfsumme](https://download.geofabrik.de/europe/monaco/monaco-260101.osm.pbf.md5). Der [Filter](../../infrastructure/routing/fixture.py) behält ausgewählte Straßenklassen, für Routing benötigte Tags und Knoten, vollständige Abbiegebeschränkungen und fünf Adresspunkte. Er entfernt Namen und Bearbeitungsmetadaten. Die abgeleitete Testkarte enthält 7.345 Knoten, 1.220 Wege und 43 Relationen. Sie ist absichtlich unvollständig.

| Artefakt | SHA-256 |
| --- | --- |
| Geofabrik-PBF | `2c0debd7676c0d0d80ec534251cb004a6797441d14512cb83d01fe1ad81363bf` |
| Gefiltertes OSM-XML | `b38a443edfbbb1c70f961ba03c0bb1b23794cbe0af8551816c2587558f2db9de` |
| Eingechecktes gzip-Archiv | `fd6ffdb9864af38dae1126246647f93716a7f013b1364186982b820600e12f62` |
| [OSRM-Image v26.11.0-debian](https://github.com/Project-OSRM/osrm-backend/pkgs/container/osrm-backend) · Datei-Quelle, Multiarch-Index | `e1929ae2818226284d7ef007329098a30851c11528ab3712bc9c8d68da78278b` |
| OSRM · Linux/amd64-Manifest | `641770fc71eb46209353a547143b13237bb63bd984cc38ddaa20f6c666bda8dd` |
| OSRM · ausgeliefertes Programm `osrm-routed`, Linux/amd64 | `2eaa6bcd5a8014790b671c573d109ea7d678a3ac6460251afb948998126a857f` |
| [Ubuntu Noble Chiseled, runtime-deps 10.0.16](https://github.com/dotnet/dotnet-docker/blob/main/README.runtime-deps.md) · Multiarch-Index | `60f122b04983d628ade272415da828786a987d929162c9e73c7e7baf6a8c2871` |
| Ubuntu · Linux/amd64-Manifest | `7230f41fc1125c54b74159f34a9669cda4cff1e18537fb84843fa67d5e4eb0aa` |

Nur zur Neuerstellung in einer getrennten Entwicklungsumgebung mit Python 3.12 und [PyOsmium 4.2.0](https://pypi.org/project/osmium/4.2.0/) (BSD-2-Clause) ausführen. Bei anderer gzip-Version den Hash des entpackten XML vergleichen. Die reguläre Ausführung lädt weder den PBF noch den Parser.

```sh
python3 -B infrastructure/routing/fixture.py monaco-260101.osm.pbf /tmp/monaco-rebuilt.osm.gz
```

[OSRM 26.11.0](https://github.com/Project-OSRM/osrm-backend/releases/tag/v26.11.0) und das mitgelieferte Pkw-Profil stehen unter der [BSD-2-Clause-Lizenz](https://github.com/Project-OSRM/osrm-backend/blob/v26.11.0/LICENSE.TXT). Das [Original der Lizenz](../../infrastructure/routing/OSRM-LICENSE.txt) und die [Kartenhinweise](../../infrastructure/routing/NOTICE.txt) liegen im fertigen Image unter `/usr/share/doc/osrm/`. Für die Ubuntu-Pakete gelten die mitgelieferten Lizenztexte unter `/usr/share/doc/`. Bei Weitergabe eines gebauten Images müssen die jeweiligen Hinweise und Lizenztexte mitgeliefert werden. Das Repository liefert Build-Anweisungen und den offenen Kartenausschnitt.

## Image-Auswahl und Prüfung

Der erste Trivy-Scan des vollständigen Debian-Images aus dem OSRM-Projekt hat das Freigabekriterium verfehlt. Dieses System bleibt für Build-Ausführung und Betrieb gesperrt. Die erste Stufe im [Containerfile](../../infrastructure/routing/Containerfile) ist ausschließlich eine unveränderliche Datei-Quelle. Aus ihr kommen die drei Werkzeuge für die Kartenaufbereitung, `car.lua` mit seinen Hilfsdateien und das einzelne Programm `osrm-routed`. Keine Debian-Systembibliothek oder Paketverwaltung wird übernommen. Alle Befehle laufen ohne Root-Rechte in der separat gepinnten [Ubuntu-Chiseled-Umgebung](https://github.com/dotnet/dotnet-docker/blob/main/documentation/ubuntu-chiseled.md). Das fertige Image enthält zusätzlich zur Ubuntu-Basis ausschließlich den Router, die Graphdateien und die Hinweise. Das Labor prüft den Kartenauszug vor dem Build mit `sha256sum`.

Mit Trivy 0.77.0 und Datenbankstand 23.12.2026 01:45 UTC wurden für Linux/amd64 im neuen Basisimage acht Ubuntu-Pakete inventarisiert. Der lokale Test ergab keine HIGH- oder CRITICAL-Meldung und keinen Secret-Treffer. 25 Paketmeldungen der Stufe MEDIUM bleiben zu beobachten. Die [CI](../operations/CI.md#sicherheits--und-lizenznachweise) prüft zusätzlich **das tatsächlich gestartete Image**. Die Hashes des Programms und der Basis-Layer sind unabhängige Referenzen aus den aufgelösten Manifesten. Zu einem Versionswechsel gehören ein erneuter Quellscan, die Prüfung der übernommenen Dateien und ihrer Lizenzen sowie ein neuer Nachweis für beide Engines. Ein Paketkatalog erfasst nicht alle statisch eingebundenen Komponenten. Die Prüfung deckt weder alle Architekturen noch eine Weitergabe des Images ab.

## Nachweise und Grenzen

Die [Modultests](../../tests/unit/CraftOS.Host.Tests/SelfHostedRoutingTests.cs) prüfen Rechte, Ortsauflösung, Abbruch, Widerruf, Protokoll und Ausfälle. Der erste [Labordurchlauf](../../tests/integration/local_lab_smoke.py) prüft den [lokalen Dienst](../../tests/integration/local_routing_smoke.py) einschließlich [Chromium](../../tests/e2e/lab-routing.ts) und unverändertem Terminkalender. Der zweite startet ohne Profil. Ein vollständiger Betriebsnachweis für weitere Gebiete, Kartenaktualisierung und Rücknahme, Datenschutz, Last, Verfügbarkeit, Paketpflege und die fachliche Qualität des Pkw-Profils steht aus. Die Probe wertet keine Verkehrs- oder Standortdaten aus.
