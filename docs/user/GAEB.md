# Leistungsverzeichnisse mit GAEB austauschen

[Angebote](ANGEBOTE.md) · [Beispieldatei Lesegarten](beispiele/Lesegarten.x83) · [Felder und Grenzen](../api/GAEB-V1.md) · [Prüfprotokoll](../testing/P03-15-ACCEPTANCE.md)

## Vom Leistungsverzeichnis zum Entwurf

1. **Angebote** öffnen und die Gesellschaft wählen. Unter **Leistungsverzeichnisse** zeigt jede Zeile den jüngsten gespeicherten Stand. Zum Einlesen **GAEB importieren** wählen.
2. Die [Testdatei](beispiele/Lesegarten.x83) lokal speichern, als **GAEB-Datei** auswählen und **Datei prüfen** drücken. Die Vorschau zeigt vier Positionen der Holzterrasse am Lesegarten. Noch wurde kein Entwurf angelegt.
3. Nach „Lärchendielen“ suchen. Unter „Außenanlagen“ und „Deck & Abschluss“ erscheint die Position **01.02.0010.A** mit **30,125 m²**. Bei ausgeblendeten Langtexten sucht das Feld weiterhin in der vollständigen Beschreibung. Auf dem Handy stehen Nummer und Menge oberhalb des Textes.
4. Zum Abbruch **Vorschau verwerfen** verwenden. **Als Entwurf übernehmen** speichert immer das vollständige Verzeichnis, auch bei aktiver Suche.
5. Mit **Aufmaß ändern** die Dielen auf **31,625 m²** setzen. Als Grund „Aufmaß nach Begehung“ eintragen und **Neuen Stand speichern** wählen. Über **Vorheriger Stand** und **Nächster Stand** die beiden Mengen vergleichen. Änderungen am jüngsten Stand bleiben unabhängig von der ursprünglichen Ausschreibung.

## Weitergeben oder kalkulieren

**X81 herunterladen** erzeugt eine Leistungsbeschreibung. **X83 herunterladen** erzeugt eine Angebotsaufforderung. Beide Aktionen exportieren den gerade geöffneten Stand in seiner ursprünglichen XML-Version. Zur Gegenprobe den Download wieder unter **GAEB importieren** prüfen. Für den Vergleich genügt die Vorschau. Die Ordnungszahlen einschließlich führender Nullen und Index, die Beschreibungen sowie die Einheiten und Mengen vergleichen. Technische Kennungen und der Prüfwert der Eingabe stehen unter **Herkunft und Prüfwert**. Die ursprüngliche Datei separat aufbewahren.

**Ins Angebot übernehmen** kopiert den jüngsten Stand in eine neue Variante. Kunde, Vorlage, Gültigkeit und Einzelpreise prüfen und ergänzen. Für das Beispiel ergeben vier Einzelpreise von je 2,00 EUR nach der Änderung **204,75 EUR netto**. Erst **Entwurf speichern** legt das Angebot an. Spätere Änderungen am Verzeichnis ändern das Angebot nicht. Vor Freigabe den vollständigen Leistungsumfang mit der Ausschreibung abgleichen. Eine Angebotsabgabe als X84 ist in diesem Paket nicht enthalten.

## Wenn etwas fehlt

- Fehlt der Einstieg, Gesellschaft, aktivierte Vorlagen, Angebotszugriff und **Leistungsverzeichnisse lesen** prüfen. Einlesen und Änderungen erfordern das Importrecht. Für Downloads gibt es ein eigenes Exportrecht. Für die Angebotskopie sind die bestehenden Rechte zum Erstellen erforderlich.
- Für den Import ein einfaches, unbepreistes X81 oder X83 in GAEB DA XML 3.3 oder 3.4 als UTF-8 verwenden. Maximal 1 MiB, 500 Normalpositionen, 250 Bereiche und fünf Bereichsebenen. Preisangaben, Sonderpositionen, Formatvorlagen und Anlagen werden nicht übernommen. Die ganze Datei wird in diesem Fall abgewiesen. Die Dateiendung allein ändert kein Austauschformat.
- Bei einer Meldung zur Gliederung erst die Ordnungszahlen und ihre Feldlängen im Quellsystem prüfen. Bei Mengen sind maximal drei Nachkommastellen zulässig. Im Formular sind Punkt und Komma möglich. Die XML-Datei verwendet einen Punkt.
- Ein Verzeichnis mit mehr als 60 Positionen, zu langen Angebotstexten oder einer nicht unterstützten Währung bleibt vollständig lesbar und exportierbar. Der Hinweis erklärt, warum die Angebotskopie nicht verfügbar ist.
- Bei konkurrierenden Änderungen das Verzeichnis neu öffnen, die gespeicherte Menge abgleichen und die eigene Änderung auf dieser Grundlage wiederholen.
