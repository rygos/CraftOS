# Lokale Entwicklungsumgebung

P00-06 · Die Umgebung stellt PostgreSQL, Valkey und einen S3-kompatiblen SeaweedFS-Dienst bereit. Die ERP-Anwendungen selbst folgen in P00-07 bis P00-09. Nur für lokale Entwicklung und synthetische Daten, nicht für Produktivbetrieb oder LAN-Freigabe.

## Start mit Podman (Standard)

Getestet unter Linux/amd64 mit rootlosem Podman 6.2.1, `podman-compose` 1.6.0 und Python 3 (mindestens 3.10). Docker, Docker Desktop, `sudo` und ein separat freigegebener Engine-Socket sind nicht nötig. `podman compose` nutzt einen externen Anbieter; der Runner wählt dafür ausdrücklich `podman-compose`.[1] Beim ersten Start werden fehlende Image-Layer vom Registry-Dienst geladen.

Im Repository-Root:

```sh
python3 tools/dev.py up
python3 tools/dev.py ps
python3 tools/dev.py logs
python3 tools/dev.py down
```

`up` erzeugt lokale Secrets bei Bedarf und wartet auf die Bereitschaft der drei Dienste. `down` prüft nach dem Stopp, dass Container und Netzwerk entfernt sind; die benannten PostgreSQL- und S3-Volumes bleiben bestehen. Valkey ist ein flüchtiger Cache. Der Projektname wird aus dem absoluten Checkout-Pfad gebildet: pro Checkout eigene Container und Volumes. Vor Umzug oder Löschen eines Checkouts in dessen altem Pfad stoppen; in einem anderen Pfad werden die alten Volumes nicht automatisch verwendet.

| Dienst | Host-Port und Umgebungsvariable | Zugang für Entwicklungswerkzeuge |
| --- | --- | --- |
| PostgreSQL | `127.0.0.1:15432`, `CRAFTOS_POSTGRES_PORT` | Datenbank `craftos`; Benutzer `postgres` nur zur lokalen Initialisierung und Administration; Passwort in `.craftos-dev/postgres-password`. ERP-Runtime und Migrationen erhalten ihre eigenen Rollen nach [ADR-0005](../adr/0005-postgres-isolation.md), nicht diesen Bootstrap-Account. |
| Valkey | `127.0.0.1:16379`, `CRAFTOS_VALKEY_PORT` | ACL-Benutzer `craftos`; Passwort aus `.craftos-dev/valkey-users.acl` nach `>` bis zum nächsten Leerzeichen. Kein anonymer Zugriff; administrative und gefährliche Befehlsgruppen gesperrt. |
| S3 | `http://127.0.0.1:18333`, `CRAFTOS_S3_PORT` | Bucket `craftos-dev`, Region `us-east-1`, Pfadstil und SigV4; lokales Schlüsselpaar in `.craftos-dev/s3.json`. S3-Kompatibilität ist auf die tatsächlich geprüften Funktionen begrenzt.[3] |

Die veröffentlichten Ports binden nur an `127.0.0.1`. Die Dienste im selben Compose-Netz sprechen sich unter `postgres:5432`, `valkey:6379` und `s3:8333` an. Andere SeaweedFS-Schnittstellen werden nicht an den Host veröffentlicht. Das Compose-Netz ist keine Mandantengrenze; hänge keine fremden Container daran.

Beispiel bei einem belegten Port: `export CRAFTOS_POSTGRES_PORT=25432` vor `up`; numerische Portbereiche 1024–65535. Der Runner liest keine projektweite `.env` ein. Wenn ein Start scheitert, zuerst `logs` prüfen und den Hostport ändern, statt einen anderen Dienst zu stoppen.

Die `.craftos-dev`-Dateien liegen in einem privaten Verzeichnis (`0700`, Git ignoriert es). Nur benötigte Dateien werden einzeln schreibgeschützt in den jeweiligen Container gemountet; Dateimodus `0644` ermöglicht dort den Zugriff für unprivilegierte Dienstnutzer. Auf dem Host schirmt das Verzeichnis die Dateien ab. Inhalte nicht ausgeben, in Shell-Argumente kopieren oder committen. `python3 tools/dev.py init` legt Secrets ohne Containerstart an; es überschreibt keine vorhandenen Werte und bricht bei unvollständigem oder falsch berechtigtem Zustand ab. Keine Secret-Datei löschen, solange sie zu einem vorhandenen Datenvolume gehört; PostgreSQL ändert das bestehende Passwort dadurch nicht. Reguläre Rotation ist separat zu planen. Für Sicherungen und neue Zielumgebungen gilt das [Wiederanlaufhandbuch](RECOVERY.md).

Der lokale SeaweedFS-Dienst hat zwölf Volume-Plätze mit jeweils 64 MiB Größenlimit. Interne Metadaten beanspruchten im Langzeittest bereits vier Plätze. Ein gesunder Prozess allein bestätigt keine Schreibkapazität im Anwendungs-Bucket. Bei Schreibfehlern freie Plätze und Datenträger prüfen. Bestehende Volumes erhalten.

## Docker-Alternative auf anderen Rechnern

Auf Linux mit echter Docker Engine ab 28.0.0 (stabile Server-Version) und Compose-Plugin lautet die Variante `python3 tools/dev.py --engine docker up` (analog `ps`, `logs`, `down`). Der Runner prüft vor dem Start die Server-Version: Ältere Engines können Loopback-Ports im selben Layer-2-Netz erreichbar machen.[5] Beide Engines verwenden dieselbe Compose-Datei.[2] Docker Engine war hier nicht verfügbar; das lokale `docker`-Kommando ist lediglich ein Podman-Wrapper und wird vom Docker-Pfad nicht als Nachweis akzeptiert. Kein Wechsel auf Docker erforderlich. Kein Nachweis für Podman Machine, Docker Desktop oder ARM64 in dieser Runde.

## Reproduzierbare Abnahme

Der Smoke-Test benötigt zusätzlich `psql` und `curl` mit `--aws-sigv4`. Für einen lokal installierten PostgreSQL-Client genügt es, sein Programmverzeichnis vor dem Aufruf in `PATH` aufzunehmen. Der Test ermittelt dort den Pfad zu `psql` und startet den Client nur mit `PGPASSWORD`, `PGCONNECT_TIMEOUT` und `LC_ALL`.

- Podman (Standard) mit `python3 -B tests/integration/dev_compose_smoke.py`
- Native Docker Engine ab 28.0.0 und Compose-Plugin mit `python3 -B tests/integration/dev_compose_smoke.py --engine docker`

Der Test startet einen eigenen temporären Stack auf freien Loopback-Ports, generiert eigene Secrets, benutzt synthetische Daten und entfernt nur seine eigenen temporären Volumes. Er startet oder bereinigt nicht die normale Entwicklungsumgebung. Siehe [P00-06-Abnahme](../testing/P00-06-ACCEPTANCE.md) und [Image-Scan](../testing/P00-06-IMAGE-SCAN.md).

## Sources

[1] https://docs.podman.io/en/latest/markdown/podman-compose.1.html
[2] https://docs.docker.com/reference/compose-file/services
[3] https://github.com/seaweedfs/seaweedfs/wiki/Amazon-S3-API
[5] https://docs.docker.com/engine/network/port-publishing
