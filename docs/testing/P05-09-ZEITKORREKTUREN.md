# P05-09 · Arbeitsende im Vier-Augen-Prinzip korrigieren

[Issue #236](https://github.com/rygos/CraftOS/issues/236) · [Zeitfreigaben](../project/BACKLOG.md#p05-09) · [REQ-M12-L676](../project/feature-backlog/M12.json) · [Anleitung](../user/ZEITKORREKTUREN.md) · [HTTP-Vertrag](../api/ZEITKORREKTUREN-V1.md)

**Teilabnahme für das Ende des letzten Arbeitsabschnitts.** Ein genehmigtes Ende gilt für die eigene Zeitaufzeichnung. Die [Freigabe eines Monats](P05-09-MONATSZEITEN.md) wird getrennt geprüft. Die Übergaben an getrennte Empfänger nach REQ-M12-L679 bleiben offen. Dieser Schritt übergibt keine Zeiten an Lohn, Rechnung oder Projekt-Ist. Er enthält keine produktive Fachfreigabe.

## Zwei Konten in derselben Niederlassung

Der [Chromium-Test](../../tests/e2e/own-corrections.spec.ts) öffnet mit zwei synthetischen Konten über die lokale Anmeldung **Personal & Planung → Eigene Zeiten**. Die prüfende Person hat die [drei zum Entscheiden benötigten Rechte](../api/ZEITKORREKTUREN-V1.md#zugriff) und keinen Zugriff auf das Personalverzeichnis. Das antragstellende Eigentümerkonto kann keinen eigenen Antrag entscheiden.

| Vorgang am Beispiel vom 25.04.2028 in Berlin | Original | Wirksame Arbeit | Version |
| --- | --- | --- | ---: |
| Gespeicherte Arbeit von 08:00 bis 10:00 öffnen | 120 Min. | 120 Min. | 0 |
| Ende 09:30 mit Begründung beantragen | 120 Min. | 120 Min. | 0 |
| Zweite Person genehmigt, Aufzeichnung erneut öffnen | 120 Min. | 90 Min. | 1 |
| Weiteren Antrag auf 09:45 ablehnen, beide Entscheidungen im Verlauf lesen | 120 Min. | 90 Min. | 1 |

Der Browser verwendet die Gerätezeitzone `America/New_York`. Die Prüfung umfasst Tastaturbedienung, Fokus, 390 Pixel Breite und automatisierte axe-Prüfungen. Im zweiten Fall verhindert die nicht vorhandene Berliner Frühlingsstunde das Absenden. In der doppelten Herbststunde am 31.10.2027 bleibt die Wahl von 02:30:00,0000002 mit UTC+02:00 nach der Entscheidung erhalten. Die Arbeit ab 23:55 Uhr am Vorabend dauert damit 2 Stunden, 35 Minuten und zwei Ticks.

## Weitere Abnahmen am migrierten Host

| Prüfung | Beobachtung |
| --- | --- |
| [Zugang und Organisation](../../tests/integration/time_corrections_smoke.py) | Fehlende Einzelrechte, reine Leserechte, andere Gesellschaft oder anderer Mandant erlauben keine Entscheidung. Nach einer während der Wartezeit geänderten Niederlassung ist der Antrag für die bisherige Prüfstelle gesperrt. Bei fehlender Niederlassung, inaktiver oder gelöster Verknüpfung greift keine Vertretung. Nach Wiederherstellung der Zuordnung erscheint der unveränderte Antrag. |
| Antrag und Entscheidung | Vier gleichzeitige identische Anfragen liefern jeweils einmal `201` und dreimal `200`. Zwei unterschiedliche Anträge zur selben Aufzeichnung und zwei gegensätzliche Entscheidungen liefern je einmal `201` und einmal `409`. Eine Wiederholung der ursprünglichen Erfassung bestätigt weiterhin das Original. |
| Wirksame Zeit | Eigene Übersicht und Detail verwenden das genehmigte Ende. Eine neue Aufzeichnung darf genau dort beginnen. Ein Tick Überschneidung scheitert auch bei konkurrierender Verlängerung und Erfassung. Eine zwischenzeitlich kollidierende Buchung verhindert die Genehmigung. Die Ablehnung bleibt möglich. |
| [Ausgeblendete Auftragszeit](../../tests/integration/own_allocations_smoke.py) | Bei Arbeit von 08:00 bis 12:00 und Zuordnung von 11:30 bis 12:00 werden zuerst die Baustellensicht und dann die Projektleserechte entzogen. 11:59:59,9999999 führt zu einer leeren Antwort mit `409`. Original, wirksame Version und Verlauf bleiben unverändert. Nach genehmigter Verlängerung auf 12:10 gelingt bei weiter ausgeblendeter Baustelle die Korrektur auf genau 12:00. Mit wiederhergestellter Sicht stimmen Zuordnungen, Summen und ursprüngliche Bestätigung überein. |
| Neue Zuordnung | Eine neue Zuordnung derselben Aufzeichnung macht einen offenen Antrag auch bei verbleibender Deckung für die Genehmigung ungültig. Die reine Wiederholung einer bestätigten Zuordnung tut das nicht. Bei gleichzeitiger Genehmigung und kollidierender Zuordnung über einen Tick kann nur eine Seite speichern. Projektfreigabe und Projekt-Ist bleiben unverändert. |
| [Betrieb](../operations/LOCAL-BACKEND.md#p05-09--zeitkorrekturen) | Bestandsaufzeichnungen und zwei Zuordnungen vom [Ausgangsstand](https://github.com/rygos/CraftOS/commit/37420023e077177d2ddd2e77602797ade8521c2a) bleiben nach Upgrade lesbar. Zweiter Migrationslauf, erneuter Rollenbootstrap und Bereitschaft sind erfolgreich. Die drei neuen Tabellen erzwingen Zeilenisolation. Außerhalb des Fachkontexts sieht die Laufzeit keine Zeilen. |
| [Wiederanlauf](../operations/RECOVERY.md#p05-09--zeitkorrekturen) | Nach `pg_dump` und `pg_restore` in eine leere Datenbank entsprechen die gelesene Historie mit drei Genehmigungen, die Zuordnungen, Zeitgrenzen und Summen dem gesicherten Stand. Die [reguläre Wiederanlaufprüfung](../../tests/integration/recovery_smoke.py) schließt Anträge, Entscheidungen und Konfliktvermerke ein. |

## Ergänzende lokale Prüfung

Mit denselben Testrollen wurden über den Host 21 weitere Aufzeichnungen mit je einem offenen Antrag angelegt. Die Prüfliste lieferte 20 und dann einen weiteren Antrag, ohne Wiederholung. Die Genehmigung des letzten Antrags verschob das chronologisch letzte Arbeitsende einer unsortiert erfassten Aufzeichnung genau an den Beginn der Pause. Pausenzeit, äußeres Ende und Eingabereihenfolge blieben erhalten. Dieselbe Entscheidungskennung bei einem anderen Antrag ergab `409`. Die 20 offenen Anträge waren anschließend auf einer Seite sichtbar. Diese zusätzliche Stichprobe läuft außerhalb des regulären CI-Tests.

## Ausführung und Grenzen

Lokal bestanden Release-Build und EF-Modellvergleich. Direkt über die gebaute Testassembly liefen [13 gezielte Fälle](../../tests/unit/CraftOS.Host.Tests/TimeCorrectionTests.cs) und alle 744 Host-Unit-Tests erfolgreich. Der lokale Aufruf über `dotnet test --solution` konnte seine Prozesskommunikation nicht öffnen. Web-Build, Typprüfungen für Web und Playwright sowie 131 Webtests einschließlich der [Formularprüfungen](../../apps/web/src/TimeCorrectionPanels.test.tsx) waren erfolgreich.

Die isolierte Prüfung mit PostgreSQL 18.7, Migrator und echtem Host führte `verify_own_times`, `verify_own_allocations`, `verify_corrections` und alle fünf Chromium-Fälle aus `own-times.spec.ts`, `own-allocations.spec.ts` und `own-corrections.spec.ts` aus. Für den separaten lokalen Kaltabruf des OpenAPI-Dokuments war eine längere Wartezeit nötig. Die [reguläre Hostprüfung](../../tests/integration/host_smoke.py) mit Podman, Browser, Providern und Wiederanlauf behält ihre Zeitgrenzen. Die Ergebnisse der vier CI-Jobs und ihr Commitbezug stehen im Pull Request.

Eine manuelle Screenreader-Prüfung und der Einsatz mit echten Personaldaten waren nicht Teil dieser Abnahme.

## Eigene Rücknahme nach Niederlassungswechsel

[Issue #255](https://github.com/rygos/CraftOS/issues/255) ergänzt den Abschluss einzelner offener Anträge. Der [Hosttest](../../tests/integration/time_corrections_smoke.py) verschiebt die antragstellende Person von Hamburg nach Kiel. Die alte und die neue Prüfstelle können den ursprünglichen Antrag nicht entscheiden. Die eigene Rücknahme lässt 90 bereits genehmigte Minuten in Version 1 bestehen. Erst die Genehmigung eines neuen Antrags in Kiel führt zu 75 Minuten in Version 2. Der ältere Verlauf bleibt unverändert.

- Vier gleichzeitige identische Rücknahmen ergeben einmal `201` und dreimal `200`. Bei konkurrierender Entscheidung und Rücknahme setzt sich in beiden Reihenfolgen der erste Abschluss unter der Personensperre durch. Die zweite Anfrage erhält `409`. Die Prüfung der 20 plus einer offenen Korrektur enthält keine zurückgenommenen Anträge.
- Fehlende Einzelrechte, Rechteentzug bei Wiederholung, fremde Gesellschaft, anderer Mandant, inaktive oder gewechselte Person und ein fremdes Konto erlauben keine Rücknahme. Die Personalverwaltung lehnt eine zweite aktive Verknüpfung ab.
- [Chromium](../../tests/e2e/own-corrections.spec.ts) öffnet am 12.11.2027 die Arbeit von 08:00 bis 10:00 Uhr Berlin. Nach Rücknahme und erneutem Öffnen stehen **Zurückgenommen** und 120 Minuten im Verlauf. Nur der neue Antrag auf 09:30 Uhr erreicht die Prüfstelle in Kiel. Nach Genehmigung bleiben die Rücknahme und 90 wirksame Minuten sichtbar.
- Das lokale Upgrade vom [Bestand mit vier Migrationen](https://github.com/rygos/CraftOS/commit/38f1d2917c2e4cbdb08331cb3d002d9877b25a59) erhielt die erste Genehmigung und den offenen Folgeantrag. Nach zweitem Migrationslauf, Rollenbootstrap, Rücknahme und erneuter Genehmigung wurden drei Anträge, zwei Entscheidungen und eine Rücknahme mit PostgreSQL 18.7 gesichert und in einer leeren Datenbank wiederhergestellt. Verlauf, leere Prüfliste und Wiederholungsbestätigung stimmten überein. Die [Wiederanlaufprüfung](../../tests/integration/recovery_smoke.py) vergleicht auch die neue Tabelle.

Der separate Nachweis gilt für das Arbeitsende. Die Monatsfreigabe und die Übergabe an Empfänger sind eigenständige Schritte.
