# P05-11 · Synthetische Prüfung der Graphabdeckung

[Issue #320](https://github.com/rygos/CraftOS/issues/320#issuecomment-7989070082) ·
[OSRM-Labor](P05-11-OSRM.md) · [M10 L599](../project/feature-backlog/M10.json#L54-L62)

Der Adresssuchbereich ist **nicht** das Routingnetz. Zwei Ziele innerhalb des
Suchgebiets können korrekt auf Straßen aufgelöst werden, obwohl ein zu knapp
ausgeschnittenes Routingnetz die bessere Verbindung entfernt. Ein passender
Dateihash nach dem Paketbau belegt keine ausreichende Graphabdeckung.

Diese Probe ist bewusst künstlich. Sie enthält keine echte deutsche Region,
keine OSM-Kartendaten, keine reale Anschrift und keinen Kundenbezug. Die
Koordinaten beschreiben erfundene Straßen nahe dem Äquator. Die
[PBF-Spezifikation](https://github.com/openstreetmap/OSM-binary/tree/master/osmpbf)
wird nur als Dateiformat verwendet.

## Zwei Karten aus einem Modell

Der [Generator](../../infrastructure/routing/regional_fixture.py) erstellt zwei
kleine ungepackte PBF-Dateien und einen separaten Adressindex pro PBF,
gebunden an dessen SHA-256:

- **Suchgebiet:** Länge 0,000–0,020°, Breite 0,000–0,010°. Beide Adressindizes
  enthalten nur `00000 Synthetikort, Innenweg 1` (A, 0,001° / 0,002°)
  und `Innenweg 2` (B, 0,019° / 0,002°).
- Beide Graphen enthalten dieselben Zufahrten zu A/B und die langsame
  beidseitig befahrbare vollständig innenliegende Verbindung.
- Der vollständige Graph (**covered**) enthält zusätzlich eine schnelle
  Einbahnstraße mit einem außerhalb des Suchgebiets liegenden Abschnitt.
  Sie beginnt und endet wieder innen und ist nur von A nach B befahrbar.
  Auch der draußen liegende synthetische Adressknoten `Aussenweg 1` bleibt
  als Graphknoten enthalten, wird aber **nicht** in den Suchindex übernommen.
- Der zu knapp begrenzte Graph (**clipped**) enthält diese Verbindung nicht.
  Dieselben A/B-Ziele bleiben trotzdem auflösbar. Ein getrenntes Inselstück
  ohne Verbindung zum Hauptnetz ist in beiden Graphen enthalten.

Die [vier Artefakte und ihre unabhängigen Dateihashes](../../infrastructure/routing/region-proof/SHA256SUMS)
liegen eingecheckt vor. Die Adressindexprüfung liest nicht sämtliche
Graphadressen als freigegebene Zielorte.

Bei Bedarf in einer Entwicklungs-/CI-Umgebung aus dem Projektstamm in einen
neuen Ordner erzeugen (nicht der normale Nutzerstart, keine neue
Host-Voraussetzung):

```sh
python3 -B infrastructure/routing/regional_fixture.py /tmp/craftos-region-fixtures
python3 -B -m unittest discover -s tests/project -p test_regional_graph_proof.py -v
```

Der zweite Befehl überprüft bytegenaue Reproduzierbarkeit, dekodiert die
PBF-Knoten, Pfade, Tags, Einbahnrichtung und Koordinaten unabhängig vom
Encoder und prüft die Adressgrenze, das negative Nachweisformat und die
Einbindung des strukturellen Tabellenprüfers. Er führt noch keine
OSRM-Routenberechnung aus.

## Reale OSRM-Tabelle im optionalen Laborbuild

`./test.sh --routing --engine podman` oder `./test.sh --routing --engine docker`
verwendet unverändert den vorhandenen gepinnten, isolierten
[OSRM-Quellbuild](P05-11-OSRM.md#image-auswahl-und-prüfung). Der
[zusätzliche Graph-Prüfschritt](../../infrastructure/routing/region-proof/prove.sh)
läuft in der graph-Buildstufe ohne Netzwerkzugriff außerhalb des
Loopback-Namensraums, unter dem bereits unprivilegierten Buildnutzer:

1. Beide Fixture-PBF und Indizes anhand ihrer SHA-256 prüfen.
2. Dieselben gepinnten OSRM-Werkzeuge wie für Monaco verwenden, `car.lua`,
   MLD-Partition und Customize für beide Graphen ausführen.
3. Nacheinander einen lokalen OSRM-Prozess auf 127.0.0.1:5318 ohne
   Portveröffentlichung starten. Von beiden Graphen die tatsächlichen
   gerichteten A/B-Tabellen mit 60-Meter-Snapgrenze abfragen. Die
   Probe fordert ausdrücklich serialisierte Waypoints an; **beide**
   Source-/Destination-Listen müssen exakt die beabsichtigte Straße
   (synthetische Namen `QA approach A`, `QA approach B`, `QA island`),
   erwartete Koordinaten (Toleranz 0,000001°) und einen Abstand von
   höchstens 1 Meter bestätigen. Keine externen oder alternativen
   Snap-Positionen.
4. Beide Ergebnisse müssen vollständig und positiv sein, ohne geschätzte
   Fallback-Zellen. A → B im vollständigen Graphen muss mindestens 20 %
   schneller als im abgeschnittenen Graphen und als die Gegenrichtung sein.
   B → A muss in beiden Graphen im Toleranzbereich von 10 Sekunden gleich
   bleiben; die Einbahnstraße darf nicht rückwärts benutzt werden.
5. Ein Ziel ohne nahe Straße muss `NoSegment` liefern, zwei nicht verbunden
   auflösbare Straßen müssen beidseitig `null` liefern, **mit** den
   oben geprüften Waypoints. Ein bloßes `NoTable` reicht hier nicht,
   weil ohne Waypoints die tatsächlich gewählten Komponenten nicht
   nachgewiesen wären. Nach kontrolliertem Stopp darf localhost keine
   neue Matrix liefern. Beide Prozesse werden innerhalb derselben Build-Shell
   beendet; keine zusätzlichen Container, Netzwerke oder Portbindungen.
6. Ein kleiner nativer [Prüfer](../../infrastructure/routing/region-proof/verify_table.cpp)
   nutzt die bereits gepinnten RapidJSON-Header zur strukturellen,
   größen-/tiefenbegrenzten Auswertung der HTTP-/JSON-Antworten. Seine
   obligatorischen Selbsttests verwerfen insbesondere falsche Waypoints,
   verfälschte oder doppelte Felder, Schätzwerte und scheinbare
   Erreichbarkeit. Kein Response-Body wird ausgegeben. Der Prüfer
   wird erst nach dem nativen Runtime-Packaging gebaut und nicht in
   das Runtime-Image kopiert. Nur der kleine rein synthetische
   textuelle Nachweis mit den tatsächlichen Sekundenwerten,
   geprüften Waypoints und Fixture-Digests gelangt ins Runtime-Image. Weder die
   beiden künstlichen Graphen noch das Prüfskript werden in das
   Monaco-Runtime-Image kopiert. Der bestehende Runtime-Graph und
   Sicherheits-/Lizenzscan bleiben maßgebend.

Der [Labortest](../../tests/integration/regional_graph_proof.py) liest den
Nachweis aus dem tatsächlich laufenden, exakt identifizierten Monaco-Image
und prüft Sekundenrelationen und Fixture-Digests erneut. Der normale
Routerausfall-/Adress-/Buchungstest sowie das frische Standardlabor ohne OSRM
bleiben bestehen. Der reguläre Laborstart ohne `--routing` führt diese
Graphprobe nicht aus und benötigt weiterhin nur Docker oder Podman.

## Warum die Waypoint-Prüfung wichtig ist

Die [OSRM-26.5.0-HTTP-Dokumentation](https://github.com/Project-OSRM/osrm-backend/blob/v26.5.0/docs/http.md)
unterscheidet Snap-Radius, Startpunkt-Eignung und die Ausgabe der
Waypoints. Der gepinnte
[Plugin-Quelltext](https://github.com/Project-OSRM/osrm-backend/blob/v26.5.0/include/engine/plugins/plugin_base.hpp)
zeigt zusätzlich die Möglichkeit, geeignete alternative Kandidaten einer
größeren Komponente zu wählen; die
[Table-Implementierung](https://github.com/Project-OSRM/osrm-backend/blob/v26.5.0/src/engine/plugins/table.cpp)
verwendet diese Auswahl vor der Matrixberechnung. `snapping=any` würde
diese Komponentenauswahl nicht abschalten. Die Probe belässt das
Default-Snapping, fordert aber die tatsächlich verwendeten Source- und
Destination-Waypoints an und prüft diese, bevor Matrixwerte angenommen werden.
Eine Neuverortung auf eine verbundene Hauptstraße kann so keinen
positiven Erreichbarkeitsnachweis erzeugen.

Die ursprüngliche QA-Probe #329 schlug mit dem Marker für die getrennte
Straße fehl. Der damals verwendete vollständig gequotete Bash-Regular-
Expression-Ausdruck wies auch ein korrektes `[[0,null],[null,0]]` zurück.
Der Marker allein beweist damit keine positive OSRM-Fahrzeit und keine
Produktregression. Die strukturierte Prüfung ersetzt diesen fehlerhaften
Prüfausdruck und belegt zusätzlich die ausgewählten Waypoints.

## Tatsächlicher Container-Nachweis

Die unabhängige gezielte [QA 51319968971](https://github.com/rygos/CraftOS/actions/runs/51319968971)
vom 23.12.2026 prüfte den Produktstand
`83c15af8b7a6272ee63012dfd947c5204774c5bc` (Tree
`82cce42578ab165f77964159430c6109084eff81`). Podman 4.9.3
([Job 158540396158](https://github.com/rygos/CraftOS/actions/runs/51319968971/job/158540396158))
und Docker 28.0.4
([Job 158540396618](https://github.com/rygos/CraftOS/actions/runs/51319968971/job/158540396618))
bauten unabhängig das vollständige Routing-Image und prüften die
tatsächlich darin enthaltene Routerdatei mit dem gepinnten SHA-256 sowie
den Proof V2 mit beiden bestätigten Waypoint-Arrays, fehlendem Snap,
beidseitig nicht erreichbarer Insel und gestopptem Router.

| Graph | A → B | B → A |
| --- | ---: | ---: |
| vollständig (covered) | 193,1 s | 720,3 s |
| innen abgeschnitten (clipped) | 716,1 s | 716,1 s |

In beiden Engines sind die Werte gleich. Die Außenverbindung spart in
der erlaubten Fahrtrichtung 523,0 Sekunden; die Gegenrichtung weicht
nur um 4,2 Sekunden ab. Beide Endpunkte bleiben in beiden Karten auf den
jeweils beabsichtigten Straßen auflösbar. Das abgefragte Inselstück wurde
auf seiner eigenen Straße bestätigt, dennoch waren beide gerichteten
Verbindungen zu A nicht erreichbar. Die außerhalb liegende getaggte Adresse
wird weiterhin nicht in den Suchindex übernommen.

Die QA baute die Images und prüfte den darin erzeugten Graphennachweis;
sie ersetzte nicht den regulären vollständigen Labor-/CI-Durchlauf oder
die tatsächliche regionale Aktivierung.

## Grenzen

Die obigen Werte stammen aus dem tatsächlich erfolgreichen gezielten
Containerbuild; die synthetischen Zahlen in den Python-Negativtests sind
keine gemessenen OSRM-Zeiten. Dieses Dokument verändert nicht den
Regionspaket-Validator aus #321 und aktiviert keine weitere Region. Es zeigt,
warum für spätere Pakete Such- und Graphgrenzen separat freigegeben und durch
geeignete Referenzrouten geprüft werden müssen. Die tatsächliche regionale
Aktivierung, eine geprüfte öffentliche deutsche Region mit geeigneter
Abdeckung, autorisierte HTTP-/UI-Adresssuche und Geräte-/Betriebsabnahme
sind weiter offen. Keine Automatikbuchung, kein externer Dienst, keine
Live-Verkehrsdaten. P05-11 bleibt offen.
