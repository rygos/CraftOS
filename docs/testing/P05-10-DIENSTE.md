# P05-10 · Bereitschaft und Notdienst

[#188](https://github.com/rygos/CraftOS/issues/188) · [REQ-M10-L601](../project/feature-backlog/M10.json) · [Bedienung](../user/RESSOURCEN.md#bereitschaft-und-notdienst) · [HTTP-Vertrag](../api/RESSOURCEN-V1.md#bereitschaft-und-notdienst)

## Synthetischer Wochenenddienst

Für Samstag, den 19. April 2031, prüft die Ressourcenplanung das Fenster von 04:00 bis 08:00 Uhr in Berlin. Das Team Montage Nord übernimmt die erste Bereitschaft bis 06:00 Uhr.

| Aktion | Erwartete Bereitschaftslücke |
| --- | --- |
| Ablösung durch eine andere Person ab 06:00 Uhr | Keine |
| Auf der Plantafel auf 07:00 Uhr verschieben | 06:00–07:00 Uhr, auch bei zeitgleichem Notdienst und regulärer Arbeit |
| Ablösung im Kalender absagen | 06:00–08:00 Uhr |

## Prüfumfang

- [xUnit](../../tests/unit/CraftOS.Host.Tests/DutyTests.cs) prüft Intervallgrenzen, Überlappungen, ungültige Typen und die bisherige JSON-Struktur ohne Diensttyp.
- Der [Ressourcentest](../../tests/integration/resources_smoke.py) nutzt den migrierten Host mit PostgreSQL. Er prüft die Wochenendfolge, Vorschau, Wiederholungen, bestehende Buchungskonflikte und eine auf einen Standort beschränkte Sicht. Diese erhält keine gesellschaftsweite Lückenaussage, auch bei einem leeren Zeitfenster.
- Der [Browsertest](../../tests/e2e/resources.spec.ts) bucht die Ablösung, verschiebt sie über die Plantafel und sagt sie im Kalender ab. Nach erneutem Laden der Auslastung müssen Typ, Besetzung und Lücken dem aktuellen Stand entsprechen. Der reguläre Ressourcenablauf bleibt ein eigener Test.
- Der [Browsertest für private Kalendersperren](../../tests/e2e/private-capacity.spec.ts) nutzt einen eigenen Testmandanten. Eine Person blockiert 09:00–10:00 Uhr nach der Vorschau im eigenen Kalender. Die Teambuchung scheitert mit HTTP 409. Beide Dienste bleiben unbesetzt. Die Disposition sieht „Personal belegt“ und die freien Randstunden. Nach der Absage kann sie die Bereitschaft buchen. Der Notdienst bleibt offen. Der Test verwendet keine HR-Abwesenheitsdaten.
- Die [Webtests](../../apps/web/src/DutyCoverage.test.tsx) prüfen die neutrale Anzeige bei fehlender Gesamtsicht und die beiden Zeitversätze beim Wechsel zur Winterzeit.

Die Planung bewertet die gespeicherten Ressourcenbuchungen je Gesellschaft und Diensttyp im gewählten Zeitfenster. Sie legt keine Mindestbesetzung oder arbeitsrechtliche Bewertung fest. Kontaktdaten, Eskalationen und Benachrichtigungen gehören nicht zu diesem Umfang.
