# P05-02 · Kalender

[Issue #152](https://github.com/rygos/CraftOS/issues/152) · [Backlog](../project/BACKLOG.md#p05-02) · [Anleitung](../user/KALENDER.md) · [HTTP-Vertrag](../api/KALENDER-V1.md) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-02)

## Prüfergebnisse

| Prüfung | Beobachtung |
| --- | --- |
| Betriebs- und persönlicher Kalender mit getrennter Sicht und geschützten Belegungen. | REQ-M10-L591. Das Mitarbeiterkonto sah nur seinen eigenen Kalender, Disponenten beim privaten Eintrag nur die Belegung. Ein Konto ohne Berechtigung erhielt 403. |
| Wöchentliche Serie über die Sommerzeit, Änderung und Absage einer einzelnen Instanz. | REQ-M10-L597. Die Ortszeit blieb bei 09:00 Uhr. Im Browser war nach dem Absagen der verschobenen ersten Instanz die zweite weiterhin um 16:00 Uhr bearbeitbar. |
| Testpostfach mit Bestätigung, Verschiebung und Absage, ohne Doppelversand oder interne Angaben. | REQ-M10-L602. Bestätigung, Änderung und Absage erzeugten zusammen drei lokale Nachrichten. Für deaktivierte, blockierte und ausgefallene Zustellung blieb das Nachrichtenfeld leer. |

## Lokale Prüfung

| Nachweis | Geprüftes Verhalten |
| --- | --- |
| [Domäne](../../tests/unit/CraftOS.Host.Tests/CalendarTests.cs) | 09 Uhr vor und nach der Berliner Sommerzeit, fehlende und doppelte Ortszeiten, ungültige Wiederholungen, Privatstatus und öffentlicher Nachrichtentext. |
| [HTTP und PostgreSQL](../../tests/integration/calendar_smoke.py) | Betrieb und persönlicher Kalender getrennt, private Inhalte vor fremder Disposition geschützt. Verschiebung und Absage einer Serieninstanz lassen die übrigen Termine unverändert. Zwei konkurrierende Buchungen ergeben einmal 200 und einmal 409. |
| [Kundenkanal](../../tests/integration/calendar_smoke.py) | Bestätigung, Änderung und Absage an genau einen zugeordneten Testkontakt. Wiederholung ohne Duplikat, veralteter Stand, fehlende Adresse, deaktivierter Kanal, simulierte Störung und eingeschränkte Lesesicht. |
| [Weblogik](../../apps/web/src/calendar.test.ts) | Tagesgrenzen, Schaltjahr und [Berliner Zeitumstellungen](https://github.com/rygos/CraftOS/issues/203). Ein 24-Stunden-Dienst ab 27.03.2027 um 23:30 Uhr endet am 29.03. um 00:30 Uhr (+2 Tage). Ab 31.10.2027 um 00:30 Uhr endet er noch am selben Tag um 23:30 Uhr. |
| [Browser](../../tests/e2e/calendar.spec.ts) | Person auswählen, Kundenserie am Telefon anlegen, erste Instanz verschieben, Absage verwerfen und anschließend bestätigen. Zweites Vorkommen bleibt erhalten. Tastatur und automatische Barrierefreiheitsprüfung. |

## Grenzen der Abnahme

Betriebszeit Berlin, drei unterstützte Zeitzonen und begrenzte Wochenserien. Der Kundenkanal ist ein lokales Testprofil ohne externen Versand. Die Prüfung verwendet synthetische Daten. Sie umfasst keine Produktionsfreigabe, keine fachliche Rechtsprüfung und keinen manuellen Screenreader-Test. Der Pull Request dokumentiert die Prüfungen des Integrationsstands, das Review und den tatsächlichen GitHub-Lauf.
