# Beiträge zu CraftOS

## Branches und Commits

- `main` ist die Integrationsbasis. `release/<version>` bleibt der Pflege veröffentlichter Versionen vorbehalten. Keine direkten Änderungen, Force-Pushes oder ungeprüften Merges auf diesen Branches.
- Vom aktuellen Integrationsstand aus pro Arbeitspaket einen Branch `feature/pXX-YY-kurzname`, `fix/pXX-YY-kurzname`, `security/pXX-YY-kurzname`, `chore/pXX-YY-kurzname` oder `docs/pXX-YY-kurzname` anlegen. Mehrere Pakete nur zusammen bearbeiten, wenn die Abhängigkeit begründet ist.
- Commit-Nachrichten verwenden `typ(pxx-yy): kurze Beschreibung`, etwa `feat(p01-01): Mandantenanlage absichern`. Bei mehreren betroffenen Paketen weitere IDs im Commit-Text nennen.
- Pull Requests verlinken Backlog-ID und Issue, enthalten tatsächlich ausgeführte Prüfungen und benennen bewusst nicht ausgeführte Prüfungen. Änderungen an Grenzen, Datenhaltung und externen Abhängigkeiten aktualisieren die betroffenen ADRs und Betriebsdokumente.

## Review und Branchschutz

Vor einem Merge auf `main` oder einen Release-Branch den Zielbranch, den vollständigen PR-Diff und das Review prüfen. Die vier [CI-Jobs](docs/operations/CI.md) `source`, `backend`, `web` und `flutter` müssen für den aktuellen PR-Commit erfolgreich sein. Fehlende, übersprungene oder noch laufende Jobs zählen nicht als bestanden. Bei Änderungen am PR die Prüfung wiederholen und nur den geprüften Commit mergen. Anschließend den Merge und die CI auf dem Zielbranch kontrollieren.

Für die am 18.12.2026 aufgetretene [Abrechnungssperre BL-005](docs/project/BLOCKERS.md#bl-005--github-actions-startet-keine-jobs) hat der Auftraggeber eine befristete Ausnahme genehmigt. Nur bei eindeutig vor dem ersten Schritt aus diesem Grund gestoppten Läufen dürfen die vier Bereiche vollständig lokal geprüft werden. Vor dem Merge den erfolgreichen lokalen Nachweis, den betroffenen Lauf, den exakten PR-Commit und das Review im PR dokumentieren. Übersprungene GitHub-Jobs bleiben als solche ausgewiesen. Fehlgeschlagene Prüfungen fallen nicht unter diese Ausnahme. Sobald Actions wieder startet, gelten die regulären Voraussetzungen.

Der Auftraggeber hat diesen manuellen Prozess für das private Repository ohne Tarifwechsel bestätigt. GitHub erzwingt die Regeln derzeit nicht ([BL-002](docs/project/BLOCKERS.md)).

## Arbeitspakete und Nachweise

1. Zunächst Arbeitsbaum, Commits, Backlog, offene Regressionen und verfügbare CI prüfen. Den Master-Prompt nicht überschreiben, um Anforderungen zu ändern.
2. In [Backlog](docs/project/BACKLOG.md) und [Feature-Matrix](docs/project/FEATURE-MATRIX.md) die Quelle und Abhängigkeiten ermitteln. Die GitHub-Issue-Vorlage erfasst Anforderungen, Test- und Sicherheitskriterien, Evidenz und Status. Ohne Remote gilt die [lokale Statusübersicht](docs/project/CURRENT-STATUS.md).
3. Änderungen mit positiven und negativen Tests absichern. Nur synthetische oder ausdrücklich freigegebene Testdaten nutzen. Für Sicherheitsmeldungen [SECURITY.md](SECURITY.md) beachten.
4. Die Dokumentation zusammen mit der Implementierung aktualisieren. P00-Basisprüfungen im Repository-Root ausführen:

   ```sh
   python3 tools/project_baseline.py --check
   python3 -B -m unittest discover -s tests/project -v
   git diff --check
   ```

5. Status und offene Freigaben nachvollziehbar aktualisieren. `TECHNICALLY_COMPLETE` ist nicht `DONE` oder eine Produktivfreigabe. Details: [Abnahmekriterien](docs/project/RELEASE-CRITERIA.md) und [Master-Prompt, §§ 13–16](docs/requirements/MASTER-PROMPT.md).
