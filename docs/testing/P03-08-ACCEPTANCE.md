# P03-08 · Nachtragsmanagement

17.12.2026 · [Issue #101](https://github.com/rygos/CraftOS/issues/101) · [Bedienung](../user/NACHTRAEGE.md) · [Vertrag V1](../api/CONTRACTS-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Nachtrag und Kundenentscheidung | Bestanden. REQ-M03-L409. Im isolierten HTTP-Test wurde ein Hallentor um eine Lichtschranke ergänzt. Der Nettobetrag änderte sich bei Annahme von 10.000 auf 11.500 EUR, der Termin um acht Tage. Ein Entwurf, eine Ablehnung und ein Rückzug ließen den bisherigen Stand erhalten. Andere Konten und ein neu freigegebener Vorgang erhielten keinen Zugriff auf die erste Vorlage. |
| Vertragsgrundlage und ältere Stände | Bestanden. REQ-M03-L410. Der übernommene Auftrag führte ausschließlich die angenommenen Positionen über 1.251,75 EUR. Eigene Betragszeilen wurden abgewiesen. Beim Direktauftrag blieben die erste Fassung, die Vorgänger-ID, der genaue Vergleich, die Antwort, Konto und Zeitpunkt nachvollziehbar. Zwei gleichzeitige Annahmen ergaben nur einen Folgestand. Bei gleichzeitigem Rückzug und Ablehnung war genau eine Aktion erfolgreich. Beide Sichten ergaben denselben Zustand. |
| Einbehalt, Bürgschaft und Zahlung | Bestanden. REQ-M03-L418. Ein Einbehalt von 1.500 EUR reduzierte den offenen Betrag auf 10.000 EUR. Nach dem regulären Eingang waren 0 EUR offen. Zu kurze, zu niedrige, abgelaufene und zukünftige Bürgschaften scheiterten. Erst nach unabhängiger Ablösung standen wieder 1.500 EUR offen. Die Zahlung über ein anderes Konto glich sie aus. Unberechtigte konnten die Abschrift nicht lesen. Eigene Freigabe, doppelte Belege und vorzeitige Rückgabe scheiterten. |
| Datenhaltung | Bestanden. Ohne Zugriffskontext blieben Journal und Urkundentabelle unsichtbar. Die Laufzeitrolle konnte bestehende Einträge nicht ändern. Die Ausweitung von Rechten an jeder der neuen Tabellen verhinderte Betriebsbereitschaft und Rolleninitialisierung. Die geprüfte Wiederherstellung schloss beide befüllten Tabellen ein. |

[Regeln und Betragsgrenzen](../../tests/unit/CraftOS.Host.Tests/ContractTests.cs) · [Portal und Vertrag](../../tests/integration/contract_smoke.py) · [Übernahme](../../tests/integration/order_document_smoke.py) · [Sicherheiten](../../tests/integration/contract_security_smoke.py) · [Browser](../../tests/e2e/contracts.ts) · [Zeilenvergleich und Beträge](../../apps/web/src/contracts.test.ts)

## Browser und Bedienung

Die von der Vorversion aktualisierte, getrennte Testinstallation enthielt eine Projektakte mit zwei Teilaufträgen. Im ersten Fall nahm das Kundenkonto im schmalen Browserfenster einen zusätzlichen Waschplatz für 1.500 EUR an. Die Stammdaten des Vertrags enthielten anschließend 12.150 EUR netto und den 30.12.2026. Über **Verlauf** ließen sich die alte Vereinbarung über 10.650 EUR zum 24.12.2026 und die neue Fassung mit Antwort öffnen.

Im zweiten Fall prüfte eine andere Person die Abschrift am Mobilbildschirm und löste den Einbehalt von 400 EUR ab. Die Prüfung konnte die Auszahlung nicht selbst bestätigen. Erst der getrennte Beleg im Betrieb erhöhte die erfassten Eingänge von 7.600 auf 8.000 EUR und senkte den offenen Betrag wieder auf 0 EUR.

Bei 320, 390, 820 und 1.440 CSS-Pixeln und in beiden Farbschemata wurde in den untersuchten Ansichten kein horizontaler Überlauf festgestellt. Eine abgeschnittene Laufzeit im schmalen Auswahlfeld führte zur zusätzlichen Darstellung der vollständigen Laufzeit im Formular. Neue, geänderte und entfallene Zeilen haben Textmarkierungen. Beim Wechsel der Entscheidung wird das Häkchen zurückgesetzt. Die automatisierten A/AA-Prüfungen meldeten keine Verstöße. Für teilweise verdeckte Texte blieb die Kontrastregel in einzelnen gescrollten Ansichten unbestimmt. Geräte- und manuelle Screenreader-Prüfung bleiben getrennt.

## Prüfstand

- Release-Build und 257 .NET-Tests erfolgreich, elf EF-Modellvergleiche ohne ausstehende Änderungen. Architekturprüfung mit 31 Projekten, 81 Referenzbeziehungen und vier kompilierten Proben bestanden.
- 32 Webtests, Typprüfung von Web und Browserabläufen, Produktionsbuild und acht Designprüfungen erfolgreich. Die Diagnostik meldete für 15 geänderte TypeScript-Dateien keine Fehler.
- Der gemeinsame HTTP-Test verwendete zuerst zwei zusätzliche Kontoaktivierungen und erreichte das Anmeldelimit. Mit denselben beiden persönlichen Testkonten für zwei unterschiedliche Mandanten bestand der Lauf mit 948 Prüfungen. Die Anwendungslimits blieben unverändert.
- Der vollständige Lauf mit `--browser --providers --recovery --flutter` bestand ebenfalls alle 948 Prüfungen. Die Wiederherstellung verglich 116 Tabellen, 55 Mandanten und 27 Objekte. Chromium bestand 1/37/1 Fälle vor und nach der Migration sowie mit Testanbieter. Auch der Flutter-Verbindungstest war erfolgreich.

## Betrieb und Grenzen

[Rollen und Migration](../operations/LOCAL-BACKEND.md) und [Wiederherstellung](../operations/RECOVERY.md) betreffen das Vertragsjournal und die Urkundenabschriften. Die Freigabe dokumentiert die Portalentscheidung über die bezeichnete Fassung. Vertragsform und Vertretungsbefugnis sind nicht fachlich abgenommen. Eine Abschrift ersetzt das verwahrte Original nicht. Die Beträge sind Nettovertragswerte ohne automatische Buchung, Bankbewegung oder Prüfung von Steuern, Fälligkeit und Sicherungsanspruch. Projektfristen und bereits ausgestellte Bestätigungen werden nicht automatisch geändert. Keine Produktionsfreigabe.
