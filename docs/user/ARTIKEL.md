# Artikel, Varianten und Ersatzteile

[Mandantenverwaltung](MANDANTEN.md) · [API](../api/CATALOG-V1.md) · [Prüfung](../testing/P02-05-ACCEPTANCE.md) · [Preise und Einheiten](PREISE.md) · [Stücklisten und Leistungen](LEISTUNGEN.md) · [Datenaustausch](DATENAUSTAUSCH.md)

Für Artikeldateien mit Einkaufspreisen verwenden Sie das [DATANORM-Profil](DATANORM.md).

## Vom Hersteller zum Artikel

1. Im gewählten Mandanten **Artikelstamm → Artikel anlegen** öffnen. Einen vorhandenen Hersteller und eine Artikelgruppe wählen oder beide im Formular anlegen. Neue Stammdaten bleiben erhalten, auch wenn Sie die anschließende Artikeleingabe abbrechen.
2. Unter **Merkmal anlegen** der Gruppe eigene Felder geben. Text, Dezimalzahl sowie Ja oder Nein sind möglich. Eine Dezimalzahl kann in der Oberfläche mit Komma eingegeben werden. Neue Merkmale gelten für alle Artikel der Gruppe. Bereits gespeicherte Werte sind unter **Artikel bearbeiten** änderbar.
3. Interne Artikelnummer, Bezeichnung und Herstellerartikelnummer erfassen. Die interne Nummer ist im Mandanten eindeutig. Beim Hersteller zählt die Kombination aus Hersteller und dessen Artikelnummer. Für den Lieferanten verwenden Sie das vereinbarte Kürzel und seine eigene Artikelnummer. Weitere Lieferanten lassen sich später ergänzen.
4. **Artikel speichern** legt die Variante **STD · Standard** an. Nummern bleiben stabil. Buchstaben werden großgeschrieben, führende Nullen bleiben erhalten. Bezeichnung und Nummernanfang finden Treffer in der Liste. Für die exakte Suche nach einer externen Artikelnummer das jeweilige Partnerkürzel mit angeben.

Bei einem gleichzeitigen Bearbeiten kann das Speichern abgelehnt werden. Öffnen Sie den Artikel erneut, vergleichen Sie den Stand und übernehmen Sie die noch benötigten Eingaben.

## Datei und Kennzeichnung

Eine Variante trägt einen eigenen Namen und ein artikelweit eindeutiges Kürzel. Öffnen Sie die Variante und wählen Sie **Bilder und Datenblätter**. Geben Sie die Quelle und das Nutzungsrecht für jedes PNG-Bild und jedes PDF-Datenblatt an. Die Größe ist je Datei auf 512 KiB begrenzt. Für den Dateinamen sind ASCII-Buchstaben, Ziffern, Leerzeichen, Punkt, Unterstrich und Bindestrich zulässig. Verwenden Sie nur geprüfte Dateien aus vertrauenswürdiger Quelle. Der [Prüfdienst](../operations/DOCUMENT-STORAGE.md) kontrolliert die Datei beim Hochladen und beim Abrufen. Ist er nicht erreichbar (503), versuchen Sie es nach Wiederherstellung des Dienstes erneut.

Ein Bild lässt sich anzeigen, beide Formate lassen sich herunterladen. **Zurückziehen → Rücknahme bestätigen** sperrt weitere Abrufe über die Anwendung. Bereits heruntergeladene Kopien bleiben bestehen. Die Historie mit Inhalt bleibt Teil der vertraulichen Sicherung.

Unter **Codes und Chargen** den Barcode und den exakten QR-Inhalt des gleichen Etiketts gemeinsam speichern. Charge und Seriennummer sind optional. Jeder Code muss je Codeart im Mandanten eindeutig sein, jede Seriennummer innerhalb einer Variante. Bei der Suche zuerst die Codeart wählen. Ein Scanner mit Tastatureingabe kann den Wert in das fokussierte Feld schreiben und mit der Eingabetaste abschließen. Die Suche zeigt auch bei ausgelaufenen Varianten die ursprüngliche Zuordnung.

## Ersatz freigeben und einsetzen

1. Öffnen Sie an der ursprünglichen Variante **Ersatzartikel**. Suchen Sie die interne Zielnummer, wählen Sie eine aktive Zielvariante und geben Sie sie als Ersatz oder Alternative frei. Pro Ausgangsvariante ist genau ein unmittelbarer Nachfolger möglich, daneben mehrere Alternativen. Eine Freigabe ist dauerhaft. Für die Freigabe ist ein eigenes Recht erforderlich.
2. **Ersatz ermitteln** folgt den Nachfolgern über ausgelaufene Zwischenstufen. Eine Alternative gilt nur für die unmittelbar freigegebene Variante. **Als ausgelaufen markieren** beendet nach Bestätigung die neue Verwendung dieser Variante. Vorhandene Ersatzteilpositionen bleiben erhalten.
3. In der Variante unter **Anlagen und Ersatzteile** eine Anlage wählen oder für einen aktiven Kunden und eine seiner [Immobilien](IMMOBILIEN.md) anlegen. Die anlegende Mitgliedschaft und die Mandantenleitung sehen diese Anlage mit den erforderlichen Rechten.
4. Eine Position mit eigener Nummer für die vorgesehene Variante anlegen. Codeart wählen, Etikett scannen und **Ersatzteil zuordnen**. Bei unbekanntem Code oder unpassendem Teil bleibt die Zuordnung unverändert. Bei einem Konflikt die Positionen aktualisieren. Die Übersicht zeigt geplante und eingebaute Variante getrennt. Eine Seriennummer kann innerhalb derselben Variante nur eine aktuelle Einbaustelle haben.

Die Zuordnung dokumentiert den Einbau. Lagerbuchungen, physische Drucker, Kameraerkennung und die Geräteabnahme werden in den jeweiligen Folgepaketen geprüft.

Das hinterlegte Etikett kann bei der [Inventur](INVENTUR.md) die Variante am Lagerplatz identifizieren. Bei vorgeschriebener Serien- oder Chargenführung prüfen Sie auch die Kennzeichen. Eine Kamera ist für die Eingabe optional.
