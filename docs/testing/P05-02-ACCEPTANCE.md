# P05-02 · Kalender

[Issue #152](https://github.com/rygos/CraftOS/issues/152) · [Backlog](../project/BACKLOG.md#p05-02) · [Anleitung](../user/KALENDER.md) · [HTTP-Vertrag](../api/KALENDER-V1.md) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-02)

## Lokale Prüfung

| Nachweis | Geprüftes Verhalten |
| --- | --- |
| [Domäne](../../tests/unit/CraftOS.Host.Tests/CalendarTests.cs) | 09 Uhr vor und nach der Berliner Sommerzeit, fehlende und doppelte Ortszeiten, ungültige Wiederholungen, Privatstatus und öffentlicher Nachrichtentext. |
| [HTTP und PostgreSQL](../../tests/integration/calendar_smoke.py) | Betrieb und persönlicher Kalender getrennt, private Inhalte vor fremder Disposition geschützt. Verschiebung und Absage einer Serieninstanz lassen die übrigen Termine unverändert. Zwei konkurrierende Buchungen ergeben einmal 200 und einmal 409. |
| [Kundenkanal](../../tests/integration/calendar_smoke.py) | Bestätigung, Änderung und Absage an genau einen zugeordneten Testkontakt. Wiederholung ohne Duplikat, veralteter Stand, fehlende Adresse, deaktivierter Kanal, simulierte Störung und eingeschränkte Lesesicht. |
| [Weblogik](../../apps/web/src/calendar.test.ts) | Tagesgrenzen, Sommerzeit, Schaltjahr und Datumswechsel. |
| [Browser](../../tests/e2e/calendar.spec.ts) | Person auswählen, Kundenserie am Telefon anlegen, erste Instanz verschieben, Absage verwerfen und anschließend bestätigen. Zweites Vorkommen bleibt erhalten. Tastatur und automatische Barrierefreiheitsprüfung. |

## Grenzen der Abnahme

Betriebszeit Berlin, drei unterstützte Zeitzonen und begrenzte Wochenserien. Der Kundenkanal ist ein lokales Testprofil ohne externen Versand. Die Prüfung verwendet synthetische Daten. Sie umfasst keine Produktionsfreigabe, keine fachliche Rechtsprüfung und keinen manuellen Screenreader-Test. Der Pull Request dokumentiert die Prüfungen des Integrationsstands, das Review und den tatsächlichen GitHub-Lauf.
