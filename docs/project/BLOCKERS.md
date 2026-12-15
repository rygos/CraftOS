# Blocker und externe Voraussetzungen

| ID | Fehlende Voraussetzung oder offene Entscheidung | Auswirkung | Fortsetzung und Freigabe |
| --- | --- | --- | --- |
| BL-001 | Der separat erwähnte freigegebene Funktionskatalog mit den Original-Feature-IDs (`01.01` bis `37.13`) wurde nicht übergeben. Im Master-Prompt steht nur die Bereichsreferenz (§ 14.3), keine Zuordnung. | Verbindliche Original-ID-Zuordnung in P00-16 bleibt offen. Der vollständig vorliegende § 6 und P00-01 sind nicht blockiert. | Auftraggeber stellt Katalog mit Versionsstand bereit. Original-IDs unverändert migrieren und gegen Module, Feature-Zeilen und Backlog-IDs abgleichen; keine IDs oder fehlenden Inhalte erraten. |
| BL-002 | Das private Zielrepository [rygos/CraftOS](https://github.com/rygos/CraftOS) ist eingerichtet. GitHub antwortet für Repository-Rulesets und den klassischen Branchschutz mit HTTP 403 und verlangt für dieses private Repository ein Upgrade. | `main` und Release-Branches sind nicht serverseitig geschützt. Die lokale P00-02-Abnahme und die Technologieprüfung P00-03 sind davon nicht blockiert. | Repository bleibt privat; kein Upgrade ohne Freigabe. Bis zur Klärung ausschließlich den vereinbarten Pull-Request-Prozess verwenden. CI-Pflichtprüfungen erst nach P00-10 an tatsächlich vorhandene Checks binden. |
| BL-003 | `flutter` nicht im PATH; `docker` startet auf dem geprüften Host Podman mit externem `podman-compose`. Das ist noch kein Docker-Kompatibilitätsnachweis. | Flutter- und Docker-/Compose-Läufe sind nicht nachgewiesen; kein P00-01-Blocker. | P00-03 prüft freigegebene Toolchain; P00-06/P00-09/P00-11 weisen Container- und Mobile-Läufe nach. iOS-Build/Geräteabnahme getrennt auf geeignetem Runner bzw. Geräten einplanen. |

## Noch zu klärende Freigaben, keine aktuellen P00-01-Blocker

- P00-03/P00-15: offizielle Quellen, stabile Versionen, Lizenzen und anwendbare Regelstände ermitteln. Kein Kauf und keine Rechtskonformitätsbehauptung vor entsprechender Prüfung.
- P07/P12/P19: Prüfer für Finanz- und Lohnbuchhaltung, Testzugänge für relevante Meldeschnittstellen und erforderliche externe Verfahren klären. Die produktive Kennzeichnung bleibt bis zum Nachweis aus.
- P08–P10/P19: Rechte an Normtexten, Herstellerdaten und 3D-Ressourcen sowie fachliche Prüfer und Referenzfälle klären. Externe Schnittstellen und Anbieterfreigaben mit eigenem Nachweis je Integration verfolgen.
