# P05-01 · Mitarbeiterstammdaten

[Issue #150](https://github.com/rygos/CraftOS/issues/150) · [Backlog](../project/BACKLOG.md#p05-01) · [Anleitung](../user/MITARBEITENDE.md) · [HTTP-Vertrag](../api/MITARBEITENDE-V1.md) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-01)

## Lokale Prüfung

Grundlage ist [Zeile 1850 des Masterplans](../requirements/MASTER-PROMPT.md#L1850). Der Eintrag ist eine Voraussetzung für Personalplanung und Zeitbezug. Die späteren M11-Anforderungen an Personalakten und Verträge bleiben ihren eigenen Paketen zugeordnet.

| Fall | Ergebnis |
| --- | --- |
| [Domänenregeln](../../tests/unit/CraftOS.Host.Tests/EmployeeTests.cs) | Nummer normalisiert, ungültige Zeichen und Längen abgelehnt. Unpassende Kombinationen aus Team und Niederlassung abgewiesen. |
| [HTTP und PostgreSQL](../../tests/integration/employees_smoke.py) | Drei Personen mit und ohne Konto angelegt. Dublette auch in anderer Gesellschaft abgewiesen. Lesezugriff ohne Kontooptionen, Schreibversuch als Leser gesperrt. Bearbeitung ohne Kontorecht erhält die verborgene Zuordnung. |
| Gleichzeitige Inaktivsetzung | Einmal 200, einmal 409. Filter und Zähler berücksichtigen nur die jüngste Fassung. Reaktivierung erfolgreich. Die Datenbank bewahrte sechs Fassungen und gab sie im falschen Kontext nicht aus. |
| [Weblogik](../../apps/web/src/staff.test.ts) | Suche, Cursor, Teamfilter, Kontowechsel und Erhalt nicht sichtbarer Zuordnungen geprüft. |
| [Browser](../../tests/e2e/staff.spec.ts) | Suche nach Tätigkeit, Neuanlage ohne Konto, Bereinigung des Teams nach Wechsel der Niederlassung, Speichern und Filtern nach inaktivem Status. Tastatur, 360 Pixel Breite und automatische Barrierefreiheitsprüfung am Formular. |

## Grenzen der Abnahme

Stammdaten einer Stammgesellschaft. Personalakte, Arbeitsvertrag und Lohnabrechnung folgen in P12. Die Prüfung verwendet synthetische Daten. Sie umfasst keine Produktionsfreigabe, keine fachliche Rechtsprüfung und keinen manuellen Screenreader-Test. Der Pull Request dokumentiert die Prüfungen des Integrationsstands, das Review und den tatsächlichen GitHub-Lauf.
