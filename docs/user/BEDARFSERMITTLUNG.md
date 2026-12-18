# Bestände prüfen und Nachschub planen

Unter **Einkauf → Bedarfsermittlung** zeigt CraftOS die Lagerartikel der gewählten Gesellschaft. Wählen Sie bei mehreren Gesellschaften zuerst die gewünschte aus. Das Lagerkürzel grenzt die Liste ein. **Zurücksetzen** zeigt wieder alle Lager der Gesellschaft. Die Zahlen über der Liste beziehen sich auf die geladenen Positionen. Mit **Weitere Positionen laden** erweitern Sie die Liste.

Öffnen Sie einen Artikel über seinen Namen. Oben sehen Sie die verfügbare Menge und den Bestellvorschlag, darunter die Buchungen und die letzten 25 Fassungen der Schwellen. Auf schmalen Geräten stehen diese Bereiche untereinander. Die Farbanzeige über **Dunkelmodus** ändert das Erscheinungsbild für Ihr Konto.

Bei zugeordneten Lagern führt **Lagerplätze öffnen** zum [Lager und seinen Plätzen](LAGERSTRUKTUR.md). Buchen Sie dort am jeweiligen Platz. Konsignationsware zählt erst nach dem Eigentumswechsel zum Eigenbestand.

## Einen Lagerartikel einrichten

1. Wählen Sie **Lagerartikel einrichten**, geben Sie die interne Artikelnummer aus dem Artikelstamm ein und wählen Sie **Artikel suchen**. Die Vorschläge zeigen die erste Seite des Artikelstamms. Andere Nummern können Sie direkt eingeben.
2. Wählen Sie eine aktive Variante und geben Sie die Einheit ein. Bei angelegten Lagern wählen Sie das Lagerkürzel aus. Sonst geben Sie es selbst ein. Verwenden Sie für jede Variante im selben Lager eine einheitliche Mengeneinheit, etwa `STK` oder `M`.
3. Tragen Sie drei Grenzen ein. Der **Mindestbestand** ist die Untergrenze für die Warnung. Der **Meldebestand** löst bei Erreichen oder Unterschreiten die Nachbestellung als Vorschlag aus. Der **Zielbestand** bestimmt, wie weit aufgefüllt wird. Der Mindestbestand darf höchstens dem Meldebestand entsprechen. Das Ziel muss darüber liegen.
4. Aktivieren Sie die Vorschläge und begründen Sie die Werte. **Lagerartikel speichern** startet das Konto mit null. Erfassen Sie den gezählten Bestand anschließend unter **Bestand buchen** als Zugang.

**Schwellen ändern** erhält die vorherigen Einstellungen im Verlauf. Durch Entfernen des Häkchens bei **Bestellvorschläge aktivieren** pausieren Sie neue Vorschläge. Der Bestand bleibt sichtbar. Offene Vorgänge im Einkauf bleiben erhalten.

## Buchen und prüfen

Wählen Sie unter **Bestand buchen** Zugang oder Abgang. Geben Sie die positive Menge mit bis zu sechs Nachkommastellen und den Buchungsgrund ein. Erst **Buchung bestätigen** verändert den Bestand. Die Entnahme darf den verfügbaren Bestand nicht überschreiten. Bei einer falschen Menge erfassen Sie eine Gegenbuchung mit nachvollziehbarem Grund.

Ist die Verbindung unterbrochen, kontrollieren Sie nach dem erneuten Öffnen zuerst die Bestandsbewegungen. Prüfen Sie nach einer unterbrochenen Übernahme [Bestellungen](BESTELLUNGEN.md). Beim Bearbeiten einer inzwischen geänderten Position laden Sie den Lagerartikel mit **Aktualisieren** neu.

## Wie die Menge entsteht

| Anzeige | Was zählt |
| --- | --- |
| Verfügbar | Gebuchter Eigenbestand abzüglich der noch für Aufträge reservierten Menge. Lieferantenware zählt erst nach der Übernahme. Der Balken zeigt den verfügbaren Anteil am Ziel, höchstens 100 %. |
| Im Zulauf | Bereits versandte oder bestätigte Bestellpositionen. Die Ware ist noch nicht im Lager gebucht. |
| Vorgemerkt | Offene Bedarfe, Bestellentwürfe, freigegebene Bestellungen und Sendungen, deren Eingang noch geklärt wird. |
| Planbestand | Verfügbar plus Zulauf plus vorgemerkt. |
| Vorschlag | Bei aktivierter Nachbestellung und Planbestand bis einschließlich Meldebestand die Differenz zwischen Ziel und Planbestand. |

Beispiel mit 4 Stück Mindestbestand, 10 Stück Meldebestand und einem Ziel von 24 Stück. Nach einem Zugang von 15 und einem Abgang von 12 bleiben 3 Stück. Bei 3 Stück ohne offenen Bedarf schlägt CraftOS 21 vor. Wenn bereits 5 Stück unterwegs sind, fehlen 16. Nach der Übernahme sind 16 vorgemerkt und der Planbestand beträgt 24. Der tatsächliche Bestand von 3 bleibt unter dem Minimum. Die Warnung bleibt deshalb auch bei gedecktem Bedarf sichtbar.

Bei **Einheit prüfen** passen offene Positionen und Lagereinheit nicht zusammen. Die abweichenden Mengen werden weder addiert noch umgerechnet. Prüfen Sie die Positionen im Einkauf. Wird eine Sendung vom Lieferanten abgelehnt, rechnet CraftOS den Bedarf beim nächsten Abruf neu.

## Aus dem Vorschlag einen Bedarf machen

Mit dem entsprechenden Einkaufsrecht erscheint **Bedarf vorbereiten**. Wählen Sie die passende Lieferantennummer und den zugeordneten Artikel aus. Fehlt eine aktive Bezugsquelle, prüfen Sie Variante, Lieferantenkürzel und Zuordnung im Artikelstamm. Ergänzen Sie Nettopreis pro Einheit und benötigten Termin. Wählen Sie **Bedarf übernehmen**.

Der neue Eintrag erscheint unter **Einkauf → Bestellungen → Offene Bedarfe**. Dort können Sie Positionen desselben Lieferanten bündeln. Eine Bestellung entsteht erst mit dem Entwurf. Freigabe und Versand sind eigene Schritte. Das Testpostfach arbeitet lokal. Eine Lieferantenbestätigung ändert den gebuchten Lagerbestand nicht. Nach dem [Wareneingang](WARENEINGANG.md) entfallen ungeprüfte und gesperrte Mengen aus den erwarteten Zugängen. Freigegebene Mengen zählen bis zur Übernahme als Zugang, danach zum Lagerbestand. Bei Abweisung wird die Menge erneut erwartet.

Für einen internen Transfer zum Fahrzeug oder zur Baustelle öffnen Sie die [Nachfüllvorschläge im Lager](NACHFUELLUNG.md). Dort zählt die Differenz zum aktiven Zielbestand unabhängig vom Meldebestand. Vor einer zusätzlichen Bestellung den bereits vorgesehenen Nachschub prüfen.
