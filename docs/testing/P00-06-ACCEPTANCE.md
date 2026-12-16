# Abnahmeprotokoll P00-06 – lokale Entwicklungsumgebung

Prüfdatum: 2026-12-15 · Basis: P00-05. Rootloses Podman 6.2.1 mit `podman-compose` 1.6.0 unter Linux/amd64. Die ausdrücklich angeforderte Podman-Umgebung ist der Standard; keine Docker-Installation vorgenommen.

| Prüfpunkt | Nachweis | Ergebnis |
| --- | --- | --- |
| Start, Readiness und Down | `python3 -B tests/integration/dev_compose_smoke.py`: reale Dienste auf einem separaten Projekt. Start wartet auf SQL, Valkey-PING und S3 samt vorhandenem Bucket. Port-Mapping nur auf Loopback, Down entfernt Container. | Bestanden |
| Daten, Zugriff und Neustart | 15 protokollierte Prüfungen einschließlich PostgreSQL über TCP mit falschem Passwort als Negativfall, Valkey ACL, S3 PUT/GET mit SigV4 und zwei Zugriffsnachweisen für Ablehnung. PostgreSQL und S3 überstehen Down/Up, Valkey bleibt flüchtig. Testvolumes entfernt. | Bestanden |
| Projekt- und Vertragsregression | `python3 -B tools/project_baseline.py --check` sowie `unittest discover -s tests/project` und `unittest discover -s tests/architecture`: 27 Projektprüfungen, 6 Ereignisvertragstests. CLI-Negativfälle umfassen unvollständiges `down` trotz Erfolgsmeldung, ungültige Ports, lokale Secret-Dateien und ungeeignete Docker-Server-Versionen. | Bestanden |
| Image-Layer | [Trivy-Evidenz](P00-06-IMAGE-SCAN.md): drei gepinnte Linux/amd64-Images gescannt. Bekannte Funde sind offen; keine Produktionsfreigabe. | Ausgeführt, offene Befunde |
| Andere Engine und CI | Native Docker Engine war lokal nicht nutzbar. Andere Plattformen, Produkt-Apps, EF-Migrationen, Testcontainers und CI-Läufe nicht geprüft. | Nicht ausgeführt |

Startbefehle und Grenzen: [Installation](../operations/INSTALLATION.md), [ADR-0006](../adr/0006-podman-dev-compose.md).
