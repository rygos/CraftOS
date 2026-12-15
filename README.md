# HandwerkERP

HandwerkERP ist der Arbeitsname eines modularen ERP-Systems für Handwerksbetriebe. Das lokale Projekt liegt im Verzeichnis `CraftOS`; das ist kein Produktname oder Rebranding.

## Projektstart

- [Verbindliche Originalanforderungen](docs/requirements/MASTER-PROMPT.md)
- [Projektauftrag](docs/project/PROJECT-SCOPE.md) und [Masterplan](docs/project/MASTER-PLAN.md)
- [Backlog](docs/project/BACKLOG.md) und [Feature-Matrix](docs/project/FEATURE-MATRIX.md)
- [Aktueller Stand](docs/project/CURRENT-STATUS.md), [Blocker](docs/project/BLOCKERS.md) und [Abnahmekriterien für 1.0](docs/project/RELEASE-CRITERIA.md)

Dieses Repository enthält zunächst die Anforderungsbaseline aus P00-01, keine startbare ERP-Anwendung.

## Dokumentation lokal prüfen

Benötigt Python 3.10+ ohne externe Pakete. Im Repository-Root ausführen:

```sh
python3 tools/project_baseline.py --check
python3 -m unittest discover -s tests/project -v
```

Backlog und Feature-Matrix werden aus der eingefrorenen Auftragsbaseline und den versionierten Planungsabhängigkeiten erzeugt. Nach bewusst geänderten Planungsdaten: `python3 tools/project_baseline.py --generate`, Diff prüfen und danach erneut `--check` ausführen. Die Originalanforderungen werden dabei nie überschrieben.
