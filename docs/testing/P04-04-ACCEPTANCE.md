# P04-04 · Lagerstruktur

[Issue #125](https://github.com/rygos/CraftOS/issues/125) · [Anleitung](../user/LAGERSTRUKTUR.md) · [Lagerstruktur V1](../api/LAGERSTRUKTUR-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Lagertypen und Zuordnung | Bestanden. REQ-M09-L569. Im Hauptlager, Außenlager, Fahrzeuglager und Baustellenlager wurden getrennte Mengen derselben Variante gebucht. Niederlassung, Fahrzeugkennung und Baustellenangabe blieben sichtbar. Falsche Zuordnungen und ein Platz aus einem anderen Lager wurden abgewiesen. |
| Lagerorte und Plätze | Bestanden. REQ-M09-L570. Ein Ort erhielt zwei Plätze, ein anderer Ort einen gleich bezeichneten Platz. Weder ein doppeltes Platzkürzel am selben Ort noch eine Entnahme vom leeren Nachbarplatz war zulässig. Die Zuordnung des älteren Kürzels ließ den Saldo von zehn Stück und die wiederholte Buchungskennung unverändert. |
| Stoff- und Platzfreigabe | Bestanden. REQ-M09-L581. Die Einlagerung scheiterte bei fehlender Information, fehlender Freigabe und gesperrtem Platz. Sechs Einheiten wurden mit Stoffrevision 3 und Platzrevision 1 gebucht. Die nächste Fassung sperrte weitere Zugänge auch in Konsignation. Zwei Einheiten konnten ausgegeben werden. Unbefugte Pflege und Freigabe blieben gesperrt. |
| Konsignation und Eigentumswechsel | Bestanden. REQ-M09-L582. Acht gelieferte Stück änderten den Eigenbestand und den Nachschubvorschlag nicht. Nur eine von zwei gleichzeitigen Übernahmen über drei Stück gelang. Nach einer Rückgabe von einem Stück blieben am Platz 13 eigene und vier fremde Stück. Unbekannte oder nicht zugeordnete Lieferanten, ein falscher Platz und Überentnahme blieben ohne Wirkung. Ohne Lieferantenleserecht war nur die Fremdmenge sichtbar. |
| Bestände und Rechte je Niederlassung | Bestanden. REQ-M32-L1277. Dieselbe Variante in zwei Niederlassungen blieb getrennt. Weder fremde Mandanten und Gesellschaften noch ein unbekanntes Lager lieferten Bestände. Nach Lesefreigabe blieb Buchen gesperrt. Die Schreibzuordnung erlaubte den Zugang. Nach Entzug lieferten auch direkte Abfragen als Laufzeitrolle keine Konten, Schwellen oder Bewegungen. |

Die [Hostprüfung](../../tests/integration/warehouse_smoke.py) verwendet PostgreSQL mit getrennter Migrations- und Laufzeitrolle. In der Probe mit zwei parallelen Übernahmen kam genau eine 200 und eine 409 zurück. Ein zweiter Platz enthielt zwei eigene Stück, sodass 15 eigene Stück auf das gesamte Lager entfielen. Der [Browsertest](../../tests/e2e/warehouses.spec.ts) verwendete einen einzelnen Platz und keine anschließende Rückgabe. Dort standen nach der Übernahme 13 eigene und fünf fremde Stück, auch nach Rückkehr über die Bedarfsermittlung.

## Migration und Wiederanlauf

Vor und nach der Migration eines bereits befüllten lokalen Testsystems waren 65 Lagerkonten, 20 Buchungen, 75 Schwellenfassungen und 36 Bedarfe vorhanden. Die separate Wiederherstellungsprobe prüfte 150 Tabellen, 67 Mandanten und 32 Objekte mit den neuen Lagerdaten. [Wiederherstellung](../operations/RECOVERY.md#lagerplätze-und-eigentumsstände) und [Zugriffsgrenzen](../api/LAGERSTRUKTUR-V1.md#zugriffsgrenzen) sind dokumentiert.

## Bedienung

Der Browser legte Gesellschaft, Niederlassung, Lieferant, Artikel, Lager und Platz an. Nach einem unterbrochenen Aufruf blieben Menge und Grund erhalten. Die erneute Bestätigung übernahm drei Stück. Der Platzfilter blieb beim Wechsel zur Freigabe und zurück erhalten. Ohne freigegebene Information blieb der gekennzeichnete Artikel für den Zugang gesperrt. Die Anzeige des freigegebenen Stands wurde auch bei 320 Pixeln geprüft.

Die ergänzende Prüfung verwendete 29 Fälle in beiden Farbschemata bei 390, 1440 und 1920 Pixeln sowie 15 weitere Zustände mit 320 Pixeln, Tastaturbedienung und angehaltenen oder unterbrochenen Anfragen. Alle 189 Zustände blieben ohne horizontalen Überlauf und ohne automatisierte axe-Befunde. Die 63 Hinweise zur Überlagerung in 24 Zuständen betrafen die für Hilfstechnik erhaltene Kopfzeile der Tabelle. Sechs weitere Aufnahmen zeigten die Textauswahl bei 200 Prozent Browserzoom. Bei erneutem Eintritt und nach der Neuanmeldung waren die getrennten Mengen erhalten.

Der Vergleich der vorherigen Bedarfsermittlung umfasste 36 Zustände mit 54 Bildpaaren. Bei den 26 mobilen Paaren waren 22 pixelgleich. Vier Aufnahmen des laufenden Vorgangs wichen nach Entfernung des statischen Ladesymbols um 0,18 Prozent ab. Auf dem Desktop lag die größte Abweichung bei 0,89 Prozent der Bildpunkte, mit Schwerpunkt in der um den Eintrag **Lager** erweiterten Seitenleiste.

Die erste unabhängige Prüfung beanstandete eine nur farbige Platzauswahl und ein stehendes Ladesymbol. Der aktive Platz trägt jetzt ein Häkchen. Beim Drücken erscheint eine Umrandung. Während der Buchung und des Ladens benennt die Oberfläche den laufenden Vorgang. Die erneute Aufnahme umfasste 256 Bilder der 189 Zustände, die sechs Zoomansichten und sechs weitere Bilder mit langen Bezeichnungen bei 320 Pixeln. Im hellen und dunklen Modus erreichten die Platzhalter Kontrastverhältnisse von 6,04 zu 1 und 8,73 zu 1. Für die Feldrahmen wurden 3,76 zu 1 und 4,36 zu 1 gemessen.

Beide unabhängigen Nachprüfungen für Gestaltung und Bedienung bestanden. In einer ergänzenden Probe erreichte die Leseanfrage die eingestellte Frist von zwölf Sekunden. Nach 12,4 Sekunden einschließlich der Bedienung zeigte der Browser „Abruf unterbrochen. Versuchen Sie es erneut.“ an. Der Fokus blieb auf dem Lager. Die Wiederholung öffnete das Lager. Die Einfügemarke entsprach in beiden Modi der Textfarbe, die nativen Bildlaufleisten verwendeten das jeweilige Farbschema.

## Technische Prüfungen am 18.12.2026

- Projektbaseline, 79 Projekt- und 42 Architekturtests, vier Prüfungen der kompilierten Modulgrenzen, Workflow und Feature-Backlog.
- Gesperrte Paketstände, NuGet-Prüfung, Release-Build, 403 .NET-Tests ohne Fehler und Modellabgleich aller 14 Datenbankkontexte. Der [Regeltest](../../tests/unit/CraftOS.Host.Tests/WarehouseTests.cs) und die Hostprüfung umfassen mehrzeilige Sicherheitsinformationen.
- Web-Build, Typprüfungen, 60 Vitest-Fälle, acht Designprüfungen und eigener Lagerablauf gegen die laufende Anwendung.
- [Host und Migration](../../tests/integration/host_smoke.py) mit Browser, Anmeldeanbietern, verschlüsselter Sicherung, Wiederherstellung und Flutter. Alle 50 Browserprüfungen nach der Migration und die Einzelprüfungen vor Migration und für Anbieter bestanden. Die zeitpunktgenaue Wiederherstellung wurde gesondert geprüft.
- Flutter-Analyse, Tests und Linux-Release-Build. Lokaler Monitoring-Test, Datenbankproben, Prüfungen der Abhängigkeiten und der Entwicklungsimages.

## Grenzen

Die Standortbezeichnung am Fahrzeug und auf der Baustelle dient der Identifikation. Umlagerung, Bewertung und Auftragsbezug folgen in P04-05, Kommissionierung in P04-06, Bestellabgleich beim Wareneingang in P04-07 und Fahrzeugnachschub in P04-10. Die Prüfmuster belegen weder eine stoffliche Eignung noch eine betriebliche Freigabe. Echte Geräte und manuelle Screenreader-Prüfung bleiben gesondert nachzuweisen. Lokale Prüfungen dokumentieren keinen erfolgreichen GitHub-Lauf. Siehe [BL-005](../project/BLOCKERS.md).
