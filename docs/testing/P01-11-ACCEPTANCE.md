# P01-11 – Mandantenspezifische Konfiguration

[Issue #49](https://github.com/rygos/CraftOS/issues/49) · Basis [P01-10](https://github.com/rygos/CraftOS/pull/50) auf `2a1693e` · REQ-M32-L1278, L1282, L1283, L1286, L1288 und REQ-M36-L1380. Alle Betriebsdaten sind synthetisch.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Konfiguration | Bestanden. Nur die Verwaltung der ausgewählten Gesellschaft kann lesen und ändern. Fremde Objekte und einfache Mitglieder abgewiesen. Die Datenbank verlangt zusätzlich zur Gesellschaft die Verwaltungsauswahl. Aktive Einstellungen sind auch nach Neustart über einen zweiten Host verfügbar. |
| Briefköpfe | Bestanden. NW-000041 mit Kopf Nord GmbH in Bremen und SO-000041 mit Süd GmbH in Kiel. Fremder Kopf bei Anlage und Wechsel abgewiesen. Gewechselte Kopf- und Regelfassungen verändern den ersten Beleg nicht. Bei veraltetem Formular scheitert die Neuanlage, eine Wiederholung des ursprünglichen Auftrags ergibt denselben alten Beleg. |
| Nummernvergabe | Bestanden. Zehn parallele Ausgaben mit getrennten Nummernfolgen in zwei Gesellschaften. Ein zusätzlicher zeitgleicher Doppelaufruf gibt denselben Beleg zurück. Eine abweichende Wiederholung, ein fremder Kreis, doppeltes Präfix und Zurücksetzen des Zählers scheitern. Erzwungener Audit-Fehler rollt Beleg und Zähler zurück. |
| Modulwechsel | Bestanden. M36 in A abgeschaltet, direkte Ausgabe und Datenzugriff gesperrt. B bleibt aktiv. Nach Einschalten sind die ursprünglichen Belege unverändert verfügbar. Zweiter Host mit expliziter Zuordnung kann M28 nur für A aktivieren. Zugriff ohne Lizenz, ohne Aktivierung und ohne fachliche Berechtigung verweigert. |
| Länderversionen | Bestanden. DE-REGEL-2026.1 bei 100,00 Euro im Standardfall mit 19,00 Euro Steuer. 0,50 Euro ergeben 0,10 Euro Steuer. Obergrenze 999999999,99 Euro netto verlustfrei gespeichert. XZ-TEST-2026.1 am 30. Juni mit 12,5 Prozent und XZ-TEST-2026.2 am 1. Juli mit 15 Prozent. Unpassender Stichtag, unbekanntes Land und unbekannte Version gesperrt. Nachweisstand jeder Fassung abgeglichen. |
| Deutschland | WAITING_FOR_EXTERNAL_APPROVAL. Die Anwendung kennzeichnet DE als offen und XZ als synthetisch. Geprüft wurde die fehlende Freigabe und ein begrenzter technischer Referenzfall. Die vollständige deutsche Fachabnahme ist [extern offen](../project/BLOCKERS.md#deutsche-fachabnahme-ab-p01-11). |
| Migration | Bestanden. Vorgänger aus `2a1693e` separat gebaut. Firma, Niederlassung, Mitgliedschaft, Anmelde- und Protokolldaten vor und nach Migration verglichen. Keine neuen Modulaktivierungen oder Belege. Die bisherige Anwendung meldet weiterhin `Healthy`. Bereitschaft und Bootstrap verweigern überzählige Rechte auf allen fünf neuen Tabellen. |
| Bedienung | Bestanden. In Chromium Gesellschaft eingerichtet, Beleg erstellt, deaktiviert, reaktiviert und denselben Beleg geladen. Automatischer axe-Regelsatz und 320-Pixel-Prüfung bestanden. Separat im Browser LIZ-000599 mit 1234,56 Euro netto und 1469,13 Euro brutto geprüft. Helle und dunkle Darstellung bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf. |

## Reproduktion und Grenzen

[Build und Vorbereitung](TEST-INFRASTRUCTURE.md), danach `python3 -B tests/integration/host_smoke.py --browser --providers`. Mit der vorherigen Version scheiterte die neue Konfigurationsabfrage mit 404. Nach der Umsetzung bestanden 32 .NET-Tests, 274 Hostprüfungen, ein Browserfall vor und 13 nach der Migration sowie der separate Anbieterlauf. [Integrationstest](../../tests/integration/settings_smoke.py) · [Browser](../../tests/e2e/settings.spec.ts) · [Betriebs- und Regelprofil](../api/COMPANY-SETTINGS-V1.md).

Die Lizenzzuordnung ist eine technische Betreiberangabe. Die kaufmännische Lizenzverwaltung folgt in P18. Die internen Rechenbelege bilden keine Rechnungen, steuerlichen Einzelfälle oder revisionssichere Archivierung ab. Die Parallelprobe ist keine Durchsatzmessung. Manuelle Screenreader-Prüfung und fachliche Abnahmen bleiben offen.
