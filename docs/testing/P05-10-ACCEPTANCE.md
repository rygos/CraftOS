# P05-10 · Bereitschaft und Notdienst

[Abnahme #237](https://github.com/rygos/CraftOS/issues/237) · [Backlog](../project/BACKLOG.md#p05-10) · [REQ-M10-L601](../requirements/MASTER-PROMPT.md#L601) · [Prüfkriterien M10](../project/feature-backlog/M10.json)

**TECHNICALLY_COMPLETE** am 22.12.2026. [#233](https://github.com/rygos/CraftOS/pull/233) ergänzte den Nachweis für zwei Teams. Der [Kontrolllauf auf `37420023`](https://github.com/rygos/CraftOS/actions/runs/51091728298) bestätigte den integrierten Stand. Die Tests verwendeten ausschließlich synthetische Daten. Die Zeitangaben gelten für Berlin. Dienstfenster schließen den Beginn ein und das Ende aus.

## Ergebnisse am Host und im Browser

| Prüfung | Beobachtung |
| --- | --- |
| Diensttypen und Buchung | [Bereitschaft und Notdienst](P05-10-DIENSTE.md) zählten getrennt. Eine Vorschau reservierte nichts. Ein unbekannter Typ ergab HTTP 400. Dieselbe Anfrage lieferte dieselbe Buchung, ein Typwechsel unter demselben Schlüssel HTTP 409. [Bisherige Buchungen ohne Diensttyp](../../tests/unit/CraftOS.Host.Tests/DutyTests.cs) blieben reguläre Arbeit. |
| Übergabe am Wochenende | Am Samstag, 19.04.2031, übergab Montage Nord (04–06 Uhr) die Bereitschaft an Montage Süd (06–08 Uhr). Die [Einzelabfragen](P05-10-TEAMWECHSEL.md) bestätigten zwei getrennte Teams mit je zwei belegten Mitgliedern. Im gemeinsamen Fenster gab es weder `standby`-Lücken noch einen Eintrag in `uncertain`. Der Notdienst blieb durchgehend offen. |
| Unbesetztes Fenster | Ein Einzeltermin des zweiten Teammitglieds nach der Vorschau verhinderte die Ablösung mit HTTP 409. Obwohl die Teamleitung frei war, wies die Auslastung von 06 bis 08 Uhr niemanden als zuständig aus. Die Bereitschaftslücke umfasste beide Stunden, `uncertain` blieb leer. Nach Absage des Einzeltermins gelang die Buchung. |
| Ungeklärte Besetzung | Eine spätere Abwesenheit des zweiten Mitglieds von Montage Süd (06:30–07:30 Uhr) ließ beide Buchungen bestehen. Nur beim zweiten Dienst erschien `availabilityReview`. Die Lückenliste blieb leer, `uncertain` enthielt nur `standby`. Nach Widerruf entsprach die Auslastung wieder dem bestätigten Stand. |
| Sicht und Datenschutz | Ohne Anmeldung antwortete der Host mit HTTP 401, ohne Berechtigung oder bei unzulässiger Gesellschaft mit HTTP 403. Die Standortdisposition sah weder die fremde Ablösung noch eine Aussage zur gesamten Abdeckung. Bei [privaten Terminen](../../tests/e2e/private-capacity.spec.ts) blieben Titel und Kennung verborgen, bei [HR-Meldungen](../../tests/integration/absence_smoke.py) Art und Historie. |
| Bedienung im Browser | Unter **Personal & Planung → Ressourcen** zeigte [Chromium](../../tests/e2e/resources.spec.ts) beide Teams und „Lückenlos“, danach von 08 bis 10 Uhr „Unbesetzt“ ohne Einsatz. Bei der Ablösung durch eine Einzelperson entstand nach dem Verschieben eine Lücke von 06 bis 07 Uhr, nach der Absage von 06 bis 08 Uhr. Eine [nachträgliche Sperre](../../tests/e2e/absences.spec.ts) zeigte „Besetzung ungeklärt“ statt „Lückenlos“. |

## Zugriff und Bedienung

Für die [Ressourcen-API](../api/RESSOURCEN-V1.md#bereitschaft-und-notdienst) prüft der Server [Mandant und Gesellschaft](../../src/Modules/Scheduling/Infrastructure/AppointmentCalendar.cs). Die Ansicht erfordert `scheduling.dispatch.read` und `scheduling.resources.read`, eine Buchung zusätzlich `scheduling.dispatch.edit` und `scheduling.resources.book`. Die [Reservierung](../../src/Modules/Scheduling/Contracts/Resources.cs) nennt die verantwortliche Person und gegebenenfalls das Team. Sie enthält keine Felder für Telefonnummer oder E-Mail.

Nur mit `scheduling.dispatch.central` und Sicht auf alle betroffenen Buchungen liefert die [Auslastung](../../src/Modules/Scheduling/Infrastructure/Capacity.cs) eine gesellschaftsweite Aussage. Sonst fehlt `dutyGaps` oder ist `null`. Auch im leeren Fenster bleibt die [Anzeige](../../apps/web/src/DutyCoverage.test.tsx) dann „Abdeckung unbekannt“. Bei vollständiger Sicht können für denselben Diensttyp eine echte Lücke und eine ungeklärte Besetzung nebeneinander bestehen.

Die [Bedienungsanleitung](../user/RESSOURCEN.md#bereitschaft-und-notdienst) erläutert Dienstwahl, Übergabe und Prüfung nach einer Änderung. Die Planung löst keine Nachricht aus. Ticketzuweisung, Reaktionsfristen und Eskalationen gehören zu [P11-11](../project/BACKLOG.md#p11-11).

## Integration und Nachweise

Für jeden PR beziehen sich der unabhängige Review und die vier erfolgreichen Jobs `source`, `backend`, `web` und `flutter` auf denselben Commit. Bei #189, #198 und #233 stimmte jeweils der gesamte Dateibaum mit der Integration überein. Abgebrochene Läufe zählen nicht als Abnahmenachweis.

| Beitrag | Geprüfter PR-Commit | Review und PR-Lauf | Integration in `main` |
| --- | --- | --- | --- |
| [#189](https://github.com/rygos/CraftOS/pull/189) · Dienstplanung | [`738f5ac0`](https://github.com/rygos/CraftOS/commit/738f5ac07283ad97f138d1d7c04959bbef97a9e9) | [Review](https://github.com/rygos/CraftOS/pull/189#pullrequestreview-6452182362) · [CI 50955404592](https://github.com/rygos/CraftOS/actions/runs/50955404592) | [`070afb9c`](https://github.com/rygos/CraftOS/commit/070afb9cb4c33333199880d6d353670540d61072) |
| [#198](https://github.com/rygos/CraftOS/pull/198) · Private Sperren | [`c4006df4`](https://github.com/rygos/CraftOS/commit/c4006df45ac4dcc72370472f284161dcc7d3ec10) | [Review](https://github.com/rygos/CraftOS/pull/198#pullrequestreview-6453504819) · [CI 50975694731](https://github.com/rygos/CraftOS/actions/runs/50975694731) | [`c7748c5f`](https://github.com/rygos/CraftOS/commit/c7748c5ff8e83d78b39b4bf9fcd9df07aeac0691) |
| [#224](https://github.com/rygos/CraftOS/pull/224) · HR-Abwesenheiten | [`e5fa7865`](https://github.com/rygos/CraftOS/commit/e5fa7865ab461c8d6cf07a1b7d2cdd80fb13b3db) | [Review](https://github.com/rygos/CraftOS/pull/224#pullrequestreview-6459990617) · [CI 51057700074](https://github.com/rygos/CraftOS/actions/runs/51057700074) | [`64a4fb7a`](https://github.com/rygos/CraftOS/commit/64a4fb7af34f7e2b744e59d2a76b4dfbd6b19ae4) |
| [#233](https://github.com/rygos/CraftOS/pull/233) · Zweites Team | [`a199f043`](https://github.com/rygos/CraftOS/commit/a199f0434cebfda675b64816d9dc4558be6231e1) | [Review](https://github.com/rygos/CraftOS/pull/233#pullrequestreview-6462191248) · [CI 51083641168](https://github.com/rygos/CraftOS/actions/runs/51083641168) | [`569129c0`](https://github.com/rygos/CraftOS/commit/569129c0d8619860891af5e7c648aecae54af450) |

- **#189** · Der [Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/50959445415) wurde abgebrochen. Auf [`05168980`](https://github.com/rygos/CraftOS/commit/05168980c9129665fec2e6dd6a78226af1248f60) blieben alle 17 Dateien unverändert. Der [Folgelauf](https://github.com/rygos/CraftOS/actions/runs/50961957696) bestand alle vier Jobs.
- **#198** · Der [Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/50980191903) bestand alle vier Jobs direkt auf `c7748c5f`.
- **#224** · Alle 54 geänderten Dateien stimmen mit der Integration überein. Die sechs weiteren Unterschiede zum PR stammen aus [#223](https://github.com/rygos/CraftOS/pull/223). Der [Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/51062533094) wurde abgebrochen. [`fc17380c`](https://github.com/rygos/CraftOS/commit/fc17380c66d6253fbee772aa85e89f79a85c67f6) änderte nur drei Dateien zur Zeitprüfung. Der [Folgelauf](https://github.com/rygos/CraftOS/actions/runs/51065715771) bestand alle vier Jobs.
- **#233** · Der [Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/51090485582) wurde während der Hostprüfung abgebrochen. [#234](https://github.com/rygos/CraftOS/pull/234) änderte 48 andere Dateien. Alle drei Dateien aus #233 sowie die Dienstplanung in Scheduling und Web blieben unverändert. Auf [`37420023`](https://github.com/rygos/CraftOS/commit/37420023e077177d2ddd2e77602797ade8521c2a) bestand der [gemeinsame Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/51091728298) alle vier Jobs.

Der [Backend-Job](https://github.com/rygos/CraftOS/actions/runs/51091728298/job/157763800859) führte `python3 tests/integration/host_smoke.py --browser --providers --recovery` aus. Der [Hosttest](../../tests/integration/host_smoke.py) prüfte nach der Migration die [Dienstplanung](../../tests/integration/resources_smoke.py) und die Abwesenheiten mit PostgreSQL. Der [Wiederherstellungstest](../../tests/integration/recovery_smoke.py) schloss belegte Termin- und Reservierungstabellen ein.

Die technische Abnahme nach [§ 13](../requirements/MASTER-PROMPT.md#L2309) gilt nur für P05-10. P05 bleibt in Arbeit. Fachprüfung, manuelle Screenreader- und Geräteprüfungen sowie Produktivfreigabe bleiben separate [Freigabeschritte](../project/RELEASE-CRITERIA.md).
