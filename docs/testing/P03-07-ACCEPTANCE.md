# P03-07 · Aufgaben und Meilensteine

17.12.2026 · [Issue #99](https://github.com/rygos/CraftOS/issues/99) · [Bedienung](../user/TERMINPLAN.md) · [Projektvertrag](../api/PROJECTS-V1.md#terminplan) · [Kommunikation](../api/ACTIVITIES-V1.md#interne-aufgaben-zu-nachrichten)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Projektphasen und Prüfpunkte | Bestanden. REQ-M03-L407. Zwei Phasen mit Montage, Checkliste und Meilenstein, getrennten Zuständigkeiten und zwei Baustellen. Abschluss mit offenem Prüfpunkt oder unerledigtem Vorgänger scheiterte. Ein Paket mit offenen Arbeiten blieb offen. Beim Abgrenzen einer Baustelle fehlten die zugehörige dritte Phase, ihre Verweise, der Prüfpunkt und die Ursache. Bei beschränkter Sicht scheiterten Plan- und Friständerungen. |
| Gantt und Abhängigkeiten | Bestanden. REQ-M03-L408. Nach der Verschiebung der Montage vom 26. auf den 28. Februar 2027 wanderte der Meilenstein vom 3. auf den 5. März. Der Vergleich mit dem vorherigen Stand blieb nach einem Kreis, einer Selbstreferenz, ungültigen Daten und einer fremden ID identisch. Nur eine von zwei gleichzeitigen Änderungen schrieb eine neue Revision. Zusätzlich Schaltjahr, Zeitpuffer, Verzweigungen und eine Kette von 10.001 Vorgängen geprüft. Der Browser zeigte nach der Verzögerung einer dreitägigen Prüfung den 9. statt des 7. Januar 2027. |
| Vertragsfristen und Verzögerungen | Bestanden. REQ-M03-L414. Baustrom und Nachprüfung verschoben die Prognose um vier und zwei Tage auf den 11. März. Die Vereinbarung blieb beim 5. März. Unberechtigte Änderung, Eigenfreigabe und Wiederholung scheiterten. Erst nach Ablehnung und einem zweiten, fremdgeprüften Antrag galt der 10. März. Die Akte bewahrte die ursprüngliche Frist, beide Anträge, beide Entscheidungen und die Konten. Der Vergleich ergab einen Tag Überschreitung. |
| Interne Aufgabe aus Nachricht | Bestanden. REQ-M25-L1082. Zuweisung und Wiederholung ergaben eine Aufgabe mit eigener Bezeichnung und Fälligkeit. Fremder Kunde, fremder Mandant und Weitergabe einer privaten Nachricht scheiterten. Ohne Nachrichtenrecht fehlten Verknüpfung, Betreff und Inhalt. Ohne Gesellschaftszugang entfiel auch die Aufgabe. Die Reihenfolge und der Seitenwechsel blieben eindeutig. Nur die zuständige Person konnte erledigen, auch nach Entzug des Nachrichtenrechts. Der Abschluss blieb bei Wiederholung gleich. |
| Rollen und Speicherung | Bestanden. Die Laufzeitrolle sah ohne Kontext keine Aufgaben oder Abschlüsse. Die Rechteprüfung für beide Tabellen war erfolgreich. [Wiederherstellung](../operations/RECOVERY.md) mit befüllten Nachrichten-, Aufgaben-, Erledigungs- und Projektjournal-Tabellen geprüft. |

[Kalenderregeln](../../tests/unit/CraftOS.Host.Tests/ScheduleTests.cs) · [Projekt und Fristen](../../tests/integration/schedule_smoke.py) · [Interne Aufgaben](../../tests/integration/internal_task_smoke.py) · [Browser](../../tests/e2e/activities.spec.ts) · [Diagramm und Abschluss](../../apps/web/src/projects.test.ts)

## Browser und Bedienung

Eine isolierte Installation wurde von der vorherigen Projektversion auf `Schedules` und `InternalTasks` aktualisiert. Die vorhandene Akte mit vier Arbeitspaketen, zwei Teilaufträgen, zwei Baustellen, 24 Quellen und zwei Fremdleistungen ließ sich mit drei Phasen, acht Vorgängen und zwei Vertragsfristen ergänzen. Ein zweites Konto bestätigte die Änderung vom 24. auf den 30. Dezember. Die ursprüngliche Frist und der Prüfvermerk blieben sichtbar. Die Prüfrolle konnte den Vorgang nicht bearbeiten.

Die Ansichten wurden bei 320, 360, 390, 412, 820, 1.440 und 1.550 CSS-Pixeln sowie in beiden Farbschemata geprüft. Anfangs stimmten einzelne zugängliche Namen im Gantt-Diagramm nicht mit den sichtbaren Beschriftungen überein. Außerdem konnte eine lange Tabelle die Kopfzeile wegschieben. Nach der Korrektur blieben die Kopfzeile und der Farbumschalter erreichbar. Der Hauptbereich hat keinen seitlichen Überlauf. Bei der Kundenhistorie ließ sich die Aufgabe „Schlüssel abholen“ mit Rücksprung zur Nachricht und Abschluss unter „Erledigt“ wiederfinden.

Die automatisierten axe-Prüfungen meldeten nach der Korrektur keine Verstöße. Bei gescrollten Ansichten konnte axe den Kontrast teilweise verdeckter Texte nicht abschließend ermitteln. Die Prüfung am Seitenanfang sowie die Detailansichten für die Checkliste und die Frist waren ohne offene axe-Befunde. Manuelle Screenreader- und Geräteabnahme bleiben separat.

## Prüfstand

- Release-Build und 253 .NET-Tests erfolgreich, elf EF-Modellvergleiche ohne ausstehende Änderungen. Architekturprüfung mit 31 Projekten, 81 Referenzbeziehungen und vier kompilierten Proben bestanden.
- 27 Webtests, Typprüfung von Web und Browserabläufen, Produktionsbuild und acht Designprüfungen erfolgreich.
- Der vollständige Hostlauf mit `--browser --providers --recovery --flutter` bestand 913 Prüfungen. Die Wiederherstellung verglich 114 Tabellen, 54 Mandanten und 27 Objekte. In Chromium bestanden 1/37/1 Fälle vor und nach der Migration sowie mit Testanbieter. Nach einer Anpassung der Statustexte bestanden beide gezielten Browserfälle, Typprüfung, Build, Web- und Designprüfungen erneut.
- 79 Projekttests, 39 Architekturtests, Baseline, Backlog, Workflow und Quellscan bestanden. Die Diagnostik meldete für 14 geänderte TypeScript-Dateien keine Fehler.

## Betrieb und Grenzen

[Rollen und Migration](../operations/LOCAL-BACKEND.md) betreffen Projects und Communication gemeinsam. Bei einem Rückfall die Akte, Aufgaben und Abschlüsse mit der passenden Hostversion wiederherstellen. Der Terminplan verwendet Kalendertage ohne Ressourcenabgleich. Er passt weder die vereinbarten Termine noch den Paketzeitraum automatisch an. Die dokumentierte Fristentscheidung ist intern. Kundenfreigaben für Vertragsnachträge folgen in P03-08. Die Aufgaben verwenden bereits vorhandene Nachrichten. Sie lösen keine externe Zustellung aus. Keine fachliche oder produktive Freigabe.
