# #320 – Prüfvorlage für den privaten Unix-Socket

**Ruhender Prüfstand für die unabhängige Sichtung.** Dieser Branch enthält
keinen ausführbaren GitHub-Workflow zusätzlich zur regulären CI. Keine
Engine-Freigabe. Ausschließlich für einen eigenen öffentlichen Standardrunner
je Engine, getrennt von PRs, Release und den vier Pflichtjobs. Der Produktstand
ist [5325075](https://github.com/rygos/CraftOS/commit/5325075c7574593d37ad716f15909d7226a9cba5).
Der [Vertrag](../../docs/api/REGION-ROUTING-VERTRAG.md) gilt unverändert.

Erst nach Prüfung des vollständigen Overlay-SHA und ausdrücklicher Zustimmung
durch die Koordination darf ein separater QA-Commit direkt auf diesem Overlay
entstehen. Einzige Datei des Folgecommits ist
`.github/workflows/regional-engine-qa.yml`, bytegleich mit
[workflow.yml.in](workflow.yml.in) nach Ersetzen des Platzhalters
`__REVIEWED_SHA__` durch den vollständigen geprüften Overlay-SHA.
Nur ein eigener Push-Branch `qa/p05-11-ipc-reviewed-<Kurz-SHA>` ist vorgesehen.
Keine Installation auf Nutzerrechnern und kein Fall für den normalen Laborstart.

## Vorbedingungen

- Getrennte gehostete Ubuntu-24.04-x64-Jobs mit reinen Leserechten,
  vorhandenes lokales Standard-Docker ab 28 oder lokal nachgewiesenes
  rootloses Podman. Keine Fern-Engine, keine Installation fehlender
  Engine-Werkzeuge, kein Fallback. Kein Rootless-Docker-Nachweis.
- Nur die vorhandenen Python- und ASP.NET-Digestreferenzen aus
  [Lab.Containerfile](../../infrastructure/docker/Lab.Containerfile) und
  [Containerfile](../../infrastructure/docker/Containerfile). Der Runner
  holt die öffentlichen Pins mit leerer Registry-Konfiguration. Vor der
  ersten Ausführung prüft das bestehende Trivy-Verfahren die exportierten
  IDs einschließlich Secrets, Konfiguration, Lizenzen, SBOM und Paketkatalog.
  Fehlende Kataloge, EOL, HIGH/CRITICAL oder Scanfehler beenden den Job.
  Lokale Berichte im Runner, nur Prüfsummen ins Protokoll. Kein Upload.
- Kein OSRM, RapidJSON, öffentlicher Kartenausschnitt, graphischer Host
  oder Provider. Der vorhandene synthetische Zweipunktgraph liefert feste
  gerichtete Zeiten. Keine Aussagen über echte Graphen, Vollständigkeit der
  nativen Lieferkette oder Behebung von [#420](https://github.com/rygos/CraftOS/issues/420).
  Das native Gate und die reguläre CI bleiben separat verpflichtend.

## Versuch und Grenzen

Die Prozesse laufen mit getrennten UIDs 32491 und 32492, gemeinsamer primärer
GID 32493, ohne Fähigkeiten, mit NoNewPrivs, ohne Netzanschluss, mit
schreibgeschütztem Root-Dateisystem und schreibgeschützten Prüfquellen.
Kein Engine-Socket, kein Host-PID-Raum, keine Lockerung von Sicherheitsprofilen.
Nur der Client tritt dem privaten PID-Raum seines eigenen Servers bei. Der
Runner ermittelt die tatsächlichen Prozesskennungen der eigens markierten
Container aus der lokalen Engine, prüft die Kernel-Abbildung und ermittelt
die Startzeit von PID 1 unabhängig vom Antwortkanal. Der Server prüft
SO_PEERCRED gegen den im privaten PID-Raum beobachteten Client. Der
unveränderte Client prüft Prozessdaten und Kernel-Credentials selbst.

Ein frisches, markiertes lokales Volume wird beim ersten Start über das
vorhandene /tmp des Python-Images initialisiert. Der Server muss darin ohne
Rechteerweiterung sein eigenes Verzeichnis (0750) anlegen können. Der Client
prüft den Nur-Lese-Mount sowie identische Geräte- und Inode-Nummern für
Verzeichnis, Marker und Socket vor und nach der Nutzung. **Ein vertrauenswürdiger
Einzelschreiber bleibt Voraussetzung.** Der Verzeichniseigentümer könnte
Einträge austauschen. Der Aufbau verhindert das für den Client und vergleicht
die beobachteten Identitäten. Er beweist keine Unveränderlichkeit gegenüber
einem kompromittierten Schreiber oder Engine-Betreiber.

1. Getrennter PID-Raum verweigert die Anfrage trotz desselben Volumes.
2. Eine gehaltene Client-Lesesperre blockiert den Schreiber. Nach Freigabe
   hält der Schreiber die exklusive Sperre und leert den Marker. Der Client
   muss vor einer Anfrage abbrechen. Diese Synchronisierung liegt vollständig
   außerhalb der synchronen Ergebnisübernahme.
3. Nach Veröffentlichung der neuen Generation ist eine gerichtete Matrix
   erfolgreich. Im Verbraucher selbst prüft ein zweites, unabhängig und
   nicht blockierend geöffnetes Handle die tatsächlich gehaltene Sperre.
4. Wechsel unmittelbar nach letzter serverseitiger Statusprüfung. Die alte
   Antwort wird übertragen und bei der dritten Freigabe verworfen.
5. Nach geordnetem Stopp mit leerem Marker startet ein neuer Server mit
   gleicher lokaler PID 1, neuer Startzeit, neuem Socket und demselben
   Marker-Inode. Eine veraltete Prozessbindung scheitert.
6. Neue Startzeit mit alter Instanz scheitert ebenfalls.
7. Erst die frische Bindung übernimmt wieder die exakte Matrix. Kein weiterer
   Verbindungsversuch darf ausstehen. Nur eigene markierte Container und das
   zugehörige Volume werden entfernt und ihr Verschwinden wird geprüft.

Ein fehlendes Runner-Werkzeug, ungeeignete Zuordnung, nicht lesbare eng
begrenzte Prozessdaten, ungeeignete Volume-Initialisierung oder fehlende
Sperrwirkung ist ein Prüfblocker. Kein Ersatz durch erhöhte Privilegien,
Host-PID, allgemein beschreibbare Endpunkte oder eine andere Engine. Die
synthetische Lesefreigabe ersetzt keine fachliche Autorisierung. Host,
Kundendaten, CRM, Benutzerrechte, UI, Wiederherstellung und produktiver
Lebenszyklus bleiben außerhalb dieses Versuchs.
