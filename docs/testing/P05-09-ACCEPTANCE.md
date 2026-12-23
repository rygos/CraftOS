# P05-09 · Technische Teilabnahme von Zeitkorrektur und Monatsübergabe

**TECHNICALLY_COMPLETE für REQ-M12-L676 und REQ-M12-L679** am 23.12.2026
nach [M12](../project/feature-backlog/M12.json#L54). Der geprüfte
Korrekturfall betrifft das Ende des letzten Arbeitsabschnitts. Die
Monatsübergabe betrifft ausschließlich die beiden getrennten, dauerhaften
internen Eingänge. P05-09, P12-10 und P15-04 bleiben fachlich offen.

| Prüffall | Ausgeführter Nachweis mit synthetischen Daten |
| --- | --- |
| Arbeitsende mit Freigabehistorie korrigieren | REQ-M12-L676 · Original 08:00–10:00 Uhr Berlin, beantragtes Ende 09:30 mit Begründung. Bis zur Entscheidung blieben 120 Minuten wirksam. Erst die Genehmigung durch eine zweite Person ergab 90 Minuten in Version 1. Nach Ablehnung von 09:45 blieben 90 Minuten und Version 1 wirksam. Original und beide Entscheidungen waren nach erneutem Öffnen nachvollziehbar. |
| Bestätigten Monatsstand getrennt übergeben | REQ-M12-L679 · Tatsächlicher, bestätigter Berliner Monatsstand in zwei getrennten PostgreSQL-Eingängen: 120 Minuten Arbeit und ein Fahrt-Tick im Lohneingang, 75 Minuten zugeordnete Projektzeiten für zwei Projekte, davon 45 abrechenbar, im Projekteingang; zwei getrennte Belege. Ein Nachfolger ersetzt den aktiven Stand, auch wenn dieser leer ist; erneute Zustellung erhöht keine Summe. Keine Lohnabrechnung oder bestätigte Projekt-Istbuchung. |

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

Die [Monatsfreigabe](P05-09-MONATSZEITEN.md) ist gesondert geprüft.
Die [Übergabeprüfung](P05-09-MONATSUEBERGABE.md) und der
[Vertrag](../api/MONATSUEBERGABE-V1.md) belegen den Stichtag, separate
Minimierungsfelder, Prüfsummen, 100-ns-Ticks, Zeitkorrekturen und die
Versionsfolge. Der Rundungsvergleich ergibt für drei Sekunden insgesamt
30.000.000 Ticks und 0,000833 Stunden bei einmaliger Rundung auf sechs
Dezimalstellen (statt 0,000834 durch Rundung je Einzelposition).
Nicht freigegebene Stände werden nicht übernommen. Die tatsächlichen
PostgreSQL-Prüfungen belegen erzwungene Zeilenisolation, getrennte
Empfängerrechte, fehlendes Laufzeit-Leserecht auf `period_source`, parallele
Empfänge mit genau einem Beleg je Ziel und aktiven leeren Nachfolgestand.
Die HTTP-Prüfung vergleicht die tatsächlich gespeicherten Werte, nicht
bloß einen Testadapter. Beim Abbruch nach den Empfangs-Commits blieben
nach beiden Wiederherstellungen die vier früheren Belege und die beiden
bereits erzeugten Belegnummern erhalten; erneute Zustellung bestätigte
einmalig eine Stunde und zwei unabhängige Quittungen. Ein Rollen-,
Sitzungs- oder Niederlassungswechsel vor der erneuten Zugriffsprüfung
sperrt den betroffenen Empfang. Bei fehlendem Vorgänger nach einem
Niederlassungswechsel bleibt der Eingang gesperrt; keine automatische
Übertragung der Zuständigkeit.

| Änderung | Alle vier PR-Jobs am exakten Head | Integration |
| --- | --- | --- |
| [#307](https://github.com/rygos/CraftOS/pull/307), [#299](https://github.com/rygos/CraftOS/issues/299) | [03d714f380282f98852296ed5557555bfb91a8a9](https://github.com/rygos/CraftOS/actions/runs/51320165636) erfolgreich | [Kontrolllauf auf 02e1237e5c16081e4762906a52f734c424df355a](https://github.com/rygos/CraftOS/actions/runs/51332351175) erfolgreich; [Backend](https://github.com/rygos/CraftOS/actions/runs/51332351175/job/158582828537) mit tatsächlichen HTTP-, PostgreSQL-, Browser- und Wiederherstellungsprüfungen |

L679 ist für die beiden tatsächlich gespeicherten, internen
Empfängerstände technisch nachgewiesen. Die Lohnstunden und
Projektzeitzuordnungen sind die jeweilige freigegebene Empfangsbasis,
keine bestätigten Projekt-Istbuchungen oder berechneten Entgelte.
Bisherige Projektwerte bleiben unverändert. Die fachliche Regel für die [berechtigte Zuständigkeitsübertragung nach
einem Niederlassungswechsel](https://github.com/rygos/CraftOS/issues/348)
ist freigegeben; Umsetzung und Abnahme bleiben offen. Nachgelagerte
Fachanwendung, Fach- und Produktivfreigabe sowie die Gesamtpakete
P05-09, P12-10 und P15-04 bleiben offen.
