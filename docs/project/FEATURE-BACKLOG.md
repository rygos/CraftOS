# Detaillierter Feature-Backlog (P00-16)

Die [Feature-Matrix](FEATURE-MATRIX.md) bleibt der automatisch erzeugte Gesamtindex zu § 6. Die [Moduldateien](feature-backlog/) ergänzen jede erfasste Zeile um ein konkretes Arbeitspaket aus dem [Backlog zu § 11](BACKLOG.md), ohne den genehmigten Wortlaut oder die Phasenabhängigkeiten zu ändern. Zusammenhängende Quellzeilen dürfen einen gemeinsamen Prüffall teilen, erscheinen im Export aber einzeln.

Stand P00-16: **779 Anforderungen aus 37 Modulen**, gebündelt in 439 Gruppen mit 287 verschiedenen federführenden Arbeitspaketen. Der Backlog enthält zusätzlich mitwirkende und übergreifende Pakete, darunter die Abnahmephase P19. Die [lokale Prüfung](../testing/P00-16-ACCEPTANCE.md) belegt die Zuordnung, nicht die Erfüllung der 779 Anforderungen.

Beispiel: [REQ-M01-L365](../requirements/MASTER-PROMPT.md#L365) führt über [M01](feature-backlog/M01.json) zu [P02-03](BACKLOG.md#p02-03). Die Paketabfrage unten liefert auch die zweite zugehörige Zeile `REQ-M01-L374`. Bei der Bearbeitung beide Prüffälle berücksichtigen und den Fortschritt je Zeile pflegen.

| Feld | Bedeutung |
| --- | --- |
| `lines` → `requirement` | Quellzeilen im jeweiligen Modul. Der Export enthält die unveränderte lokale `REQ-Mnn-L…`-Referenz der Feature-Matrix und den zugehörigen Anforderungstext; keine historische Feature-ID. |
| `ownerPackage`, `goal` | Federführendes Arbeitspaket und dessen Ziel laut § 11. P19 prüft die Umsetzung und darf nicht an deren Stelle treten. Ein abgeschlossenes Grundlagenpaket bedeutet nicht, dass die ganze Funktion fertig ist. |
| `technicalOwner`, `technicalBoundary` | Technische Zuständigkeit und Modulgrenze aus dem [Architekturregister](../architecture/module-registry.json). |
| `priorPhases`, `priorPackages` | Verbindliche Vorgänger aus der [Abhängigkeitsplanung](phase-dependencies.json). Paketvorgänger sind dort nur für P00 festgelegt. Eine leere Liste außerhalb von P00 ersetzt keine Detailplanung. |
| `contributors` | Zusätzliche Arbeitspakete, die zum vollständigen Funktionsfall beitragen. Das sind keine harten Vorgänger. Für verbindliche Phasenabhängigkeiten gilt der Backlog; konkrete technische Vorgänger sind separat zu prüfen. |
| `acceptance`, `positiveTest`, `negativeTest` | Prüfkriterium und geplante Positiv- und Negativfälle; keine bereits ausgeführten Tests. |
| `security`, `documentation` | Konkret zu prüfende Sicherheitsanforderungen und zu pflegende Dokumentation. |
| `status`, `implementations`, `executedEvidence` | Arbeitsstatus gemäß § 14.3 und Nachweise je Anforderung. Ohne Eintrag in der [Fortschrittsdatei](feature-progress.json) gelten `PLANNED` und leere Nachweislisten. Die Datei selbst ist Pflicht. |

## Fortschritt und Nachweise

Die `IN_PROGRESS`-Einträge in M35 belegen Teilfunktionen aus P00, darunter den [synthetischen Demoexport](../testing/REFERENCE-DATA.md). Für `TECHNICALLY_COMPLETE` oder `DONE` sind beide Nachweisarten erforderlich:

- `implementations`: nicht leere Dateien unter `apps`, `src`, `packages`, `infrastructure`, `tools` oder `tests`. Keine Markdown-Dokumente, Platzhalter oder Symlinks.
- `executedEvidence`: je Prüfung `path` zum Protokoll `docs/testing/Pnn-nn-ACCEPTANCE.md`, `result` als eindeutige erste Spalte einer Ergebniszeile und `limits` für die Aussagegrenzen. Beispiel: `REQ-M35-L1357` verweist auf „OTLP“ in [P00-13](../testing/P00-13-ACCEPTANCE.md), nicht auf eine Produktionsfreigabe.

Der Prüfer kontrolliert Referenzen und Struktur. Im Review prüfen, ob der Nachweis tatsächlich zur Zeile passt, der Test bestanden ist und nötige externe Freigaben vorliegen.

Die Zuordnungen sind lokale Planung und keine Implementierung der Fachfunktionen. Beim Anlegen eines GitHub-Issues die Paketansicht nutzen und die [Arbeitspaket-Vorlage](../../.github/ISSUE_TEMPLATE/work-package.yml) um konkrete Vorgänger, Nachweise und erforderliche Freigaben ergänzen. Es findet kein automatischer GitHub-Abgleich statt. Original-Feature-IDs bleiben bis zur Vorlage des freigegebenen Funktionskatalogs offen ([BL-001](BLOCKERS.md)). Vor der Übernahme keine IDs aus Modulnummer, Reihenfolge oder Quellzeile ableiten.

Aus dem Repository-Root:

```sh
python3 -B tools/feature_backlog.py --check
python3 -B tools/feature_backlog.py --json --package P02-03
python3 -B tools/feature_backlog.py --check --module M01
```

Ohne `--module` ist die Abdeckung sämtlicher Module verpflichtend. `--json` exportiert die vollständige oder gefilterte Matrix auf die Standardausgabe; beide Modi sind schreibgeschützt. `--package` filtert nach Federführung, nicht nach Mitwirkung. Der CI-Projekttest vergleicht den vollständigen Export mit dem eingecheckten Index, einschließlich Reihenfolge und Wortlaut.
