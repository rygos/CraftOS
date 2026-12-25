# Bestände am Lagerplatz führen

Öffnen Sie **Einkauf → Lager**. Bei mehreren Gesellschaften wählen Sie die Gesellschaft aus. Oben sehen Sie die Zahl der Lager, Orte, Plätze und eingerichteten Artikelpositionen in Ihrer Auswahl. Eine Artikelposition kann auf mehrere Plätze verteilt sein.

## Ein Lager finden

Grenzen Sie die Liste nach Niederlassung ein oder geben Sie in **Lager suchen** einen Teil des Namens, das Kürzel, ein Kennzeichen oder eine Baustelle ein. **Zurücksetzen** entfernt beide Filter. Wählen Sie den Lagernamen.

Links stehen die Plätze, rechts die Bestände. Auf einem schmalen Bildschirm folgen die Bestände unter den Plätzen. Über **Alle Plätze** sehen Sie wieder die Mengen des ganzen Lagers. Ein Platzfilter berücksichtigt nur die bereits geladenen Positionen. Mit **Weitere Artikel laden** können Sie die Liste erweitern.

Wählen Sie den Artikelnamen, um die Mengen je Platz und das Buchungsjournal zu sehen. Bei **Zum Lager** bleibt der Platz ausgewählt. **Aktualisieren** lädt den aktuellen Stand. Die Anzeige unter [Bedarfsermittlung](BEDARFSERMITTLUNG.md) führt mit **Lagerplätze öffnen** zum selben Lager.

## Ein Lager einrichten

Die Fragezeichen beim Lagertyp sowie bei Lagerort und Lagerplatz geben Beispiele zur Zuordnung. Öffnen und schließen Sie die Hilfe mit Klick, Berührung oder der Eingabetaste; Escape schließt sie ebenfalls. Die Hilfe speichert nichts. Auch beim Lagerzugriff und bei der Platzfreigabe können Sie die Auswirkungen direkt nachlesen.

