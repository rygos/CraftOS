# P03-01 · Kalkulationsengine

17.12.2026 · [Issue #83](https://github.com/rygos/CraftOS/issues/83) · [Bedienung](../user/KALKULATION.md) · [Rechenregel](../api/CALCULATIONS-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Kostenarten | Bestanden. REQ-M02-L381. Material, Lohn, Fahrt, Fremdleistung und fixe Gemeinkosten im selben Fall. Beide Mengen mit einer unabhängigen Dezimalrechnung, der Engine und dem laufenden Dienst verglichen. |
| Zuschlagsfolge | Bestanden. REQ-M02-L382. Gemeinkosten auf direkte Kosten, Risiko auf die Verrechnungsbasis, Gewinn auf Basis und Risiko, Rabatt zuletzt. Alle Zwischensummen und centgenaue Verteilung geprüft. |
| Sätze und Mindestmarge | Bestanden. REQ-M02-L383. 63 statt 54 EUR je Stunde bei unveränderten 35 EUR Kosten. 25 % exakt genügen. Ein Cent mehr Kosten sperrt auch bei identischer gerundeter Prozentanzeige. Bei höherer Vorgabe bleibt die bisherige Fassung unverändert. |
| Staffel und Rabatt | Bestanden. REQ-M02-L384. Staffel ab zehn einschließlich, Preiseinheit zehn, 5 % Schlussrabatt. Ungültige Preiseinheit, nicht steigende Grenzen und ungültige Vorgaben abgelehnt. Hoher Rabatt erzeugt einen gesperrten Stand ohne externe Ausgabe. |
| Automatischer Voranschlag | Bestanden. REQ-M02-L394. Bei fehlender Menge oder fehlendem Preis weder Teilsumme noch Kundendokument. Zwei Pakete, 50 m Material und zehn Stunden ergeben mit fester Leistungsfassung und Preisdatum 720,00 EUR. Externe JSON- und PDF-Ausgabe mit Annahmen, ohne internen Satz, Lieferantencode und Margenvorgabe. |
| Abschottung | Bestanden. Separates Voranschlagsrecht erlaubt keine internen Lesepfade. Ein internes Leserecht allein ohne Einkaufspreisrecht genügt nicht. Datenbankzugriffe ohne Kontext liefern je Tabelle null Treffer. Der externe Kontext liefert nur drei Voranschläge, keine Vorgabe und keine interne Berechnung. |
| Wiederholung und Konflikt | Bestanden. Wiederholung desselben Auftrags liefert die frühere Fassung. Geänderte Nutzlast unter gleicher ID scheitert. Zwei parallele Satzänderungen mit derselben Revision ergeben einmal 200 und einmal 409. |

## Unabhängige Sollrechnung

Die separate Rechnung mit Python `Decimal` und kaufmännischer Cent-Rundung verwendet 120 EUR für zehn Stück und ab zehn Stück 100 EUR für zehn. Die übrigen Ansätze sind 2 Stunden zu 35 EUR Kosten bzw. 63 EUR Verrechnung, 30 km zu 0,50 EUR, 42 EUR Fremdleistung und 8 EUR feste Gemeinkosten. Die Mindestmarge beträgt 25 %.

| Stufe | 9 Stück | 10 Stück |
| --- | ---: | ---: |
| Material | 108,00 | 100,00 |
| Direkte Kosten | 235,00 | 227,00 |
| Gemeinkosten zusätzlich 10,5 % | 24,68 | 23,84 |
| Selbstkosten einschließlich 8,00 fix | 267,68 | 258,84 |
| Verrechnungsbasis | 323,68 | 314,84 |
| Risiko 3,5 % | 11,33 | 11,02 |
| Gewinn 17,5 % | 58,63 | 57,03 |
| Vor Rabatt | 393,64 | 382,89 |
| Rabatt 5 % | 19,68 | 19,14 |
| Gesamt netto | 373,96 | 363,75 |
| Nach Kosten und Risiko | 94,95 | 93,89 |
| Marge | 25,3904 % | 25,8117 % |

Der zweite Referenzfall verwendet zwei Pakete mit jeweils zwei Rollen zu 12,5 m und 25 Leistungen zu je 12 Minuten. Für 25 m gilt ein Einkaufspreis von 50 EUR mit 10 % Nachlass. Damit ergeben sich 90 EUR für das Material, 350 EUR interne Lohnkosten und 630 EUR verrechnete Arbeit. Die [HTTP-Probe](../../tests/integration/calculations_smoke.py) prüft den Preisbezug und das extrahierte Kundendokument. Die Sichtprüfung der gerasterten PDF-Seite zeigt den Artikelnamen, die rechtsbündigen Posten 90,00 und 630,00 EUR, die Summe und den Preisstand 04.03.2026. Keine Angebotsannahme.

## Gesamtlauf und Bedienung

194 .NET-Tests und 771 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 30 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 103 Tabellen, 51 Mandanten und 25 Objekte.

Die [13 gezielten Fälle](../../tests/unit/CraftOS.Host.Tests/CostCalculationTests.cs) und die 20 gezielten HTTP-, PDF- und Datenbankprüfungen sind in den Summen enthalten. Die Architekturprüfung umfasst 31 Projekte und 79 Kanten. Die kompilierten Gegenproben haben alle vier Tests bestanden.

Der [Chromium-Test](../../tests/e2e/activities.spec.ts) hat einen unvollständigen Stand gespeichert, daraus mit korrigiertem Preis, Staffel und eigenem Stundensatz eine Fassung über 226,00 EUR erzeugt und die PDF-Datei heruntergeladen. Der frühere Stand blieb unvollständig und fehlte in der externen Liste. Automatische A/AA-Prüfung bei 320 CSS-Pixeln. Sichtprüfung des internen Ergebnisses in heller und dunkler Darstellung bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf oder Konsolenfehler. Manuelle Screenreader-Prüfung offen.

## Migration, Wiederherstellung und Rückfall

Vor dem Upgrade lieferte die neue Route 404. Nach `CalculationLedger` waren die verglichenen Organisationsdaten, Kontakte, Objektstruktur, Preise, Stücklisten, beide Protokollversionen, beide Suchabschnitte, Briefvorlage, Zusammenführung und Importbezüge unverändert. Alle 19 geprüften Rechtefunktionen lieferten wahr. Die erste Sicherungsprobe stoppte an einer zweiten Liste erlaubter Schemanamen. Die Ermittlung und die Prüfung verwenden nun dasselbe Schema-Verzeichnis. Die erneute Probe umfasst belegte Tabellen für Vorgaben, Berechnungen und Voranschläge.

Vor dem Wechsel Datenbank, Konfiguration und Objekte gemeinsam sichern. Den Rollenabgleich vor der Migration ausführen. Bei einem Fehler Schreibzugriffe anhalten, den letzten geprüften Satz mit passender Anwendung separat wiederherstellen und zwischenzeitliche Änderungen abgleichen. Eine Rückmigration würde die neuen Rechenstände verlieren. Falsche Sätze durch eine neue begründete Vorgabe korrigieren. Keine steuerliche, kaufmännische oder produktive Freigabe.
