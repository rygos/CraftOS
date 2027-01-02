# P05-11 · Entwurf einer additiven regionalen Routing-Schnittstelle

[Issue #320](https://github.com/rygos/CraftOS/issues/320) · [privater Aktivierungsbaustein](../testing/P05-11-REGION-AKTIVIERUNG.md) · [Bremen-Referenzprobe](../testing/P05-11-BREMEN-PUBLIC.md)

**Entwurf, nicht implementiert, kein neuer öffentlicher Endpunkt oder neue
Berechtigung.** Der vorhandene kleine Monaco-V1-Vertrag `LocalAddress`
(PLZ, Straße, Hausnummer) und `RouteProfile` (kleine Auswahlliste) bleiben
unverändert. Größere Regionen dürfen nicht durch heimliche Änderung dieser
Verträge, ungebundene freie URLs oder Auflisten des regionalen Indexes
verfügbar gemacht werden.

## Vorgeschlagene additive V1-Unterressource

Innerhalb des bestehenden Mandant-/Gesellschaft-/Scheduling-Routing-Pfades:

- `GET .../routes/region`: ausschließlich aktuelles aktives Profil,
  vollständiger Manifest-Digest, opaker flüchtiger Instanzbezug und
  Attribution. Keine Adresse, Liste, Koordinate oder Dateipfade. Ausfall
  bzw. deaktivierte Region liefert neutral `unavailable`, kein Monaco-Fallback.
- `POST .../routes/region/lookup`: exakt ein ausdrücklich gewählter
  `generation`-Bezug und ein exakter `address`-Schlüssel. Antwort nur
  `complete`, `missing`, `ambiguous`, `invalid`, `unavailable` bzw. ein
  explizit als veraltet klassifizierter Bezug. Keine Koordinaten, Trefferliste,
  ähnliche Adressen, generische Suche oder Übertragung an einen Provider.
- `POST .../routes/region/preview`: ausschließlich derselbe aktuelle
  `generation`-Bezug, ein lokaler Kalendertag und 2–6 Stopps mit den bereits
  bestehenden strikten Zeitfenstern und je einem vollständigen Adressschlüssel.
  Ergebnis ist eine nicht buchende gerichtete Fahrzeit-/Wartezeitvorschau
  analog zum vorhandenen Monaco-Pfad, mit dem exakten Generationbezug und
  Attribution. Fehlende/mehrdeutige/nicht erreichbare Stops ergeben keine
  scheinbar vollständige Route. Keine automatischen Ersatzkoordinaten.

Beispiel mit **synthetischen** Daten, nicht als echter Zugriffsnachweis:

```json
{
  "generation": {
    "profile": "region-test",
    "manifestSha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    "instance": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
  },
  "address": {
    "postcode": "00000",
    "city": "Testort",
    "street": "Testweg",
    "houseNumber": "1"
  }
}
```

Der Generationsbezug ist ein **Versionsvergleich, kein Berechtigungsnachweis**.
Profilkennung und Digest entsprechen dem bestehenden Regionspaketvertrag;
`instance` ist der flüchtige opake Bezug der tatsächlichen privaten
Aktivierung, nicht durch Benutzer auswählbar oder aus einer Route ableitbar.
Bei Deaktivierung, Wechsel oder Neustart sind alte Bezüge ungültig, auch
nach Wechsel zurück auf denselben Manifest-Digest. Der aktuelle Wert darf
nur nach erfolgreicher Autorisierung ausgeliefert werden. Der Server
akzeptiert ausschließlich den gerade aktiven exakt gleichen Bezug; kein
vom Anfragenden gewähltes Paket oder Dateisystem-/Graph-/URL-Pfad.
Alle vier Adressfelder sind erforderlich und unverändert exakt (Unicode NFC,
kein Rand-Leerraum/Steuerzeichen, dieselben Feldgrenzen wie der
[Regionsvalidator](../testing/P05-11-REGION-PAKET.md)).

## Rechte und Integrationsgrenzen

1. Vor dem Lesen von Profil, Adressindex oder Routerstatus dieselbe bestehende
   Mandanten-/Gesellschaftsautorisierung wie bei der öffentlichen
   `RoutePreview` mit `scheduling.dispatch.read` durchführen. Kein neuer
   Standardrollenzugriff, kein anonymer, kein Geräte- oder API-Token-Bypass.
   Welche vorhandenen zulässigen Actor-Arten exakt genutzt werden, muss die
   Implementierung gegen den bestehenden Endpunkt abgleichen; keine
   stillschweigende Erweiterung.
2. Für einen späteren tatsächlich zugewiesenen Termin/Auftrag nicht aus
   Titel, Kundennamen oder Termintext ableiten, sondern die bestehenden
   konkreten autorisierten Referenzen, Gesellschaft **und** Niederlassung,
   Zuordnungs-/Ressourcenrevision und aktuellen Projekt-/Adressbezug erneut
   unter den zuständigen Sperren prüfen. Dieser Entwurf nimmt noch keine
   neuen Auftrags-IDs oder personenbezogenen Standortdaten an.
3. Verbindliche lokale Betreiberkonfiguration, unabhängig gepinnter
   Manifest-/Graphstand, unveränderliches read-only Abbild und derselbe
   tatsächliche Prozess für Index und Matrix. Eine neue Produktintegration
   darf keinen unverbundenen gehosteten Index mit einem anderen OSRM-Graph
   am lokalen Port koppeln. Kein externes Netz, keine Logs roher Adressen.
4. Berechtigung und relevanter Actor-/Scope-/Generationsstand vor der
   Rückgabe erneut prüfen. Kein langes Netzwerk-I/O unter einer
   Mandantentransaktion; bei Wechsel/Entzug laufende Ergebnisse verwerfen.
5. Vor Produktaktivierung: konkrete HTTP-/UI-Integrationsprüfung mit
   absichtlich fremden Mandant-/Gesellschaft-/Auftragsbezügen, gleicher
   PLZ/Straße/Hausnummer aber anderem Ort, ungültigen/mehrdeutigen Adressen,
   altem Manifest-/Instanzbezug, deaktiviertem Router, gerichteten
   Erreichbarkeitswerten und tatsächlicher Docker-/Podman-Bereinigung.

Noch ausdrücklich zu entscheiden/implementieren ist die private technische
Kopplung von Betreiberprozess und bestehendem .NET-Host ohne neue
unvertrauenswürdige Netzschnittstelle, ein versionierter DTO-/Parser-/Fehler-
Vertrag, sichere Konfigurations-/Reload-Lebensdauer, gezielte Berechtigungs-
Prüfung und das passende UI. Keine produktive Betriebsfreigabe, bevor dieser
Entwurf und die tatsächliche Weiterentwicklung unabhängig geprüft wurden.

## Warum die regionale Eingabe noch gesperrt bleibt

Die [Routenvorschau](../../src/Modules/Scheduling/Infrastructure/Routing/LocalPreview.cs)
prüft Mandant, Gesellschaft und `scheduling.dispatch.read`. Die
[Weboberfläche](../../apps/web/src/RoutePreviewPanel.tsx) wählt bekannte
öffentliche Orte im Monaco-Profil. Der [V1-Schlüssel](../../src/Modules/Scheduling/Contracts/LocalRoute.cs)
enthält keinen Ort und keinen Bezug zu einem zugewiesenen Auftrag. Ein
Freitextfeld für beliebige Viererschlüssel würde die bisherige Auswahl
auf den gesamten Regionalindex ausweiten.

Der [persönliche Auftrag](../../src/Modules/Scheduling/Contracts/MobileOrders.cs)
bindet die serverseitige Momentaufnahme an Person, Mitgliedschaft, Mandant,
Gesellschaft, Niederlassung, Zuweisung und Buchungsstand. Die
[Prüfung](../../src/Modules/Scheduling/Infrastructure/MobileOrderSelection.cs)
nutzt eine aktive Sitzung und aktuelle Projektdaten. Der Bezug `SiteId`
enthält jedoch keine Anschrift. Weder [Projektort](../../src/Modules/Projects/Contracts/ProjectWork.cs)
noch [Objektverweis](../../src/Modules/CRM/Contracts/Properties.cs)
liefern eine freigegebene Einsatzadresse. Das
[Adressbuch](../../src/Modules/CRM/Infrastructure/AddressBook.cs) prüft
zusätzlich `crm.addresses.read`. Seine
[Adressen](../../src/Modules/CRM/Contracts/Addresses.cs) gehören zum Kunden
und haben keine eigene Hausnummer als separates Feld.

Für eine auftragsbezogene Abfrage fehlt daher die fachlich bestätigte
Zuordnung einer genauen, versionierten Einsatzadresse zum zugewiesenen
Objekt. Beim späteren Lesen müssten die zuständigen Module sowohl diesen
Bezug als auch die genannten Rechte vor der Abfrage und vor der Ausgabe
bestätigen. Keine Ableitung aus Kundendaten, Freitext, Titel oder
Rechnungsanschrift. Bis dahin bleiben die regionale Suche in API und
Oberfläche sowie die Kopplung an echte Auftragsdaten gesperrt.

## Privater Wire-V1-Zwischenschritt (noch ohne Listener und Host-Anbindung)

Der interne Baustein `tools/routing_ipc.py` und sein .NET-Gegenstück
`RegionalIpc` behandeln ausschließlich einen bereits verbundenen lokalen
AF_UNIX-Stream. Sie öffnen/binden selbst keinerlei produktiven Socket oder
Adresse.

### Linux-Empfang im Regionsprozess

Bei jedem `serve_connected` muss der Betreiber die erwartete UID und GID
der Gegenstelle im Namensraum des Empfängers unabhängig vorgeben.
Der Empfänger verlangt einen verbundenen Unix-Stream und prüft vor
der ersten Anfrage die vom Kernel gelieferte Gegenstelle mit
[`SO_PEERCRED`](https://man7.org/linux/man-pages/man7/unix.7.html).
Kennung 0, 65534 und die systemeigenen
[Ersatzkennungen für nicht abgebildete IDs](https://man7.org/linux/man-pages/man7/user_namespaces.7.html)
werden abgewiesen. Eine nicht sichtbare Prozess-ID oder ein nicht lesbarer
Wert unter `/proc/sys/kernel/overflow{uid,gid}` sperrt die Anfrage.

`SO_PASSCRED` muss vor dem ersten Byte eingerichtet sein. Der Empfänger
vergleicht PID, UID und GID jedes empfangenen Datenabschnitts mit der
ursprünglichen Gegenstelle. Zusätzliche oder abgeschnittene Kontrolldaten
führen zum Abbruch. Die Tests verwenden zwei verbundene lokale Sockets
unter einer unprivilegierten Linux-Kennung. Sie prüfen auch einen Wechsel
des sendenden Prozesses nach dem Längenfeld sowie unzulässige
Dateideskriptoren.

Diese Prüfung schützt die Empfängerseite des internen Transports.
Sie authentifiziert keinen CraftOS-Benutzer. Der private .NET-Client
prüft seine Gegenstelle unabhängig. Sie setzt eine eigens isolierte Dienstkennung
ohne privilegierte Prozesse und ohne Weitergabe des verbundenen Sockets
voraus. Vor einer Hostkopplung fehlen insbesondere der tatsächliche Betrieb
mit geschützten Socketpfaden, sichtbaren Prozesskennungen und der
Nachweis der UID-/GID-Abbildung je Engine. Kein Ausweichen auf eine
schwächere Prüfung bei getrennter PID-Sicht.

```sh
python3 -B -m unittest tests.project.test_routing_ipc tests.project.test_routing_selection -v
```

### Nachrichtenformat

Ein Verbindungsversuch umfasst genau eine Nachricht je Richtung:
vier Bytes unsigned Big-Endian Länge (1–16384), genau so viele Bytes
UTF-8-JSON, anschließend EOF der Senderichtung. Keine Folgeframes,
unbekannten Felder, alternativen Operationen, Fallbacks oder Pfad-/URL-Felder.
Nur folgende Anfragen (jeweils zusätzlich `v:1`):

- `op:"status"`
- `op:"lookup"`, `generation` und genau eine `address`
- `op:"matrix"`, `generation` und `addresses` (2–6 exakte Schlüssel)

Generationen und Adressen verwenden die oben angegebenen Feldnamen und
unveränderten Feldgrenzen. Jede Antwort enthält `v:1`, dieselbe `op` und
`state`. Status `complete` enthält `generation` und `source`
(`name`, ISO-Datum `version`, `license`). Lookup und Matrix enthalten bei
`complete`, `missing`, `ambiguous` ausschließlich den exakt angefragten
Generationsbezug; eine vollständige Matrix enthält zusätzlich `deciseconds`
als gerichtetes quadratisches Array mit ggf. null für nicht erreichbare
Richtung, ganzzahligen Werten 0–864000 und Nullzeit auf der Diagonale.
Gleiche exakte Adresse muss Nullzeit aufweisen; verschiedene Schlüssel
können nach validierter Auflösung denselben Punkt haben. Keine Koordinaten
oder abgeleiteten Alternativtreffer. `invalid`, `stale`, `unavailable`
enthalten keinerlei Generation/Details. Status kennt nur `complete`
oder `unavailable`. Fehlerhafte Frames werden geschlossen, nicht
protokolliert; der Client liefert keine erfolgreiche Antwort daraus.

Ein durchgehendes monotones 3s-Transportbudget umfasst Schreiben, Lesen
und EOF; keine Verlängerung durch einzelne empfangene Bytes. Abbruch wird
beachtet und Socket-Eigentum endet nach der einzelnen Anfrage. Python
liefert nach Ablauf/Abbruch auch dann kein neues Ergebnis aus, wenn eine
synchron aufgerufene Runtime später zurückkehrt. Das ist keine neue
Interruptionsgarantie für den bereits vorhandenen Aktivierungs-Lock:
ein zukünftiger Listener muss seine parallelen Annahmen und
Aktivierungs-/Shutdown-Lebensdauer gesondert begrenzen. Keine abgelösten
Worker des Adapters. Dieselbe Runtime prüft den Generationstand vor
und nach Auflösung; der Adapter prüft ihn erneut vor der Antwort.
Eine spätere Host-Integration muss vor Freigabe den aktuellen
Generations- **und** Berechtigungsstand erneut prüfen; eine Übertragung
kann nicht zukünftige Entzüge vorwegnehmen.

Synthetische gemeinsame Wire-Vektoren in
`tests/project/routing_ipc_vectors.json` und verbundene lokale
Teststreams in Python/.NET prüfen exakte Richtungen, Generationen,
Ausfall, Format/EOL und Abbruch. Dies ist keine produktive
Socket-/Container-, Netzwerk-, Berechtigungs- oder Regionsfreigabe.
Die Testdateien enthalten nur künstliche Adressschlüssel.

Vor tatsächlicher Kopplung sind der fest konfigurierte Socket in einem
betreibereigenen nicht durch den Host beschreibbaren Verzeichnis,
Datei-/Verzeichnisrechte, identische tatsächlich gemappte Peer-IDs
in Docker und rootless Podman (beide Richtungen), keine symbolischen
Umleitungen und eine sichere Listener-Lebensdauer unabhängig nachzuweisen.
Der bestehende Monaco-V1-Pfad bleibt unverändert. Kein neuer API-Endpunkt.

## Privater Client und Freigabe beim Verbrauch

[RegionalClient](../../src/Modules/Scheduling/Infrastructure/Routing/RegionalClient.cs)
ist ein interner Baustein für Linux x86-64. Es gibt keine Registrierung,
keinen produktiven Listener und keine öffentliche Routensuche. Der Betreiber
muss Verzeichnis, beide Prozesskennungen, Startzeit des Regionsprozesses
in Kernel-Ticks, getrennte UIDs und eine dedizierte gemeinsame primäre GID
unabhängig vorgeben. Keine dieser Angaben kommt aus einer Adressanfrage.
Beide Prozesse benötigen gleiche reale, effektive, gespeicherte und
Dateisystem-IDs je Prozess, keine weiteren Gruppen, keine wirksamen,
vererbbaren, erlaubten oder ambienten Fähigkeiten und `NoNewPrivs=1`.
Die Kennungen müssen im selben PID-, Benutzer- und Zeitbezug sichtbar
sein. Die Gegenstelle prüft der Client vor dem Senden mit
[`SO_PEERCRED`](https://man7.org/linux/man-pages/man7/unix.7.html).
[RegionalPeer](../../src/Modules/Scheduling/Infrastructure/Routing/RegionalPeer.cs)
prüft zusätzlich die Kernel-Absenderdaten jedes Antwortfragments und
verwirft zusätzliche oder abgeschnittene Kontrolldaten. Eine Übergabe
verbundener Deskriptoren ist unzulässig.

Der private Ordner gehört dem Regionsprozess, hat Modus `0750` und
enthält genau die fest benannten Betriebsmittel `region.sock` (`0620`)
und `generation` (reguläre Datei, `0640`), jeweils mit der gemeinsamen
Gruppe. Beide haben genau einen Verzeichniseintrag. Keine symbolischen
Links. Der Betreiber schützt auch alle übergeordneten Verzeichnisse.
Der Anwendungshost darf die Einträge weder erzeugen noch austauschen.
Für den gekoppelten Betrieb ist `publication_directory` in
[RegionalRuntime](../../tools/routing_activation.py) auf denselben privaten
Ordner zu setzen. Der Betreiber stellt die leere Generationsdatei bereit
und hält ihren Inode unverändert. Genau eine Runtime darf schreiben.

Ein Server kann noch nach der letzten Versionsprüfung eine alte Antwort
versenden. Daher gilt eine Antwort auf dem Transportweg immer als ungeprüft.
Vor einem Wechsel oder Stopp nimmt die Runtime eine exklusive
[`flock`-Sperre](https://man7.org/linux/man-pages/man2/flock.2.html) und
leert die Generationsdatei. Nach erfolgreichem Start schreibt sie PID,
Prozessstart, Profil, Manifest-Digest und Instanz, je eine ASCII-Zeile.
Scheitert die Auswahl nach dem Leeren, gibt es keinen gültigen Stand.
Wenn die Sperre binnen einer Sekunde nicht zu bekommen ist, hat der
Wechsel noch nicht begonnen. Der Betreiber darf ihn nicht als abgeschlossen
melden und muss die Ursache vor einem erneuten Versuch klären.

Der Client prüft vor der Verbindung, nochmals vor dem Senden und zur
Übernahme des Ergebnisses die aktive fachliche Freigabe und dieselbe
Generation. Nur im letzten synchronen Aufruf darf er die Antwort nutzen.
Dabei hält er zugleich die nicht blockierend erworbene gemeinsame
Dateisperre und die fachliche Lesesperre. Während der Socketübertragung
hält er keine davon. Ein laufender Wechsel, ein anderer Prozess oder eine
abweichende Instanz unterbindet die Übernahme auch bei einer formal
gültigen verspäteten Antwort. Der Empfang unterliegt einer gemeinsamen
Drei-Sekunden-Frist. Die synchronen Prüfungen und der Verbraucher müssen
kurz und begrenzt bleiben. Sie dürfen keine weiteren Netzwerkoperationen
starten. Der Verbraucher erhält nur eine an den Aufruf gebundene Ansicht.

### Noch erforderliche Nachweise

- Erst nach Klärung von [#420](https://github.com/rygos/CraftOS/issues/420)
  mit den freigegebenen Images je Docker und rootlosem Podman das feste
  lokale Verzeichnis ohne Netzfreigabe koppeln. Schreibzugriff nur für
  den Regionsprozess. Gleiche Inodes und tatsächlich wirksame Sperren auf
  beiden Seiten, ID-Abbildung, Prozessstart, fehlende Privilegien, EOF,
  Ausfall, Neustart, blockierter Wechsel und begrenztes Herunterfahren
  nachweisen. Der Listener muss `SO_PASSCRED` vor dem ersten Byte
  einrichten. Keine gemeinsame privilegierte Benutzerkennung als Ausweg.
- Die spätere Implementierung von `IRegionalReadAuthority` muss die
  aktuelle Sitzung sowie den vollständigen oben beschriebenen fachlichen
  Bezug unter den zuständigen Sperren mit genau diesen Adressschlüsseln
  und ihrer Reihenfolge vergleichen. Es gibt bisher keine solche
  freigegebene Quelle. Eine spätere Anzeige benötigt eine eigene aktuelle
  Freigabe unmittelbar bei der Übernahme. Keine Zwischenspeicherung oder
  spätere Veröffentlichung einer früheren Transportantwort. Ein bereits
  dargestellter Stand muss bei Widerruf oder Wechsel ungültig werden.
- [Clientprobe](../../tests/integration/regional_client/Probe.cs) und
  [lokale Gegenstelle](../../tests/integration/regional_client/peer.py)
  verwenden ausschließlich synthetische Schlüssel, zwei getrennte
  unprivilegierte Prozesse und vorgegebene Testzeiten. Sie prüfen keine
  realen Kundenadressen, produktiven Berechtigungen oder OSRM-Container.
