# P05-11 · Regionale Operator-Aktivierung (isolierter Teilnachweis)

[Issue #320](https://github.com/rygos/CraftOS/issues/320) · [Paketvertrag](P05-11-REGION-PAKET.md) · [Graphgrenzen](P05-11-REGION-GRAPHGRENZEN.md)

Der private [Aktivierungsbaustein](../../tools/routing_activation.py) koppelt
**einen konkreten unveränderlichen Regionsstand** mit genau einem eigenen
lokalen OSRM-Prozess. Er ist noch nicht im Anwendungshost eingebunden.
Kein neuer API-Endpunkt, keine Rechte, keine externe Adressübertragung,
kein externer Dienst, keine automatische Buchung. Das bisherige Monaco-Labor
`./test.sh --routing` und der Standardstart bleiben unverändert.

## Vertrauensgrenze und Bedienung

Der Betreiber stellt das Paket in einem geschützten Verzeichnis, einen
**unabhängig** freigegebenen Manifest-Digest und den exakt gepinnten Router
im geprüften Quellbuild-Image bereit. Der Prozess muss in einer exklusiven
isolierten Umgebung ohne äußeren Netzwerkzugriff ausgeführt werden;
Port 5318 ist ausschließlich für seinen lokalen Router bestimmt. Kein Schutz
gegen böswillige Administratoren, fremde Prozesse oder manipulierte
Laufzeitbibliotheken im gleichen Namensraum. Der bisherige OSRM-Sicherheits-
und Lizenznachweis bleibt unverändert erforderlich; das QA-Toolchain-Image
ist kein freigegebenes Runtime-Image und wird nicht veröffentlicht.

Der Baustein prüft vorab das vollständige Paket, kopiert ausschließlich die
29 erlaubten regulären Dateien begrenzt und ohne Symlink-Folgen in sein
privates temporäres Verzeichnis, prüft **die kopierten Bytes** erneut gegen den
externen Digest (Manifest, PBF, Index und alle 26 Graphdateien) und verwendet
für Index und Router ausschließlich dieses schreibgeschützte Abbild. Es wird
kein Dateipfad, ausführbarer Befehl, Ziel-URL oder GPS-Punkt aus einem
Aufruf einer Routenabfrage übernommen. Der Router wird nur mit seinem
bekannten binären SHA-256 und fester lokaler MLD-Konfiguration gestartet.
Ein fremder lokaler Listener wird nicht angefasst und verhindert Aktivierung.

Ein erfolgreicher Operator-Aufruf `RegionalRuntime.activate(package, profile,
manifest_sha)` liefert Profil, Digest und einen neuen flüchtigen Instanzbezug.
`matrix(handle, (Address(...), Address(...)))` akzeptiert zwei bis sechs exakt
aufgelöste Adressen einschließlich Ort. Fehlende, mehrdeutige, veraltete oder
fremde Adressen/Instanzbezüge verhindern verlässliche Ergebnisse. Der Pfad
fragt nur `127.0.0.1:5318/table/v1/driving/` ab, ohne Proxy, Redirect oder
Fallback; gerichtete Dezimalsekunden werden ohne Schätzung übernommen,
negative/unplausible Werte sowie nicht passende Zeilen oder Waypoints
verworfen. Beide Waypoint-Arrays müssen innerhalb der 60-m-Snapgrenze
liegen; diese Prüfung ist kein Beweis richtiger Straßenverbindungen für
beliebige Karten. Nicht erreichbare Verbindungen bleiben `null`.

Ein Wechsel sperrt den bisherigen Instanzbezug, auch wenn gerade eine
Matrix gelesen wird; das begrenzte Ergebnis wird verworfen, der alte eigene
Prozess beendet und erst dann der neue Stand geprüft. Fehler bei der
Aktivierung lassen **keinen** Ersatzstand aktiv. Nach Deaktivierung, Wechsel
oder erneuter Aktivierung desselben Manifests bleiben frühere Instanzbezüge
ungültig. Der Context Manager räumt den eigenen Prozess und das eigene
Abbild auf. Host-Process-Manager, atomare externe Deployments und ein
öffentliches Produkt-Routing sind separate spätere Arbeiten.

## Reproduzierbare Entwicklerprüfung

```sh
python3 -B -m unittest tests.project.test_routing_activation -v
```

Format-, Transport- und Lifecycle-Tests verwenden synthetische Fixtures
und teilweise ausdrücklich simulierte Prozesse, nicht reale Fahrzeiten.
Der separate [QA-Container](../../infrastructure/routing/Containerfile.activation-qa)
übernimmt den vorhandenen OSRM-Quellbuild (`--target build`) und verwendet
nur die beiden eingecheckten synthetischen PBF/Index-Paare. Er erzeugt
mit den konkreten gepinnten `osrm-extract`, `osrm-partition`, `osrm-customize`
die 26 Graphdateien pro Paket, erstellt daraus jeweils sein Manifest und
verifiziert die lokale Umschaltung mit echten OSRM-Matrizen. Die Bauwerkzeuge
sind keine zusätzlichen Host-Voraussetzungen; der normale Testlaborstart
wird nicht um Python/Compiler erweitert. Die QA-Prüfung veröffentlicht
keine Images oder Kartendaten. Der tatsächliche Container-Nachweis wird
nach erfolgreichem Lauf dokumentiert.

Offen: der bestehende öffentliche Monaco-Adressvertrag enthält weder Ort
noch Regionsdigest und bietet eine kleine Auswahlliste. Eine größere Region
darf nicht darüber ungefiltert aufgelistet werden. Der spätere autorisierte
HTTP-/UI-Adapter muss daher bewusst eine separate exakte Suche und die
Instanz-/Versionsbindung bereitstellen, bevor dieses Modul im Anwendungshost
eingeschaltet werden kann. Eine real nutzbare deutsche OSM-Region mit
Attribution, Referenzrouten und Betriebsfreigabe bleibt ausdrücklich offen.
P05-11/M10 L599 nicht als vollständig ausweisen.
