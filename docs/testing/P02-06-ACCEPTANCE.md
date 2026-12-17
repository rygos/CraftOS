# P02-06 · Preise, Einheiten und Konditionen

17.12.2026 · [Issue #69](https://github.com/rygos/CraftOS/issues/69) · REQ-M06-L503, L504, L510 und L513 · [Bedienung](../user/PREISE.md) · [API](../api/PRICING-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Preisverlauf | Bestanden. Einkaufsreihen je Lieferant und Verkauf getrennt. 27 Versionen in zwei Seiten ohne Duplikate. Bei zwei gleichzeitigen Änderungen derselben Ausgangsfassung genau ein Erfolg und ein Konflikt. Die ursprüngliche Fassung blieb einschließlich Zeitstempel erhalten. |
| Einheiten | Bestanden. Basiseinheit mit Faktor 1, Ring zu 12,5 m und Karton zu 50 m angelegt. Null, Negativwert, Überpräzision, Dezimalzahl als JSON-Zahl, unbekanntes Gebinde, zu große Menge und abweichende Währung abgewiesen. |
| Listenübernahme | Bestanden. Externe Artikelnummer und Variante für zwei Artikel aufgelöst. Eine fehlerhafte zweite Zeile veröffentlichte keinen Preis. Identische Wiedervorlage lieferte dieselbe Quittung, abweichender Inhalt mit gleicher ID und ältere Ausgaben wurden abgelehnt. Ab dem ersten Gültigkeitstag galt die neue Fassung. |
| Preisvergleich | Bestanden. Zwei Ringe mit insgesamt 25 m und 10 % Rabatt ergaben 1,80 EUR je m. Der Karton ergab 1,75 EUR je m. Die neue Liste mit 1,60 EUR je m änderte die Reihenfolge erst am 01.06.2026. Am Vortag blieb die alte Fassung abrufbar. Die Regeltests vergleichen auch enge Werte an der oberen Grenze und die kleinste darstellbare Kombination. |
| Zugriffe | Bestanden. Ein Verkaufsleser konnte weder Einkaufskonditionen noch Listen lesen oder Preise schreiben. Die Pflege des Artikelstamms allein berechtigte zu keiner Preisänderung. Der Entzug von Importrechten blockierte die Wiederholung. Der Verkaufsbereich der Datenbank sah 27 Verkaufsstände und keine Einkaufspreise oder Importbelege. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/PricingRuleTests.cs) · [Hostprüfung](../../tests/integration/pricing_smoke.py) · [Browserablauf](../../tests/e2e/catalog.spec.ts) · [Tabelleneingabe](../../apps/web/src/prices.test.ts)

121 .NET-Tests und 564 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 23 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 83 Tabellen, 34 Mandanten und 3 Objekte.

Vor dem Upgrade lieferte die Preisroute auf der befüllten Variante HTTP 404. Nach Bootstrap und PriceEditions waren die verglichenen Organisations-, Kunden-, Objekt-, Vertriebs- und Artikeldaten identisch. Hersteller, Lieferant, Merkmal, Etikett, Charge und Seriennummer blieben erhalten. Die zehn abgefragten Rechteprüfungen lieferten jeweils wahr. Der laufende Host meldete Bereitschaft. Vier neue Tabellen wurden im Wiederherstellungslauf einschließlich Import und Preisfassungen geprüft.

Der Chromium-Test bestätigte den Wechsel des preisgünstigsten Lieferanten nach Listenimport, die Vorversion und den unabhängigen Verkaufspreis. Die Stichtagsansicht hatte bei 320 CSS-Pixeln keine automatisiert erkannten A/AA-Verstöße. Manuelle Eingabe von 20 Stück für 113,50 EUR mit 5 % Rabatt ergab 5,39125 EUR je Stück. Keine Konsolenfehler oder horizontalen Überläufe bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung.

## Grenzen und Rückfall

Die Lieferantenliste wird per API oder Tabelle übergeben und nach festem Datum wirksam. Externe Lieferantenanfragen und Bestände bleiben P04-14 zugeordnet. Die Berechnung dokumentiert Nettopreise der Variante in einer Währung. Es gibt keine Beleg-, Steuer- oder Produktionsfreigabe. Die manuelle Screenreader-Prüfung bleibt offen.

Den geprüften Ausgangsstand sichern und den Bootstrap sowie den Migrator ausführen. Für einen Rückfall Anwendung und vollständige Sicherung vom gemeinsamen Ausgangsstand isoliert wiederherstellen. Eine Rückwärtsmigration würde die neuen Preisstände löschen.
