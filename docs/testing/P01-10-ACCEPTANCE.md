# P01-10 – Audit-Protokollierung

[Issue #47](https://github.com/rygos/CraftOS/issues/47) · REQ-M33-L1302 · Basis [P01-09](https://github.com/rygos/CraftOS/pull/48) auf `15b1662`. Isoliertes PostgreSQL und synthetische Konten.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Rechteänderung | Bestanden. Rolle angelegt und einem zweiten Mitglied zugewiesen. Der Eintrag enthält Mandant, Rolle, Akteur, Zielkonto, Mitgliedschaft, explizite Ausnahme, Revision, UTC-Zeit und Ergebnis. Die anschließende delegierte Umbenennung hat das Mitglied als Akteur. |
| Rücknahme | Bestanden. Eine temporäre Datenbankbedingung verhindert den nächsten Eintrag. Der Dienst antwortet mit 503. Rechtematrix und Protokoll bleiben unverändert. |
| Zugriff | Bestanden. Unangemeldete, fremde Konten und einfache Mitglieder erhalten keinen Einblick. Eigene Mandanten bleiben getrennt. Das Mitglied mit Umbenennungsrecht erhält keine Verwaltung. Sicherheitsereignisse enthalten keine Netzlisten, Anmeldewerte, Geräte oder Rollennamen. Scheitert die Aufzeichnung einer Ablehnung, bleibt der Zugriff verwehrt. |
| Lesepfad | Bestanden. Die Laufzeitrolle erhält ohne Kontext leere Sichten. Direkte Lese- und Löschversuche auf allen fünf Basistabellen und Änderungen über Sichten abgewiesen. Bereitschaft und Bootstrap reagieren auf überzählige Rechte. |
| Verlauf | Bestanden. 29 vorhandene Mandantenstände seitenweise gelesen, während eine weitere Änderung hinzukommt. Keine Lücke oder Wiederholung. Die neue erste Seite zeigt Stand 30. Fremde Konten, andere Quellen und andere Mandanten können die Seitenmarke nicht einsetzen. Zahl der Zugangsereignisse über alle Seiten gegen den Datenbestand abgeglichen. |
| Migration | Bestanden. Mit der Vorgängerversion ein Konto aktiviert, Sitzung, API-Zugang, Mandant, Gruppe, Gesellschaft und Niederlassung angelegt. Nach beiden Migrationen unveränderte Bestandswerte und Status `Healthy` des bisherigen Hosts. Vier frühere Firmenänderungen und vier Zugangsvorgänge über die Sichten nachgewiesen. |
| Browser | Bestanden. Auswahl, Seitenwechsel, leere Trefferliste, Aktualisieren und Konto- und Mandantenwechsel im gebauten Webclient. Keine Verletzung im geprüften automatischen axe-Regelsatz. Zusätzlich Rolle angelegt und das passende Ereignis manuell geprüft. Bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung kein horizontaler Überlauf. |

## Reproduktion und Grenzen

[Build und Testvorbereitung](TEST-INFRASTRUCTURE.md), danach `python3 -B tests/integration/host_smoke.py --browser --providers`. Mit der vorherigen Version scheiterte die neue Leseprüfung am fehlenden Endpunkt (404). Nach der Umsetzung bestanden 246 Hostprüfungen, ein Browserfall vor und zwölf nach der Migration sowie der separate Anbieterlauf. [HTTP- und Datenbankfälle](../../tests/integration/audit_smoke.py) · [Browserfälle](../../tests/e2e/audit.spec.ts).

Prüfumfang sind die [dokumentierten Aktionen und Leserechte](../api/AUDIT-V1.md). Offene Punkte sind der produktive Aufbewahrungs- und Löschprozess, externe Archivierung, Lastmessung bei großem Datenbestand und die manuelle Screenreader-Abnahme. Kein Nachweis rechtlicher Konformität.
