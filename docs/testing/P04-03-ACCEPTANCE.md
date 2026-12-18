# P04-03 · Bedarfsermittlung

[Issue #123](https://github.com/rygos/CraftOS/issues/123) · [Anleitung](../user/BEDARFSERMITTLUNG.md) · [Bedarfsermittlung V1](../api/BEDARFSERMITTLUNG-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Lagerbezogene Schwellen und Bewegungen | Bestanden. REQ-M09-L572. Die Variante R-18 erhielt in zwei Lagern und zwei Gesellschaften unabhängige Bestände. Der zweite Zugang durfte die Schwellen nur in der eigenen Gesellschaft ändern. Zwei gleichzeitige Abgänge über 12 von 15 Stück ließen 3 Stück übrig. Eine Wiederholung des Zugangs erhöhte die Menge kein zweites Mal. Fehlerhafte Schwellen, eine fremde Variante und ein veralteter Stand blieben ohne Wirkung. |
| Automatische Vorschläge und kontrollierte Übernahme | Bestanden. REQ-M09-L573. Bei 15 Stück und einer Meldeschwelle von 10 erschien kein Vorschlag. Bei 3 Stück und einem Ziel von 24 waren es 21 Stück. Zwei parallele Übernahmen erzeugten einen offenen Bedarf und keine Bestellung. Eine unklare Sendung blieb vorgemerkt. Nach Abgleich standen 21 Stück im Zulauf, nach Ablehnung waren 21 erneut erforderlich. Fremde Einheiten und pausierte Schwellen sperrten die Übernahme. |

Der [HTTP-Test](../../tests/integration/inventory_smoke.py) hat gegen den migrierten Host mit PostgreSQL zwei Konten, mehrere Mandanten und zwei Gesellschaften verwendet. Nach Entzug des Leserechts verschwand der Arbeitsbereich. Die Datenbank lieferte die beiden Bewegungen der geprüften Position nur im richtigen Kontext. Die Liste ergab über zwei Seiten 25 und eine weitere Position. Der Verlauf zeigte die Fassungen der Schwellen und die Zu- und Abgänge in absteigender Folge.

Im [Einkauf](../user/BESTELLUNGEN.md) blieb der Bezug zur Bestandsposition über die Bündelung hinaus prüfbar. Die Wiederholung lieferte die zugehörige Bestellung zurück. Zwei konkurrierende Übernahmen mit unterschiedlichen Aufrufkennungen deckten die Lücke nur einmal. Die Antwort der Bedarfsermittlung enthielt keine Lieferantenpreise.

## Bedienung

Der [Browsertest](../../tests/e2e/inventory.spec.ts) hat ein Lagerkonto eingerichtet, 15 Stück zu- und 12 abgebucht, die Vorschläge aus- und wieder eingeschaltet und die verbleibenden 21 Stück an den Einkauf übergeben. Nach einer simulierten Verbindungsunterbrechung blieb der eingegebene Preis erhalten. Der Abgleich ermittelte die bereits vorgemerkte Menge. Im Netzwerk erschien eine Übernahme. Unter Bestellungen stand ein offener Bedarf ohne Bestellentwurf.

In der Bedienprüfung verwarf eine Aktualisierung zunächst einen noch nicht angewendeten Filter. Nach der Korrektur blieben Eingabe und angewandter Filter beim Aktualisieren und Nachladen getrennt. In der schmalen Ansicht verschob eine Rückmeldung nach Verbindungsabbruch die Schaltfläche. Der Test vergleicht jetzt Position und Maße vor und nach dem Fehler. Markierter Text nutzt die gemeinsamen Designfarben.

Die ergänzende Prüfung umfasste 23 Fälle in beiden Farbschemata bei 390, 1440 und 1920 Pixeln und 13 weitere Zustände einschließlich 320 Pixeln, Tastaturbedienung und angehaltener Anfragen. Alle 151 Zustände blieben ohne horizontalen Überlauf und ohne automatisierte axe-Befunde. Die Hinweise in 30 Zuständen betrafen die für Hilfstechnik erhaltenen Tabellenüberschriften. Die sichtbaren Kartenbeschriftungen lagen frei. Acht Aufnahmen dokumentieren den tatsächlichen Chromium-Browserzoom und die Textauswahl.

## Technische Prüfungen am 18.12.2026

- Projektbaseline, 79 Projekt- und 42 Architekturtests, vier Prüfungen der kompilierten Modulgrenzen, Workflow und Feature-Backlog.
- Gesperrte Paketstände, NuGet-Prüfung, Release-Build, 389 .NET-Tests ohne Fehler und Modellabgleich aller 14 Datenbankkontexte.
- Web-Build, Typprüfungen, 57 Vitest-Fälle, acht Designprüfungen und gesonderter End-to-End-Test der Bedarfsermittlung nach den Korrekturen.
- [Host und Migration](../../tests/integration/host_smoke.py) mit Browser, Anmeldeanbietern, verschlüsselter Sicherung, Wiederherstellung und Flutter. Alle 49 Browserprüfungen nach der Migration und die Einzelprüfungen vor Migration und für Anbieter bestanden. Die Wiederherstellung umfasste 144 Tabellen einschließlich der drei befüllten Bestandstabellen und 32 Objekte. Auch die zeitpunktgenaue Wiederherstellung wurde mit positiven und negativen Fällen geprüft.
- Flutter-Analyse, Tests und Linux-Release-Build. Lokaler Monitoring-Test, Datenbankproben, Prüfungen der Abhängigkeiten und der Entwicklungsimages.

## Grenzen

Das Lagerkürzel bezeichnet die Bestandsgruppe einer Gesellschaft. Die Struktur aus Lagerort und Platz folgt in P04-04. Reservierungen sind bis P04-06 null. Wareneingänge aus Bestellungen folgen in P04-07. Es erfolgt keine automatische Bestellung und keine externe Zustellung. Reale Geräte und manuelle Screenreader-Prüfung bleiben gesondert nachzuweisen. Die lokalen Tests weisen keine erfolgreiche Ausführung auf GitHub nach. Siehe [BL-005](../project/BLOCKERS.md).
