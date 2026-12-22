# P05-05 · Pflichtqualifikation während des gesamten Einsatzes

[#185](https://github.com/rygos/CraftOS/issues/185) · [Backlog](../project/BACKLOG.md#p05-05) · [REQ-M10-L598](../project/feature-backlog/M10.json) · [HTTP-Vertrag](../api/RESSOURCEN-V1.md#pflichtqualifikation) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-05)

Die [Zeitpunktprüfung aus #181](https://github.com/rygos/CraftOS/pull/182) bleibt erhalten. Für die Disposition gilt die Entscheidung vom 22.12.2026. Die verantwortliche Person muss die geforderte Qualifikation im gewählten Mandanten und in der Gesellschaft während des gesamten Einsatzes besitzen. Für andere Teammitglieder bleibt die Kapazitätsprüfung maßgeblich.

## Synthetischer Prüffall

Am 15. Januar 2031 gelten in Berlin drei Fenster derselben Qualifikation für die verantwortliche Person. Sie reichen von 09:00 bis 09:30 Uhr, 09:30 bis 10:00 Uhr und 11:00 bis 12:00 Uhr. Das zweite Teammitglied hat keine Zuordnung. Der Einsatz dauert 60 Minuten und belegt einen Montagewagen.

| Aktion | Erwartung |
| --- | --- |
| Ab 09:00 Uhr in Stundenschritten vorschlagen | 09:00 und 11:00 Uhr passen. 10:00 Uhr entfällt mit `qualification`. |
| 09:00 Uhr buchen und identisch wiederholen | Eine Reservierung für beide Personen und den Wagen. Die beiden angrenzenden Fenster reichen bis genau zum Einsatzende. |
| Zuordnung fehlt, ist falsch, vergangen, zukünftig, zu kurz oder für eine Mikrosekunde unterbrochen | Kein passender Vorschlag für das betroffene Fenster. Die Buchung scheitert mit HTTP 409 ohne Belegung. |
| Auf 10:00 Uhr verschieben, auf 61 Minuten verlängern oder die Verantwortung dem zweiten Mitglied übertragen | HTTP 409. Revision, Zeit, Besetzung und Mengen bleiben unverändert. |
| Auf 11:00 Uhr verschieben, dann auf der Plantafel 10:00 und 09:00 Uhr versuchen | Zuerst Erfolg. Nach dem Konflikt bleibt 11:00 Uhr sichtbar. Die Rückkehr auf 09:00 Uhr gelingt. |

## Nachweise

- [HR-Tests](../../tests/unit/CraftOS.Host.Tests/QualificationValidityTests.cs) prüfen überlappende, angrenzende und unterbrochene Fenster auf der absoluten Zeitachse, einschließlich der doppelten Herbststunde. [Vertragstests](../../tests/unit/CraftOS.Host.Tests/RequiredQualificationTests.cs) prüfen die bisherige JSON-Form, die neue Kennung und die Ablehnung der leeren UUID.
- Der [Hosttest](../../tests/integration/qualification_smoke.py) legt die Zuordnungen ausschließlich in der isolierten Testdatenbank an. Er prüft den eingeschränkten Laufzeitzugang, getrennte Mandanten und Gesellschaften, Standortfilter und die API mit einem Dispositionskonto ohne Personalzugriff. Antworten enthalten keine Gültigkeitsfenster oder Nachweise.
- Der [Browsertest](../../tests/e2e/qualification.spec.ts) nutzt denselben migrierten Datenbestand und die bestehende Plantafel. Beide laufen im regulären [Host-Smoke](../../tests/integration/host_smoke.py) mit `--browser`. Der [Wiederherstellungstest](../../tests/integration/recovery_smoke.py) prüft zusätzlich die befüllte Tabelle im Gesamtsatz.

## Pflege und erneute Prüfung

[#208](https://github.com/rygos/CraftOS/issues/208) · [HR-Vertrag](../api/MITARBEITENDE-V1.md#qualifikationen) · [Fachrollen](../user/RECHTE.md#qualifikationen) · [Bedienung](../user/PLANTAFEL.md#pflichtqualifikation)

| Synthetischer Ablauf | Erwartung |
| --- | --- |
| Arten und Zuordnungen mit getrennten Rechten lesen und ändern | Eine Art gilt mandantenweit. Die persönliche Zuordnung bleibt auf ihre Gesellschaft beschränkt. Die Auswahl in der Disposition enthält nur aktive IDs und Namen. |
| 30. März und 26. Oktober 2031 als ganze Berliner Tage zuordnen | 23 bzw. 25 Stunden. 23:00 Uhr plus 60 Minuten passt. Eine weitere Minute scheitert. |
| Einsatz für eine Person ohne Abdeckung prüfen, dann für die durchgehend berechtigte Person buchen | Die erste Vorschau schließt das Fenster aus. Erst die zweite Person kann den Einsatz übernehmen. |
| Ende verkürzen und die Plantafel aktualisieren | Nur künftige Einsätze mit fehlender Deckung erscheinen zur Prüfung. Die Buchungsrevision bleibt unverändert. Ein Verschieben in ein unzulässiges Fenster scheitert mit 409. |
| Den Zeitraum wiederherstellen, widerrufen und neu zuordnen | Der Hinweis verschwindet, erscheint bei der Lücke erneut und entfällt nach der neuen Abdeckung. Keine automatische Änderung der Buchung. Absagen bleibt möglich. |
| Gleichzeitig korrigieren oder widerrufen und buchen | Von zwei Korrekturen eines Stands gelingt eine. Bei Widerruf und Buchung bleibt entweder der Zeitraum frei oder die Buchung mit Prüfhinweis bestehen. |

[Unit-Tests](../../tests/unit/CraftOS.Host.Tests/QualificationDirectoryTests.cs) prüfen Datumsgrenzen und Rechte. Die [HTTP-Fälle auf PostgreSQL](../../tests/integration/qualification_directory_smoke.py) prüfen außerdem Fassungen, Gesellschaft, Mandant, Wiederholung und den Austausch der Vorgabe. Der [Chromium-Fall](../../tests/e2e/qualification-directory.spec.ts) verwendet zwei getrennte Fachrollen ohne Eigentümerzugriff, prüft Historie und Planungsansicht sowie Tastatur und schmale Ansichten. Der [Webtest](../../apps/web/src/qualifications.test.ts) prüft die Darstellung der jüngsten Fassungen.

Die [technische Abnahme zu #158](P05-05-ACCEPTANCE.md) fasst die Prüfergebnisse und ihre Grenzen zusammen. Fach- und Produktivfreigabe stehen aus. Nachweise und deren gesonderte Rechte gehören zu P12-04.
