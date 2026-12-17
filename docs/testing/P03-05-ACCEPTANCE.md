# P03-05 · Auftragsumwandlung

17.12.2026 · [Issue #95](https://github.com/rygos/CraftOS/issues/95) · [Bedienung](../user/ANGEBOTE.md#aus-einer-annahme-einen-auftrag-anlegen) · [Schnittstelle](../api/ORDERS-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Auftragsumwandlung | Bestanden. REQ-M02-L396. Die angenommene englische Variante „Comfort“ aus Stand 2 über 1.640,00 EUR netto wurde ohne erneute Eingabe übernommen. Geprüft wurden Empfänger, ursprüngliche Anschrift „Am Speicher 17“, Texte, Ausstellungsdatum und Frist, Währung, Preis und Menge jeder gewählten Position sowie die enthaltene Paketsumme. Der interne Stand 3 mit 2.200,00 EUR blieb unberücksichtigt. |
| Auftragsgrundlage | Bestanden. REQ-M02-L398. Der Abruf über Angebots-ID und Revision lieferte denselben Stand wie der Abruf über Kunde und Auftrag. Die Datenbank enthält die eindeutige Verbindung zur Annahme mit Prüfsumme, Zeitpunkt und Variante. Die Kundenhistorie enthielt genau einen Eintrag. Der Nachweis im Portal blieb unverändert. |
| Parallelität und Wiederholung | Bestanden. Nach einer manuellen Nummer AU-000001 lieferten zwei gleichzeitige Übernahmen und der Wiederholungsaufruf denselben Auftrag AU-000002. Die zweite Annahme ergab AU-000003 mit dem zuständigen Mitarbeiterkonto. Ein erneuter Aufruf durch ein anderes berechtigtes Konto veränderte diesen Eintrag nicht. |
| Grenzen und Rechte | Bestanden. Falscher Mandant, falsche Gesellschaft, fremde Annahme, veränderter Kunde, selbst gesetzter Preis, Rücknahme, offene Freigabe und späterer Entwurf führten zu keinem neuen Auftrag. Reines Leserecht erlaubte keine Anlage. Gesonderte Prüfung des entzogenen Angebotsrechts und der Vorlage. Weder Kundenunterschrift noch interne Bezugsdaten waren in der Auftragsantwort enthalten. |
| Übersicht | Bestanden. Ein interner Folgeentwurf erhöhte die Zahl offener Angebote nicht. Ein solcher Entwurf wird in der Oberfläche eigens gekennzeichnet und lässt sich nicht für eine zweite Annahme freigeben. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/QuoteApprovalTests.cs) · [HTTP- und Datenbankprüfung](../../tests/integration/order_conversion_smoke.py) · [Browserablauf](../../tests/e2e/activities.spec.ts)

## Aktualisierung und Bedienung

In einer getrennten Installation mit 109 Angebotsfassungen zu 106 Angeboten wurde vor der Migration die Komfortausführung für 653,00 EUR netto am simulierten Handy angenommen. Nach dem Wechsel auf `AcceptedOrders` war der vollständige Annahmenachweis unverändert. Die neue Herkunftstabelle war leer. Der anschließende interne Entwurf erhöhte den Einzelpreis der letzten Leistung von 87,00 auf 112,00 EUR. Die Übernahme verwendete trotz des Entwurfs mit 678,00 EUR die fünf vereinbarten Leistungen zu 653,00 EUR.

Nach erneutem Start ergaben der Aufruf im Angebot und der Weg über die Kundenakte dieselben Auftragsdaten, dieselbe Nummer und dieselbe Annahme-ID. Chromium zeigte die Ansichten bei 320, 390, 820 und 1440 CSS-Pixeln ohne horizontales Überlaufen. Die Stichproben im hellen und dunklen Modus meldeten in den gewählten axe-Regeln keine Verstöße. Für beim Scrollen teilweise verdeckte Texte war die maschinelle Kontrastprüfung stellenweise unvollständig. Keine vollständige WCAG-, Screenreader- oder Geräteabnahme.

## Prüfstand

- Release-Build ohne Fehler, 222 erfolgreiche .NET-Tests, elf EF-Modellvergleiche, 31 Projekte, 81 Referenzbeziehungen und vier kompilierte Architekturproben. Isolierter Test der Angebotsabläufe mit 58 erfolgreichen Prüfungen.
- 20 Webtests, Web- und E2E-Typprüfung, Produktionsbuild und acht Designprüfungen erfolgreich.
- Der vollständige Hostlauf mit `--browser --providers --recovery --flutter` bestand 840 Prüfungen. Die Wiederherstellung verglich 107 Tabellen, 53 Mandanten und 25 Objekte. 1/36/1 Chromium-Fälle vor und nach der Migration sowie mit Testanbieter bestanden. Der Browser verfolgte den angenommenen Stand mit 286,00 EUR trotz des neuen Entwurfs mit 301,00 EUR von der Übernahme bis zum Aufruf in der Kundenakte.
- 79 Projekttests, 39 Architekturtests, Baseline, Backlog, Workflow und Quellscan bestanden. Der Testgraph berücksichtigt den Übergang von Projects zu Sales.Contracts. Direkte Verbindungen zur Sales-Implementierung und zur Datenhaltung werden weiterhin abgewiesen.

## Betrieb und Grenzen

Vor der Migration Rollen, Daten, Konfiguration, Schlüssel und Objekte gemeinsam sichern. Beim Rückfall den dazu passenden Anwendungssatz mit der isolierten [Wiederherstellung](../operations/RECOVERY.md) prüfen. Eine Rückmigration würde die Herkunftseinträge entfernen. Seit der Sicherung erfasste Aufträge gesondert abgleichen.

Die Auftragsgrundlage enthält die vereinbarten Nettobeträge. Sie erstellt keine Rechnung, schließt keinen Nachtrag und versendet keine Bestätigung. Konfigurierbare Auftragsnummern und die Bestätigung folgen in [P03-06](../project/BACKLOG.md#p03-06). Fachliche, steuerliche und produktive Freigaben bleiben offen.
