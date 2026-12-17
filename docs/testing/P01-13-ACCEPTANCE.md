# P01-13 – Datenschutzfunktionen

[Issue #53](https://github.com/rygos/CraftOS/issues/53) · Basis [P01-12](https://github.com/rygos/CraftOS/pull/54) auf `e42388b` · REQ-M33-L1310 · ausschließlich synthetische Daten.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Auskunft | Bestanden. Persönliche Sitzung und erneute Identitätsbestätigung. Kontoprofil nur im erweiterten Umfang. Die Auskunft enthält ausschließlich eigene Mitgliedschaft, Einzelrechte, zugewiesene Rollen und Zugänge im gewählten Mandanten. Der Browser lud die JSON-Datei und prüfte die tatsächlichen Inhalte. Keine Zugangsdaten oder Löschbestätigung in der Datei. |
| Löschung | Bestanden. Zwei freie Zugänge physisch entfernt. Ein mit Rechtsanspruch und Prüftermin gesperrter Datensatz blieb widerrufen erhalten. Der Zugang im zweiten Mandanten funktionierte unverändert. Separate Löschung dort ohne Änderung der globalen Profilrevision. Im erweiterten Umfang wurden Anzeigename und Darstellung zurückgesetzt. |
| Autorisierung | Bestanden. Testausweis, API-Token, fremder Mandant, fremde Sitzung, ungeprüfte Identität, fehlender und verbrauchter App-Code, fremde Kontokennung und zusätzlicher Löschauftrag für Auditdaten abgewiesen. Neue Zugänge, geänderter Umfang und zwischenzeitlich aktivierte App machten alte Bestätigungen unbrauchbar. |
| Nachweise | Bestanden. Erzwungener Audit-Fehler nahm alle Änderungen zurück. Zwei gleichzeitige Anträge mit derselben Bestätigung ergaben genau einen erfolgreichen Abschluss. Quittung und Audit blieben erhalten. Die Laufzeitrolle kann weder Sperren noch Nachweise oder Zugänge direkt löschen. |
| Migration | Bestanden. Der erste Lauf meldete SQLSTATE 42601. Die Funktionsdefinition wurde als zusammenhängender SQL-Text abgegrenzt. Neuer Lauf auf leerer Datenbank und Upgrade über den befüllten P01-12-Bestand bestanden. Mitgliedschaften, Zugänge, Gesellschaften, Niederlassungen, Modul und Abschlussquittung unverändert. Der bisherige Host blieb bereit. Überrechte verhindern Readiness und Bootstrap. |
| Web | Bestanden. Manuell in Chromium Auskunft mit optionalem Profil angefordert, Löschung bestätigt und Rückkehr zum zurückgesetzten Profil geprüft. Bestätigung über einen entfernten API-Zugang. Helle und dunkle Ansicht bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf oder Konsolenfehler. Automatisierter Pflichtfeld-, Download- und axe-Test. |

## Reproduktion und Grenzen

[Build und Vorbereitung](TEST-INFRASTRUCTURE.md), danach `python3 -B tests/integration/host_smoke.py --browser --providers`. Mit der Vorgängerversion endete der erste neue Aufruf mit HTTP 404. Nach der Umsetzung bestanden 32 .NET-Tests, 313 Hostprüfungen, ein Browserfall vor und 15 nach der Migration sowie der separate Anbieterlauf. [Integrationstest](../../tests/integration/privacy_smoke.py) · [Rechteprüfung](../../tests/integration/permissions_smoke.py) · [Browser](../../tests/e2e/privacy.spec.ts).

Der [erste PR-Lauf](https://github.com/rygos/CraftOS/actions/runs/49958707197) sperrte den Kandidaten wegen [CVE-2026-150246](https://ubuntu.com/security/CVE-2026-150246) in `login` und `passwd`. Wechsel auf Microsofts Noble Chiseled Extra bei gleicher ASP.NET-Version 10.0.16. Der lokale OCI-Scan mit Trivy 0.77.0 und Datenbank vom 17.12.2026 um 01:08 UTC erfasste elf Ubuntu-Pakete und vier .NET-Kataloge ohne die betroffenen Pakete und ohne hohe oder kritische Befunde. Unveränderte Scanregeln. Host und Migrator lehnten den Start ohne Datenbankkonfiguration ab. Der getrennte Identitätstest akzeptierte 1654:1654 und wies alle drei Kombinationen mit Benutzer- oder Gruppenkennung 0 zurück.

Die technische Prüfung gilt für [diesen Umfang](../compliance/DATENSCHUTZVERFAHREN.md). Ein vollständiges Verfahren für sämtliche Betroffenenrechte und Datenquellen, die fachliche Bewertung von Sperren und Fristen, die manuelle Screenreader-Abnahme und die Produktionsfreigabe bleiben offen.