1. Prüfen Sie unter **Unternehmensstruktur**, ob die Niederlassung zur gewünschten Gesellschaft gehört.
2. Öffnen Sie **Lager anlegen** und wählen Sie Niederlassung und Lagertyp. Ein Hauptlager oder Außenlager braucht ein Kürzel und einen Namen. Geben Sie beim Fahrzeuglager zusätzlich das Fahrzeug oder Kennzeichen an, beim Baustellenlager die Baustelle oder Auftragsnummer. Diese Angaben bezeichnen den Standort. Eine Fahrzeugdisposition oder Auftragsbuchung erfolgt dadurch nicht.
3. Legen Sie den ersten Ort und Platz an. Für die Halle **A** und das Regal **01** lautet die Adresse **A / 01**. Ein Regal **01** ist auch in Halle **B** möglich. Vergeben Sie je Ort eindeutige Platzkürzel.
4. Über **Lager speichern** legen Sie das Lager mit dem ersten Platz an. Weitere Plätze ergänzen Sie mit **Platz anlegen**. Wählen Sie einen vorhandenen Ort oder **Neuen Lagerort anlegen**.
5. Über **Lagerartikel einrichten** suchen Sie die interne Artikelnummer und wählen Variante, Einheit und [Bestandsgrenzen](BEDARFSERMITTLUNG.md#einen-lagerartikel-einrichten). Das Lager ist vorgegeben. Die erste Buchung erfasst den gezählten Bestand.

**Bisherige Lagerkürzel.** Die Lagerverwaltung sieht die noch nicht zugeordneten Kürzel. Wenn Sie ein solches Kürzel verwenden, erscheinen frühere Buchungen am ersten Platz dieses Lagers. Kontrollieren Sie die Zuordnung vor dem Speichern. Erfassen Sie diese Mengen kein zweites Mal. Sobald das erste Lager besteht, dürfen nur Lagerverantwortliche die noch nicht zugeordneten Bestände sehen. Weitere Buchungen benötigen eine Zuordnung.

## Eigenbestand und Konsignation

Öffnen Sie den Artikel und **Bestand buchen**. Wählen Sie die Buchungsart und einen zulässigen Platz. Tragen Sie die positive Menge in der angezeigten Einheit und einen Buchungsgrund ein. Erst die Bestätigung löst die Buchung aus. Ein Abgang darf weder die freie Menge im Lager noch die eigene Menge an diesem Platz überschreiten.

| Buchungsart | Wirkung am gewählten Platz |
| --- | --- |
| Zugang oder Abgang | Erhöht oder verringert die eigene Menge. |
| Konsignation einlagern | Die Ware gehört dem ausgewählten Lieferanten. Er muss aktiv und dem Artikel zugeordnet sein. |
| Ins Eigentum übernehmen | Die ausgewählte Menge wechselt am selben Platz vom Lieferanten in den Eigenbestand. Die physische Menge ändert sich dabei nicht. |
| An Lieferanten zurückgeben | Verringert den Bestand dieses Lieferanten. Der Eigenbestand bleibt gleich. |

**Beispiel.** Am Platz liegen 10 eigene Stück und 8 Stück des Lieferanten. Sie übernehmen 3 Stück. Die Anzeige wechselt auf 13 eigene und 5 fremde Stück. Die Bedarfsermittlung berücksichtigt 13 eigene Stück. Eigentumswechsel und Rückgaben erzeugen weder Rechnungen noch Zahlungen. Der [Lagerwert](BESTANDSBEWEGUNGEN.md#lagerwert-und-fehlende-preise) berücksichtigt die übernommene Menge ab dem Eigentumswechsel.

Bei einer unterbrochenen Antwort prüfen Sie vor einem erneuten Versuch das Journal. Hat inzwischen eine andere Person gebucht, laden Sie den Artikel neu. Für eine Umlagerung zwischen Plätzen ist eine zusammengehörige Quell- und Zielbuchung erforderlich. Wählen Sie dazu [Umlagern](BESTANDSBEWEGUNGEN.md#von-der-werkstatt-zum-auftrag).

## Gefahrstoffe und Platzfreigabe

Neue Plätze sind für Gefahrstoffe gesperrt. Wählen Sie für einen geprüften Platz **Platzfreigabe** und begründen Sie die Entscheidung. Der Verlauf zeigt die letzten 25 Entscheidungen.

Am Artikel erfasst die zuständige Person über **Gefahrstoff kennzeichnen** die Nummer und Stoffbezeichnung. Die Kennzeichnung betrifft diese Variante in allen Lagern der Gesellschaft. Falls vorhanden, ergänzen Sie unter **Sicherheitsinformation liegt vor** den Dokumentverweis mit Fassung und den zugehörigen Text. Eine berechtigte Person prüft unter **Sicherheitsinformation** die Angaben und bestätigt die Entscheidung mit Begründung.

Für einen Zugang, eine Einlagerung in Konsignation oder eine Übernahme ins Eigentum müssen sowohl die aktuelle Information als auch der Platz freigegeben sein. Jede Änderung der Information hebt die bisherige Freigabe auf. Ein Entzug lässt bestehende Bestände und frühere Entscheidungen sichtbar. Abgänge und Rückgaben bleiben mengen- und rechtegebunden möglich.

Die hier eingegebenen Angaben dokumentieren betriebliche Entscheidungen. CraftOS prüft in diesem Paket keine Stoffeigenschaften oder tatsächliche Eignung eines Lagerplatzes. Die Beispieldaten sind fiktiv.

## Wer darf was?

Die Lagerverwaltung sieht alle Lager ihrer Gesellschaften und vergibt unter **Lagerzugriff** je Person **Kein Zugriff**, **Nur lesen** oder **Lesen und buchen**. Die Person muss der Gesellschaft angehören. Geben Sie für jede Änderung eine Begründung ein. Das Lagerrecht ergänzt die Rollenrechte für Artikel, Bestände, Schwellen und Buchungen.

Ohne Lieferantenleserecht erscheinen fremde Mengen zusammengefasst je Platz. Für Konsignation, Gefahrstoffpflege, Freigabe der Sicherheitsinformation und Platzfreigabe gibt es eigene Rechte. Die Zugriffsliste enthält keine Zugangsdaten.

Mit **Inventur** erfassen Sie den eigenen Bestand je Platz. Eine [Anleitung mit Nachzählung](INVENTUR.md) erläutert den Vergleich und die getrennte Freigabe. Ein im Lager gewählter Platz ist bei der Erfassung vorbelegt.

In Fahrzeug- und Baustellenlagern finden Sie über den Plätzen die [Nachfüllvorschläge](NACHFUELLUNG.md). Sie gelten für das ganze Lager, auch wenn Sie in der Bestandsliste nach einem Platz filtern.
