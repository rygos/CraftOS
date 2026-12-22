# P05-05 · Teilprüfung der Qualifikationsgültigkeit

[#181](https://github.com/rygos/CraftOS/issues/181) · [Backlog](../project/BACKLOG.md#p05-05) · [REQ-M10-L598](../project/feature-backlog/M10.json) · [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/QualificationValidityTests.cs)

Die [interne HR-Prüfung](../../src/Modules/HumanResources/Infrastructure/QualificationValidity.cs) erwartet die bereits ausgewählten Zeitfenster einer Person im jeweiligen Mandanten und in der jeweiligen Gesellschaft. Ohne Pflichtqualifikation entfällt diese Einschränkung. Andernfalls muss ein einzelner Eintrag sowohl die geforderte Kennung haben als auch den angegebenen Einsatzzeitpunkt enthalten.

Wie bei den [Abwesenheitsfenstern](../../src/Modules/HumanResources/Infrastructure/UnavailabilityProjection.cs) zählt der absolute Zeitpunkt. Der Beginn gehört zum Fenster, das Ende ist ausgeschlossen. Die synthetischen Tests unterscheiden unter anderem 02:30 Uhr mit UTC+02:00 von 02:30 Uhr mit UTC+01:00.

**[P05-05 bleibt offen](https://github.com/rygos/CraftOS/issues/158).** Die Umrechnung eines kalendertäglichen Ablaufdatums in eine Zeitgrenze und die Auswahl des Prüfzeitpunkts für längere Einsätze bleiben offen. Tätigkeitsvergleich, Vorschläge, Buchungen und Verschiebungen bleiben unverändert. Die Prüfung liest weder Personaldaten noch Nachweise.
