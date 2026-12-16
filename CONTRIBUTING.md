# Beiträge zu CraftOS

## Branches und Commits

- `main` ist die Integrationsbasis. `release/<version>` bleibt der Pflege veröffentlichter Versionen vorbehalten. Keine direkten Änderungen, Force-Pushes oder ungeprüften Merges auf diesen Branches.
- Vom aktuellen Integrationsstand aus pro Arbeitspaket einen Branch `feature/pXX-YY-kurzname`, `fix/pXX-YY-kurzname`, `security/pXX-YY-kurzname`, `chore/pXX-YY-kurzname` oder `docs/pXX-YY-kurzname` anlegen. Mehrere Pakete nur zusammen bearbeiten, wenn die Abhängigkeit begründet ist.
- Commit-Nachrichten verwenden `typ(pxx-yy): kurze Beschreibung`, etwa `feat(p01-01): Mandantenanlage absichern`. Bei mehreren betroffenen Paketen weitere IDs im Commit-Text nennen.
- Pull Requests verlinken Backlog-ID und Issue, enthalten tatsächlich ausgeführte Prüfungen und benennen bewusst nicht ausgeführte Prüfungen. Änderungen an Grenzen, Datenhaltung und externen Abhängigkeiten aktualisieren die betroffenen ADRs und Betriebsdokumente.

## Review und Branchschutz

Ein Merge auf `main` beziehungsweise Release-Branches erfordert einen geprüften Pull Request und grüne Pflichtprüfungen, sobald diese existieren. Nicht vorhandene CI ist kein grüner Check. Zur Absicherung werden nach Einrichtung des GitHub-Ziels serverseitige Regeln geprüft: Pull Requests und Review erzwingen, Force-Pushes und Löschung geschützter Branches verhindern. Nach P00-10 werden die tatsächlich vorhandenen Check-Namen als Pflichtprüfungen hinterlegt und die Regeln nachgelesen. Bis dahin den lokalen Branchprozess einhalten; Git-Konventionen ersetzen keine serverseitige Durchsetzung.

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
