# P05-11 · Öffentlicher Bremer Routing-Ausschnitt (isolierte QA)

[Issue #320](https://github.com/rygos/CraftOS/issues/320) · [#298](https://github.com/rygos/CraftOS/issues/298) · [regionale Aktivierung](P05-11-REGION-AKTIVIERUNG.md)

Diese Prüfung ergänzt die synthetischen Graphen durch einen **echten,
kleinen, datierten deutschen Kartenausschnitt**. Keine Aktivierung im
Anwendungshost, keine realen Kundenaufträge, keine externe Adressübertragung,
kein externer Routing-/Geocodingdienst, kein Live-Verkehr. Das Testlabor,
sein Monaco-Profil und der bestehende API-/Berechtigungs-Vertrag bleiben
unverändert. Kein Gesamtabschluss von P05-11/M10 L599.

## Primärquelle, Umfang und Attribution

[Geofabrik Bremen Archiv](https://download.geofabrik.de/europe/germany/bremen/),
[`bremen-260101.osm.pbf`](https://download.geofabrik.de/europe/germany/bremen/bremen-260101.osm.pbf),
Datumskennung **2026-01-01**, 20.804.576 Bytes. Der öffentlich angebotene
[MD5-Nachweis](https://download.geofabrik.de/europe/germany/bremen/bremen-260101.osm.pbf.md5)
`e573615a6d4d4070cdde282e36645ae6` wurde am tatsächlich geladenen Archiv
bestätigt; der unabhängig ermittelte SHA-256 lautet
`f53e7d31150ddb34a6464282ec58422c1dd8f16a7f69f7dee060d44a8fac9b51`.
Dieses Archiv ist rund 19,8 MiB statt eines großen Deutschland-Downloads.
Keine Geofabrik-Intern-/Historienquelle mit Mapper-Metadaten wird verwendet.

**Kartendaten © OpenStreetMap-Mitwirkende**, [ODbL 1.0 / Attribution](https://www.openstreetmap.org/copyright/de).
Datenbereitstellung: [Geofabrik GmbH](https://download.geofabrik.de/).
Der lokale abgeleitete Datensatz ist ebenfalls ODbL 1.0; keine zusätzliche
Werk-/Softwarelizenz wird für die OSM-Daten behauptet. Quellarchiv, Filter-
verfahren und Pin stehen hier nachvollziehbar bereit. Weder Original- noch
abgeleitete PBF/Graphdateien werden eingecheckt oder als Images veröffentlicht.
Vor einer öffentlichen Produktbereitstellung sind die ODbL-Pflichten für
abgeleitete Datenbanken und die vorhandenen nativen Lizenztexte gesondert
umzusetzen. Der Versuch verwendet nur öffentlich angebotene OSM-Straßendaten
und die wenigen ausdrücklich gewählten öffentlichen Besuchsorte.

## Deterministischer Graph und kleiner Adressindex

[`bremen_fixture.py`](../../infrastructure/routing/bremen_fixture.py) prüft
Archivgröße und SHA-256 vor der Offline-Extraktion. Alle im *gesamten kleinen
Bremer Geofabrik-Auszug* vorhandenen `highway`- und `route=ferry`-Ways samt
referenzierten Knoten und vollständigen unterstützten Abbiegebeschränkungen
bleiben im Graph-Eingang. Keine zusätzliche enge Innenstadt-Beschneidung;
keine Aussage über durch den originalen Landesauszug bereits fehlende
Niedersachsen-Verbindungen. Ein engerer Suchbereich ist ausdrücklich nicht
die Graphgeometrie. Der Filter behält die dokumentierten Transport-Tagfamilien
für den [gepinnten Pkw-Quellbuild](P05-11-OSRM.md), entfernt fremde
Standalone-Objekte, Adress-/Kontakt-/Freitexttags und OSM-Bearbeitermetadaten.
Straßennamen und transportbezogene Richtungs-/Zugangs-/Zeitwerte bleiben.
Die konkrete Filterauswahl und Referenzrouten sind ein QA-Nachweis, nicht ein
Beweis für jede komplexe OSM-Zugangsbeschränkung oder Verkehrssituation.

Nur fünf konkrete, im datierten PBF enthaltene öffentliche Institutionsknoten
behalten ihre vier Adresstags; aus **demselben gefilterten PBF** werden die
fünf Indexzeilen gelesen. Es wird keine Adresse aus einem Namen, einer
anderen Quelle oder einem Koordinatenraten hergeleitet:

| OSM-Knoten | Öffentlicher Ort | Adresse laut archiviertem OSM |
| --- | --- | --- |
| 416473077 | [Hafenmuseum](https://hafenmuseum-bremen.de/kontakt/) | 28217 Bremen, Am Speicher XI 1 |
| 2528100306 | [Bremer VHS, Bamberger-Haus](https://www.vhs-bremen.de/standorte/aussenstelle/vhs-im-Bamberger-Haus/21) | 28195 Bremen, Faulenstraße 69 |
| 2362568231 | [Bremer Rundfunkmuseum](https://www.bremer-rundfunkmuseum.de/kontakt-buchung/) | 28215 Bremen, Findorffstraße 22-24 |
| 250800951 | [Zentralbibliothek](https://stabi-hb.de/bibliotheken/zentralbibliothek/) | 28195 Bremen, Am Wall 201 |
| 1848675938 | [Deutsches Tanzfilminstitut](https://dancefilm.info/kontakt/) | 28195 Bremen, Am Wall 201 |

Die zwei getrennten OSM-Knoten am Wall bleiben bewusst **mehrdeutig**;
keine willkürliche Auswahl, kein Geocoder-Fallback. Die drei anderen
Referenzen haben jeweils genau einen explizit freigegebenen Indexeintrag.
Eine unbekannte oder nicht freigegebene Adresse wird nicht aufgelöst,
auch wenn ihre Straße in der Graphgeometrie existiert. Kein Kunden-/Wohnungs-
Adressindex und keine Liste der regionalen OSM-Topologie als Produkt-API.

Zwei lokale tatsächliche Extraktionen mit dem unveränderten Archiv und
PyOsmium 4.4.0 ergaben byteidentische Artefakte:

- 257.868 Knoten, 71.786 Ways, 1.163 Restriktionsrelationen, 5 Indexzeilen;
- gefiltertes PBF SHA-256 `ee960f8c1682fd6b04a349646a93195880a86b54e0c5937b2dd8b65bed47803e`;
- Index SHA-256 `4d563c67fe5e14f406655f66b3c963da48182dea2eb1ab47d4b5ea674ed3b51c`.

PyOsmium ist nur Entwickler-/QA-Abhängigkeit, nicht Produkt- oder Host-Paketvoraussetzung.
Die geprüfte Linux x86_64 CPython 3.12 Wheel-Datei aus [PyPI 4.4.0](https://pypi.org/project/osmium/4.4.0/)
`osmium-4.4.0-cp312-cp312-manylinux_2_27_x86_64.manylinux_2_28_x86_64.whl` hat
SHA-256 `ecafde45fe14ee68ac6090745b797aecc907dc7daa2ea4d33ebd568b37aa9733`.
Die unabhängige QA verwendet exakt dieses Artefakt, ohne globale Installation.

```sh
python3 -B -m unittest tests.project.test_bremen_fixture -v
# Offline, in der isolierten Entwicklerumgebung nach geprüfter Quellenbeschaffung:
python3 -B infrastructure/routing/bremen_fixture.py bremen-260101.osm.pbf neuer-ausgabeordner
```

[`bremen_qa.py`](../../infrastructure/routing/bremen_qa.py) verwendet exakt
beide gefilterten Pins, erzeugt die 26 tatsächlichen OSRM-Graphdateien im
netzlosen [QA-Container](../../infrastructure/routing/Containerfile.bremen-qa)
mit dem vorhandenen gepinnten Quellbuild und baut daraus das Manifest.
Geprüft werden eine reale 3×3-Fahrzeitmatrix (alle sechs gerichteten Werte
positiv; mindestens ein Richtungsunterschied), echte Mehrdeutigkeit,
fehlende/außerhalb liegende Adresse, Aktivierungswechsel vom synthetischen
Stand zu Bremen und zurück, alte Instanzbezüge, Routerausfall und Cleanup.
Der echte Docker-/Podman-Nachweis wird erst nach erfolgreichem Lauf eingetragen.
Kein produktiver Routingbetrieb oder Nachweis ganzer Bundesländergrenzen.

Die vorgeschlagene additive, autorisierte Schnittstelle ist in
[REGION-ROUTING-VERTRAG](../api/REGION-ROUTING-VERTRAG.md) getrennt entworfen;
sie ist ausdrücklich noch kein aufrufbarer API-Vertrag.
