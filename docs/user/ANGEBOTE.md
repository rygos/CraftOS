# Angebote erstellen und vergleichen

[Kalkulation](KALKULATION.md) · [Vorlagen](VORLAGEN.md) · [Schnittstelle](../api/QUOTES-V1.md) · [Abnahme](../testing/P03-02-ACCEPTANCE.md)

## Gesellschaft und Texte vorbereiten

1. Im gewünschten Mandanten die Gesellschaft einrichten, das Vorlagenmodul aktivieren und einen Briefkopf erfassen. Unter **Dokumentvorlagen** eine deutsche Vorlage veröffentlichen. Die Wortmarke, Akzentfarbe und das optionale Firmenlogo werden in das Angebot übernommen. Das Logo als PNG wählen. Die Vorschau zeigt die auf weißer Fläche eingepasste Grafik.
2. Für feste Texte den Vorlagentext oder veröffentlichte eigene Felder nutzen. `{{feld.SERVICE}}` setzt beispielsweise den freigegebenen Wert des Felds SERVICE ein. Mit `{{text}}` bleibt Platz für eine Nachricht je Angebot. Eingeschränkte oder gesperrte Werte können nicht in ein Angebot übernommen werden.
3. Für eine englische Ausgabe eine eigene Vorlage mit übersetzten Texten veröffentlichen. Falls beide Fassungen gleich aussehen sollen, dieselbe Wortmarke, dasselbe Logo, dieselbe Farbe und denselben Briefkopf verwenden. Texte und Feldwerte übersetzt die Anwendung nicht automatisch.
4. Im **Kundenstamm** den aktiven Kunden und seine Adressauswahl prüfen. Die gewählte Rechnungsanschrift wird im Empfängerfeld verwendet. Ohne diese Anschrift erscheint im Entwurf nur der Kundenname.

## Angebot erfassen

Unter **Angebote** die Gesellschaft wählen und auf **Angebot erstellen** klicken. Kunden, Angebotsdatum, Gültigkeit und Währung festlegen. Deutsche Vorlage auswählen, Titel und gegebenenfalls Nachricht eintragen. Für die zweite Fassung **Englische Ausgabe ergänzen** aktivieren. Englische Bezeichnungen für Varianten, Pakete und alle Positionen einschließlich nicht gewählter Alternativen eintragen.

Jede Variante hat ihren eigenen Namen und ihre eigene Nettosumme. Mit **Variante 1 kopieren** lassen sich die Eingaben übernehmen und beispielsweise einzelne Ausstattungsmerkmale austauschen. Den kopierten Stand vor dem Speichern neu benennen.

| Positionsart | Auswahl und Wirkung |
| --- | --- |
| Pflichtposition | Ist immer enthalten. |
| Alternative | Mindestens zwei Positionen mit demselben Gruppenkürzel anlegen, etwa A. Genau eine davon wählen. Für eine zweite unabhängige Gruppe ein neues Kürzel verwenden. |
| Optional | Zählt nur bei **In die Auswahl aufnehmen**. |
| Auf Bedarf | Menge und Preis beschreiben die mögliche Zusatzarbeit. Nur bei ausdrücklicher Auswahl zählt sie zur Summe. |

Bei **Eigene Position** Bezeichnung, Menge, Einheit und externen Einzelpreis angeben. Bei **Stückliste oder Leistung** die Fassung wählen und Menge sowie externen Einzelpreis eintragen. Der interne Stand hält die aufgelösten Komponenten fest. Auf dem Angebot erscheint die Hauptposition. Bei **Kostenvoranschlag** die gespeicherte Nettosumme aus derselben Währung als Pauschale übernehmen. Gesperrte Berechnungen stehen nicht zur Verfügung.

Für eine Zwischensumme dieselbe Bezeichnung unter **Ausstattungspaket** für alle zugehörigen Positionen eintragen. Sie ist bereits in der Gesamtsumme enthalten. Bei einer englischen Ausgabe den Paketnamen in allen Positionen gleich übersetzen.

## Auswahl prüfen und drucken

**Entwurf speichern** hält den Stand mit seinen ausgewählten Positionen fest. Die Variantenübersicht zeigt ihre gespeicherten Beträge. In der Detailansicht die Auswahl ändern und **Auswahl berechnen** drücken. Die Vorschau verändert keinen gespeicherten Betrag. **Gespeicherte Auswahl** führt zum ursprünglichen Stand und zu den PDF-Schaltflächen zurück.

Beispiel mit 180 EUR Planung, zwei Sätzen zu 520,50 EUR und 1,5 m Abdeckung zu 20,50 EUR. Mit der Abdeckung ergeben sich 1.251,75 EUR. Bei der anderen Variante sind stattdessen 1.300 EUR für das Anschlusspaket und 160 EUR Nacharbeit gewählt. Mit der Planung ergeben sich 1.640,00 EUR. Die nicht gewählten Preise sind im Dokument ausdrücklich als nicht enthalten gekennzeichnet.

Im heruntergeladenen Dokument Kopf, Anschrift, Gültigkeit, Pflichttexte, Summen, Sprache und letzte Seite prüfen. Die Ausgabe bleibt ein Entwurf ohne Freigabe und enthält Nettobeträge. Änderungen der Stammdaten überschreiben den gespeicherten Stand nicht. Gesperrte Feldzugriffe können den späteren Abruf verhindern. Dann muss eine berechtigte Person die Feldfreigabe klären.
