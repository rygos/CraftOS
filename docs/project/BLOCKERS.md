# Blocker und externe Voraussetzungen

| ID | Fehlende Voraussetzung oder offene Entscheidung | Auswirkung | Fortsetzung und Freigabe |
| --- | --- | --- | --- |
| BL-001 | Der separat erwähnte freigegebene Funktionskatalog mit den Original-Feature-IDs (`01.01` bis `37.13`) wurde nicht übergeben. Im Master-Prompt steht nur die Bereichsreferenz (§ 14.3), keine Zuordnung. | Verbindliche Original-ID-Zuordnung in P00-16 bleibt offen. Der vollständig vorliegende § 6 und P00-01 sind nicht blockiert. | Auftraggeber stellt Katalog mit Versionsstand bereit. Original-IDs unverändert migrieren und gegen Module, Feature-Zeilen und Backlog-IDs abgleichen; keine IDs oder fehlenden Inhalte erraten. |
| BL-002 | Kein GitHub-Zielrepository festgelegt. Lokale Prüfung: kein Remote; die geprüften Namen `rygos/CraftOS`, `rygos/HandwerkERP`, `rygos/handwerk-erp` waren für `gh` nicht auflösbar. | Keine Remote-Issues, Branchschutz oder GitHub-Actions-Nachweise. Die lokale Arbeit ist möglich. | In P00-02 Ziel, Eigentümer und Sichtbarkeit klären; bis dahin kein Upload. GitHub-CLI war angemeldet. |
| BL-003 | `flutter` nicht im PATH; `docker` startet auf dem geprüften Host Podman mit externem `podman-compose`. Das ist noch kein Docker-Kompatibilitätsnachweis. | Flutter- und Docker-/Compose-Läufe sind nicht nachgewiesen; kein P00-01-Blocker. | P00-03 prüft freigegebene Toolchain; P00-06/P00-09/P00-11 weisen Container- und Mobile-Läufe nach. iOS-Build/Geräteabnahme getrennt auf geeignetem Runner bzw. Geräten einplanen. |

## Noch zu klärende Freigaben, keine aktuellen P00-01-Blocker

- P00-03/P00-15: offizielle Quellen, stabile Versionen, Lizenzen und anwendbare Regelstände ermitteln. Kein Kauf und keine Rechtskonformitätsbehauptung vor entsprechender Prüfung.
- P07/P12/P19: Prüfer für Finanz- und Lohnbuchhaltung, Testzugänge für relevante Meldeschnittstellen und erforderliche externe Verfahren klären. Die produktive Kennzeichnung bleibt bis zum Nachweis aus.
- P08–P10/P19: Rechte an Normtexten, Herstellerdaten und 3D-Ressourcen sowie fachliche Prüfer und Referenzfälle klären. Externe Schnittstellen und Anbieterfreigaben mit eigenem Nachweis je Integration verfolgen.
