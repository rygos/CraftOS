# P04-05 · Bestandsbewegungen

[Issue #127](https://github.com/rygos/CraftOS/issues/127) · [Anleitung und Rechenbeispiel](../user/BESTANDSBEWEGUNGEN.md) · [API](../api/BESTANDSBEWEGUNGEN-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Ein-, Ausgang und Umlagerung | Bestanden. REQ-M09-L571. Zwei Zugänge über 10 und 15 m, eine Umlagerung von 12 m in den Wagen und eine Auftragsausgabe von 4 m ergaben dort 8 m. Ziel ohne Recht, falsche Variante, andere Einheit und veraltete Zielsequenz ließen den Quellsaldo unverändert. Im selben Konto erzeugte der Platzwechsel ein konsistentes Paar. |
| Journal und Korrekturen | Bestanden. REQ-M09-L577. Die Journalabfrage führte von der Ausgabe über die Zielbuchung zu beiden Zugängen. Frühere Bewegungen erschienen beim Weiterblättern genau einmal. Eine Gegenbuchung zum falschen Zugang stellte Menge und Wert wieder her. Nach einer Gegenbuchung zur Ausgabe war keine zusätzliche Rücknahme möglich. |
| Wert am Stichtag | Bestanden. REQ-M09-L578. FIFO am Platz ordnete der Umlagerung 10 m zu 2,50 EUR und 2 m zu 3,40 EUR zu. Nach der Ausgabe blieben 21,80 EUR im Wagen. Preisrevisionen blieben erhalten. Ein früherer Stichtag schloss spätere Buchungen aus. Bei fehlendem Preis oder fehlender Sicht auf den Ursprung blieb die Gesamtsumme offen. |
| Serie und Charge | Bestanden. REQ-M09-L579. Die Suche nach einem Auftrag führte über Seriennummer und Charge bis zum ursprünglichen Zugang. Fehlende Pflichtangaben und eine doppelte Serie in einem nicht einsehbaren Lager wurden abgewiesen. Im Browser übernahm die Eingabetaste die Charge KI-42 vom hinterlegten Barcode. |
| Restmaterial zum Auftrag | Bestanden. REQ-M09-L580. Die Rücknahme von 2 m auf einen anderen Platz stellte die ursprünglichen Preise wieder her. Das Journal wies noch 2 m als rückgabefähig aus. Falsche Einheit, fremder Auftrag und Übermenge scheiterten. Zwei gleichzeitige Rücknahmen an verschiedenen Lagern überschritten die Ausgabemenge nicht. |
| Wiederholung und Konkurrenz | Bestanden. REQ-M09-L585. Eine wiederholte Ausgabe und eine doppelt gesendete Umlagerung belasteten den Bestand jeweils einmal. Zwei gleichzeitige Reservierungen über je 9 von 15 m ergaben genau eine Zusage. Eine Teilfreigabe ließ sich ohne doppelte Wirkung wiederholen. Die Bedarfsermittlung berücksichtigte die gebundene Menge. |

Eine zusätzliche Gegenprobe nahm dieselbe Aufrufkennung zunächst für eine Reservierung und danach für einen eigenständigen Abgang. Vor der Korrektur erschien der Abgang beim reservierenden Auftrag. Jetzt scheitert die Wiederverwendung in beiden Richtungen, auch für eine Freigabe. Geprüft wurden Buchungsfolge, verfügbare Menge und die leere Trefferliste zur Auftragsnummer.

Der [Hosttest](../../tests/integration/movement_smoke.py) prüfte die Bewegungen mit getrennten Benutzern in einer echten Testdatenbank. Die eingeschränkte Rolle sah bei einer Umlagerung nur den eigenen Teil. Weder die Kennung des fremden Lagerkontos noch sein Preis waren sichtbar. Direkte Leseversuche über die Laufzeitrolle lieferten ohne Zusatzrechte weder Einstandspreise noch Auftragsbezüge. Das reine Bewertungsrecht erlaubte keine Preisänderung.

## Migration und Wiederherstellung

Die Migration `20261218102613_MaterialJournal` bewahrte bei der Übernahme der bestehenden Testdaten unter anderem 90 Konten, 67 Bewegungseinträge, 100 Schwellenfassungen, 19 Lager und 27 Plätze. Die Wiederherstellungsprobe prüfte 155 Tabellen, 68 Mandanten und 32 Objekte. Die Laufzeitrolle konnte vorhandene Fassungen der fünf neuen Tabellen weder verändern noch löschen. Der Bereitschaftstest wies zusätzlich gewährte unzulässige Rechte zurück.

## Bedienung im Browser

Der [Browserablauf](../../tests/e2e/movements.spec.ts) verwendete einen eigenen Mandanten, ein hinterlegtes Etikett, zwei Plätze und einen Kundenauftrag. Die Anzeige wechselte nach Preiseingabe von „Offen“ auf 25,00 EUR. Nach Umlagerung, Ausgabe und Rücknahme waren noch acht der zehn Ventile vorhanden, im Gesamtwert von 20,00 EUR. Die kleinste getestete Breite betrug 320 CSS-Pixel.

Beim ersten Tastaturdurchgang verloren zwei ersetzte Schaltflächen den Fokus. Jetzt führen **Auftrag zuordnen** und **Herkunft anzeigen** zur Suche bzw. zur Ergebniszahl. Die Schaltfläche für die Auftragssuche erhält beim Entfernen der Zuordnung den Fokus zurück. Beim Einlesen eines Barcodes mit der Eingabetaste erhält ihn das erste übernommene Kennzeichen. Der Browsertest enthält alle vier Prüfungen.

Nach der Korrektur wurden 30 Situationen mit je zwei Farbschemata bei 390, 1440 und 1920 Pixeln sowie 18 weitere Zustände geprüft. Die 306 Aufnahmen und 16 zusätzlichen Bilder bei 200 Prozent Browserzoom wurden in zwei unabhängigen Durchgängen nach Gestaltung und Bedienung beurteilt. Beide bestanden. 46 Bildpaare dokumentierten die bisherigen Artikeldetails und Buchungen im Vergleich. Die 83 Überlappungshinweise in 29 Zuständen betrafen die für assistive Technik erhaltene, optisch ausgeblendete Kopfzeile. Kein sichtbarer Überlauf, keine zu kleinen Bedienelemente und kein automatischer axe-Befund in diesen Zuständen.

Die ergänzenden Prüfungen wechselten die Systemfarben bei ausgefüllter Umlagerung, unterbrachen die Anfrage und kontrollierten die Position der Taste davor, währenddessen und danach. Sie blieb 191 × 44 Pixel groß und behielt nach dem Fehler den Fokus. Gesperrte Steuerelemente erreichten für ihre Beschriftung in den beiden Modi Kontrastverhältnisse von 5,36 und 6,74. Die Texteingabe blieb erhalten. Abbrechen vor dem Buchen änderte den Bestand nicht. Bis zum Abschluss der Anfrage waren Bereichs- und Mandantenwechsel gesperrt. Der Wertabruf endete beim Zeitüberschreitungstest nach rund 12,4 Sekunden. Die Wiederholung gelang. Nach erneutem Anmelden zeigte der Artikel wieder 15 m und 49,20 EUR. Ein Neuladen fordert eine Anmeldung. Die private Detailauswahl hat keine eigene Adresse im Browserverlauf.

## Technische Prüfungen am 18.12.2026

- Projektbaseline, Projekt- und Architekturtests, vier Prüfungen der kompilierten Modulgrenzen, Workflow und Feature-Backlog.
- Release-Build, 415 .NET-Tests ohne Fehler oder Auslassung einschließlich der [Bestandsregeln](../../tests/unit/CraftOS.Host.Tests/MovementTests.cs), Modellabgleich aller 14 Datenbankkontexte und Paketprüfung.
- Web-Build, beide Typprüfungen, 64 Vitest-Fälle, acht Designprüfungen, Proxy und separate Browserläufe für Lagerstruktur und Material.
- [Hostlauf](../../tests/integration/host_smoke.py) mit Browser, Providern, Wiederherstellung und Flutter. Alle 51 Browserprüfungen nach der Migration und beide Einzelprüfungen vor Migration und für Provider bestanden. Datenbankproben, Wiederherstellung auf einen Zeitpunkt und lokales Monitoring wurden zusätzlich geprüft.
- Flutter-Analyse, Tests und Linux-Release-Build. Prüfungen der gesperrten Abhängigkeiten und Entwicklungsimages.

## Grenzen

Die Berechnung dient der internen Materialübersicht. Eine fachliche Abschlussbewertung, externe Geräte, reale Scanner und die manuelle Screenreader-Prüfung sind nicht belegt. Kommissionierung und Reservierungsoberfläche folgen in [P04-06](../project/BACKLOG.md#p04-06), Bestellabgleich und Qualitätsprüfung in P04-07. Lokale Nachweise belegen keine erfolgreiche Ausführung auf GitHub. Siehe [BL-005](../project/BLOCKERS.md).
