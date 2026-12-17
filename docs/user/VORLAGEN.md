# Briefe mit eigenen Vorlagen erstellen

[Mandantenverwaltung](MANDANTEN.md) · [Dokumentablage](DOKUMENTE.md) · [Technische Grenzen](../api/TEMPLATES-V1.md) · [Mehrsprachige Angebote](ANGEBOTE.md)

## Vorlage vorbereiten

Eine Vorlage kann neben der Wortmarke ein Firmenlogo enthalten. Dazu eine PNG-Datei mit höchstens 2 MiB und maximal 4096 Pixeln je Seite auswählen. Die Vorschau zeigt die auf 240 × 96 Pixel eingepasste Grafik mit weißem Hintergrund. Beim Veröffentlichen bleiben die älteren Fassungen erhalten.

1. Als Mandantenleitung in der **Unternehmensstruktur** die Gesellschaft öffnen. In der **Unternehmenskonfiguration** das lizenzierte Modul über **Nummernkreise und Rechenbelege aktivieren** einschalten. Den gewünschten Briefkopf hinzufügen. Alle darin stehenden Angaben sind in jedem damit gedruckten Brief sichtbar.
2. Zur Mandantenverwaltung zurückkehren, **Dokumentvorlagen** öffnen und die Gesellschaft wählen. Unter **Vorlagenfeld anlegen** beispielsweise das Kürzel `SERVICE`, die Bezeichnung „Service“ und den Wert „Durchwahl 58“ speichern. Die Vorauswahl sperrt den Wert. „Freigegeben“ erlaubt ihn in Vorlagen. „Nur mit zusätzlichem Feldrecht“ beschränkt die Verwendung auf entsprechend Berechtigte.
3. **Vorlage erstellen** wählen, einen Namen, die Wortmarke, Akzentfarbe und den Briefkopf festlegen. Den Text ergänzen. Unter dem Eingabefeld stehen die verfügbaren Kürzel. Nur zur Weitergabe bestimmte Texte, Namen und Briefköpfe eintragen.
4. **Vorlage veröffentlichen** macht die Fassung sofort verfügbar. Zum Ändern **Bearbeiten** wählen. Hat jemand zwischenzeitlich eine neue Fassung gespeichert, die Liste neu laden und die eigenen Änderungen anhand der aktuellen Vorlage prüfen.

## Platzhalter

| Angabe | Eingesetzter Text |
| --- | --- |
| `{{firma}}` | Name der ausgewählten Gesellschaft |
| `{{sitz}}`, `{{rechtsform}}` | Sitz und Rechtsform, sofern für die druckende Person sichtbar |
| `{{feld.SERVICE}}` | Aktueller Wert des eigenen Felds SERVICE in genau dieser Gesellschaft |
| `{{datum}}`, `{{empfaenger}}`, `{{betreff}}` | Datum im Format TT.MM.JJJJ, Empfängeranschrift und Betreff. Sie erscheinen bereits auf der ersten Seite. |
| `{{text}}` | Nachricht für diesen Brief. Das Eingabefeld erscheint nur bei diesem Platzhalter. |

Beispiel für eine Terminbestätigung

```text
Guten Tag,

{{text}}

Für Rückfragen erreichen Sie uns unter {{feld.SERVICE}}.

Mit freundlichen Grüßen
{{firma}}
```

Die Schreibweise und beide Klammerpaare sind verbindlich. Ein gesperrtes oder nicht lesbares Feld verhindert die Ausgabe. Die Leitung kann den Platzhalter entfernen oder die Freigabe prüfen. Eine Änderung am Feld gilt für alle künftigen Ausgaben der betreffenden Gesellschaft.

## PDF prüfen

**Brief erstellen** wählen und Empfänger mit Anschrift, Datum, Betreff und gegebenenfalls Nachricht ausfüllen. **PDF erstellen** startet den Download. Das PDF wird weder versendet noch automatisch in der Dokumentablage gespeichert.

Vor Weitergabe in einem PDF-Leser die Gesellschaft, Wortmarke, Anschrift, Seitenumbrüche und die letzte Zeile überprüfen. Bei einem Fehler Pflichtangaben ergänzen, lange Kopfzeilen kürzen und nicht unterstützte Zeichen wie Emoji ersetzen. Unterstützt sind A4-Briefe mit bis zu zwölf Seiten in lateinischer Schrift, einschließlich deutscher Umlaute und Eurozeichen. Für Rechnungen, signierte Dokumente und Langzeitarchivierung sind eigene Verfahren erforderlich.
