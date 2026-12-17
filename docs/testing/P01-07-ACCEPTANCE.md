# P01-07 – Datensatz- und Feldberechtigungen

[Issue #42](https://github.com/rygos/CraftOS/issues/42) · REQ-M33-L1296 · Basis [P01-06](https://github.com/rygos/CraftOS/pull/41) auf `3192ddc`. Lokaler Rootless-Podman-Stack und Chromium mit synthetischen Testdaten.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Datensätze | Bestanden. Zwei unabhängige Mandanten. Im ersten Mandanten bleibt die zweite Gesellschaft ohne Freigabe unsichtbar. Detail, Einzeländerung und Export liefern für sie 404. Auch die Auswahl der richtigen ID im falschen Mandanten liefert keine Daten. |
| Feldrechte | Bestanden. Von der ersten Freigabe an fehlt die verborgene Rechtsform in der Antwort. Sitz bearbeitbar. Die Bearbeitung verändert nur den Sitz. Gesamtänderung, zusätzliche Eingabefelder und Schreibzugriff auf verborgene oder nur lesbare Angaben abgewiesen. Wechsel der Rechte in beide Richtungen und Konflikt bei veraltetem Stand geprüft. |
| Suche und Export | Bestanden. Die Suche findet denselben Rechtsformtext nur für die berechtigte Person. Zwei Suchseiten über 26 freigegebene Datensätze ohne Wiederholungen oder ausgelassene Zeilen. Nach Entzug keine Treffer und keine Fortsetzung für das andere Konto. Export enthält genau die jeweils zulässigen Angaben. |
| Browser | Bestanden. Zwei unabhängige Profile. Sitz unter eingeschränktem Zugriff von Erfurt nach Jena geändert. Erste heruntergeladene JSON-Datei enthält Jena und keine Rechtsform. Nach Entzug des Feldrechts im Verwaltungsprofil enthält der zweite Download aus der noch offenen Ansicht nur ID und Name. Nach Aktualisierung fehlt die Bearbeitung. |
| Persistenz | Bestanden. Nur bestätigte Änderungen erscheinen im gesellschaftsbezogenen Audit. Eine Änderung der Feldfreigaben ohne passenden Verwaltungskontext betrifft null Zeilen. |
| Upgrade | Bestanden. Auf P01-06 mit zwei Mitgliedern und zwei Freigaben ergänzt der Migrator allein `CompanyFields`. Rechteprüfung erfolgreich, beide bisherigen Freigaben mit Stufe `read` für beide Felder. Mandantenrevision, Auditanzahl, Gesellschaft, Rechtsform, Sitz, Niederlassung und Freigabezuordnungen unverändert. |
| Bedienung | Bestanden. Im lokalen Chromium manuell eine begrenzte Freigabe eingerichtet, Bremen gesucht und den Sitz auf Hamburg geändert. Rechtsform im Mitgliedsprofil verborgen. Kein horizontaler Überlauf bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Einstellung. |

## Reproduktion und Grenzen

[Build und Testvorbereitung](TEST-INFRASTRUCTURE.md), danach `python3 -B tests/integration/host_smoke.py --browser`. Die [HTTP- und Datenbankfälle](../../tests/integration/fields_smoke.py) meldeten vor der Implementierung für die neue Freigaberoute noch 404 anstelle der erwarteten 403. Der [Browserablauf](../../tests/e2e/organization.spec.ts) prüft den tatsächlichen Dateiinhalt. Für die zusätzliche Upgrade-Probe zuerst im bisherigen Stand einen zweiten Zugang mit Leserecht für eine Gesellschaft anlegen, den neuen Migrator ausführen und die Bestände vergleichen.

Der geprüfte Anwendungsfall ist die Gesellschaftsverwaltung. Die Suche prüft seitenweise zugängliche Gesellschaften und der JSON-Export einen Stammdatensatz. Die globale Suche, weitere Exportwege sowie Rechte in anderen Fachmodulen benötigen eigene Nachweise. Bereits vorhandene Kopien bleiben außerhalb der Kontrolle des Dienstes.
