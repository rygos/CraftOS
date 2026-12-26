# P19-14 · Einmalige Offline-Prüfung mit Rootless-Podman

[#411](https://github.com/rygos/CraftOS/issues/411) · [#414](https://github.com/rygos/CraftOS/pull/414) · [Prüfprofil und Grenzen](../operations/SELF-HOSTING-RELEASE-VERIFICATION.md)

**Nur für isolierte Entwicklungsprüfstände.** Ziel ist ein einziger
[Durchlauf](../../tests/integration/installer_release_native.py) über
`./install.sh verify-release` mit lokalem Rootless-Podman. Die
[57 Fälle](../../tests/integration/installer_release_verification.py) sind für
Podman und den separaten Rootless-Docker-Kontrolllauf identisch. Der Aufruf ist
optional und startet keinen GitHub-Workflow.

## Voraussetzungen

- Sauberer, separat geprüfter QA-Checkout auf Linux/amd64 unter einem
  normalen Benutzer. Prüfprogramm und Startskript stammen aus
  [d3102cd](https://github.com/rygos/CraftOS/commit/d3102cdd9f2aa733b61555fdf050ea9661326dba).
  Sieben feste SHA-256-Werte binden diese Dateien, den Indexgenerator und
  die verwendeten Testmodule. Bei Abweichungen anhalten und den geänderten
  Stand erneut prüfen. Keine Pins aus dem zu prüfenden Paket übernehmen.
- Bereits funktionierendes lokales Rootless-Podman und die üblichen
  Linux-Werkzeuge. Bei fehlender Engine, Remote-Verbindung, abweichender
  Plattform oder fehlenden Rootless-Funktionen endet die Prüfung. Kein
  Ausweichen auf Docker, kein Einrichten von Benutzerzuordnungen, Diensten
  oder weiteren Berechtigungen.
- Bereits vorhandene Entwicklerlaufzeit mit System-Python, `python3-cryptography`,
  `python3-cffi-backend`, den zugehörigen Distributionsbibliotheken und
  [aktualisiertem libsodium23](../operations/SELF-HOSTING-RELEASE-VERIFICATION.md#synthetische-prüfung-und-offene-entscheidungen).
  Vorgesehene Profile sind Ubuntu 24.04 mit CPython 3.12 und Debian 13 mit
  CPython 3.13. Keine Installation oder Aktualisierung durch den Test.
  Der Zielhost benötigt diese Entwicklungswerkzeuge nicht.

## Ausführung und Abnahmekriterium

Im Repository-Stamm einmal ausführen. Der Befehl benötigt keinen Netzwerkzugriff.

```bash
env -i PATH=/usr/local/bin:/usr/bin:/bin HOME="$HOME" \
  /usr/bin/python3 -I -B tests/integration/installer_release_native.py --engine podman
```

1. Der Lauf bestätigt die lokale Engine und prüft Quellstand sowie
   Paketversionen. Er erzeugt ein auf diesen Lauf beschränktes Testimage
   ohne Tag aus dem gepinnten Prüfprogramm und einer festen Auswahl
   installierter Dateien. Die Prüfsummen aus der lokalen Paketdatenbank
   dienen der Fehlererkennung. Sie belegen keine unabhängige Herkunft.
   Kein Registry-Abruf oder Build-Dienst. Das Image wird lokal aus der
   Standardeingabe importiert. Der Import hat 60 Sekunden Zeit.
2. Der Test erzeugt flüchtige Testschlüssel und eine übertragene
   Kandidatenablage mit dem echten Indexgenerator. Für den Aufruf des Startskripts
   sind nur Bash, Systemwerkzeuge und die angegebene Engine samt Helfern
   im Suchpfad. Der aufgezeichnete Port wird nie geöffnet. Der Prüfcontainer
   läuft mit schreibgeschütztem Dateisystem, ohne Daten-Mounts, Netzwerk
   oder zusätzliche Capabilities. Keine Paketimages starten.
3. **Alle 57 Aufrufe müssen in 300 Sekunden abschließen.** Erwartet werden
   acht Erfolge und 49 Ablehnungen. Rückgabecode, Standardausgabe,
   Fehlermeldung, Eingabebytes und Dateirechte werden je Fall verglichen.
   Der letzte Fall mit zwei frischen Schlüsseln muss nach den Ablehnungen
   erfolgreich sein. Die Fälle decken unter anderem ungültige Punkte in
   allen Rollen, unabhängige Signaturen, geänderte Artefakte, Refs und Tags,
   Wiederholung, Rückstufung, Fristgrenzen, Widerruf und die Wiederverwendung
   stillgelegter Schlüssel nach mehreren Wechseln ab.
4. Nach Ablauf der Frist erhält der laufende Aufruf TERM und bis zu
   90 Sekunden für seine Bereinigung. Bei Abbruch des Testprogramms wird
   der laufende Schritt beendet und kein weiterer Fall gestartet. Der Test
   entfernt nur das eigene, weiterhin ungetaggte Image nach Prüfung der
   vollständigen ID und der einmaligen Markierung. Kein erzwungenes Löschen,
   keine pauschale Bereinigung. Bei unklarem Ergebnis isolierten Prüfstand
   kontrollieren. Nur Exitcode 0 mit abschließender Bereinigungsbestätigung
   zählt als erfolgreich.

Für einen gesonderten Docker-Kontrolllauf auf einer vorhandenen lokalen
Rootless Docker Engine ab 28 nur das Argument `--engine docker` verwenden.
Die [Tests der Schutzbedingungen](../../tests/integration/test_installer_release_native.py)
verwenden einen Ersatz und liefern keinen Nachweis für eine echte Engine.

Als Nachweis den genauen QA-Commit, Engine und Version, Betriebssystem,
Paketstand, ausgegebener SHA-256 des Testdateisystems, Anzahl der Fälle und
Bereinigungsergebnis festhalten. Ein fehlender oder abgebrochener Durchlauf
bleibt offen. Weder ein lauffähiges Produktpaket noch ein vollständiger
Offline-Wiederanlauf oder der produktive Vertriebsweg für den Prüfer
werden damit nachgewiesen.
