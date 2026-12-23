# Blocker und externe Voraussetzungen

Stand: 21.12.2026 · [Technische Abnahme P00](../testing/P00-18-ACCEPTANCE.md) auf `4abb335`. Für die Integration gilt weiterhin der [PR- und Reviewprozess](../../CONTRIBUTING.md). Eine technische Abnahme ist keine Produktionsfreigabe.

## BL-001 – Anforderungsreferenzen (geschlossen)

Der Auftraggeber hat am 16.12.2026 [Variante B verbindlich festgelegt](PROJECT-SCOPE.md#nachtrag-vom-16122026--verbindliche-anforderungsreferenzen). Maßgeblich sind der Master-Prompt und die vorhandenen `REQ-Mnn-L<Zeile>`-IDs. Alle 779 Anforderungszeilen aus 37 Modulen sind im [Feature-Backlog](FEATURE-BACKLOG.md) zugeordnet. Ein zusätzlicher Katalog ist keine Voraussetzung. Die Bereichsangabe `01.01` bis `37.13` wurde nicht in erfundene Einzel-IDs übersetzt.

## BL-002 – Manueller PR-Prozess bestätigt, Branchschutz technisch offen

Am 21.12.2026 meldete GitHub für das öffentliche Repository auf `main` weiterhin `protected: false`. Die Liste der Repository-Regelsätze war leer. Gemäß [PR-Prozess](../../CONTRIBUTING.md#review-und-branchschutz) sind Zielbranch, Diff, Review und die vier erfolgreichen Jobs am exakten PR-Commit vor jedem Merge manuell zu prüfen. Direkte Pushes auf `main` oder Release-Branches bleiben ausgeschlossen.

**Historie.** Am 16.12.2026 war das Repository privat. Die GitHub-API verwies für Branchschutz und Regelsätze damals auf den Tarif. Der Auftraggeber bestätigte den manuellen Prozess ohne Tarifwechsel. Die [vier grünen Jobs](https://github.com/rygos/CraftOS/actions/runs/49899623847) sind ein früherer Prüfnachweis. Der damalige Tarifhinweis belegt keine aktuelle Einschränkung für das öffentliche Repository.

BL-002 bleibt offen, bis die wirksamen Regeln für PRs, Review, Pflichtchecks, Force-Pushes und Löschung nachgewiesen sind.

## BL-003 – Docker optional, Geräteabnahme in P06-17

- **Linux:** Rootless Podman ist gemäß [ADR-0006](../adr/0006-podman-dev-compose.md) der abgenommene Standard. Flutter 3.50.3 und Dart 3.14.3 laufen aus dem geprüften SDK-Archiv. Eine systemweite Installation ist nicht erforderlich.
- **Optionale Docker-Alternative:** Das lokale `docker` startet Podman. Für einen separaten Nachweis auf einem geeigneten Linux-Rechner mit nativer Docker Engine ab 28.0.0, Compose-Plugin, Python, `psql` und `curl` im Repository-Root `python3 -B tests/integration/dev_compose_smoke.py --engine docker` ausführen. Versionen, Commit und Ergebnis protokollieren. [Voraussetzungen](../operations/INSTALLATION.md).
- **Android/iOS:** Die [Plattformprojekte](../operations/LOCAL-MOBILE.md) liegen vor. Native Debug-Builds und SQLCipher wurden auf Android-KVM/API 34 (x86_64) und mit unsigniertem iOS-ARM64-Build/iPhone-Simulator [geprüft](../testing/P06-04-NATIVE.md); [drei getrennte App-Prozesse auf beiden Plattformen](../testing/P06-05-NATIVE.md) wurden mit simulierten Uhrproben und synthetischem Empfänger geprüft. Das belegt keine physische Hardware, echte Drei-Tage-/Server-Synchronisation oder Signierung. Erforderlich bleiben Android-SDK, Mac und Xcode sowie Testtelefone und Tablets beider Plattformen und signierte Geräteprüfung. Emulatoren ersetzen die [Geräteabnahme P06-17](BACKLOG.md#p06-17) nicht. Die [Produktfreigabe P19-16](BACKLOG.md#p19-16) ist separat.

## BL-004 – Container-Images (Produktionssperre bleibt bestehen)

Die [Berichte zu `4abb335`](../testing/P00-18-ACCEPTANCE.md) unterscheiden das eigene Backend-Image von den drei Entwicklungsimages. Für die Entwicklungsdienste und den [Monitoring-Stack](../testing/P00-13-ACCEPTANCE.md) bleiben hohe bzw. kritische Befunde offen. Nur für lokale Entwicklung und CI mit synthetischen Daten verwenden.

Die Entwicklung muss vor dem jeweiligen Rollout die Zielplattformen und freizugebenden Images festlegen, gepflegte Versionen per Digest binden, Kompatibilität, Datenübernahme und Neustart prüfen sowie die [Scan- und Lizenznachweise](../operations/CI.md) einschließlich SBOM erneuern. Restbefunde beheben oder einzeln mit Begründung und zuständiger Freigabe dokumentieren. Ein grüner Entwicklungsbuild hebt die Produktionssperre nicht auf. Für P01 ist keine pauschale Risikoübernahme erforderlich.

## BL-005 – GitHub Actions startet keine Jobs

**Geschlossen am 21.12.2026.** GitHub Actions führt die Prüfungen wieder aus. Die befristete Ausnahme für lokale Nachweise ist beendet. Der [Reviewprozess](../../CONTRIBUTING.md#review-und-branchschutz) verlangt wieder vier erfolgreiche Jobs in GitHub Actions am exakten PR-Commit.

Für [PR #160](https://github.com/rygos/CraftOS/pull/160) bestanden `source`, `backend`, `web` und `flutter` im [zweiten Anlauf auf `f832f15`](https://github.com/rygos/CraftOS/actions/runs/50882714114). Nach dem Merge startete der [CI-Kontrolllauf auf `main` bei `292852f`](https://github.com/rygos/CraftOS/actions/runs/50888995020). Der frühere [erfolgreiche Lauf auf `main` bei `c1b7b7c`](https://github.com/rygos/CraftOS/actions/runs/50883000014) aktualisierte nur den Abhängigkeitsgraphen für pip und zählt daher nicht als Nachweis für die vier Jobs.

**Historie.** Am 18.12.2026 liefen die vier Prüfungen für [PR #122](https://github.com/rygos/CraftOS/pull/122) auf `97e34a4` [erfolgreich](https://github.com/rygos/CraftOS/actions/runs/50252265473). Der Dateibaum des Merge-Commits `5198df8` ist identisch. Den [Kontrolllauf auf main](https://github.com/rygos/CraftOS/actions/runs/50255549393/job/155001065772) stoppte GitHub vor dem ersten Schritt. Als Ursache nennt die Anmerkung die Abrechnung oder das Ausgabenlimit. Es gibt für diesen Lauf keinen ausgeführten Test.

Die am 18.12.2026 genehmigte Ausnahme galt ausschließlich für Läufe, die laut GitHub-Anmerkung wegen der Abrechnung vor dem ersten Schritt stoppten. Vor dem Merge mussten alle vier Bereiche am exakten PR-Commit lokal erfolgreich geprüft und das Review dokumentiert sein. Fehler in Tests, Builds oder Scans waren von der Ausnahme ausgeschlossen.

Bei [PR #124](https://github.com/rygos/CraftOS/pull/124) ist die lokale Prüfung von `4328140` für Quellcode, Backend, Web und Flutter dokumentiert. [PR-Lauf](https://github.com/rygos/CraftOS/actions/runs/50259102731/job/155013006709) und [Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/50261915401/job/155022450482) brachen vor dem ersten Schritt ab. Der Merge `7569bf7` enthält den identischen Dateibaum.

## Deutsche Fachabnahme ab P01-11

REQ-M32-L1288 bleibt `WAITING_FOR_EXTERNAL_APPROVAL`. Der [Nachweis zu P01-11](../testing/P01-11-ACCEPTANCE.md) belegt Rechenbeispiele und die getrennte Kennzeichnung ungeprüfter Rechtsordnungen. Für eine vollständige Unterstützung fehlen die freigegebenen Referenzfälle, zuständigen externen Prüfungen und fachlichen Abnahmen in P19-07 bis P19-10 sowie die abschließende Release-Entscheidung P19-21. Keine weitere Rechtsordnung vor Deutschland freigeben. Die Entwicklung unabhängiger Funktionen kann fortgesetzt werden.

## Weitere externe Freigaben für spätere Pakete

- P00-13/P00-15: Grafana-Deployment ohne betroffene Fremdplugins und ohne Zugangsdaten in Plugin-URLs prüfen; Lizenzauflagen vor Distribution klären. Die [CI](../operations/CI.md) erfasst tatsächliche Container-Layer; künftige Images und Zielarchitekturen sind separat nachzuweisen.
- P04-13 deckt ausschließlich [begrenzte Dateiprofile und isolierte Testverbindungen](../operations/LOCAL-BACKEND.md#offene-voraussetzungen-je-profil) ab. Verbindliche Partnerspezifikationen, Herstellerfreigaben, Rechte an Produktunterlagen, Testkonten und Transportnachweise sind je Profil offen. Die produktive Online-Anbindung bleibt gesperrt.
- P04-14 benötigt vor dem produktiven Einsatz pro Konto einen vereinbarten [Antwortvertrag](../api/PREISABFRAGE-V1.md), geprüfte Artikel- und Gebindezuordnungen und einen Testzugang des Partners. Die technische Prüfung mit lokaler Gegenstelle erteilt keine Anbieterfreigabe.
- P07/P12/P19: Prüfer für Finanz- und Lohnbuchhaltung, Testzugänge für relevante Meldeschnittstellen und erforderliche externe Verfahren klären. Die produktive Kennzeichnung bleibt bis zum Nachweis aus.
- P08–P10/P19: Rechte an Normtexten, Herstellerdaten und 3D-Ressourcen sowie fachliche Prüfer und Referenzfälle klären. Externe Schnittstellen und Anbieterfreigaben mit eigenem Nachweis je Integration verfolgen.
