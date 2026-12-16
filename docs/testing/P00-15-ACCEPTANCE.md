# Prüfprotokoll P00-15 – Compliance-Register

Stand: 2026-12-16 · Lokaler Arbeitsstand auf Basis des P00-14-PR-Commits `059e1ab`. Quelle: [§ 9.4 der Anforderungsbaseline](../requirements/MASTER-PROMPT.md#L1616-L1660).

| Prüfumfang | Nachweis |
| --- | --- |
| Vollständigkeit | 25 Themenzeilen aus § 9.4, abgedeckt durch 26 Einträge. XRechnung und ZUGFeRD sind getrennt geführt. Eintrags-IDs und JSON-Felder müssen eindeutig sein. |
| Rückverfolgung | Modul- und Backlog-IDs gegen das Projekt geprüft. Betroffene Module, Grenzen des aktuellen Implementierungsstands und offene Fachfragen sind pro Eintrag ausgewiesen. |
| Quellen und Stichtage | [Register](../compliance/compliance-register.json) enthält Quellen und erläutert feste, versionsbezogene oder erst je Fall zu ermittelnde Stichtage. [Pflegedokumentation](../compliance/REGISTER.md) enthält Quellenzitate für ausgewählte Stichtage. Strukturtests prüfen keine externe Rechtsauslegung. |
| Prüfstatus | Zwei Einträge (DSGVO und kommerzielle Distribution/CRA) verweisen auf begrenzte Vorarbeiten mit vorhandenen Testprotokollen. Geplante Abnahmen sind getrennt geführt. Alle Fachreviews und benannten Prüfer stehen aus. |

Reproduzierbar im Repository-Root:

```sh
python3 -B tools/project_baseline.py --check
python3 -B -m unittest discover -s tests/project -p test_compliance_register.py -v
python3 -B -m unittest discover -s tests/project -q
git diff --check
```

Keine Aussage über Rechtskonformität, Anwendbarkeit im Einzelfall, Zertifizierung oder Zulassung. Nicht geprüft: produktive Datenschutzprozesse, fiskalische oder fachtechnische Verfahren, Normen-/Asset-Lizenzen, Vertriebsmodelle und regulatorische Einstufung. Vor Nutzung oder Auslieferung die [Release-Prüftore](../project/RELEASE-CRITERIA.md) beachten. P00-15 war bei dieser Prüfung weder gepusht noch in GitHub CI ausgeführt.
