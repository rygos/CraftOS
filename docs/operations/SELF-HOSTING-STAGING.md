# Installationskandidaten privat aufbewahren und erneut prüfen

[Auftrag #411](https://github.com/rygos/CraftOS/issues/411) · M35 · P19-13/14/17/19

**Für synthetische Vorbereitung.** `stage` legt zum ersten Mal einen
dauerhaften lokalen Satz aus Host/Migrator, Web, Metadaten und einer
Installationszuordnung ab. `verify-stage` prüft auch eine übertragene Kopie.
Beide Befehle behandeln Archive nur als Bytes. Es gibt keine Freigabe,
Image-Ladung, Entpackung, Dienstaktivierung, Kontoanlage oder Migration.
Das [Testlabor](TESTLABOR.md) verwirft seine Daten und bleibt strikt getrennt.

Bei Übergaben die beiden Vorgänge vollständig benennen: **Installationspaket
privat ablegen (`install.sh stage`)** legt den geprüften Installationskandidaten
als Bytes ab; **Mandantenexport geschützt prüfen (`backup stage`)** erzeugt
[dagegen entschlüsselte Prüfdaten](RECOVERY.md#nur-einen-mandanten-bereitstellen).
Ein Prüfverzeichnis mit Mandantendaten ist kein Installationskandidat und
kein routinemäßiger Supportanhang. Beide Befehle installieren oder importieren nichts.

## Voraussetzungen und Bedienung

1. Eine vertrauenswürdig bereitgestellte ausführbare [install.sh](../../install.sh)
   und die [Voraussetzungen der Vorprüfung](SELF-HOSTING-PREFLIGHT.md) verwenden.
   Linux x86_64, normaler Benutzer, lokale Docker Engine ab 28 oder Rootless
   Podman, Bash und übliche Linux-Werkzeuge genügen. Für die Ablage sind
   zusätzlich `flock` (util-linux) und GNU `dd`, `sync` und `mv` erforderlich.
   Nur absolute Suchpfade für vertrauenswürdige Werkzeuge verwenden.
   Kein Python, SDK, Compose, Registry-Zugang oder `sudo` auf dem Ziel.
2. Ein eigenes lokales Dateisystem mit POSIX-Rechten, Verzeichnissperre,
   bestätigten Schreibvorgängen und Umbenennen innerhalb desselben Ordners
   vorsehen. Quell- und Zielpfade müssen absolut, kanonisch, ohne Links und
   unter alleiniger Kontrolle des Betreibers sein. Kein Netzlaufwerk, keine
   parallel schreibenden Werkzeuge. Der Zielordner muss leer, eigen und
   privat sein (0700). Einen neuen Ordner je Vorbereitung verwenden.
3. Die sechs Dateien und den getrennten [Kandidatenindex](SELF-HOSTING-BUNDLE.md)
   aus demselben geprüften Build beziehen. Die volle Commit-SHA und den
   erwarteten Index-SHA256 **unabhängig von der Lieferung** erhalten.
   Dazu eine explizite UUIDv4, die lokale Engine und den vorgesehenen
   HTTPS-Port im privaten Übergabeprotokoll festhalten. Diese Sollwerte
   später aus diesem Protokoll entnehmen. Fehlende oder abweichende Werte
   stoppen den Vorgang. Niemals einen lokal vorgefundenen Hash als
   Ersatz für die unabhängige Erwartung übernehmen.

Im folgenden Bash-Beispiel sind die Variablen vorab zu belegen. `STATE`
ist der absolute Pfad eines **neuen** Ordners in einem bereits privaten
Bereich. `BACKEND`, `WEB` und `INDEX` liegen außerhalb. 8443 und 1024 MiB
sind Beispielwerte. Den Port und die fachlich benötigte Reserve vorab
bestimmen. Der erste Block führt bei Fehler keinen weiteren Schritt aus.

```bash
(
  set -eu
  umask 077
  mkdir -m 0700 -- "$STATE"
  ./install.sh stage --engine podman --state-dir "$STATE" \
    --installation "$INSTALLATION_ID" --https-port 8443 --min-free-mib 1024 \
    --revision "$EXPECTED_REVISION" --expected-index-sha256 "$EXPECTED_INDEX_SHA256" \
    --backend-dir "$BACKEND" --web-dir "$WEB" --index "$INDEX"
)
```

Alternativ bei beiden Befehlen `--engine docker` angeben. Wer zuerst
nur die Planung lesen möchte, verwendet am schon angelegten leeren Ordner
`plan` mit denselben Optionen. `stage` prüft vor dem ersten Schreiben
erneut Revision, Index, Dateien, Platz, Port und lokale Engine.
Der Port wird dabei nicht reserviert. Erst bei Exitcode 0 ist die
geprüfte Kopie abgelegt. Das Skript startet keine Anwendung.

Für die spätere Prüfung `STATE` auf den Ordner **oberhalb** von
`candidate` setzen. Auf einem zweiten isolierten Ziel den ganzen
Zustandsordner mit privaten Rechten und lokaler Eigentümerschaft
übertragen. Eine separat vertrauenswürdig beschaffte Skriptkopie nutzen.
Erwartete Engine und Port sind hier Vergleichswerte. Es werden weder
eine laufende Engine noch die ursprünglichen Downloads benötigt.

```bash
./install.sh verify-stage --engine podman --state-dir "$STATE" \
  --installation "$INSTALLATION_ID" --https-port 8443 \
  --revision "$EXPECTED_REVISION" --expected-index-sha256 "$EXPECTED_INDEX_SHA256"
```

## Daten, Grenzen und Abbruch

- Im Ordner steht ausschließlich `candidate/` mit `backend/`, `web/`,
  `candidate.index` und `installation.v1`. Unterordner haben 0700, die acht
  regulären, einfach verknüpften Dateien 0600. Die Zuordnung bindet
  `candidate-only`, Plattform, UUID, Engine-Typ, Port, Revision und
  Index-Digest. Sie enthält keine Secrets, Pfade, Aufrufe oder Rechte.
  `verify-stage` leitet die erwarteten Bytes neu her und prüft den
  vollständigen Inhalt. Sie ist kein signierter Herkunftsnachweis und
  keine Bindung an einen bestimmten Daemon.
- Höchstens 8 GiB pro Archiv und 4096 Bytes je Metadaten- oder Indexdatei.
  Vorab muss zusätzlich zur geforderten Reserve der Platz für sieben auf
  KiB aufgerundete Dateigrößen und ein KiB für die Zuordnung verfügbar sein.
  Die Reserve (1 bis 1.048.576 MiB) wird vor dem Umbenennen erneut geprüft.
  Dateisystem-Overhead, Quoten und parallele Belegung können eine Kopie
  scheitern lassen. Für Datenbank, Objektablage, Logs, Engine-Layer,
  temporäre Migration, paralleles Wiederanlaufziel und Sicherungen braucht
  der Betrieb eigene Messungen und Warnschwellen.
- `stage` sperrt den vorhandenen Zielordner gegen weitere solche Zugriffe.
  Es kopiert begrenzt und exklusiv unter `.pending.*`, prüft die Kopie
  vor dem Umbenennen und ersetzt keinen Bestand. Die Sperre schützt nur
  kooperierende Prozesse. Ein erneutes `stage` auf demselben befüllten
  Zustand wird abgelehnt. Zur Wiederprüfung `verify-stage` verwenden.
- Bei Abbruch, fehlender Schreibbestätigung oder einem anderen Fehler
  **anhalten**, auch wenn schon `candidate` sichtbar ist. Quelle, Sollwerte,
  Rechte, freien Platz und Speichermedium separat prüfen. `.pending.*`
  niemals selbst freischalten. Es gibt keine automatische Bereinigung oder
  Reparatur. Den eigenen, eindeutig identifizierten synthetischen Ordner
  isoliert beiseitestellen und für einen neuen Versuch nach Ursachenklärung
  einen neuen leeren Ordner wählen. Eine lesbare Kopie allein bestätigt
  keine Dauerhaftigkeit nach einem Schreibfehler.
- Im Supportprotokoll nur Schritt, Zeitpunkt, Exitcode, geprüfte Version,
  Engine-Typ und neutrale Meldung erfassen. Keine Pfade mit Personenbezug,
  Schlüssel, Konten, Rohlogs oder Verbindungszeichenfolgen veröffentlichen.

Für die getrennte Zuordnung zu einer Sicherung vergleicht
[`verify-pair` die externe Bestandskarte und lokale Kopien](SELF-HOSTING-PAIRING.md).
Dieser zusätzliche synthetische Vergleich ändert die Ablage nicht.

## Was vor dem Feldtest zusätzlich belegt werden muss

Der [historische Entwurf der Betreiberabnahme (Stand vor #474–#477)](https://github.com/rygos/CraftOS/blob/a027ad953b76d3f892b92076abc4f8dd409f980c/docs/operations/SELF-HOSTING-OPERATOR-ACCEPTANCE.md)
belegt frühere Prüfschritte, ist aber keine aktuelle Status- oder Installationsanleitung.
Seine damaligen Integrations- und CI-Aussagen sind überholt. Für die heute
beschriebene Bedienung gelten die obigen Abschnitte; die nachstehenden Prüftore
und die [offenen Entscheidungen](INSTALLER-PERSISTENT-STATE-DESIGN.md) bleiben offen.

| Integrierter Teilnachweis | Nicht damit geprüft |
| --- | --- |
| [#474](https://github.com/rygos/CraftOS/pull/474) Lesenden Plan geprüft | Nichts installiert oder gestartet. |
| [#475](https://github.com/rygos/CraftOS/pull/475) Private Kandidatenkopie geprüft | Kein gestarteter Dienst. |
| [#476](https://github.com/rygos/CraftOS/pull/476) Kandidaten-/Sicherungs-Paarung geprüft | Kein Wiederherstellungsnachweis. |
| [#477](https://github.com/rygos/CraftOS/pull/477) Synthetische Testsignatur geprüft | Keine produktive Vertrauenswurzel. |

Die Ablage und diese Teilprüfungen schließen keines der folgenden Prüftore.

1. **Release und Herkunft.** Vier grüne CI-Jobs auf der genauen Revision,
   unabhängige Prüfung und Freigabe, behobener [#420](https://github.com/rygos/CraftOS/issues/420)
   und vollständig geprüfte Image-Digests mit Scans, SBOM und Lizenzen
   gemäß [BL-004](../project/BLOCKERS.md#bl-004--container-images-produktionssperre-bleibt-bestehen).
   Keine Entwicklungsimages. Vor dem ersten Laden das vollständige
   Versionsmanifest mit einem separat autorisierten Vertrauensanker prüfen.
   Herkunft, Widerruf, Rotation und zulässige Versionspaare festlegen.
   Ein mitgelieferter Hash genügt dafür nicht.
2. **Betrieb und Ersteinrichtung.** Ressourcenkollisionen, tatsächliche
   Dienstidentitäten und private persistente Daten-, Objekt-, Konfigurations-
   und Schlüsselablagen je Engine prüfen. Keine öffentlichen Datenbankports.
   Getrennte, minimale Secret-Zugriffe für Bootstrap, Migrator und Runtime,
   echter direkter HTTPS- und DNS-Nachweis und PostgreSQL mit
   [VerifyFull](../../src/Host/Persistence/DatabaseAccess.cs) samt negativem
   CA-/Namensfall. Erst nach gesonderter Genehmigung den lokalen, einmaligen
   Weg zum ersten Plattformkonto mit Audit, Aktivierung, Entzug und
   Wiederzugang prüfen. Kein Testmanifest oder Standardpasswort. Der
   [Mandantenassistent](../../src/Host/Web/SetupWizard.cs) setzt Zugriff
   voraus. Persönliche Anmeldung, zwei getrennte synthetische Mandanten,
   ein Originaldokument und Neustart ohne Zustandsverlust tatsächlich prüfen.
3. **Sicherung und isolierter Wiederanlauf.** Für jeden aufbewahrten
   [Sicherungsstand](RECOVERY.md) das **passende, bereits verifizierte
   lokale Release-Bundle gemeinsam mit dem Backup erhalten**. Im geschützten
   Bestandsnachweis Installations-ID, Backup-Referenz, Schema- und
   Produktversion, Manifest- und Image-Digests verknüpfen. Vollständige
   lokale Host-/Migrator-/Web-, Dienst- und Wartungsartefakte, das
   vertrauenswürdige Prüfverfahren und die Freigabebelege verfügbar halten.
   Sicherungsintervall, Aufbewahrung, Verlustfenster (RPO), Zielzeit (RTO)
   und Alarme messen und freigeben. Schlüssel getrennt verwahren. Keine letzte passende Version
   entfernen, solange der Sicherungssatz benötigt wird. Auf **frischem
   isoliertem Ziel ohne Registry, Build-Checkout oder SDK** die Herkunft
   erneut prüfen, die exakten lokalen Images laden und identifizieren,
   vollständig wiederherstellen und Daten, Objekte, Schlüsselbund,
   Quittungen, Rollen und Wiederanlaufzeit vergleichen. Diese Lade- und
   Wiederherstellungsprobe steht noch aus. Ein Dateienvergleich oder der
   [Podman-DB-Nachweis](https://github.com/rygos/CraftOS/actions/runs/51672012824)
   genügt nicht. Nie übermittelte Gerätevorgänge fehlen im Serverbackup.
   Eine Nachlieferung vom weiterhin autorisierten Gerät muss doppelfrei sein.
4. **Update und Rückfall.** Kompatibles Versionspaar auf einer befüllten
   Kopie nachweisen. Schreibstopp, bestätigte Sicherung und geprüfter
   Restore vor Wechsel, alte Runtime stoppen, getrennten
   [Migrationsweg](DATABASE-MIGRATIONS.md) zweimal prüfen, danach
   Readiness und Fachprobe. Bei Fehler das neue Ziel gesperrt lassen.
   Rückfall nur über isolierte Wiederherstellung des passenden Paars und
   fachlichen Abgleich neuer Vorgänge vor autorisierter Umschaltung.
   Keine Journalreparatur oder alte Runtime gegen ein neueres Schema.

Der [P06-Meilenstein](../project/P06-MEILENSTEIN.md) und die einschlägigen
[P19-Abnahmen](../project/RELEASE-CRITERIA.md) bleiben vor einem parallelen
Feldtest erforderlich. Die lokale Dateiprüfung sagt nichts über
allgemeine Offline-Fähigkeit, Konten, echte Geräte oder Kundenbetrieb aus.
