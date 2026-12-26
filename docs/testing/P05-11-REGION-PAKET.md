# P05-11 · Regionale Routingpakete: Vorprüfung

[Issue #320](https://github.com/rygos/CraftOS/issues/320) · [P05-11 OSRM-Labor](P05-11-OSRM.md)

**Keine zusätzlichen Regionen im Anwendungshost.** Dieses Werkzeug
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

## Lokale Betreiberwahl für ein Paket

Der Betreiber kann Paket und unabhängig geprüfte Freigabe getrennt bereitstellen.
Die Vorprüfung im Linux-Entwicklungscontainer mit eingehängtem `/proc` lautet

```sh
python3 -B tools/routing_region.py --selection /run/craftos-region
```

Der absolute Ordner gehört der ausführenden UID und hat Modus `0500` oder
`0700`. Der Pfad darf keine symbolischen Links oder `..` enthalten.
Übergeordnete Verzeichnisse müssen root oder der ausführenden UID
gehören. Bei Schreibrechten für Gruppe oder andere ist das Sticky-Bit
erforderlich. Als `package/` genau den zuvor geprüften, schreibgeschützten
Paketordner einhängen. Die Betreiberdatei
`selection.json` daneben **getrennt** bereitstellen, niemals aus dem
Paket übernehmen. Sie gehört derselben UID, hat Modus `0400`, höchstens
1024 Byte, keine weiteren Hardlinks und genau eine der folgenden Formen.

- `{"schema":1,"enabled":false}` schaltet die Region ausdrücklich aus.
  Dafür ist kein Paket nötig.
- Für die Auswahl die Profilkennung und den vollständigen SHA-256 aus der
  unabhängigen Freigabe einsetzen. Die Platzhalter unten sind absichtlich
  keine gültige Auswahl.

```json
{
  "schema": 1,
  "enabled": true,
  "profile": "<freigegebenes-profil>",
  "manifest_sha256": "<64-kleine-hexadezimalzeichen>"
}
```

Bei Erfolg meldet das Werkzeug entweder die Deaktivierung oder das geprüfte
Profil mit Manifest-Digest und Anzahl der Adresszeilen. Es startet keinen
Router. Exitcode 1 bezeichnet eine abgelehnte Auswahl, Exitcode 2 einen
falschen Aufruf. Keine Kombination mit einem Paketpfad oder überschreibenden
Optionen. Die Auswahl enthält weder Dienstziel noch Pfad zum Router.

Die [private Aktivierung](P05-11-REGION-AKTIVIERUNG.md) übernimmt eine
Auswahl erst beim ausdrücklichen Aufruf von `RegionalRuntime.activate_selected`.
Es gibt keinen automatischen Dateiwächter. Zum Entziehen den Wechsel
auslösen oder die Runtime schließen. Vor dem Lesen der neuen Auswahl
widerruft die Runtime die vorige Instanz. Sie prüft die Auswahl vor der
Freigabe nochmals. Ein erkannter Austausch während des Starts beendet
den begonnenen Prozess. Fehlende Auswahl, ein unpassender Digest oder
ein ungültiges Paket lassen die Region gesperrt. Bei Rückkehr zum gleichen
Paket ist eine neue Instanzkennung erforderlich. Die Auswahl ersetzt weder
die Rechteprüfung im Anwendungshost noch den Schutz der Betreiberdateien.

```sh
python3 -B -m unittest tests.project.test_routing_selection -v
```

Die Tests prüfen den CLI-Aufruf in eigenen Prozessen, zwei künstliche
Pakete, Austausch und Entzug sowie den Weg vom verbundenen Unix-Stream
über die lokale Adressauflösung bis zur gerichteten HTTP-Testmatrix auf
Loopback. Die Routerprozesse sind simuliert. Die Graphbytes sind synthetisch.
Die [frühere Bremer Referenzprobe](P05-11-BREMEN-PUBLIC.md) und die
[Graphprüfung](https://github.com/rygos/CraftOS/pull/329) belegen nur
ihre jeweiligen Quellstände.

## Offene Nachweise

Eine erneute native Prüfung mit Docker und rootlosem Podman setzt die
vollständige Freigabe aus [#420](https://github.com/rygos/CraftOS/issues/420)
voraus. Für [#320](https://github.com/rygos/CraftOS/issues/320) fehlen
weiterhin die abgesicherte Anbindung des Anwendungsservers an die
[regionale Schnittstelle](../api/REGION-ROUTING-VERTRAG.md), die
berechtigungsgebundene Suche in der Oberfläche sowie die Abnahme des
tatsächlichen Einsatzgebiets. Die manuelle Routenvorschau und das
optionale Monaco-Labor bleiben unverändert.
