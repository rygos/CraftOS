# Abnahmeprotokoll P00-02 – Git-Repository und Repository-Struktur

Prüfdatum: 2026-12-15 · Prüfumfang: versioniertes Monorepo-Layout, lokales Git und privates GitHub-Ziel.

| Prüfpunkt | Nachweis | Ergebnis |
| --- | --- | --- |
| Bestehende Arbeit erhalten | P00-01-Basis unverändert übernommen; `main` am Ausgangscommit angelegt, Arbeit auf `chore/p00-02-monorepo`; Baseline-Hash und Artefakte mit `python3 tools/project_baseline.py --check` geprüft | Bestanden |
| Monorepo aus § 4.3 reproduzierbar | 79 vorgesehene Pfade aus der Originalanforderung, einschließlich exakter Schreibweise, geprüft; 66 leere Blattverzeichnisse durch Git-Marker verankert. Prüfung in separatem Checkout aus dem Git-Index wiederholt | Bestanden |
| Git-Konventionen und Abweichungen | [Beitragskonventionen](../../CONTRIBUTING.md) und [ADR-0001](../adr/0001-monorepo-struktur.md); keine Sprachversionen oder Laufzeitprojekte festgelegt | Bestanden |
| Issue- und PR-Vorlagen | Issue-Formular lokal als YAML geparst: 10 Felder, alle neun Statuswerte aus § 14.3. PR- und Sicherheitsdokumentation liegen versioniert vor | Lokal bestanden; GitHub-Rendering der Issue-Vorlage auf dem Hauptbranch noch nicht geprüft |
| Ignore-Regeln | `git check-ignore` an sechs synthetischen Pfaden für Geheimnisse beziehungsweise Build-Artefakte und vier nicht zu ignorierenden Pfaden für Beispielkonfiguration, Lockfiles und Migrationen geprüft | Bestanden |
| Regression | `python3 -B -m unittest discover -s tests/project -v`: 14 Tests, davon vier Layouttests (einschließlich Negativfällen mit Symlinks) und zehn Baseline-Tests; auch im Index-Checkout | Bestanden |
| Privates GitHub-Ziel und Issue | [rygos/CraftOS](https://github.com/rygos/CraftOS) per GitHub API als privat verifiziert; `main` mit neuer Produktbezeichnung veröffentlicht und Commit-Referenz abgeglichen; [Issue #1](https://github.com/rygos/CraftOS/issues/1) nach Erstellung gelesen | Bestanden |
| Externer Branchschutz und CI | GitHub antwortet für Rulesets und klassischen Branchschutz mit HTTP 403; keine Tarifänderung. Keine GitHub-Actions-Läufe vorhanden; Workflow folgt in P00-10 | Offen, siehe [BL-002](../project/BLOCKERS.md) |

Ergebnis: P00-02 lokal technisch abgenommen; privates Remote und Issue verifiziert. Keine Freigabe für Branchschutz, CI oder Produktbetrieb. Verzeichnisreservierungen sind keine startbaren Anwendungen.
