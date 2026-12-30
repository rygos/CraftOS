# P05-03 · Plantafel

[Issue #154](https://github.com/rygos/CraftOS/issues/154) · [Backlog](../project/BACKLOG.md#p05-03) · [Anleitung](../user/PLANTAFEL.md) · [HTTP-Vertrag](../api/PLANTAFEL-V1.md) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-03)

## Prüfergebnisse

| Prüfung | Beobachtung |
| --- | --- |
| Gleicher Termin in Tages-, Wochen- und Monatsansicht | REQ-M10-L592. Nach dem Verschieben auf den 13. Februar 2031 um 10:15 Uhr stimmten alle drei Ansichten überein. |
| Mit der Maus verschieben und veraltete Änderungen abweisen | REQ-M10-L593. Aus zwei gleichzeitig geöffneten Seiten setzte sich 14:20 Uhr durch. Die andere Seite zeigte den gültigen Stand anstelle ihrer Eingabe 15:00 Uhr. |
| Niederlassungen lokal begrenzen und zentral disponieren | REQ-M10-L607. Lokal erschienen eine Niederlassung, zwei Personen und eine Belegung. Die zentrale Rolle sah beide Niederlassungen und alle vier Belegungen. Der Rechteentzug sperrte auch den Direktabruf. |

## Lokale Prüfung

- [Zeitregeln](../../tests/unit/CraftOS.Host.Tests/CalendarTests.cs) für London mit Datumswechsel und für fehlende oder doppelte Berliner Ortszeiten.
- [API gegen PostgreSQL](../../tests/integration/board_smoke.py) mit zwei Niederlassungen, Entzug zentraler Sicht, direkter Einzelabfrage, unveränderter Kalenderroute, konkurrierender Änderung und fremder Gesellschaft.
- [Weblogik](../../apps/web/src/board.test.ts) zu Monatsgrenzen, Mitternacht, Zielort, Minuten und geschütztem Eintrag.
- [Browserablauf](../../tests/e2e/board.spec.ts) mit tatsächlichem Ziehen, Prüfung aller drei Ansichten, Tastatur am schmalen Bildschirm und zwei getrennten Seiten für eine konkurrierende Verschiebung.

### Planungsstart aus der Tagesansicht · [#485](https://github.com/rygos/CraftOS/issues/485)

Ausgangspunkt für den lokalen Chromium-Vergleich mit synthetischer API war der angezeigte 14.02.2031 mit Filter **Kiel**. Ziel war das offene Formular für 14:00 Uhr in Kiel. Auf `8dd4f89f` waren ein Klick auf **Einsatz planen** und zwei Feldänderungen nötig (Uhrzeit eingeben, Einsatzort auswählen). Der Klick auf **14:00 +** erreichte das Ziel ohne Feldänderung. Beide Wege lösten beim Öffnen genau eine Ressourcenabfrage per GET und keinen POST aus. Die Feldänderungen sind als Bedienhandlungen gezählt, die Zahl nativer Klicks für Zeiteingabe und Auswahl hängt vom Gerät ab.

Der [Browsertest](../../tests/e2e/board-context.spec.ts) prüft außerdem Enter, Touch bei 390 Pixeln Breite, leere und entzogene Ortsauswahl, veraltete Antworten, Sitzungs- und Rechteverlust. Erst **Zeiten prüfen** sendet die Vorschau. Nach der Auswahl sendet **Einsatz buchen** die Buchung. Der Test simuliert dort 409 und erwartet keine Erfolgsmeldung. Die Prüfung gegen die migrierte Datenbank steht für diese Änderung separat aus.

## Grenzen der Abnahme

Die freigegebene Gesellschaft und der eigene Standort beziehungsweise die zentrale Disposition bestimmen die Sicht. Die Plantafel zeigt Berliner Ortszeit. Betriebsmittel und Teamkapazität folgen in P05-04. Die Prüfung verwendet synthetische Daten. Sie umfasst keine Produktionsfreigabe, keine fachliche Rechtsprüfung und keinen manuellen Screenreader-Test. Der Pull Request dokumentiert die Prüfungen des Integrationsstands, das Review und den tatsächlichen GitHub-Lauf.
