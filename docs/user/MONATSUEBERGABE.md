# Freigegebene Monatszeiten übernehmen

Eine Freigabe stellt denselben Monatsstand getrennt für Lohn und Projekt bereit.
Die Übernahme speichert eine Prüfgrundlage. Sie berechnet keinen Lohn und ändert
keine bestätigten Projekt-Istwerte oder Rechnungen.

## Empfang prüfen

1. Öffnen Sie in **Personal & Planung** die Seite **Monatszeiten übernehmen**.
   Wählen Sie bei mehreren Gesellschaften zuerst die richtige Gesellschaft.
2. Öffnen Sie **Lohneingang** oder **Projekteingang**. Sie sehen nur die für
   Sie freigegebenen Eingänge Ihrer aktuellen Niederlassung. Für ein Projekt
   müssen alle zugeordneten Aufträge und Einsatzorte sichtbar sein.
3. Vergleichen Sie Monat, Version und Freigabe mit dem
   [bestätigten Monatsantrag](MONATSZEITEN.md). Eine Folgeversion zeigt die
   vorige Freigabe nur bei aktueller Berechtigung. Übernehmen Sie diese zuerst,
   falls der Beleg noch fehlt und die frühere Freigabe zugänglich ist.
4. Wählen Sie **Für Lohn übernehmen** oder **Für Projekt übernehmen**.
   Prüfen Sie Eingangszeit und Belegnummer. Die andere Seite führt einen eigenen Beleg.

Im Lohneingang kommt die tatsächliche Dauer je Zeitart an, im Projekteingang
die Arbeitszeit je freigegebener Zuordnung. Beispielsweise bleiben zwei Stunden
Arbeit auch nach der Zuordnung von 75 Minuten zu einem Auftrag zwei Stunden Arbeit.
Sind davon 45 Minuten abrechenbar, bleiben 30 zugeordnete Minuten nicht abrechenbar.

## Korrekturen und fehlende Bestätigung

- Reichen Sie eine Korrektur über die [Monatsprüfung](MONATSZEITEN.md) erneut ein.
  Erst nach der neuen Freigabe und Übernahme ersetzt die Folgeversion beim jeweiligen
  Empfänger den vorherigen Stand. Dies gilt auch, wenn der neue Stand leer ist.
  Frühere Belege bleiben nachvollziehbar.
- Falls die Verbindung abbricht, wählen Sie **Liste neu laden**. Bei einer laufenden
  Zustellung ist der früheste Zeitpunkt für die nächste Prüfung angegeben.
  Wiederholen Sie die Übernahme derselben Referenz. Sie erhalten denselben Beleg.
- Fehlt der Eingang, lassen Sie die [Empfangsrechte](../api/MONATSUEBERGABE-V1.md),
  die aktive Person und die Niederlassung beider Seiten prüfen. Bei einem
  Niederlassungswechsel oder einem gesperrten Einsatzort bleibt eine unzulässige
  Übergabe gesperrt. Erstellen Sie dafür keinen doppelten Monatsantrag.

## Wenn die Niederlassung gewechselt hat

Fehlt nach dem Wechsel der Beleg einer früheren Freigabe, kann die neue
Niederlassung diesen Schritt nicht überspringen. Halten Sie das betroffene
Ziel, den Monat und die sichtbare Referenz fest. Lassen Sie die Zuständigkeit
und die Belegfolge von der berechtigten Fachstelle prüfen. Ein schon vollständig
bestätigter Eingang beim anderen Ziel bleibt gültig.

Bleibt die frühere Freigabe unzugänglich, ist der Fall fachlich offen. Für die
Übertragung der Zuständigkeit fehlt noch eine freigegebene Regel. Lassen Sie die
Zuordnung unverändert und legen Sie keine Ersatzbuchung an.
