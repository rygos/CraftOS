# P01-04 – Benutzerverwaltung

[Issue #35](https://github.com/rygos/CraftOS/issues/35) · Basis [P01-03](https://github.com/rygos/CraftOS/pull/36) auf `dd3dd48`. Die Plattformkonten sind ein eigener Teil der Phase P01. Die Anzeigeoptionen tragen zusätzlich zu REQ-M35-L1360 und REQ-M35-L1361 bei.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Upgrade | Bestanden. Ein laufender P01-03-Stack erhielt per Rollenbootstrap und Migrator ausschließlich `20261216231632_InitialIdentity`. Vorher und nachher identische Mandantenrevision 6, Gesellschaft, Standort, Abteilung und Team, eine Freigabe und sechs Audit-Einträge. Neues Konto-Verzeichnis leer. Der alte Host blieb bereit, berücksichtigt aber keine Kontosperren. |
| Kontolebenszyklus | Bestanden. Konto angelegt, gefunden, geändert, gesperrt und reaktiviert. Einheitliche Kleinschreibung und eindeutige Benutzernamen. Suche mit 26 passenden Konten über zwei Seiten ohne Duplikate oder Lücken. Anlage erzeugt keine Mitgliedschaft. |
| Zugriff | Bestanden. Ohne Anmeldung 401. Trotz eigenem Mandanten kein Zugriff auf die Plattformverwaltung für das zweite Testkonto. Selbstsperre, fremde Änderung und zusätzliche Rechtefelder zurückgewiesen. Nach Sperre liefern Profil und Mandantenliste 401. Die Anmeldung über das lokale Manifest hebt die Sperre nicht auf. Nach Reaktivierung nur bestehende Mitgliedschaften. |
| Profil und Anzeige | Bestanden. Je Konto eigener Name, Farbschema und Abstände. Chromium zeigte Dunkel und Kompakt nach Abmelden und erneutem Verbinden. Das zweite Konto behielt eigene Einstellungen. Ungültige Layoutwerte wurden verworfen. Die Verwaltungsliste enthält keine persönlichen Anzeigeoptionen. Hell und Dunkel auch bei 320 CSS-Pixeln bedienbar. |
| Audit und Datenbank | Bestanden. Ein konkurrierendes Änderungspaar ergab 200 und 409. Ein erzwungener Audit-Fehler verwarf Sperre und Revision. Kontorevisionen und Anzahl der Änderungen stimmen überein. RLS beschränkt die Profilsicht. Readiness und Bootstrap erkennen zusätzliche Rechte. Laufzeitrolle ohne Journal-, Audit-Lese- oder DDL-Rechte. |
| Web | Bestanden. Konten erstellen, Name ändern, suchen, sperren, reaktivieren und bei einem doppelten Namen zum Formular zurückkehren. axe ohne automatisierte A/AA-Befunde im geprüften dunklen Profil. Manuelle Bedienung in Chromium bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf oder Konsolenfehler. |

## Reproduktion und Grenzen

[Backend](../operations/LOCAL-BACKEND.md) und [Webtests](TEST-INFRASTRUCTURE.md) vorbereiten. `python3 -B tests/integration/host_smoke.py --browser` führt [HTTP-/Datenbankfälle](../../tests/integration/identity_smoke.py) und [Browserfälle](../../tests/e2e/users.spec.ts) in einem isolierten Stack aus. Für den zusätzlichen Upgrade-Test mit den P01-03-Binaries eine Unternehmensstruktur bis zum Team anlegen, neuen Rollenbootstrap ausführen, Migrator starten und den Bestand wie oben vergleichen.

Die Anwendung nutzt synthetische Entwicklungskonten. Die Prüfung deckt keine produktiven Anmeldemittel, echte Geräte oder vollständigen Sitzungs- und Rollennachweise ab. P01-05 und P01-06 folgen separat. Die Anzeigeoptionen sind für die angemeldete Webanwendung geprüft, mobile Ansichten bleiben gesondert nachzuweisen.
