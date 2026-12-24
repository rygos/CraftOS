# Installer #411: isolierte persistente Datenbank-Lifecycle-QA (nur synthetisch)

**Quellstand für eine getrennte Rootless-Podman-Prüfung, keine echte
Installation, kein Kunden-/Feldtest, keine Produktivfreigabe.** Docker-
Lifecycle-Abnahme, vollständige verschlüsselte Sicherung, Release-
Authentizität, Web-Registrierung/IDS und Plattform-Admin bleiben offen.

## Bestehende Nachweise und die fehlende Grenze

In [main 0cc7ce4a](https://github.com/rygos/CraftOS/actions/runs/51646667484/job/159642534585)
wurden im tatsächlichen Backend-Lauf die Unmigrated-Readiness-503,
das Verbot automatischer Migration, der konkurrierende Migrator,
Migration→Readiness-200 und die isolierte vollständige
Wiederherstellungsprobe mit Tabellen-, Mandanten-, Datei- und Host-
Vergleich erfolgreich ausgeführt. Der spätere Scan-Fehler dieses
Laufs ist davon getrennt; der Lauf ist **nicht** insgesamt grün.
[Recovery](RECOVERY.md) und die tatsächliche
[Artefakt-Vorprüfung](https://github.com/rygos/CraftOS/actions/runs/51663550362)
bleiben die jeweils eigenen Nachweise.

`host_smoke.py` und `recovery/drill.py` verwenden den lokalen Checkout,
Loopback-PostgreSQL und separat gestartete Host-Prozesse. `test.sh`
verwendet wegwerfbaren Tmpfs und einen gemeinsamen Loopback-
Netzwerk-Namespace. Keiner dieser Nachweise belegt die hier fehlende
Kombination aus tatsächlich separat persistiertem PostgreSQL, Host-
Schlüsselvolume, echter Nicht-Loopback-DB-Authentifizierung mit
`VerifyFull` und neu erzeugtem, isoliertem Restore-Ziel. Der
vollständige vorhandene Recovery-Pfad verlangt zudem einen vorhandenen
Ankermandanten und Objektspeicher. Wir erzeugen hier ausdrücklich
weder Mandant/Administrator noch Testkonten, um diese Grenze nicht zu
umgehen.

## Geltungsbereich der vorbereiteten neuen QA

Der isolierte Workflow ist nur für seinen genauen Quellstand und den
dedizierten Testbranch `test/installer-db-lifecycle-411` vorgesehen.
Keine Änderung an normaler CI, Host, Migrator, Rollen-SQL,
Sicherungs-/Restore-Tools, Installationsskript oder Plattformrechten.
Nur vorhandene nichtprivilegierte lokale Rootless-Podman-/Netavark-
Funktionen auf einem kurzlebigen Linux-amd64-CI-Runner verwenden. Kein
Installieren von Engine, Subuid-/Gruppen-/Socket-/Netzwerkrechten,
keine globale CA oder Änderung von Netzwerkeinstellungen.
Ungeeignete Engine, UID-Abbildung, internes DNS, TLS oder
Port-/Netzwerkisolation sind ein Fehlschlag, kein Skip oder Ausweichen
auf unsichere Konfiguration.

- Host und Migrator werden mit der normalen gepinnten .NET-SDK-Version
  10.0.405, Locked Restore, NuGet-Audit und Release-Build erzeugt.
  Das unveränderte `tools/ci_bundle.sh backend-linux-amd64` erstellt
  den echten OCI-Kandidaten wie in der erfolgreichen Artefakt-
  Vorprüfung (gewöhnliche 022-Build-Modi innerhalb privater 0700-
  Buildbereiche; private äußere 077-Maske). Bestehende negative
  Network-none-Start-/UID-Prüfung und eigener Backend-Trivy-Gate
  bleiben erforderlich. Die QA prüft die exakten Archiv-/Metadaten-
  Prüfsummen, einen einzelnen OCI-Manifest-/Config-Digest und
  dessen Revision/amd64/Linux-Bindung an die tatsächlich erzeugte
  lokale Image-ID vor Benutzung. Es wird kein fremdes Artefakt geladen;
  die nachfolgenden Container verwenden nur diese lokale geprüfte ID.
  Das ist Integrität des eigenen synthetischen Kandidaten, keine
  kundenseitige Release-Signatur oder Freigabe.
- PostgreSQL wird ausschließlich aus dem vorhandenen fest gebundenen
  Entwicklungsimage
  `docker.io/library/postgres@sha256:64c8b0d31e4ab6ea665e8426ea406a94bf52de3c05b3a4a8bf713704eefa9328`
  (Compose-Dev) als lokales Image ausgeführt; der tatsächliche Server
  muss Version 180007 melden. [BL-004](../project/BLOCKERS.md#bl-004--container-images-produktionssperre-bleibt-bestehen)
  bleibt bestehen. Keine freigegebene Produktions-DB, kein Ersatz
  eines anderen Engines oder einer realen Installation.

## Ablauf (nur QA, keine Kundendaten)

1. Pro synthetischem Ziel eine zufällige Run-ID, neues privates
   Verzeichnis, Netzwerk und genau zwei gelabelte benannte
   persistente Volumes. Vor Anlage dürfen die festen Namen nicht
   belegt sein. Tatsächlicher interner IPv4-Bridge-Modus mit internem
   DNS, unabhängiger eigener Netzwerkidentität und Zugehörigkeit
   zu genau diesem Netz muss nachgewiesen sein. Keine Default-IPv4-
   Route in den tatsächlichen laufenden eigenen PostgreSQL-/Host-
   Namespaces, kein IPv6-Netz und keine veröffentlichten DB-Ports.
   Es wird keine externe Zieladresse kontaktiert. Nur Host-HTTPS
   wird tatsächlich an 127.0.0.1 veröffentlicht und geprüft.
2. Kurzlebige getrennte QA-CAs, PostgreSQL-Serverzertifikat nur für
   SAN DNS:postgres und Host-Serverzertifikat für DNS:craftos.test.
   Kein Vertrauen in globale Zertifikatsablagen; der konkrete CA-
   Pfad wird jeweils separat gemountet bzw. beim Probeclient
   festgelegt. PostgreSQL-Privatschlüssel verbleibt im DB-Dienst.
   Host/Migrator erhalten lediglich ihre verschiedenen privaten
   Verbindungsdateien und öffentliche DB-CA. Tatsächliche
   PostgreSQL-UID/GID wird aus dem gepinnten Image ohne Netzwerk
   festgestellt. `keep-id` ordnet den vorhandenen unprivilegierten
   Betreiber für diese Testcontainer genau der jeweiligen Service-
   UID/GID zu; kein zusätzliches Subuid-/Gid-Setup, kein chmod/chown
   fremder Dateien und kein pauschal gemountetes Secret-Verzeichnis.
   Host/Migrator bleiben 1654:1654. Capabilities werden fallengelassen,
   Privileged/Host-Netz und Engine-Sockets sind ausgeschlossen.
   Die tatsächlichen Einzeldatei-/Volume-Mounts werden am Container
   geprüft. Nicht unterstützte Ownership-/Mount-Semantik führt
   zum Fehler. Dieses Mapping belegt nichts für Docker.
3. PostgreSQL initialisieren und die **unveränderte** bestehende
   `bootstrap_host_db.provision_sql`-Rollen-SQL und SCRAM-Verifier
   als Betreiber über lokalen Peer-Zugang ausführen. Die dort nur
   für diese Übung erzeugten beiden Verbindungsdateien werden vor
   Containerverwendung auf den festen DNS-Namen postgres und
   `SSL Mode=VerifyFull` mit gemounteter konkreter CA umgestellt;
   keine Runtime- oder Modulrechte geändert. Die synthetische
   HBA erlaubt lokalen PostgreSQL-Betreiber per Peer und nur die
   beiden vorhandenen Host-/Migrator-Rollen per hostssl SCRAM;
   andere Verbindungen werden abgewiesen. Keine Anmeldedaten im
   Log/CLI. Ein Migrator mit falscher CA muss ohne Migration
   scheitern. Vor und nach diesem Fehler werden alle erwarteten
   Fachschema-Identitäten sowie der tatsächlich leere `pg_class`-
   Bestand (auch Tabellen, Indizes, Sequenzen und EF-Journale) als
   exakte geordnete Katalogliste und interner SHA-256 verglichen;
   zusätzlich bleibt die Host-Capability-Tabelle nachweislich abwesend.
   Keine Katalogzeilen oder Digests werden ausgegeben. Danach korrektes
   TLS, vollständiger und wiederholter Migratorlauf, unveränderter
   Tabellen-/Journalfingerprint.
4. Production-Host direkt mit TLS und ohne Entwicklungsmanifest
   starten. Tatsächliche HTTPS-System-API und Readiness=Healthy
   sowie TLS der realen gepoolten Runtime-Verbindungen in
   `pg_stat_ssl` prüfen. Leere Konto- und Mandantenbestände
   bestätigen (kein Admin, kein Seed). Host und PostgreSQL
   stoppen/entfernen, aus denselben tatsächlichen benannten
   Volumes neu erzeugen; PostgreSQL ohne Initialisierungspasswort-
   Mount starten. Datenbankfingerprint und wiederholte echte
   Readiness, sowie die Hashgleichheit des persistenten
   synthetischen Host-Schlüsselbunds nachweisen. Leere oder
   nicht lesbare Schlüsselablage zählt nicht als Nachweis.
5. Host stoppen. Mit genau den vorhandenen Recovery-
   Tabellen-/Fingerprintfunktionen und SHARE-Sperre den
   dokumentierten `pg_dump -Fc` der fachlichen Schemata
   erzeugen und seine geprüften Bytes temporär privat ablegen.
   Eigenes zweites Netzwerk und neue Volumes mit eigener Run-ID,
   frischen TLS- und Rollen-Anmeldedaten erstellen. Nur dort
   nach Leerstandsprüfung die vom vorhandenen Rollenbootstrap
   erzeugten leeren Schemata wie im Recovery-Drill mit
   `DROP SCHEMA ... RESTRICT` entfernen, niemals Quelle oder
   vorhandenen Zustand. `pg_restore --single-transaction --exit-on-error`
   aus den gepinnten Dump-Bytes, vollständige Tabellen-/
   Fingerprint-Gleichheit sowie echte Production-HTTPS-Readiness
   und unveränderte Quelle nachweisen. Das ist ausdrücklich
   **DB-only**: keine Wiederherstellung des Schlüsselbunds im
   Ziel, kein verschlüsseltes Gesamtarchiv, kein S3/Dokumenten-
   oder Mandanten-/Admin-Nachweis.
6. Nur eindeutig zu diesem Lauf gehörende Container, Volumes,
   Netzwerke und exakt erzeugtes lokales Kandidatenimage ohne
   Force/Prune entfernen; niemals fremde oder nicht identifizierte
   Ressourcen. Fehlschlag der geprüften Bereinigung macht die
   QA nicht erfolgreich. Private Zertifikate, Schlüssel,
   Konfigurationen, Dump und rohe Protokolle nicht veröffentlichen;
   nur feste Nachweis-/Fehlerkategorien. Kein Upload.

Noch nicht ausgeführt in diesem Quellstand. Ein grüner isolierter
Lauf würde nur diesen beschriebenen Rootless-Podman-DB-Lifecycle-
Teilnachweis liefern. Tatsächliche Kundeninstallation, Release-
Vertrauen, beide Engine-Lifecycle-Pfade, vollständige verschlüsselte
Wiederherstellung mit Identitätsschlüsseln und Objekten, sichere
Operator-/Plattformverwaltung und Web-/IDS-Entscheidung bleiben die
[separaten Prüftore](INSTALLER-PERSISTENT-STATE-DESIGN.md).
