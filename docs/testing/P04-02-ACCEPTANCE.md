# P04-02 · Bestellwesen

[Issue #121](https://github.com/rygos/CraftOS/issues/121) · [Anleitung](../user/BESTELLUNGEN.md) · [Bestellungen V1](../api/BESTELLUNGEN-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Vom Bedarf zur Bestellung | Bestanden. REQ-M07-L524. Zwei gleichzeitige Eingaben mit derselben Kennung lieferten denselben Bedarf. Eine geänderte Menge mit dieser Kennung wurde abgewiesen. Auch ein zweiter Bestellversuch konnte den Bedarf nicht erneut binden. |
| Einzelbestellung und Sammelbestellung | Bestanden. REQ-M07-L525. Ein Lagerbedarf von 4 Stück zu 10 EUR und 12 m Planmaterial zu 5 EUR ergaben bei 7,50 % Rabatt 37,00 und 55,50 EUR. Beide Ursprünge blieben unverändert erhalten. Eine fremde Position blieb offen. Einzelne Lager- und Projektbestellungen hatten jeweils die richtige Bestellart. |
| Freigabe der Fassung | Bestanden. REQ-M07-L526. Ohne Grenze und mit einer Grenze von 92,49 EUR scheiterte die eingeschränkte Freigabe über 92,50 EUR. Bei 92,50 EUR gelang genau eine von zwei gleichzeitigen Freigaben. Der Wechsel des Bestelldatums erzeugte erneut einen Entwurf. Nach einer Vertragsänderung war der Versand der alten Fassung gesperrt. |
| Übermittlung und Rückmeldung | Bestanden. REQ-M08-L555. Der Versand aus dem Entwurf scheiterte. Zwei zeitgleiche Sendeversuche ergaben einen Beleg für Fassung 2. Die Eingangsprüfung behielt Referenz und Prüfsumme. Die Antwort erforderte richtige Fassung, Lieferant, Referenz und Ereignisstand. Eine zweite Bestellung erhielt eine Ablehnung. |
| Bestellübergabe aus der Planung | Bestanden. REQ-M18-L932. Zwei zeitgleiche Übernahmen mit verschiedenen Aufrufkennungen ergaben dieselbe Position mit 12 m. Eine abweichende Menge, eine alte Projektfassung und eine fehlende Freigabe wurden abgewiesen. Die Wiederholung nach der Bündelung verwies auf die bestehende Bestellung. |

Der [HTTP-Test](../../tests/integration/purchase_orders_smoke.py) hat am migrierten Host mit PostgreSQL zwei Konten, mehrere Mandanten und zwei Gesellschaften verwendet. Das zweite Konto konnte weder eine Grenze setzen noch den Versand auslösen und sah ausschließlich die zugeordnete Gesellschaft. Der Entzug des Vertragsleserechts sperrte die gespeicherten Bestellakten und entfernte den Menüeintrag. Die direkte Datenbankprobe lieferte zwei Sendebelege im richtigen Kontext und keine Zeilen bei anderer Gesellschaft oder anderer Operation.

Der Übertragungsbeleg enthielt die vereinbarten Artikel, Mengen, Beträge und den Empfänger. Die eigene Berechnung der Prüfsumme über den Text stimmte überein. Kundenkennung, Projektkennung, Benutzerkennungen, Lagerkürzel und interner Vermerk wurden nicht übertragen. Der Übergang von 7,50 auf 10 % Rahmenrabatt änderte die einzelne Projektbestellung nach neuer Fassung von 37,00 auf 36,00 EUR.

## Bedienung

Der [Browsertest](../../tests/e2e/purchase-orders.spec.ts) hat zwei Lagerbedarfe über 2 und 4 Stück zu je 12,50 EUR in einer Bestellung über 75,00 EUR zusammengeführt. Im Freigabegrund löste Enter keine Übermittlung aus. Nach Tastaturbestätigung wurde die ausbleibende Empfangsbestätigung auf 320 Pixeln simuliert. Der anschließende Abgleich und die Lieferantenantwort behielten die Übertragungsreferenz. Im Netzwerk erschien genau ein Versand.

In der ersten Prüfung fiel auf, dass eine erneute Artikelsuche die bereits eingegebenen Werte verwerfen konnte. Nach der Korrektur blieben Lager, Menge, Einheit, Einzelpreis und Termin mit nur einer Abfrage erhalten. Ein Lieferantenwechsel entfernte die vorherige Artikelzuordnung. Die Arbeitslisten stehen bei 1920 Pixeln nebeneinander und auf schmalen Geräten untereinander. Die Browserprobe prüft die Anordnung der beiden Bereiche.

Die ergänzende Sicht- und Bedienprüfung umfasste 27 Fälle in beiden Farbschemata bei 390, 1440 und 1920 Pixeln sowie zwölf weitere Zustände. In allen 174 Zuständen gab es weder horizontalen Überlauf noch automatisierte axe-Befunde. Die Warnungen in 39 Zuständen bezogen sich auf die für Hilfstechnik erhaltenen Tabellenüberschriften. Die sichtbaren Kartenbeschriftungen lagen frei. Chromium zeigte bei 200 % Browserzoom Auswahltext und Bestellpositionen in beiden Farbschemata. Bei angehaltenen Anfragen blieben Position, Abmessungen und Fokus der Schaltflächen stabil. Nach einem Verbindungsfehler blieb der Freigabegrund erhalten.

## Technische Prüfungen am 18.12.2026

- Projektbaseline, 79 Projekt- und 41 Architekturtests, vier Prüfungen der kompilierten Modulgrenzen, Workflow und Feature-Backlog.
- Gesperrte Paketstände, NuGet-Prüfung, Release-Build, 375 .NET-Tests ohne Fehler und Modellabgleich aller 13 Datenbankkontexte.
- Web-Build, Typprüfungen, 55 Vitest-Fälle, acht Designprüfungen und gesonderter End-to-End-Test der Bestellung nach den Korrekturen.
- [Host und Migration](../../tests/integration/host_smoke.py) mit Browser, Anmeldeanbietern, verschlüsselter Sicherung, Wiederherstellung und Flutter. Alle 48 Browserprüfungen nach der Migration und die Einzelprüfungen vor Migration und für Anbieter bestanden. Die Wiederherstellung umfasste 140 Tabellen, darunter zehn befüllte Einkaufstabellen, und 32 Objekte. Auch die zeitpunktgenaue Wiederherstellung wurde mit positiven und negativen Fällen geprüft.
- Flutter-Analyse, Tests und Linux-Release-Build. Lokaler Monitoring-Test, Datenbankproben, Prüfungen der Abhängigkeiten und der Entwicklungsimages.

## Grenzen

Der Versand endet im Testpostfach. Keine reale Bestellung, keine externe Lieferantenbestätigung und keine Produktivfreigabe. Die Materialquelle ist die Projektakte. Der Anschluss an die spätere Fachplanung bleibt P10 zugeordnet. Automatische Bestellvorschläge folgen in P04-03. Reale Geräte und manuelle Screenreader-Prüfung bleiben gesondert nachzuweisen. Die lokalen Tests weisen keine erfolgreiche Ausführung auf GitHub nach. Siehe [BL-005](../project/BLOCKERS.md).
