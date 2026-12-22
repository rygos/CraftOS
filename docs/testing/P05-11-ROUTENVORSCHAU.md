# P05-11 · Manuelle Routenvorschau

[#209](https://github.com/rygos/CraftOS/issues/209) · [REQ-M10-L599](../project/feature-backlog/M10.json#L54-L62) · [Bedienung](../user/PLANTAFEL.md#routenfolge-prüfen) · [Vertrag](../api/PLANTAFEL-V1.md#manuelle-routenvorschau)

## Synthetischer Planungstag

Alle drei Stopps dauern am 17. April 2031 jeweils 15 Minuten. Stopp A muss in Berlin zwischen 08:00 und 08:30 Uhr liegen, B und C zwischen 08:30 und 09:45 Uhr. Jede Zeile gibt die Fahrzeit vom Ausgangsstopp zum Ziel in Minuten an.

| Von / nach | A | B | C |
| --- | ---: | ---: | ---: |
| A | – | 30 | 5 |
| B | 25 | – | 20 |
| C | 25 | 10 | – |

| Änderung | Erwartung |
| --- | --- |
| Keine | A 08:00–08:15, C 08:30–08:45, B 08:55–09:10. 15 Minuten Fahrt und 10 Minuten Warten vor C. |
| B endet spätestens um 09:00 Uhr | A 08:00–08:15, B 08:45–09:00, C 09:20–09:35. 50 Minuten Fahrt ohne Wartezeit. |
| A → C unerreichbar | A → B → C ist weiterhin möglich. |
| Alle Verbindungen ab A unerreichbar | Keine vollständige Folge. Keine Teilstrecke oder Gesamtdauer anzeigen. |
| Ein Wert fehlt, ist negativ oder ein Paar ist doppelt | Eingabe abweisen. Nach Bearbeitung den alten Vorschlag ausblenden. |

## Abnahme

- [RouteSequence](../../tests/unit/CraftOS.Host.Tests/RouteSequenceTests.cs) und [Vorschau](../../tests/unit/CraftOS.Host.Tests/RoutePreviewTests.cs) prüfen Reihenfolge, Grenzen, Gleichstände und Zeitumstellungen. Am 30. März 2031 liegen zwischen 01:45 und 03:15 Uhr in Berlin 30 reale Minuten.
- Der [Hosttest](../../tests/integration/route_preview_smoke.py) prüft die Beispiele in migriertem PostgreSQL mit reinem Dispositionsleserecht, fehlender Berechtigung und zweiter Gesellschaft. Terminstand und Anzahl der Termin-, Belegungs- und Ressourcenfassungen bleiben unverändert.
- [Webtests](../../apps/web/src/routePreview.test.ts) unterscheiden leere, ausdrücklich mit null Minuten belegte und unerreichbare Verbindungen. Der [Chromium-Test](../../tests/e2e/route-preview.spec.ts) prüft Tastatur, Mobilansicht, ungültige Eingaben und die unverbindliche Anzeige im regulären [Hostlauf](../../tests/integration/host_smoke.py) mit `--browser`.

P05-11 bleibt offen. Die Fahrzeiten stammen ausschließlich aus manueller Eingabe. Adressauflösung, tatsächliche Fahrzeitermittlung und die Abnahme bei Ausfall eines freigegebenen Dienstes stehen aus.
