# Fahrzeuge und Baustellen nachfüllen

Öffnen Sie **Einkauf → Lager** und wählen Sie den Wagen oder die Baustelle. Unter **Nachfüllvorschläge** finden Sie die Artikel, bei denen der verfügbare Eigenbestand unter dem Zielbestand liegt. Die Einträge mit einer nutzbaren Quelle stehen oben. Ein Vorschlag verändert keine Mengen und legt keine Reservierung an.

Für den Einstieg legen Sie ein [Fahrzeug- oder Baustellenlager](LAGERSTRUKTUR.md) mit seiner Zuordnung an. Richten Sie den Artikel mit derselben Variante und Einheit in diesem Lager und mindestens einem Haupt- oder Außenlager ein. Legen Sie in der [Bedarfsermittlung](BEDARFSERMITTLUNG.md) den Zielbestand für das Fahrzeug und den Mindestbestand für die Quelle fest.

## Wie viel fehlt?

Ein Wagen soll 15 Kabelschellen mitführen. Acht sind verfügbar. Die Liste schlägt sieben aus der Werkstatt vor, auch wenn der Meldebestand von vier noch nicht unterschritten ist. Wird eine davon im Wagen für einen Auftrag reserviert, fehlen acht für den freien Vorrat. Lieferantenware zählt erst nach einem Eigentumswechsel.

Die Anzeige gilt für alle Plätze dieses Lagers. Der Platzfilter darunter betrifft die Bestandsliste. **Vorschläge ausblenden** schafft Platz für die Lagerplätze. Sind noch nicht alle Artikel geladen, erweitern Sie die Bestandsliste mit **Weitere Artikel laden**. Mit **Aktualisieren** prüfen Sie den aktuellen Stand. Eine offene Bestellung und die Umlagerung sind getrennte Vorgänge. Prüfen Sie vor der Bestätigung, ob bereits ein passender Zugang unterwegs ist.

## Woher kommt die Ware?

CraftOS sucht in den buchbaren Haupt- und Außenlagern der Gesellschaft. Die Quelle mit der größten nutzbaren Teilmenge hat Vorrang. Bei gleicher Deckung wird die Niederlassung des Ziels bevorzugt, danach entscheidet das Lagerkürzel. Bereits reservierte Mengen und der aktive Mindestbestand der Quelle bleiben geschützt. Bei deaktivierten Schwellen der Quelle gilt nur der freie Bestand.

| Anzeige | Was Sie tun können |
| --- | --- |
| Teilmenge | Übernehmen Sie die verfügbare Menge und prüfen Sie anschließend den Restbedarf. Hat die Werkstatt 8,5 m Leitung, davon 2 m reserviert und 2 m Mindestbestand, kann sie 4,5 m abgeben. |
| Keine freie Quelle | Prüfen Sie Artikel, Variante, Einheit, freie Mengen und Buchungsrechte der möglichen Quelllager. |
| Freigabe fehlt | Prüfen Sie die Freigabe der Sicherheitsinformation und des Zielplatzes. |
| Kein Buchungsrecht | Für die Umlagerung brauchen Sie die Bestandsbuchung und die Berechtigung an beiden Lagern. |

## Umlagern

1. Wählen Sie **Nachfüllen**. Prüfen Sie Zielbestand, Fehlmenge, Quelle und Ziel.
2. Wählen Sie einen Quellplatz und einen zulässigen Zielplatz. Wenn möglich, ist der vorher gefilterte Zielplatz ausgewählt. Vergleichen Sie bei gekennzeichneter Ware die Charge und Seriennummer mit dem Material. Bei mehreren Quellplätzen oder Kennzeichen buchen Sie jede Teilmenge einzeln.
3. Übernehmen Sie die Menge oder verringern Sie sie. Bei einem Gerät mit Seriennummer ist die Menge eins vorgegeben. Ergänzen Sie den Buchungsgrund.
4. **Abbrechen** verwirft den Entwurf. Mit **Umlagerung bestätigen** buchen Sie beide Lager gemeinsam. Danach zeigt das Ziel nur noch die verbleibenden Fehlmengen. Über den Lagerartikel und das [Bewegungsjournal](BESTANDSBEWEGUNGEN.md) verfolgen Sie Zugang, Abgang und Herkunft.

Bei geänderten Mengen, Rechten oder Schwellen aktualisieren Sie das Lager und prüfen den neuen Vorschlag. Fehlt nach der Bestätigung die Rückmeldung, prüfen Sie zuerst den Verlauf. Im noch offenen Formular können Sie dieselbe Buchung unverändert erneut bestätigen.
