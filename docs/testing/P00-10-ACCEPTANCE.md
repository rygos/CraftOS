# Prüfprotokoll P00-10 – CI/CD-Pipeline

Prüfdatum: 2026-12-15 · Arbeitsbranch `feat/p00-10-ci` auf P00-09 · Linux/amd64. Stand: `TECHNICALLY_COMPLETE` für den geprüften CI-Umfang. GitHub Actions ist im privaten Repository aktiviert. Keine Releases oder Tarifänderungen.

| Prüfpfad | Lokaler Nachweis |
| --- | --- |
| Workflow und Projekt | `actionlint` 1.7.12 mit ShellCheck 0.12.0, ShellCheck der CI-Skripte, unveränderte Anforderungsbaseline, 39 Projekt- und 6 Architekturtests im bereinigten Snapshot. Negative Fälle für fehlende Audit-Inventare, schwere Befunde, ungepinnte Actions, persistierte Checkout-Credentials und Berechtigungs-Overrides. |
| Secret-Scanning | Marker- und Trivy-Scan der versionierten Dateien; separate Trivy-Scans für das Backend-OCI-Layout, Web- und Flutter-Buildverzeichnisse: kein Fund gemeldet. Die Flutter-Notice mit synthetischem Marker wurde nach dem Entpacken erkannt und nicht für den Upload bereitgestellt; die echte Notice wurde erfolgreich geprüft. Keine Aussage über die gesamte Git-Historie. |
| Backend | .NET 10.0.405, Locked Restore mit vollständigem NuGet-Audit, Release-Build und 16 xUnit-Tests erfolgreich. `host_smoke.py` gegen einen isolierten Podman-Stack: echte HTTP-/DB-Verbindung, Migration, Wiederholung, Rollback und Rollen-Negativfälle. Separate P00-05-Referenzprobe zur RLS-/Rollback-Prüfung mit synthetischen Daten erfolgreich. |
| React | Node 24.24.0, npm 11.21.3; 8 Vitest-Tests, Typprüfung, Release-Build sowie Dev- und Preview-Proxy gegen den Testdienst erfolgreich. `npm audit` ohne Treffer. Kein Browser-E2E. |
| Flutter | Flutter 3.50.3 / Dart 3.14.3, SDK-Archiv mit SHA-256 geprüft; Locked Pub, Analyse, Suite und Linux-Release-Build erfolgreich. Live-Host-Abfrage ist optional und war in diesem Prüflauf nicht aktiviert. ELF-Nachweis ohne fehlende Bibliotheken auf dem Testsystem; `NOTICES.Z` aus dem Build geprüft. Keine Geräteabnahme. |
| Artefakte | Backend als OCI-Archiv mit Host und Migrator, Web und Flutter-Linux als Tarballs gebaut. Beide .NET-Einstiegspunkte lehnen im Container fehlende DB-Konfiguration ab; der Container läuft als UID 1654. Versionsdaten und SHA-256 für alle drei Kandidaten geprüft. |

## Trivy und Lizenzinventare

Trivy 0.77.0, Vulnerability-DB `UpdatedAt: 2026-12-15T19:06:38.998832223Z` für das Backend, `2026-12-15T07:15:34.800201293Z` für die Entwicklungsimages und Client-Eingaben. Die Tabelle zählt Funde je Scanner-Ziel, keine deduplizierten CVEs. Keine produktive Sicherheits- oder Lizenzfreigabe.

| Prüfobjekt | CRITICAL | HIGH | MEDIUM | LOW | UNKNOWN | CycloneDX-Komponenten |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Gebautes CraftOS-Backend-Image auf Ubuntu 24.04 | 0 | 0 | 40 | 5 | 0 | 130 |
| PostgreSQL-Entwicklungsimage | 2 | 102 | 181 | 176 | 35 | 154 |
| Valkey-Entwicklungsimage | 0 | 49 | 70 | 72 | 16 | 80 |
| SeaweedFS-Entwicklungsimage | 0 | 0 | 0 | 0 | 2 | 295 |
| Web-Build-Eingaben inkl. Entwicklungsabhängigkeiten | 0 | 0 | 0 | 0 | 0 | 121 |
| Flutter-Pub-Eingaben | 0 | 0 | 0 | 0 | 0 | 32 |

Die Entwicklungsimages sind nicht Teil des Backend-Kandidaten; BL-004 bleibt offen. SeaweedFS: Trivy meldet eine Lücke in der EOL-Liste für Alpine 3.25. Im Web-Laufzeitgraphen wurden drei Komponenten mit Lizenzmetadaten inventarisiert. Flutter-Notices, ELF-Abhängigkeiten und Pub-Graph sind getrennte Nachweise, keine vollständige Lizenzprüfung der Distribution. Siehe [CI-Betriebsdokument](../operations/CI.md) und [Lizenzregister](../compliance/THIRD-PARTY-LICENSES.md).

## GitHub-Nachweis

[Draft-PR #18](https://github.com/rygos/CraftOS/pull/18) gegen P00-09, [Issue #17](https://github.com/rygos/CraftOS/issues/17). Maßgeblich sind die Checks des aktuellen PR-Commits.

- [Erster Lauf](https://github.com/rygos/CraftOS/actions/runs/49667119126): Auf dem Runner fehlten Python-Testabhängigkeiten für die Ereignisverträge. Ein gesondertes Python-3.12-Environment installiert seitdem nur Wheels mit versionierten Prüfsummen; die sechs Architekturtests liefen damit auf GitHub erfolgreich.
- [Zweiter Lauf](https://github.com/rygos/CraftOS/actions/runs/49667452064): `source`, `web` und `flutter` erfolgreich. Im Backend liefen die HTTP-/PostgreSQL-Prüfungen durch; das anschließende Cleanup schlug fehl, da der Ubuntu-Compose-Provider 1.0.6 das Standardnetz stehen ließ. Der Runner verwendet jetzt einen isoliert und per Hash installierten `podman-compose` 1.6.0. Die unveränderte Cleanup-Prüfung bestand damit lokal.

- [Grüner Nachweislauf](https://github.com/rygos/CraftOS/actions/runs/49668504876) für `5f11be3f404b0bd8ac0548606a69c95bf412f48e`: `source`, `backend`, `web` und `flutter` erfolgreich. Die drei Berichtsartefakte wurden gelesen und geprüft. Die Kandidaten wurden gebaut und gehasht, aber aus dem PR bewusst nicht veröffentlicht.

Offen für die Integration: Review der gestapelten PRs und BL-002 (Branchschutz und Rulesets liefern weiterhin HTTP 403). Browser-E2E (P00-11), produktive Mandantentrennung (P01), Geräte-Builds und produktive Release-/Lizenzfreigabe sind keine Nachweise dieses Laufs.
