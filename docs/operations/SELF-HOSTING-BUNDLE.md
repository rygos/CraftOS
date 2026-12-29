# Self-Hosting: versionsgebundener Kandidatenindex

Teilnachweis zu [#411](https://github.com/rygos/CraftOS/issues/411). **Kein Installerstart, kein Release-Paket und keine Produktionsfreigabe.**

Die bestehende CI liefert zwei getrennte Kandidaten: Host/Migrator als OCI-Archiv und Web als Tar-Archiv, jeweils mit eigenem BUILD-INFO.txt und SHA256SUMS. Ein späterer Self-Hosting-Installer benötigt zusätzlich eine gemeinsame, eindeutige Identität der tatsächlich vorgesehenen Paketdateien. Der hier definierte Index bindet deshalb beide Kandidaten samt Metadaten an eine erwartete Commit-SHA und eine gemeinsame Prüfsumme. Er enthält keine freigegebenen Dienstimages, keine Zugangsdaten, keine Konfigurationswerte und keine Freigabesignatur.

## Erzeugung und Prüfung auf der Build-/Distributionsseite

Python 3 mit Standardbibliothek dient nur der Entwicklungs-/Distributionsseite; auf dem späteren Kundenhost ist Python nicht vorgesehen. Die bestehende CI wird durch diesen Teilbaustein nicht verändert.

Zwei bereits entpackte Kandidaten aus demselben bekannten CI-Commit in ein privates, unveränderliches Prüfverzeichnis legen:

```text
candidate/
  backend/
    craftos-backend-linux-amd64-<commit>.oci.tar
    BUILD-INFO.txt
    SHA256SUMS
  web/
    craftos-web-<commit>.tar.gz
    BUILD-INFO.txt
    SHA256SUMS
```

Der Dateibaum muss genau diese sechs regulären Dateien enthalten. Der Index selbst liegt **außerhalb** des Prüfverzeichnisses. Die Werkzeuge extrahieren, laden und starten keine Archive. Aufruf im Entwicklungscheckout, Beispielwerte ersetzen:

```sh
python3 tools/installer_index.py generate \
  --root /home/operator/candidate \
  --revision 0123456789abcdef0123456789abcdef01234567 \
  > /home/operator/candidate.index
sha256sum /home/operator/candidate.index
python3 tools/installer_index.py verify \
  --root /home/operator/candidate \
  --revision 0123456789abcdef0123456789abcdef01234567 \
  --index /home/operator/candidate.index \
  --expected-index-sha256 ERWARTETE_INDEX_PRUEFSUMME
```

Im letzten Befehl die Platzhalter-Prüfsumme durch den **unabhängig erwarteten** 64-stelligen Hex-Wert ersetzen. Revision und Index-Prüfsumme dürfen nicht allein der zu prüfenden Lieferung vertraut werden; ein Angreifer kann Dateien und ungeschützte Prüfsummen gemeinsam austauschen. Die Ausgabe belegt daher ausschließlich Konsistenz mit der vorgegebenen Identität, nicht deren Authentizität, Release-Freigabe oder Produktivsicherheit. Eine spätere Distributionssignatur und ihre Vertrauensanker bleiben getrennt zu definieren. Keine Option erlaubt ein Produktiv-/Freigabeprofil.

## Lesen und Installationsplan auf dem späteren Kundenhost

Mit vorhandenem lokalem Rootless-Podman oder Docker Engine ab 28 auf Linux
x86_64 kann der Betreiber die erhaltenen Kandidatendateien ohne Python,
.NET, Node, Compose oder zusätzliche SDKs prüfen. Bash und übliche
Linux/GNU-Systemwerkzeuge genügen. Der Zustandsordner muss bereits leer,
privat (0700), kanonisch und im Eigentum des normalen Benutzers vorhanden
sein. Beispielwerte ausdrücklich ersetzen:

```sh
./install.sh plan --engine podman \
  --revision 0123456789abcdef0123456789abcdef01234567 \
  --backend-dir /home/operator/candidate/backend \
  --web-dir /home/operator/candidate/web \
  --state-dir /home/operator/craftos-state \
  --https-port 8443 --min-free-mib 1024 \
  --installation 09f34ea9-9508-45e8-946f-f5ffbf8f6df5 \
  --index /home/operator/candidate.index \
  --expected-index-sha256 ERWARTETE_INDEX_PRUEFSUMME
```

Der erforderliche 64-stellige Digest und die Commit-SHA müssen bereits
unabhängig erwartet und vertrauenswürdig erhalten worden sein. UUIDv4
explizit wählen (keine automatische Neuanlage). `plan` verlangt beide
Indexoptionen; `check` behält die vorhandene Prüffunktion mit optionalem
Index unverändert. `plan` umfasst dieselbe Artefakt-, Speicherplatz-,
lokale TCP-Port- und Engine-Vorprüfung und gleicht zusätzlich beobachtete
Datei-/Verzeichnisidentitäten vor/nach der Prüfung ab. Bei Nichtleere,
beobachtetem Austausch oder Widerspruch wird kein Plan ausgegeben. Die
Momentaufnahme ist kein Lock und keine atomare TOCTOU-Sicherung; nur
vertrauenswürdig kontrollierte Kandidaten und Verzeichnisse verwenden.
Der Port wird weder gebunden noch reserviert.

Die Ausgabe ist absichtlich nur eine **nicht ausführbare Übersicht**:
UUID-gebundene Namen/Labels, zukünftige persistente PG-/Identitäts-
schlüssel-Volumes, getrennte Konfiguration, DB-TLS VerifyFull und
Loopback-HTTPS. Die Namen sind nicht auf Verfügbarkeit/Altressourcen in
der Engine geprüft; die tatsächliche produktive Mount-/UID-Abbildung ist
noch ungeklärt. Nur lesende Engine-Abfragen mit dem bereits vorhandenen
temporären Prüfprofil finden statt. Keine Daten, Secrets, Container,
Volumes oder Netzwerkressourcen werden angelegt, keine Zertifikate
installiert, keine Archive geladen oder entpackt. Die Prüfung belegt
Integrität, nicht Signatur, Herkunft, produktive Freigabe oder erfolgreiche
Installation. Siehe [Zustandsplanung und offene Prüftore](INSTALLER-PERSISTENT-STATE-DESIGN.md).

Für die anschließende [private Kandidatenablage](SELF-HOSTING-STAGING.md)
prüft `stage` die Eingaben erneut und kopiert sie in den bis dahin leeren
Zustandsordner. `verify-stage` prüft die Kopie gegen separat vorgegebene
Sollwerte. Beide Befehle entpacken die Archive nicht und starten keine Dienste.

## Kanonischer Inhalt und Grenzen

- ASCII, LF, abschließender LF. Vier feste Kopfzeilen: `format=craftos-install-index-v1`, `profile=candidate-only`, `revision=<40 lowercase hex>`, `platform=linux/amd64`.
- Genau sechs Memberzeilen in fester Reihenfolge: Backend-Archiv, dessen BUILD-INFO.txt/SHA256SUMS, dann Web-Archiv und dessen BUILD-INFO.txt/SHA256SUMS. Pro Zeile `member=<fester relativer Pfad>`, TAB, dezimale Bytezahl, TAB, SHA-256 (64 lowercase hex). Der Index enthält keine beliebigen Pfade oder von einem gelieferten Manifest übernommenen Einträge.
- Beide BUILD-INFO- und SHA256SUMS-Dateien werden zuvor mit dem exakt erwarteten Inhalt aus Revision, festem Namen und tatsächlich berechneten Hashes verglichen. Prüfung erzeugt die erwarteten Indexbytes erneut aus den tatsächlichen Dateien und verlangt Bytegleichheit. Unbekannte, doppelte, umsortierte oder nicht kanonische Zeilen, zusätzlicher/fehlender Inhalt, symbolische Links, Mehrfach-Hardlinks, nichtreguläre oder leere Dateien werden abgewiesen. Die Werkzeuggrenze beträgt 8 GiB je Archiv und 4096 Bytes je Metadaten-/Indexdatei; dies ist keine Freigabe einer Produktkapazität.
- Verzeichnisse und Dateien müssen vom vertrauenswürdigen Betreiber kontrolliert werden. Dateigröße und Identität werden während der Leseprüfung abgeglichen; diese Prüfung ist kein Schutz gegen beliebige böswillige gleichzeitige Hoständerung und keine spätere Installations-TOCTOU-Sicherung. Ein tatsächlicher Installer muss vor Verwendung erneut geschützt prüfen.

Die synthetischen Projektprüfungen (`python3 -B -m unittest discover -s tests/project -p test_installer_index.py -v`) benötigen keine echten Images oder Anwendungsdaten. Die vollständige persistente Installation auf tatsächlicher Docker-/Podman-Engine, freigegebene Image-Digests mit Scan/Lizenz/SBOM (BL-004), HTTPS, geschützte Erst-Administration, Neustart, Update, Sicherung und Wiederanlauf bleiben die getrennten #411-Prüftore.
