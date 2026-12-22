# P05-10 · Bereitschaft von Team zu Team

[Issue #232](https://github.com/rygos/CraftOS/issues/232) · [REQ-M10-L601](../project/feature-backlog/M10.json) · [Quelle](../requirements/MASTER-PROMPT.md#L601) · [Dienstplanung](P05-10-DIENSTE.md)

## Synthetischer Samstag

Im Testmandanten **Bereitschaft · Teamwechsel** teilen sich zwei Teams derselben Hamburger Abteilung am 19. April 2031 einen Bereitschaftsdienst. Alle Zeiten in der Tabelle gelten für Berlin (UTC+02:00).

| Zeitfenster | Team | Verantwortlich | Ebenfalls belegt |
| --- | --- | --- | --- |
| 04:00–06:00 Uhr | Montage Nord | Mira Thiel | Joris Brandt |
| 06:00–08:00 Uhr | Montage Süd | Kim Beispiel | Robin Beispiel |

Der [Hosttest](../../tests/integration/resources_smoke.py) fragt beide Zeitfenster einzeln ab. Mit dem Ende um 06:00 Uhr werden beide Mitglieder von Montage Nord frei. Ab diesem Zeitpunkt sind beide Mitglieder von Montage Süd belegt. Von 04:00 bis 08:00 Uhr bleibt die Bereitschaft lückenlos. Der Notdienst bleibt über die gesamten vier Stunden unbesetzt.

## Konflikt zwischen Vorschau und Buchung

Nach der ersten Buchung ist der zweite Abschnitt noch offen. Die Vorschau lässt Montage Süd zu. Vor der Bestätigung erhält Robin Beispiel einen Einzeltermin von 06:30 bis 07:30 Uhr. Obwohl Kim Beispiel frei ist, scheitert die Teambuchung mit HTTP 409. Für 06:00 bis 08:00 Uhr erscheint keine zuständige Reservierung. Die Lücke bleibt im einzelnen Fenster und in der Gesamtansicht bestehen. Nach Absage des Einzeltermins gelingt die Übergabe.

## Abwesenheit nach bestätigter Übergabe

Eine nachträgliche Abwesenheit von Robin Beispiel von 06:30 bis 07:30 Uhr lässt beide Buchungen bestehen. Nur Montage Süd erhält den Hinweis `availabilityReview`. Die Bereitschaft bleibt gebucht, ihre Besetzung ist aber ungeklärt. Der Hosttest unterscheidet drei Zustände in `dutyGaps`.

| Stand | `standby` in Berliner Zeit | `uncertain` |
| --- | --- | --- |
| Ablösung fehlt oder wurde abgewiesen | 06:00–08:00 Uhr | leer |
| Beide Teams bestätigt | leer | leer |
| Abwesenheit im zweiten Team nachgetragen | leer | `standby` |

Ein leeres `uncertain` kann in der Antwort entfallen. Nach Widerruf der Abwesenheit stimmt die gesamte Auslastungsantwort wieder mit dem bestätigten Stand überein.

## Nachweis

Der vorhandene Einstieg `python3 -B tests/integration/host_smoke.py --browser` ruft nach der Migration `verify_resources` und damit `verify_team_handover` auf. Der [Chromium-Test](../../tests/e2e/resources.spec.ts) öffnet **Personal & Planung → Ressourcen** und prüft für 04:00 Uhr und 240 Minuten beide Verantwortlichen, Teamnamen, Uhrzeiten und **Lückenlos**. Bei 08:00 Uhr und 120 Minuten zeigt die Oberfläche **Unbesetzt** und keine Buchung.

Lokal bestanden der Ressourcenablauf am migrierten PostgreSQL-Host und alle drei Chromium-Fälle der Ressourcendatei. Dieser Nachweis ergänzt die Übergabe an eine Einzelperson. Er ändert weder die Zugriffsregeln noch den Abnahmestand von P05-10.
