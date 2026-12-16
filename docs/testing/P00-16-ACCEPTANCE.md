# Prüfprotokoll P00-16 – Vollständiges Feature-Backlog

Stand: 2026-12-16 · Basis `0104bd6` · `docs/p00-16-feature-backlog` · lokale Prüfung, keine gehostete Abnahme.

| Prüfpfad | Lokaler Nachweis |
| --- | --- |
| Quellenbindung | `python3 -B tools/project_baseline.py --check` bestätigt die eingefrorene Quelle und beide generierten Verzeichnisse: 37 Module, 779 Anforderungszeilen, 20 Phasen, 337 Arbeitspakete. |
| Abdeckung | `python3 -B tools/feature_backlog.py --check` bestätigt M01–M37 mit 439 Gruppen. Der vollständige JSON-Export enthält 779 verschiedene lokale Referenzen mit 287 verschiedenen federführenden Arbeitspaketen. Der Projekttest vergleicht Referenz, Wortlaut und Reihenfolge mit der eingecheckten Matrix. |
| Rückwärtssuche | `python3 -B tools/feature_backlog.py --json --package P02-03` liefert ausschließlich `REQ-M01-L365` und `REQ-M01-L374` mit der technischen Zuständigkeit CRM. |
| Fortschritt | 772 Zeilen `PLANNED`, sieben `IN_PROGRESS` mit abgegrenzten Teilnachweisen aus P00. Kein fachliches Feature wird aufgrund dieser Planung als vollständig umgesetzt ausgegeben. |
| Regression | `python3 -B -m unittest discover -s tests/project -q`: 68 Tests bestanden. Negativfälle umfassen fehlende Module, fremde und doppelte Zeilen, unbekannte Pakete, P19 als Ersatz für Umsetzung, erfundene Alt-IDs, doppelte JSON-Schlüssel, fehlende Fortschrittsdatei, ungeeignete Nachweise und Symlinks. |
| Workflow | `python3 -B tools/check_workflow.py` bestätigt die Action-Pins. Die bestehende Projekttest-Discovery umfasst den vollständigen Export. |

Die geplanten Positiv- und Negativfälle im [Feature-Backlog](../project/FEATURE-BACKLOG.md) gehören zu den jeweiligen Umsetzungspaketen. Sie sind keine Testläufe von P00-16. Das Protokoll bestätigt weder fachliche Richtigkeit aller künftigen Implementierungen noch eine Produktivfreigabe.

[BL-001](../project/BLOCKERS.md) betrifft die zusätzliche Zuordnung der historischen IDs. Der separate freigegebene Katalog liegt nicht vor. Die lokalen Quellreferenzen bleiben auch nach dessen Übernahme erhalten. Es wurden keine GitHub-Issues automatisch angelegt.
