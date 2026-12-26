# Self-Hosting: erste Installations-Vorprüfung (kein Installerstart)

[#411](https://github.com/rygos/CraftOS/issues/411) · M35, P00-06/07/10, P19-13/14/17

Diese erste Grundlage für eine spätere Kundeninstallation **installiert und startet CraftOS nicht**. Sie prüft vorhandene, separat aus der CI bezogene Build-Kandidaten für Host/Migrator und Web und einige lokale Voraussetzungen einer leeren Einzelinstallation. Sie gilt weder als freigegebenes Kundenpaket noch als Feldtest-, Sicherheits- oder Produktionsabnahme. Die bestehende Sperre für Entwicklungs-/Monitoring-Images in [BL-004](../project/BLOCKERS.md#bl-004--container-images-produktionssperre-bleibt-bestehen) wird nicht aufgehoben. `test.sh` bleibt ein getrenntes, wegwerfbares Testlabor.

Die Befehle `check` und `plan` bleiben rein lesend. Der getrennte nächste
Schritt [stage und verify-stage](SELF-HOSTING-STAGING.md) beschreibt die
ausdrücklich ausgelöste persistente Kopie und ihre spätere lokale Prüfung.

## Voraussetzungen und Aufruf

- Linux x86_64, normaler Benutzer. Lokales Rootless-Podman oder echte lokale Docker Engine ab 28. Bash und übliche GNU/Linux-Systemwerkzeuge (insbesondere coreutils, awk, cmp, Portstatus unter /proc) sind Voraussetzung. Keine SDKs, Compiler, Python oder Compose-Installation für diese Vorprüfung.
- Zwei **bereits entpackte** [Build-Kandidaten](CI.md#artefakte-und-lokale-prüfung) aus derselben vollständigen erwarteten Git-Commit-SHA: Backend-Linux-amd64 und Web. Jedes Kandidatenverzeichnis enthält genau seine eigene Archivdatei, BUILD-INFO.txt und SHA256SUMS; keine zusätzlichen Dateien. Das Backend-Archiv ist der OCI-Kandidat mit Host und Migrator, das Web-Archiv der zugehörige gebaute Browserclient.
- Bereits vorhandenes, leeres, privat berechtigtes Datenverzeichnis für **eine neue** Installation (0700, Eigentümer aktueller Benutzer). Alle drei Verzeichnisse als absolute, kanonische Pfade ohne symbolische Links oder Pfadumwege auswählen. Keine Zugangsdaten darin bereitstellen. Verzeichnisse während der Prüfung nicht von anderen Prozessen verändern lassen.
- Einen vorgesehenen HTTPS-Port ab 1024 und den vom Betreiber vorgegebenen Mindestfreiraum auf dem Datenträger des Datenverzeichnisses in MiB festlegen. Diese Größe ist keine Produktkapazitätsempfehlung. Das Release-Profil, die tatsächlichen Storage-Volumes sowie langfristig benötigte Kapazität sind noch festzulegen.

Im Projektverzeichnis (Beispielwerte ersetzen; vollständige Commit-SHA **unabhängig** von den erhaltenen Dateien auswählen, z. B. aus dem bekannten CI-Lauf):

```sh
./install.sh check --engine podman \
  --revision 0123456789abcdef0123456789abcdef01234567 \
  --backend-dir /home/operator/candidates/backend \
  --web-dir /home/operator/candidates/web \
  --state-dir /home/operator/craftos-data \
  --https-port 8443 --min-free-mib 10240
```

Alternativ `--engine docker`. Keine automatische Engine-Auswahl: eine Entscheidung für die vorhandene lokale Engine treffen. Hilfe: `./install.sh --help`. Ein Fehlschlag verhindert die positive Abschlussmeldung; kein `install`-, `start`-, `reset`- oder `update`-Befehl ist umgesetzt.

### Zusätzlicher unabhängig gepinnter Kandidatenindex

Für eine zusammengehörige Kandidatenpaarung kann der Betreiber die
beiden Optionen `--index /home/operator/candidates.index` und
`--expected-index-sha256 <64-kleine-hex-Zeichen>` gemeinsam ergänzen.
Der erwartete Digest muss **unabhängig** von den heruntergeladenen
Dateien und dem Index bezogen werden (wie die erwartete Commit-SHA).
Das [Build-seitige Indexformat](SELF-HOSTING-BUNDLE.md) wird bytegenau
aus den tatsächlich geprüften sechs Dateien rekonstruiert: feste
Reihenfolge, logische Pfade backend/web, Größen, SHA-256, Revision und
Kandidatenprofil; keine aus Eingaben abgeleiteten Dateipfade. Die zwei
explizit übergebenen Kandidatenverzeichnisse entsprechen dabei den
logischen Labels backend und web. Index und Metadaten sind auf je 4096
Bytes beschränkt, Archive auf je 8 GiB. Ein optionaler Index darf nicht
einzeln oder mit fehlendem Digest übergeben werden. Ohne beide Optionen
bleibt der ursprüngliche Modus nur eine lokale Konsistenzprüfung; er
belegt ausdrücklich keinen unabhängig gepinnten Index.

Der Betreiber muss Index und Kandidatendateien während der Prüfung
vor konkurrierenden Veränderungen schützen. Diese Vorprüfung ist weder
Signaturprüfung noch Installationsfreigabe. Ein späterer Installer muss
die unveränderlichen tatsächlich verwendeten Daten erneut prüfen.

## Prüfgrenze

- Zu beiden Kandidaten wird der jeweils exakte Dateiname mit der erwarteten Revision gebildet. Die exakt erwarteten BUILD-INFO- und SHA256SUMS-Zeilen werden verglichen. Ohne Index werden pro Kandidat nur die beiden benötigten Dateien gehasht; mit Index wird auch SHA256SUMS gehasht, **keine Pfade aus einem gelieferten Prüfsummenmanifest ausgeführt oder geöffnet**. Archive werden weder ausgepackt, geladen noch ausgeführt. Links, nichtreguläre oder leere Dateien und zusätzliche Manifesteingaben sind Fehler. Interne Prüfsummen belegen nur Konsistenz/Integrität innerhalb des Kandidaten, nicht Herkunft, Signatur oder Freigabe. Ein späterer Installer muss zusätzlich das freigegebene, authentifizierte Distributionsmanifest und die Artefakte vor tatsächlicher Verwendung geschützt prüfen; die Prüfung dieses Skripts ist kein Installations- oder Image-Scan.
- Portprüfung betrachtet IPv4- und IPv6-TCP-Tabellen des lokalen Netz-Namespace. Ein vorhandener Eintrag zum Port (auch kein Listener) gilt vorsichtshalber als belegt. Der Port bleibt unreserviert; fehlende oder nicht eindeutig lesbare Informationen führen zum Fehler. Ein späterer Start muss die tatsächlichen Bindungen separat kontrollieren.
- Datenpfad und freier Platz sind Momentaufnahmen. Der Check erstellt bzw. verändert keine Datenordner und lässt bestehende Daten nicht zu. Er prüft weder die tatsächliche Container-Storage-Kapazität noch UID-/SELinux-/Dateisystemverhalten. Ein Upgrade ist **nicht** Teil dieser Erstinstallationsprüfung.
- Der Check fragt nur die lokale Engineversion und Host-/Serverinformationen ab. Kein Pull, Build, Load, Run, Compose, Port-Bind oder Download, keine Registry-/Remote-/Compose-Kontexte aus der aufrufenden Umgebung. Für die Abfragen wird eine kurzlebige private, leere Client-Konfiguration unter /tmp verwendet und danach entfernt. Podman nutzt die vorhandene lokale Rootless-Engine und deren Betriebskonfiguration; Docker nur die üblichen lokalen Unix-Sockets. Die Engine selbst kann bei einer ersten Leseabfrage lokale interne Betriebsmetadaten initialisieren. Der Check erstellt keine Anwendungs- oder Dienstressourcen und erzwingt keine Hoständerung. Er bringt keine Engine, keine Engine-Berechtigungen und keinen Netzwerkdienst mit.
- Die Ergebniszeile lautet absichtlich „Vorprüfung bestanden – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe.“ Bevor tatsächliche Bereitstellung möglich ist, müssen die offenen Prüftore aus #411 erfüllt werden: freigegebene Images und Distributionsartefakte, persistente Volumes/Installation-ID/Dienstisolation, getrennte Rollen und Secret-Ablagen, geschützter persistenter Schlüsselbund, tatsächliche HTTPS-/DNS-Grenze ohne unautorisierte Proxy-Vertrauensregeln, sichere erstmalige Plattform-Admin-Provisionierung vor dem bestehenden Mandantenassistenten, getrennte Upgrade-/Sicherungs-/Restore-Tests und Betriebsübergabe. Keine Standardpasswörter, Entwicklungsmanifest-Aktivierung oder Kundendaten in Prüfungen.

## Synthetische Prüfung dieses Bausteins

Im Entwicklungscheckout: `python3 -B -m unittest discover -s tests/project -p test_install_preflight.py -v`. Tests laufen als normaler Linux-Benutzer, verwenden synthetische Paketbytes, eigene private temporäre Verzeichnisse, einen Mock für ausschließlich lesende Podman-Kommandos und einen temporären synthetischen lokalen Socket für den belegten Port. Sie prüfen Versions-/Hash-/Manifestfehler, Pfade, Speicherplatz-/Portgrenzen, Enginekontext und dass keine eigenen Paket-/Dateninhalte verändert werden. Die Mock-Akzeptanz ist **keine** echte Engine-/Installationsabnahme; echte Docker-/Podman-Installation, Restart, Upgrade und Restore werden getrennt nach #411 geprüft. Ein ausgelassener oder nicht ausgeführter Test zählt nicht als Nachweis.

### Referenzen

- [Build-Kandidaten und CI](CI.md), [Entwicklungsumgebung](INSTALLATION.md), [Wiederanlauf](RECOVERY.md), [Netzregeln](NETWORK-POLICY.md)
- [Podman info](https://docs.podman.io/en/latest/markdown/podman-info.1.html), [Podman HostInfo](https://github.com/podman-container-tools/podman/blob/main/libpod/define/info.go), [Docker version](https://docs.docker.com/reference/cli/docker/version/)
