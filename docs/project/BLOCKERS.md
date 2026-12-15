# Blocker und externe Voraussetzungen

| ID | Fehlende Voraussetzung oder offene Entscheidung | Auswirkung | Fortsetzung und Freigabe |
| --- | --- | --- | --- |
| BL-001 | Der separat erwähnte freigegebene Funktionskatalog mit den Original-Feature-IDs (`01.01` bis `37.13`) wurde nicht übergeben. Im Master-Prompt steht nur die Bereichsreferenz (§ 14.3), keine Zuordnung. | Verbindliche Original-ID-Zuordnung in P00-16 bleibt offen. Der vollständig vorliegende § 6 und P00-01 sind nicht blockiert. | Auftraggeber stellt Katalog mit Versionsstand bereit. Original-IDs unverändert migrieren und gegen Module, Feature-Zeilen und Backlog-IDs abgleichen; keine IDs oder fehlenden Inhalte erraten. |
| BL-002 | Das private Zielrepository [rygos/CraftOS](https://github.com/rygos/CraftOS) ist eingerichtet. GitHub antwortet für Repository-Rulesets und den klassischen Branchschutz mit HTTP 403 und verlangt für dieses private Repository ein Upgrade. | `main` und Release-Branches sind nicht serverseitig geschützt. Die lokale P00-02-Abnahme und die Technologieprüfung P00-03 sind davon nicht blockiert. | Repository bleibt privat; kein Upgrade ohne Freigabe. Bis zur Klärung ausschließlich den vereinbarten Pull-Request-Prozess verwenden. CI-Pflichtprüfungen erst nach P00-10 an tatsächlich vorhandene Checks binden. |
| BL-003 | `flutter` nicht im PATH; keine native Docker Engine verfügbar oder installierbar. | Flutter-Nachweis und native Docker-Variante offen. [Rootless Podman ist getestet](../testing/P00-06-ACCEPTANCE.md) und blockiert die lokale Entwicklung nicht. | P00-09/P00-11 für Mobile-Nachweise; native Docker Engine nur auf separat geeignetem Runner testen. iOS-Build/Geräteabnahme auf geeignetem Runner bzw. Geräten einplanen. |
| BL-004 | [Image-Scan P00-06](../testing/P00-06-IMAGE-SCAN.md) meldet offene Schwachstellen. | Nur lokale Entwicklung mit synthetischen Daten, keine produktive Freigabe. | P00-10/P19: erneuter Scan der Release-Images, Bewertung, Behebung und notwendige Freigaben. |

## Noch zu klärende Freigaben, keine aktuellen P00-01-Blocker

- P00-13/P00-15: Grafana-Deployment ohne betroffene Fremdplugins und ohne Zugangsdaten in Plugin-URLs prüfen; Lizenzauflagen vor Distribution klären. P00-10 muss tatsächliche Artefakte und ihre OS-Layer scannen und eine SBOM erstellen.
- P07/P12/P19: Prüfer für Finanz- und Lohnbuchhaltung, Testzugänge für relevante Meldeschnittstellen und erforderliche externe Verfahren klären. Die produktive Kennzeichnung bleibt bis zum Nachweis aus.
- P08–P10/P19: Rechte an Normtexten, Herstellerdaten und 3D-Ressourcen sowie fachliche Prüfer und Referenzfälle klären. Externe Schnittstellen und Anbieterfreigaben mit eigenem Nachweis je Integration verfolgen.
