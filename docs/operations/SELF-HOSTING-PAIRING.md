# Sicherung und aufbewahrtes Release eindeutig zuordnen

[#411](https://github.com/rygos/CraftOS/issues/411) · P19-13, P19-14, P19-17

**`verify-pair` ist ein lokaler Inventarvergleich mit synthetischen
Dateien.** Die Prüfung erkennt fehlende oder vertauschte Kopien. Sie prüft
weder Signaturen noch den Inhalt eines Sicherungssatzes. Sie erteilt keine
Betriebsfreigabe und startet keine Wiederherstellung.

Für den getrennten Versuch mit signierten Installationsmedien gibt es
[`verify-release`](SELF-HOSTING-RELEASE-VERIFICATION.md). Er verlangt
unabhängige Vertrauenseingaben und authentifiziert keine Sicherung.

## Aufbewahrung vor dem Feldtest

Für **jede** aufbewahrte Sicherung das dazu passende, freigegebene und
lauffähige Release einschließlich Installer, erforderlicher Dienstimages und
Wartungswerkzeuge lokal aufbewahren. Ein Git-Stand, ein Registry-Tag oder der
neueste Installer genügt nicht. Die letzte passende Kopie erst entfernen,
wenn keine Sicherung mehr von ihr abhängt. Sicherungsschlüssel getrennt
verwahren. Den Wiederzugriff auf Datenträger und Schlüssel getrennt erproben.

Die externe, zugriffsgeschützte Bestandskarte gehört zur unabhängigen
Betriebsdokumentation. Änderungen nachvollziehbar versionieren. Eine
aktuelle Kontrollkopie getrennt vorhalten, damit auch eine versehentliche
Rückkehr zu einem alten, in sich stimmigen Satz auffällt. Keine Schlüssel,
Passwörter, personenbezogenen Inhalte oder Serverpfade in die Karte aufnehmen.

| Vor einem Feldtest verbindlich zu belegen | Erforderlicher Abgleich |
| --- | --- |
| Installation und Sicherung | Stabile Installations-ID, Satz-ID **und** genauer UTC-Aufnahmezeitpunkt, SHA-256 des verschlüsselten Satzes, Sicherungsformat, Umfang und zugehöriger erfolgreicher, aktueller Restore-Nachweis. Satzname und Erstellungszeit der Kopie ersetzen den Aufnahmezeitpunkt nicht. |
| Laufbarer Stand | Ausdrücklich freigegebene **Release- und Installer-Version**, jeweilige unveränderliche Artefakt-SHA-256, Plattform, Repository, Commit, Kanal, zulässige Sequenz und Kompatibilität. Auch Host/Migrator, Web, alle erforderlichen Dienst- und Hilfsimages mit Plattform-Manifest-Digest und Image-ID sowie Digest des vollständigen Freigabemanifests erfassen. |
| Unabhängige Herkunft | Nachweis der autorisierten Herkunft und gesonderte Freigabe für genau dieses Manifest mit Prüferidentität, Geltung, Widerrufs- und Rotationsstand. Verifikationswerkzeug, Verfahren und unabhängig verankerten Prüfstand lokal verfügbar halten. Ein beigefügter öffentlicher Schlüssel oder eine Kartensumme begründet kein Vertrauen. |
| Reproduzierbarer Inhalt | Anwendungs-Fingerprint, vollständige geordnete Journale je Modul, Rollenstand, Objektversionen und Prüfsummen, Quittungen, Schlüsselbund und Konfigurationsstand aus dem bestätigten Sicherungsumfang. Vor Wiederanlauf mit dem tatsächlichen Ziel vergleichen. |
| Nachweis auf Ersatzsystem | Auf frischem, isoliertem Linux-Ziel ohne Registry, SDK oder Build-Checkout die Herkunft erneut prüfen, lokale Artefakte laden, Plattform und effektive Image-IDs vergleichen. Danach den vollständigen Satz mit getrenntem Schlüssel wiederherstellen, direktes HTTPS und DB-TLS mit `VerifyFull`, fachliche Stichproben, Wiederanlaufzeit und Verlustfenster prüfen. Ergebnis und Freigabe separat festhalten. |

Diese Freigabekarte und die echte Offline-Ladeprobe stehen aus. Der folgende
Versuchsaufbau prüft nur den Vergleich transportierter Bytes. Er trifft keine
Entscheidung über Signaturverfahren, Produktionsformate oder Dienstetopologie.

## Bedienung im synthetischen Prüfprofil

Eine separat bezogene, geprüfte [install.sh](../../install.sh) verwenden.
Die [private Kandidatenablage](SELF-HOSTING-STAGING.md) muss bereits
erfolgreich abgeschlossen sein. Die Engine und der HTTPS-Port sind hier
Sollwerte. Bei der Prüfung findet keine Engine-, Port- oder Netzanfrage statt.
Es gelten dieselben lokalen Werkzeuge wie für `verify-stage`. Auf dem Ziel
sind weder Python noch ein SDK, Compose oder ein Archivprogramm erforderlich.

Vier getrennte, private lokale Ordner unter alleiniger Kontrolle des normalen
Betriebsbenutzers bereitstellen. Absolute kanonische Pfade ohne Links,
Ordner 0700 und einfach verknüpfte reguläre Dateien 0600 im eigenen Besitz.
Keine Neben- oder versteckten Dateien. Ausschließlich unveränderliche
Arbeitskopien verwenden. Nie das aktive Sicherungsverzeichnis umordnen.

| Eingabe | Einziger zulässiger Inhalt |
| --- | --- |
| `STATE` | Vollständige unveränderte Ablage mit `candidate/` und `installation.v1` innerhalb von `candidate/`. |
| Ordner von `BACKUP_COPY` | Genau eine synthetische Sicherungskopie mit unverändertem Satznamen. |
| `MEDIA` | `release.bundle`, `installer.bundle`, `release.manifest`, `provenance.bundle`, `approval.bundle`. Die vier Bundle-Dateien sind undurchsichtige Testbytes. Keine davon wird ausgeführt. |
| Ordner von `CARD` | Ausschließlich `pair.v1`, die separat erhaltene synthetische Bestandskarte. |

Den erwarteten SHA-256 der Karte **getrennt von der Karte** beziehen.
Installations-ID, Engine, Port, Release- und Installer-Commit, Index-Digest,
Satzname und Aufnahmezeit aus den unabhängigen Sollunterlagen übernehmen.
Fehlt eine Erwartung oder stammt sie nur aus der Lieferung, anhalten.
Die Prüfung kann die Herkunft dieser Eingaben technisch noch nicht bestätigen.

```bash
./install.sh verify-pair --engine "$ENGINE" --state-dir "$STATE" \
  --installation "$INSTALLATION_ID" --https-port "$HTTPS_PORT" \
  --revision "$EXPECTED_REVISION" --expected-index-sha256 "$EXPECTED_INDEX_SHA256" \
  --installer-revision "$EXPECTED_INSTALLER_REVISION" \
  --backup "$BACKUP_COPY" --snapshot-unix "$SNAPSHOT_UNIX" --media-dir "$MEDIA" \
  --card "$CARD" --expected-card-sha256 "$EXPECTED_CARD_SHA256"
```

Exitcode 0 bestätigt ausschließlich die Übereinstimmung der Dateien mit
dem vorgegebenen Inventar. Bei jedem anderen Ergebnis Kopien und Belege
isoliert aufbewahren, Ursache klären und die Prüfung mit dem unabhängig
bestätigten Bestand wiederholen. Keine Sollwerte aus einem Fehlerfall neu
errechnen. Für Support genügen Zeitpunkt, Schritt, Exitcode und neutrale
Meldung. Keine Kopien der Karte, privaten Pfade oder Rohlogs veröffentlichen.
Die Sperre auf dem Zustandsordner gilt für kooperierende Aufrufe. Metadaten
vor und nach dem Vergleich erkennen beobachtbare Änderungen. Das ist keine
atomare Absicherung gegen fremde Schreiber oder Änderungen nach der Prüfung.

## Zwei private Kandidatenablagen gemeinsam prüfen

Vor einem geplanten Wechsel die bisherige Ablage A samt Sicherungskopie,
Karte und Medien unverändert behalten. Den synthetischen Kandidaten B in
einem zweiten eigenen Ordner [privat ablegen](SELF-HOSTING-STAGING.md).
Für den gemeinsamen Vergleich an den obigen Befehl alle drei Optionen
anhängen (die letzte bisherige Zeile mit einem Rückstrich fortsetzen):

```bash
  --next-state-dir "$NEXT_STATE" --next-revision "$NEXT_REVISION" \
  --expected-next-index-sha256 "$EXPECTED_NEXT_INDEX_SHA256"
```

Revision und Index-SHA-256 für B unabhängig vorgeben. Beide müssen von A
abweichen. Installations-ID, Engine-Typ und Port müssen übereinstimmen.
Ohne Zusatzoptionen prüft der Befehl nur A. Mit unvollständigen Angaben
oder belegter Sperre bricht er ab. Er hält die Sperre auf B während des
gesamten Inventarvergleichs von A und vergleicht danach erneut die
Metadaten von B. Das schützt nur gegenüber kooperierenden Aufrufen.

Ein Treffer für B betrifft nur die acht Dateien der Kandidatenablage.
Medien, Signaturen, zulässige Versionsfolge, Kompatibilität und tatsächliche
Wiederherstellbarkeit bleiben separat zu prüfen. Der Vergleich startet
nichts, schreibt keinen Kontrollstand fort und erlaubt keinen Wechsel.

## Festes Vergleichsformat für Tests

Die [Testdaten](../../tests/project/test_install_pair.py) bilden das Format
außerhalb des Kundenhosts. Die Karte besteht aus dem ersten Block und direkt
anschließend den vollständigen Bytes des zweiten Blocks. Der zweite Block
allein ist `release.manifest`. Beide sind ASCII mit LF nach jeder Zeile.
Keine Leerzeilen, Zusätze oder Ersetzungen durch Tags. Platzhalter in spitzen
Klammern stehen für tatsächliche synthetische Werte. Hashes sind jeweils
64 kleine Hex-Zeichen. Die beiden Versionsfelder sind hier die vollen
40-stelligen Git-Revisionen der jeweiligen Artefakte.

```text
format=craftos-pair-inventory-v1
profile=candidate-only
installation=<UUIDv4>
engine=<docker oder podman>
https_port=<Port>
backup_id=<Satzname>
snapshot_unix=<UTC-Sekunden>
backup_sha256=<Sicherungskopie>
provenance_sha256=<provenance.bundle>
approval_sha256=<approval.bundle>
manifest_sha256=<release.manifest>
```

```text
manifest_format=craftos-candidate-media-v1
repository=rygos/CraftOS
platform=linux/amd64
release_version=<Release-Revision>
installer_version=<Installer-Revision>
index_sha256=<candidate.index>
release_sha256=<release.bundle>
installer_sha256=<installer.bundle>
image.backend=sha256:<Manifest>,sha256:<Image-ID>
image.cache=sha256:<Manifest>,sha256:<Image-ID>
image.maintenance=sha256:<Manifest>,sha256:<Image-ID>
image.objects=sha256:<Manifest>,sha256:<Image-ID>
image.postgres=sha256:<Manifest>,sha256:<Image-ID>
image.scanner=sha256:<Manifest>,sha256:<Image-ID>
```

- Der Satzname folgt dem bestehenden Muster aus 20 Ziffern, Bindestrich,
  32 kleinen Hex-Zeichen und `.cob`. Den separaten Wert `snapshot` aus
  dem [Prüfnachweis](../../tools/recovery/drill.py) als Dezimaltext
  übernehmen. Eine bis zehn Vorkommastellen ohne führende Null, optional
  Punkt und ein bis neun Nachkommastellen. Keine Rundung oder Ableitung
  aus dem Dateinamen. Die Prüfung vergleicht ihn mit der Karte. Sie
  entschlüsselt oder authentifiziert den Inhalt der Kopie nicht.
- Die sechs Rollen und zugehörigen Paare aus Plattform-Manifest-Digest
  und Konfigurations-ID sind synthetische Deklarationen. Die Prüfung
  vergleicht Schreibweise, Reihenfolge und Übereinstimmung mit der Karte.
  Sie öffnet keine Image-Strukturen und bestätigt weder geladene IDs
  noch die Lauffähigkeit oder den Inhalt von Freigabe und Herkunftsbeleg.
- Die externe Karte ist auf 8192 Bytes, das Medienmanifest auf 4096 Bytes
  und jeder der beiden Belege auf 1 MiB begrenzt. Für Release, Installer
  und Sicherungskopie gelten jeweils höchstens 8 GiB. Leere Dateien
  sind unzulässig. Diese Leselimits erhöhen weder die Kapazität der
  [bestehenden Sicherung](RECOVERY.md) noch die zulässige Betriebsgröße.

## Wiederaufnahme, Versionswechsel und Rückfall

**Abnahmedesign, noch keine ausführbaren Betriebsbefehle.** Für jeden
Vorgang einen getrennt geschützten, monoton fortgeschriebenen Nachweis mit
Vorgangs-ID, Installations-ID, Ausgangs- und Zielmanifest, Sicherungskarte,
Betriebsidentität, Phase, bestätigtem Ergebnis und Zeitpunkt führen. Einen
Schritt erst nach bestätigter Dauerhaftigkeit und Abgleich mit dem Iststand
fortschreiben. Wiederanlauf und Versionswechsel exklusiv serialisieren.
Bei unbekanntem Ausgang einer Operation zuerst die Wirkung prüfen.

| Beobachtung unter erneuter Sperre | Zulässige Fortsetzung nach gesonderter Freigabe |
| --- | --- |
| Leerer Zustand oder nur geprüfte Ablage | Keine vorhandene Installation daraus ableiten. Neue Bereitstellung setzt eine unbenutzte ID sowie nachweislich freie Ressourcen und Freigabe voraus. Bei `.pending.*`, Schreibfehler oder fremdem Bestand anhalten und isolieren. |
| Bestätigter laufender oder gestoppter Stand | Nur bei exakter Übereinstimmung von ID, lokaler Engine-Identität, Dienst- und Volume-IDs, Eigentum, Labels, Mounts, TLS-Identität, Netz, Rollen, Konfigurations- und Schlüsselreferenzen, Manifest, geladenen Image-IDs und Moduljournalen denselben Stand fortsetzen. Keine neue Ersteinrichtung oder Schlüsselerzeugung. |
| Wechsel A → B vorbereitet | Nur das ausdrücklich zugelassene Paar mit bestätigtem Rückfall nach A verwenden. Beide Medien und Speicherreserve für Sicherung, parallele Datenkopie, Migration und Rückfall prüfen. Alle Schreibwege anhalten. Den exakten Stand A vollständig sichern und **diese** Sicherung isoliert wiederherstellen und fachlich prüfen. Erst danach alte Runtime stoppen. |
| Abbruch vor der ersten Änderung | Vor erneutem Start von A nachweisen, dass die Journale, Daten und Ressourcen zu A unverändert sind und kein zweiter Schreiber existiert. Sonst gesperrt bleiben. |
| Abbruch während Bootstrap oder Migration | Ziel gesperrt halten. [Migrationssperre und Journale](DATABASE-MIGRATIONS.md) erneut prüfen. Nur bei vollständig belegtem zulässigem Zwischenstand und nachgewiesen wiederholbarem Schritt mit demselben B fortfahren. Unklarer Commit, fremdes Journal, Restobjekte oder verlorene Sperre erfordern Klärung. Keine manuelle Journalreparatur. |
| Migration vollständig, Freigabe fehlt | Zweiten Migrationslauf ohne Veränderung, Rollen und RLS, negative CA- und Namensprobe, direktes HTTPS, Readiness, fachliche Belegprobe und Neustart bestätigen. Erst nach erneuter Betreiberentscheidung genau einen Stand freigeben. |
| Fehlgeschlagene Prüfung oder Rückfall nach neuen Schreibvorgängen | Beide Stände schützen. Kein altes Programm am neueren Schema starten. A mit zugehöriger Karte in ein **neues isoliertes Ziel** zurücksichern. Neuere Daten, Nummern, Quittungen, Rechteentzüge, offene Geräteereignisse und ausgehende Vorgänge abgleichen. Vor Umschaltung Datenverlust und doppelte Zustellung ausschließen oder fachlich entscheiden und dokumentieren. Kein automatisches Überschreiben. |

Vor dem Feldtest diese Fälle mit zwei synthetischen Mandanten und einem
Originaldokument auf jeder unterstützten Engine durchspielen. Unterbrechungen
jeweils vor und nach Bestätigung, belegte Sperre, Teilausfall, falsche
Version, veraltete Karte, abweichende Objektversion, fehlenden Schlüssel,
fehlenden Dienst und nicht mehr zugelassene Herkunft einbeziehen. Auch
nach Restore die unterbrochene mobile Übergabe genau einmal und unter
aktuellen Rechten prüfen. Nicht übermittelte Daten können im Serverbackup
fehlen.

[BL-004](../project/BLOCKERS.md#bl-004--container-images-produktionssperre-bleibt-bestehen),
[#420](https://github.com/rygos/CraftOS/issues/420), reguläre CI und
unabhängige Prüfung gelten weiterhin. Die [Entscheidungen zu
Release-Vertrauen und Plattformkonto](INSTALLER-PERSISTENT-STATE-DESIGN.md),
die [P19-Betriebsabnahmen](../project/RELEASE-CRITERIA.md) und der
[P06-Meilenstein](../project/P06-MEILENSTEIN.md) bleiben offen. Das
[Testlabor](TESTLABOR.md) ist kein Installations- oder Wiederanlaufziel.
