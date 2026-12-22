# P05-05 · Qualifikationsbasierte Disposition

[Issue #158](https://github.com/rygos/CraftOS/issues/158) · [Backlog](../project/BACKLOG.md#p05-05) · [REQ-M10-L598](../requirements/MASTER-PROMPT.md#L598) · [Prüfkriterien M10](../project/feature-backlog/M10.json)

**TECHNICALLY_COMPLETE** am 22.12.2026. Der integrierte Stand [`d9dad6a5`](https://github.com/rygos/CraftOS/commit/d9dad6a508dace341f9f30b558771827cf92d360) hat denselben Dateibaum wie der geprüfte Head von #218. Die Prüfung stützt sich auf die [Mitarbeiterstammdaten](P05-01-ACCEPTANCE.md), den [Kalender](P05-02-ACCEPTANCE.md) und die [Ressourcenplanung](P05-04-ACCEPTANCE.md). Die [Plantafel](P05-03-ACCEPTANCE.md) zeigt nach Auswahl der verantwortlichen Person und der Pflichtart die passenden Zeitfenster.

## Prüfergebnisse für REQ-M10-L598

| Prüfung | Beobachtung |
| --- | --- |
| Qualifikation erfassen und gültig zuteilen | HR legte in Chromium eine Art an und ordnete sie einer Person zu. Für diese verantwortliche Person bot die Plantafel am 26.10.2031 das Fenster ab 23 Uhr an. Die Auswahl per Eingabetaste und die bestätigte Buchung bis Mitternacht gelangen. |
| Fehlende oder abgelaufene Deckung ablehnen | Für die andere Person ohne Zuordnung erschien „Pflichtqualifikation nicht durchgehend erfüllt“ ohne buchbares Fenster. Die API meldete auch bei abgelaufener, künftiger, falscher oder zu kurzer Gültigkeit `qualification` und wies die Buchung mit HTTP 409 ohne Belegung ab. |
| Gesamte Einsatzdauer prüfen | Angrenzende oder überlappende Zeiträume derselben Art deckten den Einsatz bis zum exklusiven Ende. Eine Mikrosekunde Lücke genügte für die Ablehnung. Am 30.03. und 26.10.2031 reichte der inklusive Berliner Endtag bis zur nächsten lokalen Mitternacht. Ab 23 Uhr passten 60, aber keine 61 Minuten. |
| Buchung ändern und erneut prüfen | Nach Verkürzung oder Widerruf erhielten nur betroffene künftige Buchungen einen Prüfhinweis. Eine unzulässige Verschiebung scheiterte ohne Teiländerung. Nach erneuter Deckung verschwand der Hinweis beim Aktualisieren und die Verschiebung gelang. Historie und Absagemöglichkeit blieben erhalten. |
| Fachrollen und Sicht trennen | Die HR-Prüfungen trennten Leserecht, Zuordnungspflege und Katalogverwaltung. Der Katalog war je Mandant gemeinsam, die Zuordnung an Person und Gesellschaft gebunden. Die Disposition erhielt nur aktive Arten mit ID und Name, die Prüfung und den neutralen Hinweis. |

## Ausgeführte Prüfungen

Jeder angegebene PR wurde integriert. Die Review-Notizen und die erfolgreichen Jobs `source`, `backend`, `web` und `flutter` beziehen sich jeweils auf den verlinkten PR-Commit. Die letzte Spalte nennt die Zahlen der gesamten xUnit-Suite und der Chromium-Fälle nach der Migration im jeweiligen Backend-Protokoll.

| Beitrag | PR-Commit | Belege | xUnit / Chromium |
| --- | --- | --- | --- |
| [#180](https://github.com/rygos/CraftOS/pull/180) · Tätigkeitsfeld | [`e85888b2`](https://github.com/rygos/CraftOS/commit/e85888b21b12fdd62a9185120d910b073bb356bb) | [Review](https://github.com/rygos/CraftOS/pull/180#pullrequestreview-6450790780) · [CI 50929356387](https://github.com/rygos/CraftOS/actions/runs/50929356387) | [645 / 65](https://github.com/rygos/CraftOS/actions/runs/50929356387/job/157217652162) |
| [#182](https://github.com/rygos/CraftOS/pull/182) · Zeitpunkt | [`bcee4d5a`](https://github.com/rygos/CraftOS/commit/bcee4d5ad96ca21fe52d721502cbfb48d5092b19) | [Review](https://github.com/rygos/CraftOS/pull/182#pullrequestreview-6451118233) · [CI 50934495691](https://github.com/rygos/CraftOS/actions/runs/50934495691) | [651 / 65](https://github.com/rygos/CraftOS/actions/runs/50934495691/job/157235093644) |
| [#205](https://github.com/rygos/CraftOS/pull/205) · Gesamtfenster und Reservierung | [`e5ce0985`](https://github.com/rygos/CraftOS/commit/e5ce09858abbe3560855ec52de839ad9eed03aa5) | [Review](https://github.com/rygos/CraftOS/pull/205#pullrequestreview-6454812332) · [CI 50994004321](https://github.com/rygos/CraftOS/actions/runs/50994004321) | [673 / 69](https://github.com/rygos/CraftOS/actions/runs/50994004321/job/157431273179) |
| [#218](https://github.com/rygos/CraftOS/pull/218) · HR-Pflege und Plantafel | [`212db311`](https://github.com/rygos/CraftOS/commit/212db3114fd2d45e8b95f1cb3b74806297ba6f3b) | [Review](https://github.com/rygos/CraftOS/pull/218#pullrequestreview-6457852117) · [CI 51031893905](https://github.com/rygos/CraftOS/actions/runs/51031893905) | [695 / 71](https://github.com/rygos/CraftOS/actions/runs/51031893905/job/157558124011) |

- #180 prüfte die [Eingabegrenzen der Tätigkeit](../../tests/unit/CraftOS.Host.Tests/RequiredJobValidationTests.cs). #182 ergänzte die [Zeitpunktprüfung](../../tests/unit/CraftOS.Host.Tests/QualificationValidityTests.cs). Erst #205 belegte die lückenlose Deckung bei Vorschlag, Reservierung, Verlängerung und Wechsel der Verantwortung im [migrierten Host](../../tests/integration/qualification_smoke.py) sowie die [Verschiebung im Browser](../../tests/e2e/qualification.spec.ts).
- #218 belegte [Rollen, Gesellschaftsgrenzen, konkurrierende Korrekturen und Widerruf](../../tests/integration/qualification_directory_smoke.py). Der [Browserfall](../../tests/e2e/qualification-directory.spec.ts) verwendete getrennte Fachrollen, Tastatur und schmale Ansichten. Beide Qualifikationsfälle liefen auf diesem Stand erneut erfolgreich.
- Der [PR-Bericht #218](https://github.com/rygos/CraftOS/pull/218) dokumentiert zusätzlich die wiederholte Migration, den Übergang mit Altbuchungen und die Wiederherstellung mit Datenbankrechten. Der wiederhergestellte Host zeigte Historie und Prüfhinweis. [Separate Kontrolle auf main](https://github.com/rygos/CraftOS/actions/runs/51036732789).

## Bedienung und Grenzen

[Personalverwaltung](../user/MITARBEITENDE.md#qualifikationen-pflegen) · [Fachrechte](../user/RECHTE.md#qualifikationen) · [Plantafel](../user/PLANTAFEL.md#pflichtqualifikation) · [HR-API](../api/MITARBEITENDE-V1.md#qualifikationen) · [Dispositions-API](../api/RESSOURCEN-V1.md#pflichtqualifikation) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-05) · [Einzelbefunde](P05-05-QUALIFIKATION.md)

Die Pflicht gilt für die verantwortliche Person während des ganzen Einsatzes. Für weitere Teammitglieder gilt die Kapazitätsprüfung. Vorhandene Buchungen ohne Pflicht bleiben unverändert. Die vier zusätzlichen Fachrechte wurden keiner Standardrolle automatisch zugewiesen. Dokumente, Schulungen und gesonderte Nachweisrechte gehören zu [P12-04](../project/BACKLOG.md#p12-04).

Alle Funktionsprüfungen verwendeten synthetische Daten. Die technische Abnahme gemäß [§ 13](../requirements/MASTER-PROMPT.md#L2309) erteilt weder eine fachliche noch eine produktive Freigabe. Manuelle Screenreader- und Geräteprüfungen bleiben separate [Freigabekriterien](../project/RELEASE-CRITERIA.md). P05 bleibt in Arbeit.
