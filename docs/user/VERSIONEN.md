# Versionen, Texterkennung und Office

[Dokumente ablegen](DOKUMENTE.md) · [API](../api/DOCUMENTS-V1.md) · [Dokumentverarbeitung betreiben](../operations/DOCUMENT-PROCESSING.md)

## Eine Fassung ersetzen

1. Die Mappe öffnen und das freigegebene Dokument wählen. **Versionsverlauf** zeigt die freigegebenen Fassungen, die jüngste zuerst.
2. Als anlegende Person mit Bearbeitungsrecht **Neue Version** wählen. Eine geänderte Datei im ursprünglichen Format bis 4 MiB auswählen. Den **Änderungsgrund** so formulieren, dass ihn alle Leseberechtigten sehen dürfen.
3. **Neue Version prüfen** wählen. Bis zur Freigabe bleibt die bisherige Fassung abrufbar. Ein fehlgeschlagener Versuch kann eine Lücke in der Nummerierung hinterlassen.
4. Bei einer Freigabe die neue Fassung erneut klassifizieren und ihre Zuständigkeit festlegen. Der vorherige Termin entfällt. Ein bereits erledigter Vorgang ist wieder offen.

Ein Wechsel des Formats erfordert eine neue Ablage. Das schützt unter anderem den Zusammenhang zwischen der Office-Kopie und ihrem Ausgangsdokument. Eine Datei mit unveränderten Bytes wird abgewiesen.

**Dateinachweis** zeigt die Versions-ID, gegebenenfalls den Vorgänger und die SHA-256-Prüfsumme. Über **Version … herunterladen** erhalten Sie genau diese Fassung. **Ältere Versionen** lädt bei langen Verläufen weitere Einträge.

Während der Prüfung einer Folgefassung können Sie die Klassifizierung und den Abschluss nicht ändern. Nach einer Störung unter **Gesperrte Uploads** die betroffene Datei öffnen und **Erneut prüfen**. Ein abgelehnter Nachfolger ändert weder Original noch Termin.

## Den Text eines Scans lesen

Unter **Versionsverlauf** bei der gewünschten PNG- oder PDF-Fassung **Text erkennen** wählen. Die anlegende Person benötigt Bearbeitungsrechte. Sobald die Erkennung abgeschlossen ist, können Leseberechtigte über **Text anzeigen** den zu dieser Fassung gehörenden Text lesen. Der Auftrag bleibt lokal. Beim Wechsel der Fassung wechselt auch die Textanzeige.

Der Wert von 0 bis 100 ist der gerundete Mittelwert der erkannten Wortwerte. Er ist keine Trefferquote. Vergleichen Sie insbesondere Beträge, Kontonummern, Datumsangaben und Eigennamen mit dem Original. Die Erkennung verwendet deutsche und englische Sprachdaten. Klare, gerade, kontrastreiche Druckschrift ergibt meist die besten Ergebnisse. Handschrift, Tabellen und mehrspaltige Anordnungen sind nicht zuverlässig abgedeckt.

Unterstützt werden PNG-Dateien bis 20 Millionen Bildpunkte mit höchstens 8.192 Pixeln je Seite sowie unverschlüsselte PDF-Dateien mit höchstens zehn Seiten. Bei einer leeren Seite, einem unlesbaren Beleg oder einem zu großen Ergebnis wird kein Teiltext veröffentlicht. Die Datei bleibt erhalten. Bei einer Dienststörung die Fassung später erneut öffnen.

## Mit der lokalen Textverarbeitung arbeiten

1. Ein einfaches ODT-Textdokument in der Mappe ablegen. Verschlüsselte Dateien, Makros, externe Verweise, eingebettete Objekte und zusätzliche Paketdateien sind für diese Übergabe nicht zugelassen.
2. **Lokal in Office bearbeiten** und **Office-Kopie herunterladen** wählen. Ein lokales Verzeichnis ohne Cloud-Synchronisierung verwenden. Wenn die Datei bereits existiert, eine andere Ablage für die neue Arbeitskopie wählen.
3. Die Kopie zum Beispiel in LibreOffice Writer öffnen, bearbeiten und im ODT-Format unter demselben Namen speichern. Der Name `CraftOS-<Versions-ID>.odt` verbindet die Arbeitskopie mit der geöffneten Fassung. Der ursprüngliche Anzeigename bleibt in der Mappe erhalten.
4. Unter **Bearbeitete ODT-Kopie** die Datei wählen, den Änderungsgrund angeben und **Office-Kopie zurückgeben** wählen. Erst die erfolgreich geprüfte Datei erscheint als neue Fassung.

Bei einem Konflikt die bearbeitete Kopie aufbewahren. Die Mappe neu öffnen, die aktuelle Fassung in ein zweites Verzeichnis herunterladen und die eigenen Änderungen anhand beider Dateien in diese Fassung übertragen. Eine alte Kopie nicht auf die neue Versions-ID umbenennen. Es gibt keine automatische Zusammenführung. CraftOS lädt keine Arbeitskopien zu einem externen Office-Anbieter hoch.
