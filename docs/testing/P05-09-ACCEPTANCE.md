# P05-09 · Teilabnahme der Zeitkorrektur

**TECHNICALLY_COMPLETE für REQ-M12-L676** am 23.12.2026 nach
[M12](../project/feature-backlog/M12.json#L54). Der geprüfte Korrekturfall betrifft das Ende
des letzten Arbeitsabschnitts. P05-09 bleibt offen.

| Prüffall | Ausgeführter Nachweis mit synthetischen Daten |
| --- | --- |
| Arbeitsende mit Freigabehistorie korrigieren | REQ-M12-L676 · Original 08:00–10:00 Uhr Berlin, beantragtes Ende 09:30 mit Begründung. Bis zur Entscheidung blieben 120 Minuten wirksam. Erst die Genehmigung durch eine zweite Person ergab 90 Minuten in Version 1. Nach Ablehnung von 09:45 blieben 90 Minuten und Version 1 wirksam. Original und beide Entscheidungen waren nach erneutem Öffnen nachvollziehbar. |

[Chromium](../../tests/e2e/own-corrections.spec.ts) prüft beide Sitzungen und den Verlauf.
Der [Hosttest](../../tests/integration/time_corrections_smoke.py) trennt Antrags-, Lese-
und Entscheidungsrechte. Selbstfreigabe, fehlende Rechte und fremde Zuständigkeit
lassen keine Entscheidung zu. Nach Niederlassungswechsel darf keine der beiden Prüfstellen
den alten Antrag entscheiden. Eigene Rücknahme ändert keine Arbeitszeit. Bei konkurrierenden
Abschlüssen zählt nur der erste. Original, Antrag, Entscheidung und Rücknahme bleiben
getrennt und unveränderlich erhalten. [Rollen, Upgrade und Wiederherstellung](P05-09-ZEITKORREKTUREN.md)
und [Bedienung](../user/ZEITKORREKTUREN.md) sind dokumentiert.

| Änderung | Alle vier PR-Jobs am exakten Head | Integration |
| --- | --- | --- |
| [#239](https://github.com/rygos/CraftOS/pull/239) | [2a6b9d1693a51e6b3946c65781b42f2f05311be5](https://github.com/rygos/CraftOS/actions/runs/51101536541) | [Kontrolllauf auf 91f8e80a](https://github.com/rygos/CraftOS/actions/runs/51141284291) erfolgreich |
| [#256](https://github.com/rygos/CraftOS/pull/256) | [eff106d4b877d1478312c5a4611b1d8584e874fe](https://github.com/rygos/CraftOS/actions/runs/51171614769) | [Kontrolllauf auf 4297afef](https://github.com/rygos/CraftOS/actions/runs/51179377681) abgebrochen. Der [spätere integrierte Stand cae1ea00](https://github.com/rygos/CraftOS/actions/runs/51202141938) bestand alle vier Jobs einschließlich der Korrekturfälle im Backend. |

Die [Monatsfreigabe](P05-09-MONATSZEITEN.md) ist gesondert geprüft. Übergabe an Lohn
und Projektkalkulation (L679), Fach- und Produktivfreigabe bleiben offen.
