# CI-Abnahme der tatsächlichen Installationskandidaten (Vorprüfung)

Teil von [#411](https://github.com/rygos/CraftOS/issues/411), **keine
Produktinstallation oder Release-Freigabe**. Das CI-Hilfsskript
`tests/integration/installer_artifact_preflight.py` ist nicht als
Kundenabhängigkeit vorgesehen; `install.sh` bleibt ein Bash-Einstieg.

## Vorgesehener Workflow-Anschluss (noch nicht registriert)

Die bestehenden Backend-/Web-Jobs erzeugen und prüfen jeweils die
Kandidatenarchive mit `tools/ci_bundle.sh`. Aktuell laden sie diese
Archive nur außerhalb von Pull Requests hoch. Es gibt keinen
separaten Release-Workflow. Wiederverwendung genau dieser Artefakte
aus **demselben erfolgreichen Workflow-Lauf**, ohne erneuten Build:

1. Ein kleiner Indexjob nach Backend und Web lädt beide exakten Artefakte
   `craftos-backend-linux-amd64-<GITHUB_SHA>` und
   `craftos-web-<GITHUB_SHA>` nach `candidate/backend` und
   `candidate/web` in ein eigenes privates Prüfverzeichnis. Kandidatenwurzel und beide
   Teilverzeichnisse müssen dem nicht privilegierten Prüfnutzer gehören
   und Modus 0700 besitzen; Kandidatendateien und Index müssen regulär,
   eindeutig verknüpft, eigentümergebunden und nicht gruppen-/weltbeschreibbar sein.
2. Er erzeugt den kanonischen Index außerhalb des Kandidatenbaums
   (`python3 tools/installer_index.py generate --root "$candidate" --revision "$GITHUB_SHA" > "$index"`).
   Den SHA-256-Wert des fertig erzeugten Index liefert er getrennt als
   einen festen Workflow-Job-Output; den Index als eigenes Artefakt.
3. Der Vorprüfungsjob lädt die drei tatsächlichen Artefakte aus demselben
   Lauf erneut. Die erwartete Commit-SHA kommt aus `GITHUB_SHA`, der
   erwartete Index-SHA aus dem Indexjob-Output, nicht aus einem mitgelieferten
   Manifest. Die Bestandteile werden nicht geladen, entpackt oder ausgeführt.
4. Vor Shell-Ausführung im Workflow die Werte in Umgebungsvariablen
   übergeben und als Daten quoten, nicht als Shell-Code interpolieren.
   Der Workflow darf keine geheimen Variablen, erweiterten Tokenrechte,
   Registry-Anmeldung oder zusätzliche kostenpflichtige Runner benötigen.
   Für einen Anschluss wäre eine explizit geprüfte und auf einen vollständigen
   Commit gepinnte First-Party-Download-Action mitsamt enger Änderung der
   bisherigen Workflow-Allowlist nötig. Keine öffentliche PR-Kandidatenausgabe
   oder neue Workflow-Trigger als Nebenwirkung dieser Vorprüfung.

## Einstieg (isolierter CI-Host)

Bereits bestehende lokale, zugängliche Engine-Daemons verwenden; keine
Installation, Einrichtung oder Berechtigungsänderung beim Kunden bzw.
im Skript.

```sh
python3 -B tests/integration/installer_artifact_preflight.py \
  --root "$candidate" --revision "$GITHUB_SHA" --index "$index" \
  --expected-index-sha256 "$EXPECTED_INDEX_SHA" --min-free-mib 64
```

Der Hilfseinstieg verlangt Linux x86_64, Nichtroot, exakte Kandidatenstruktur
und unabhängig erhaltenen Index-Digest, prüft die tatsächlichen Archivbytes
vor den Engines sowie nach beiden Vorprüfungen. Feste Dateinamen,
Verzeichnis-Deskriptoren ohne Symlink-Folgen und beobachtete Dateisystemidentität
(inklusive Schreibzeitstempel, ohne Zugriffszeit) begrenzen die Prüfung. Es akzeptiert **keinen**
fehlenden Engine-Nachweis als Erfolg. Je Engine wird ein eigener leerer
privater Datenpfad erstellt und nach dem Test ausschließlich der eigene
temporäre Pfad entfernt (auch bei Fehler). Der private Datenpfad wird
vor und nach jeder erfolgreichen Vorprüfung auf dieselbe Identität, Modus,
Besitzer, Zeitstempel und Leere geprüft. Die lokale Portauswahl verwendet
nur eine kurzlebige Loopback-Kernelzuordnung ohne Listener; nach Freigabe
beobachtet `install.sh` wie gewohnt nur den momentanen Portstatus.

Der bestehende `install.sh check` fragt die lokale Rootless-Podman-Engine
bzw. den lokalen Docker-Daemon ab. Der CI-Hilfseinstieg prüft die
Docker-Daemon-Sicherheitsoptionen zusätzlich am exakt ausgewählten lokalen
Socket, dessen Identität während jeder Leseabfrage kontrolliert wird;
die lokale Daemon-ID wird intern verglichen, nie ausgegeben. Ein zugänglicher
**rootful** Docker-Daemon wird als solcher gemeldet,
nicht als Rootless-Docker-Nachweis. Weder Engine-Start/Provisionierung noch
neue Gruppenrechte, öffentliche Bindung, Load/Pull oder Kundendaten.
Die CLI-Aufrufe sind nur lesend; die Engine selbst kann bei erstmaligem
Abruf interne Betriebsmetadaten initialisieren. Die beobachteten Identitäten
sind keine atomare Sicherung gegen einen beliebigen gleichzeitig schreibenden
Hostakteur. Fehlende lokale Voraussetzungen führen zu einem Fehler, nicht zu einem
Skip-/Mock-Ergebnis. Der Mechanismus belegt lediglich Vorprüfung gegenüber
einem unabhängig erhaltenen erwarteten Digest im selben Lauf. Eine
Distributionssignatur, reale Installation, persistenter Neustart,
Bootstrap, TLS, Update und Wiederanlauf bleiben gesonderte Abnahmetore.

Die Projekt-Fixtures `python3 -B -m unittest discover -s tests/project -p test_installer_artifact_preflight.py`
prüfen den Kontrollfluss mit synthetischen Kandidaten und gemockten
Engine-Antworten, nicht die tatsächlichen Engines oder Release-Kandidaten.
