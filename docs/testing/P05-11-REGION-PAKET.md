# P05-11 · Regionale Routingpakete: Vorprüfung

[Issue #320](https://github.com/rygos/CraftOS/issues/320) · [P05-11 OSRM-Labor](P05-11-OSRM.md)

**Noch keine Aktivierung weiterer Regionen.** Diese isolierte Entwicklungsstufe
prüft einen lokalen Paketordner und dessen Adressindex vor einer späteren
Installation. Das bestehende `./test.sh --routing` mit Monaco und der reguläre
Laborstart ohne Routing bleiben unverändert. Es werden weder Kundendaten noch
ein externer Dienst verwendet. Es gibt keine Änderung an Rechten, API, UI,
OSRM-Transport, Containerimage, Quellbuild oder an der Buchungslogik.

## Paketformat V1

Ein vertrauenswürdiger, separater, netzloser Graph-Build muss Adressindex und
OSRM-Graph aus **demselben gefilterten PBF** erzeugen. Das Paket wird anschließend
schreibgeschützt abgelegt. Das Manifest enthält:

| Pflichtfeld | Inhalt |
| --- | --- |
| `schema` | Ganzzahl 1 |
| `profile` | 2–64 ASCII-Kleinbuchstaben/Ziffern/Bindestriche, Anfang und Ende alphanumerisch |
| `source` | `name`, ISO-Datum `version`, `original_sha256`, `filtered_pbf_sha256`, `license` (`ODbL-1.0` oder reine synthetische Testdaten: `synthetic`) |
| `bounds` | `west`, `south`, `east`, `north`: nicht entartetes Rechteck in WGS84 |
| `index_sha256` | SHA-256 von `addresses.json` |
| `graph` | `router`: `osrm-backend 26.5.0+dfsg1-3`; `algorithm`: `mld`; `profile`: `car`; `filtered_pbf_sha256`; `files`: vollständige Liste fixer OSRM-Dateinamen und SHA-256 |

Zulässig sind exakt `manifest.json`, `region.osm.pbf`, `addresses.json` und
die 26 vom festgelegten MLD-Graphen erwarteten
[`region.osrm.*`-Dateien](../../tools/routing_region.py).
Zusätzliche Dateien, fehlende Einträge, fremde Pfade, Symlinks, nicht reguläre
Dateien, andere Versionen und doppelte JSON-Felder werden abgewiesen.
Das Manifest ist höchstens 32 KiB groß; Index maximal 16 MiB bzw. 100.000
Adresszeilen, PBF maximal 256 MiB, jede Graphdatei maximal 512 MiB und Paket
insgesamt maximal 2 GiB. Dateiinhalte werden während der Prüfung begrenzt
gelesen und gehasht, Graphdaten nicht vollständig in den Speicher übernommen.
Diese Grenzen dienen kleinen regionalen Laborpaketen, nicht ganz Deutschland.

Der Index ist ein JSON-Objekt mit `filtered_pbf_sha256` und `addresses`.
Je Zeile sind `postcode`, `city`, `street`, `house_number`, `longitude`
und `latitude` erforderlich. Koordinaten haben höchstens sieben Nachkommastellen
und müssen innerhalb der angegebenen Grenzen liegen. Die Adressschlüssel sind
nichtleere, begrenzte Unicode-NFC-Texte ohne Rand-Leerraum oder
Steuerzeichen. Ein Schlüssel wird nur bei genau einem Datensatz aufgelöst.
Auch zwei Einträge mit demselben Punkt bleiben mehrdeutig. Ortsname und
PLZ sind beide erforderlich; keine Normalisierung auf ähnliche Treffer.

Das Ergebnis von `Region.exact` ist genau eine der Zustandsangaben
`complete` (mit einem Punkt), `missing`, `ambiguous` oder `invalid`.
Es gibt keine Liste aller Adressen, keine teilweise Suche, keinen
Geocoder-Fallback und keine URL. Ein Verweis enthält immer Profil *und kompletten
Manifest-Digest*. Selbst beim Wechsel auf eine neue Version derselben Region
wird ein alter Verweis abgewiesen. Die Methode ist nur ein interner Baustein:
Die bestehende Routing-Berechtigungsprüfung muss **vor** einer späteren
API-Nutzung erfolgen.

## Prüfung und Vertrauensgrenze

Nur als Entwicklungs-/CI-Hilfswerkzeug in geeigneter isolierter Umgebung:

```sh
python3 -B tools/routing_region.py /pfad/zum/paket --profile hamburg-test \
  --manifest-sha256 <separat-gepruefter-manifest-sha256>
python3 -B -m unittest discover -s tests/project -p test_routing_region.py -v
```

Der Manifest-Digest muss **unabhängig** aus dem überprüften Build-/Freigabeprozess
kommen, nicht aus einem unvertrauten Paket berechnet und blind übernommen
werden. Erfolgreich ist nur die Prüfung, keine Installation. Ein Digest beweist
Dateigleichheit mit dem freigegebenen Manifest, nicht die Herkunft oder fachliche
Gültigkeit beliebiger Graphbytes. Die Bindung zum gefilterten PBF wird in Index
und Graphnachweis geprüft, ersetzt aber nicht die tatsächliche Herleitung beider
Artefakte im vertrauenswürdigen Build. Der Paketordner einschließlich Verzeichnispfad
muss vor Überprüfung und während eines späteren Betriebs unveränderlich und
gegen Austausch durch andere Prozesse geschützt sein. Die Prüfung ist kein
Schutz gegen einen böswilligen Administrator.

Für Nutzer des Testlabors bleibt es beim vorhandenen Docker-/Podman-only-Start;
das Hilfswerkzeug ist **keine zusätzliche Host-Voraussetzung**.

## Noch offen

- Vertrauenswürdig reproduzierbarer Index-/Graph-Build mit geeignetem kleinen
  regionalen OSM-Auszug, Kartenattribution und Lizenznachweis.
- Tatsächliche Aktivierung/Deaktivierung über serverseitig gepinnten Digest,
  read-only Graph und Backend-Index derselben Generation, atomarer
  Neustart/Wechsel und Abbruch laufender Vorschauen. Kein ungeprüfter
  Graph darf den bestehenden Loopback-Dienst ersetzen.
- An die vorhandenen Rechte gekoppelte einzelne Adresssuche, UI, HTTP-Tests
  einschließlich fremder und veralteter Verweise, tatsächliche gerichtete
  OSRM-Tabellen, Ausfall, Docker und Podman mit scoped cleanup.
- Kleiner deutscher öffentlicher Kartenausschnitt mit drei geeigneten
  Adressen, Geräte-/Betriebsabnahme und die übrigen P05-11-Nachweise.

Die synthetischen Testpakete prüfen Format, Hashes, Grenzen, Mehrdeutigkeit
und Generationswechsel; sie enthalten **keine lauffähigen OSRM-Graphen**.
Eine erfolgreiche Paketprüfung ist daher keine technische Gesamtfreigabe
für P05-11 oder M10 L599.
