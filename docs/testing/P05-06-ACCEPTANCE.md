# P05-06 · Teilabnahme der persönlichen Tagesauswertung

**TECHNICALLY_COMPLETE für REQ-M12-L670, L671, L677 und L678** am 23.12.2026 nach
[M12](../project/feature-backlog/M12.json#L24). P05-06 bleibt offen.
Die [Trennung von Arbeits- und Auftragszeit](P05-07-ACCEPTANCE.md) ist separat belegt.

| Prüffall | Ausgeführter Nachweis mit synthetischen Daten |
| --- | --- |
| Fahrt und Pause getrennt ausweisen | REQ-M12-L670 · Am 18.01.2027 blieben 90 Minuten Arbeit, 30 Fahrt, 15 Pause und 45 Lücken in beiden Profilvarianten gleich. Die Lücken erhöhten das Ist nicht. |
| Überstunden mit gültigem Modell berechnen | REQ-M12-L671 · Bei 110 Minuten Soll ergaben Arbeit und Fahrt 120 Minuten Ist, +10 Differenz und 10 Überstundenminuten. Erst die ausdrückliche Zuordnung der neuen Profilrevision mit Arbeit und Pause ergab 105 Minuten Ist, −5 Differenz und 0 Überstundenminuten. Nach Widerruf erschien das fehlende Modell ohne erfundenen Saldo. |

Der [Chromium-Fall](../../tests/e2e/work-models.spec.ts) prüft beide Konten, Modellversionen
und Widerruf. Der [PostgreSQL-Hostfall](../../tests/integration/work_models_smoke.py)
prüft Einzelrechte, fremde Gesellschaft und Mandant, gleichzeitige Zuordnungen und den
unveränderten bestätigten Monatsstand. Die [Prüfnotizen](P05-06-WOCHENMODELL.md) enthalten
Zeitumstellungen, Upgrade und Wiederherstellung. Der [Vertrag](../api/WOCHENMODELLE-V1.md)
beschreibt Akteur, Revisionen und Auswertungszeitpunkt. Maßgeblich ist der wirksame Stand
beim Abruf für den Berliner Kalendertag mit zwei lokalen Mitternachtsgrenzen. Die Berechnung
verwendet 100-ns-Ticks ohne Rundung. [Bedienung](../user/WOCHENMODELLE.md).

[PR #262](https://github.com/rygos/CraftOS/pull/262) bestand am Head
`3155cec6e08e9c2d69acb29c3f08568cde5cc075` [alle vier Jobs](https://github.com/rygos/CraftOS/actions/runs/51195754007).
Der [Kontrolllauf](https://github.com/rygos/CraftOS/actions/runs/51202141938) auf
`cae1ea00fe8df0acc7583fd4bb9faf359db3ce77` bestand ebenfalls alle vier Jobs.

## Plausibilitätsprüfung und revisionsgebundene Warnungsbearbeitung

Die folgenden Nachweise betreffen die in [M12 L677–678](../project/feature-backlog/M12.json#L64-L71)
definierte technische Prüfung, nicht die fachliche Festlegung betrieblicher Grenzwerte.

| Prüffall | Ausgeführter Nachweis mit synthetischen Daten |
| --- | --- |
| Arbeits- und Ruhezeit | Am 06.01.2025 ergeben 120 Minuten Arbeit bei 110 Minuten Höchstzeit und acht Stunden Ruhe bei zehn Stunden Vorgabe zwei offene Warnungen. Ende vor Beginn wird mit HTTP 400 abgewiesen; der regelkonforme Kontrolltag am 08.01.2025 zeigt keine Warnung. |
| Wirksame Grundlage | Eine neue Modellzuordnung oder genehmigte Korrektur um einen Tick erzeugt eine neue offene Warnungsreferenz. Bei gleicher Ruhezeit, aber neuer Vorgängerschichtversion, öffnet sich nur die Ruhezeitwarnung erneut. Beide Tagesansichten derselben Nachtschicht haben dieselbe Grundlage; fehlende oder mehrdeutige Regeln bleiben ungeprüft. |
| Berechtigung und Protokollierung | Nur eine zweite aktive und gezielt berechtigte Person derselben Gesellschaft und Niederlassung bestätigt die Kenntnisnahme. Eigentümerstellung allein, Selbstbestätigung, fremder Mandant beziehungsweise Gesellschaft oder Niederlassung, Rechteentzug und Kontosperre gewähren keinen Zugriff. Vier gleichzeitige Versuche ergeben einmal HTTP 201 und dreimal HTTP 200; alte Grundlage ergibt HTTP 409. Originale, Korrekturen und bestätigte Monatszeiten bleiben unverändert. |
| Wiederherstellung und Bedienung | Echte PostgreSQL-Migrationen, Upgrade und Restore bewahren die Bestätigungen; eine identische Wiederholung liefert HTTP 200 und dieselbe Referenz. Chromium prüft zwei getrennte Browserprofile mit den Zeitzonen Tokio und New York. Warnwerk prüft Kenntnisnahme, neue Modellrevision und Rücksetzung im Testlabor. |

Der [Hostfall](../../tests/integration/work_warnings_smoke.py), die
[PostgreSQL-Prüfung](../../tests/integration/CraftOS.PostgreSql.Tests/WorkWarningChecks.cs)
und die [Prüfnotizen zu Wochenmodellen](P05-06-WOCHENMODELL.md#kenntnisnahme-einer-warnung)
dokumentieren die ausgeführten Positiv-, Negativ- und Wiederanlauffälle. Der
[API-Vertrag](../api/WOCHENMODELLE-V1.md#warnungen-prüfen) und die
[Bedienung](../user/WOCHENMODELLE.md#arbeitszeitwarnungen-prüfen) erläutern die getrennten Rechte,
den Warnungsstand und die Kenntnisnahme ohne Zeitänderung.

| Integrierter Nachweis | Vier erfolgreiche CI-Jobs am exakten PR-Head |
| --- | --- |
| [#291](https://github.com/rygos/CraftOS/pull/291) · Grundlage, wirksame Revisionen | [29011d095026ff6d94328bf507f7ea45f4280b22](https://github.com/rygos/CraftOS/actions/runs/51259777316) |
| [#302](https://github.com/rygos/CraftOS/pull/302) · persistierte Kenntnisnahme (832 .NET-, drei PostgreSQL- und 83 Chromium-Fälle, Restore/PITR) | [4754a039f605fb4bc910dabcb14d2d67648c7f5c](https://github.com/rygos/CraftOS/actions/runs/51271000660) |
| [#305](https://github.com/rygos/CraftOS/pull/305) · Warnwerk, frische Podman-Starts und Reset | [24feb2310b05948ec01defed76a876fe13688039](https://github.com/rygos/CraftOS/actions/runs/51280097611) |

Der zusätzliche [Docker-Laborlauf](https://github.com/rygos/CraftOS/actions/runs/51280278325/job/158405988661)
prüfte den exakten Produktstand von #305 mit zwei frischen Starts und erfolgreicher Bereinigung.
[Warnwerk im Testlabor](../operations/TESTLABOR.md#warnwerk--arbeitszeitwarnungen)
ist eine ergänzende Nutzerprobe, keine rechtliche Fachabnahme.

Der auf Wochenmodelle und Laufzeitwarnungen begrenzte Umfang von [#245](https://github.com/rygos/CraftOS/issues/245)
ist technisch belegt. P05-06 bleibt offen für mobile und stationäre Stempelung einschließlich NFC
(L673/674) und optionale punktuelle Standortnachweise (L675/681) in
[#297](https://github.com/rygos/CraftOS/issues/297). Keine gesetzliche Regelannahme, Zeitkontobuchung,
Fach-, Hardware- oder Produktivfreigabe.
