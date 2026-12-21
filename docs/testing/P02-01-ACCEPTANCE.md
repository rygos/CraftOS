# P02-01 · Kundenstamm

17.12.2026 · [Issue #59](https://github.com/rygos/CraftOS/issues/59) · REQ-M01-L363 · [Kunden und Ansprechpartner](../user/KUNDEN.md) · [CRM-API](../api/CRM-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Kundenarten | Bestanden. Ein Geschäftskunde mit zwei Kontakten, ein Privatkunde und ein Interessent wurden unabhängig gespeichert und erneut abgerufen. Filter nach Art und Begriff, 27 Einträge auf zwei Seiten, Archivierung und Reaktivierung geprüft. |
| Kontakte | Bestanden. Ein Kontakt wurde mehreren Kunden zugeordnet, zentral korrigiert und bei einem Kunden gelöst. Ein fremder Kontakt im zweiten Listeneintrag führte zum Abbruch ohne Teiländerungen. Die beiden Mandanten durften dieselbe Nummer und Anfragekennung verwenden. |
| Rechte | Bestanden. Leserecht ohne Kontaktfelder, Bearbeitung ohne Zugriff auf bestehende Verknüpfungen, ausdrückliche Lesefreigabe, fehlendes Schreibrecht und Entzug der Mitgliedschaft geprüft. PostgreSQL zeigte ohne Kontext keine Fachdaten und ohne Kontaktfreigabe keine Kontakte oder Verknüpfungen. |
| Konkurrenz | Bestanden. Zwei gleichzeitige Änderungen derselben Revision ergaben einmal 200 und einmal 409. Wiederholung der Anlage mit demselben Inhalt gab dasselbe Profil zurück. Eine abweichende Wiederholung und eine doppelte Kundennummer scheiterten. Nur bestätigte Revisionen erreichten das Journal. |
| Upgrade | Bestanden. Das erneute Bootstrap ergänzte die getrennte CRM-Rolle. Der Migrator spielte nur `20261217031929_CustomerDirectory` ein. Vorherige Gesellschaft, Niederlassung, Revision, Mitgliedschaften, Konto- und Zugangsdaten blieben in der Vergleichsabfrage gleich. Der vorherige Host blieb bereit. |
| Betrieb | Bestanden. Das Abschalten des erzwungenen Zeilenfilters fiel in Readiness auf. Readiness und Bootstrap lehnten überzählige Spalten- bzw. Tabellenrechte ab. Das Runtime-Konto konnte weder die Eigentümerrolle übernehmen noch das Journal auslesen. |

## Nachstellen

[Vorbereitung und Kommandos](TEST-INFRASTRUCTURE.md). Release-Build mit gesperrten Abhängigkeiten, Modellabgleich aller vier EF-Kontexte, anschließend `python3 -B tests/integration/host_smoke.py --browser --providers --recovery` und `bash tests/integration/pitr_smoke.sh`. Verwendet wurden ausschließlich synthetische Daten. Der Ausgangstest gegen P01 lieferte HTTP 404 für die Anlage. Beim Erstlauf lehnte PostgreSQL die Rollenkonstante in der Prüffunktion ab. Die Migration verwendet jetzt die Rollenauflösung über `to_regrole`.

[Regeln](../../tests/unit/CraftOS.Host.Tests/CustomerRuleTests.cs) · [API, Rechte und Journal](../../tests/integration/crm_smoke.py) · [Browser](../../tests/e2e/customers.spec.ts) · [Sicherung](../../tests/integration/recovery_smoke.py)

## Ergebnis und Grenzen

49 .NET-Tests, 77 Projekttests, 33 Architekturtests und vier Tests der kompilierten Modulgrenzen bestanden. Acht Vitest-Fälle, beide Typprüfungen, Release-Build und sechs Designprüfungen waren erfolgreich. Chromium speicherte zwei Kontakte, öffnete das Profil erneut, korrigierte einen Kontakt, verknüpfte einen bestehenden Kontakt und erhielt den Entwurf nach einer doppelten Nummer. Archiv und Reaktivierung sowie die automatisierte Prüfung der Barrierefreiheit im Profil bestanden. Beim manuellen Durchgang mit einem Geschäftskunden und einem Kontakt gab es bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung keine horizontalen Überläufe oder Konsolenfehler. Die Wiederherstellung verglich 42 Tabellen, 25 Mandanten und drei Objekte. Auch der zeitpunktbezogene Wiederanlauf bestand.

Der Kundenstamm gilt mandantenweit. Die zugehörigen Kontaktdaten sind getrennt freizugeben. Adressen und Geschäftsrollen folgen in P02-02. Archivieren erhält die Daten. Eine produktive Datenschutz- oder Löschfreigabe wird aus diesem technischen Nachweis nicht abgeleitet.

## Ergänzung zur Kundensuche am 21.12.2026

Für [#165](https://github.com/rygos/CraftOS/issues/165) bestanden beide [Browserfälle](../../tests/e2e/customers.spec.ts) zweimal mit jeweils frischer Datenbank. Der neue Fall prüft 27 aktive Geschäftskunden und fünf Kontrollfälle in einem eigenen Testmandanten. Nach den ersten 25 Treffern ergänzt „Weitere Kunden laden“ genau zwei weitere in der Reihenfolge der Kunden-IDs. Die Nummernsuche ersetzt die Liste durch einen Treffer. Im Archiv bleibt bei kombinierter Suche nach Nummer und Kundenart nur der passende Geschäftskunde sichtbar.

Die gezielte Prüfung lief mit dem gebauten Webclient, dem ASP.NET-Core-Host, dem Migrator, lokalem PostgreSQL 18.7 und Playwright mit Debian Chromium 156. Der vollständige Compose-Lauf stand lokal mangels Podman aus.
