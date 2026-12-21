# P05-04 · Team- und Ressourcenplanung

[Issue #156](https://github.com/rygos/CraftOS/issues/156) · [Backlog](../project/BACKLOG.md#p05-04) · [Anleitung](../user/RESSOURCEN.md) · [HTTP-Vertrag](../api/RESSOURCEN-V1.md) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-04)

## Prüfergebnisse

| Prüfung | Beobachtung |
| --- | --- |
| Team und Arbeitsmittel gemeinsam buchen | REQ-M10-L594. Die Buchung reservierte beide Mitglieder von Montage Nord, den Transporter, zwei Bohrhämmer und einen Montageplatz. |
| Überlappende Belegung verhindern | REQ-M10-L595. Ein konkurrierender Fahrzeugtermin sowie Verschiebungen über Kalender und Plantafel wurden abgewiesen. Die vorherige Buchung blieb bestehen. |
| Freie Kapazität darstellen | REQ-M10-L600. Nach der Buchung waren kein Transporter, ein Bohrhammer und ein Montageplatz frei. Die Absage gab die Teambesetzung wieder frei. |
| Automatische Vorschläge manuell bestätigen | REQ-M10-L604. Von vier Wetterfenstern war nur 15 Uhr geeignet. Vor der Bestätigung lag keine Reservierung vor. Eine unpassende Tätigkeit schloss einen weiteren Vorschlag aus. |
| Wetterbedingungen prüfen | REQ-M10-L605. Regen, ein 361 Minuten alter Bericht und ein fehlender Bericht führten zum Ausschluss. Eine neue Windmeldung verhinderte die zuvor angebotene Buchung. |
| Gesellschaftsübergreifend freigeben und disponieren | REQ-M32-L1284. Zwei Gesellschaften buchten denselben freigegebenen Hubsteiger gleichzeitig. Genau ein Versuch gelang. Die fremde Ansicht enthielt weder den Auftragstitel noch die Person. |

## Lokale Prüfung

- [Kapazitäts- und Wetterregeln](../../tests/unit/CraftOS.Host.Tests/ResourceTests.cs) für exklusive Enden, einen Sprung über Mitternacht, Grenzwerte und ungültige Mengen.
- [API gegen PostgreSQL](../../tests/integration/resources_smoke.py) mit Team, Kalender, Plantafel, Einzelbelegung, Freigabeentzug, geändertem Wetter und konkurrierenden Buchungen aus zwei Gesellschaften.
- [Weblogik](../../apps/web/src/resources.test.ts) zu Suchbereich, Gesellschaft und angeforderten Mengen.
- [Browserablauf](../../tests/e2e/resources.spec.ts) mit ausgeschlossenem Wetterfenster, erhaltener Eingabe, Bestätigung und Sicht der verleihenden Gesellschaft im schmalen Browser.

## Grenzen der Abnahme

Die Tätigkeit der verantwortlichen Person dient als erster Filter. Gültigkeitsnachweise folgen in P05-05. Es gelten Berliner Ortszeit und manuell erfasste Testwetterdaten. Eine Fahrzeug- oder Werkzeugakte ist nicht Teil dieses Pakets. Die Prüfung verwendet synthetische Daten. Sie umfasst keine Produktionsfreigabe, keine fachliche Rechtsprüfung und keinen manuellen Screenreader-Test. Der Pull Request dokumentiert die Prüfungen des Integrationsstands, das Review und den tatsächlichen GitHub-Lauf.
