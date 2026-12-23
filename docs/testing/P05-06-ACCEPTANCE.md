# P05-06 · Teilabnahme der persönlichen Tagesauswertung

**TECHNICALLY_COMPLETE für REQ-M12-L670 und REQ-M12-L671** am 23.12.2026 nach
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

Die Anrechnung beeinflusst auch die Höchstzeitprüfung. Warnungsbearbeitung und deren
Protokollierung (L677/678), mobile und stationäre Erfassung, NFC und optionale
Standortnachweise bleiben offen. Keine gesetzliche Regelannahme, Zeitkontobuchung,
Fach- oder Produktivfreigabe.
