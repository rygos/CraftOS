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
Matrix gelesen wird. Der lokale HTTP-Client setzt neben seinem
Verbindungs-/Inaktivitätstimeout eine absolute Zwei-Sekunden-Frist:
ein einzelner Watchdog beendet ausschließlich den verbundenen Socket,
auch während Header-/Body-Lesen. Er wird bei jeder Rückgabe abgebrochen
und gejoint; keine dauerhaften Threads. Das begrenzte Ergebnis wird
verworfen, der alte eigene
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
keine Images oder Kartendaten. Der tatsächliche Container-Nachweis:

[QA 51343066124](https://github.com/rygos/CraftOS/actions/runs/51343066124)
prüfte den Produktstand `25a2cf6fb76aff5b68d32c08ca0e75596510cff7` (Tree
`d5816ec8a4ae817a3be75b7b4533abcb7f25b1f5`). Beide unabhängigen Jobs
verifizierten die exakte Produktidentität, bauten den gepinnten Quellbuild,
erzeugten zwei vollständige reale 26-Datei-Graphen und lasen die tatsächlichen
Matrizen nach privater Paketaktivierung mit dem gepinnten Router.

| Engine | Vollständiger Graph A→B / B→A | Abgeschnittener Graph A→B / B→A |
| --- | ---: | ---: |
| [Docker 28.0.4](https://github.com/rygos/CraftOS/actions/runs/51343066124/job/158619025354) | 193,1 s / 720,3 s | 716,1 s / 716,1 s |
| [Rootless Podman 4.9.3](https://github.com/rygos/CraftOS/actions/runs/51343066124/job/158619024741) | 193,1 s / 720,3 s | 716,1 s / 716,1 s |

Die beiden isolierten QA-Image-IDs waren
`sha256:5518ea1ab82432612c5292a1722eee753c2ad2624f94c9b9b2df9027ab9d1042`
(Docker) und
`sha256:a197609ca87e7974d24cc7962cfae2e29f6ac349e9a9794979642104db89cc17`
(Podman); keine Veröffentlichung. Beide Laufprotokolle bestätigen explizit
verweigerte alte Instanzbezüge (auch nach Rückwechsel), falschen externen
Manifest-Digest, absichtlich beschädigte Graphdatei, ausgeschlossene
Außenadresse und deaktivierten Router, jeweils ohne Ersatzstand. Eigene
lokale Prozesse wurden beendet. Dieser Nachweis ergänzt die vorhandene
Graphgrenzenprobe; er ist keine Produktivfreigabe. Lokal außerdem 36
Routing-Unittests, 44 Architekturtests und Projektbaseline bestanden.

**Review-Nachtrag:** Der tatsächliche Containerlauf oben verwendete noch
den früheren HTTP-Client. Die unabhängige Reproduktion einer langsam
fragmentierten Header-Antwort zeigte 3,288 s statt der vorgesehenen
Zwei-Sekunden-Frist. Die anschließende gezielte Transportkorrektur
ändert weder Graphdaten noch Router-/Indexbindung, Aktivierungslogik oder
Paketformat. Zwei tatsächliche private Loopback-Server senden bewusst
Headerfragmente alle 0,65 s bzw. Bodyfragmente alle 0,075 s: beide
Antworten wurden lokal als `unavailable` verworfen (2,014 s / 2,046 s;
Testgrenze <2,8 s zur Berücksichtigung der Systemplanung). Ein normaler
JSON-Response blieb tatsächlich nutzbar; eine vollständige JSON-Nutzlast
mit unvollständiger deklarierter Content-Length wurde abgewiesen. Die
synthetischen HTTP-Testwerte sind keine neuen gemessenen OSRM-Fahrzeiten.
38 Routingtests nach der Korrektur erfolgreich. Die genaue reguläre CI
bleibt erforderlich.

Offen: der bestehende öffentliche Monaco-Adressvertrag enthält weder Ort
noch Regionsdigest und bietet eine kleine Auswahlliste. Eine größere Region
darf nicht darüber ungefiltert aufgelistet werden. Der spätere autorisierte
HTTP-/UI-Adapter muss daher bewusst eine separate exakte Suche und die
Instanz-/Versionsbindung bereitstellen, bevor dieses Modul im Anwendungshost
eingeschaltet werden kann. Eine real nutzbare deutsche OSM-Region mit
Attribution, Referenzrouten und Betriebsfreigabe bleibt ausdrücklich offen.
P05-11/M10 L599 nicht als vollständig ausweisen.

## Private Status- und exakte Lookup-Verträge (Folgeschritt #320)

`RegionalRuntime.status()` beschreibt ausschließlich die gerade aktive und lebende
Instanz mit dem genauen Profil-/Manifest-/Instanzbezug und den validierten
Quellmetadaten (Name, Version, Lizenz). Kein Index, Adressbestand, Pfad, keine
Koordinate und kein Aktionsrecht wird ausgegeben. Ein fehlender oder gestoppter
Router liefert neutral `unavailable`. `lookup(handle, address)` prüft denselben
aktuellen, exakt adressierten Instanzbezug und genau einen vierteiligen Schlüssel.
Nur Zustand und bei aktuell bestätigter Instanz der angefragte Bezug werden
zurückgegeben (`complete`, `missing`, `ambiguous`, `invalid`, `stale`,
`unavailable`); kein Trefferpunkt oder alternativer Vorschlag. Ein Wechsel
widerruft in Bearbeitung befindliche Abfragen; Rückwechsel erzeugt eine neue
Instanzkennung. Der Index und die Quellmetadaten stammen aus demselben bereits
validierten privaten Snapshot wie der Router. Das bestehende Matrix-Verhalten
und der Monaco-Vertrag bleiben unverändert.

Die ergänzten deterministischen Tests verwenden synthetische Paketdateien und
simulieren nur den Routerprozess; sie beanspruchen keinen neuen OSRM-, Container-
oder Betriebsnachweis. Ein späterer Host-Adapter muss jeden Zugriff mit dem
bestehenden Mandant-/Gesellschaftsrecht autorisieren und vor Rückgabe erneut
prüfen, den privaten Betreiberprozess über eine kausal gebundene, feste und
begrenzte IPC-Schnittstelle erreichen (kein frei wählbarer Dateipfad, URL oder
Aktivierungsaufruf) und geänderte Instanzen verwerfen. Ein isolierter lokaler
Unix-Socket mit minimalen Eigentümer-/Mount-Rechten, ohne Netzfreigabe,
getrennt geprüftes Runtime-Image und echte Docker-/Podman-Laufzeitnachweise sind
noch nicht implementiert. Keine Änderung des Standardprofils, keine neuen Rechte,
keine Buchung und kein öffentlicher Endpunkt in diesem Schritt.
