# Dokumente ablegen und wiederfinden

[Mandantenverwaltung](MANDANTEN.md) · [Kunden](KUNDEN.md) · [API](../api/DOCUMENTS-V1.md) · [Betrieb und Quarantäne](../operations/DOCUMENT-STORAGE.md) · [Versionen, Texterkennung und Office](VERSIONEN.md) · [Briefe mit Vorlagen](VORLAGEN.md) · [Globale Suche](SUCHE.md)

## Die richtige Mappe wählen

1. Im Mandanten **Dokumentablage** und **Mappe auswählen** öffnen. Einen Teil des Kundennamens oder der Nummer eingeben und den Kunden auswählen. Eine leere Suche listet aktive Kunden.
2. Optional ein Projekt auswählen. Wer Projekte anlegen darf, kann hier Gesellschaft, Projektnummer und Namen erfassen. Die Projektnummer ist je Gesellschaft eindeutig.
3. Für eine Zuordnung zur Immobilie das **Objekt** wählen. Dann stehen die dafür sichtbaren Anlagen zur Auswahl. **Mappe öffnen** übernimmt die Auswahl.
4. Über **Dokument ablegen** einen Titel und eine PDF-, PNG- oder UTF-8-Textdatei oder ein einfaches ODT-Textdokument von 8 Byte bis 4 MiB auswählen. Der Dateiname beginnt mit Buchstabe oder Ziffer. Erlaubt sind A–Z, a–z, Ziffern, Punkt, Leerzeichen, Binde- und Unterstrich.
5. Die Datei ist standardmäßig privat. Mit **Für das berechtigte Team freigeben** können auch Teammitglieder mit den erforderlichen Rechten sie öffnen. **Hochladen und prüfen** startet die Prüfung.

Die Kundenmappe enthält auch die Dokumente aus ihren Projekten, Objekten und Anlagen. Eine zusätzliche Auswahl schränkt die Treffer ein. Ein Dokument aus der Kunden- und der Projektmappe hat dieselbe Dokument-ID. Die Verweise im Dokument öffnen die einzelnen Mappen. Unter **Alle Dokumente** oder in einer Mappe sucht **Titel suchen** nach dem vollständigen Titel ohne Unterscheidung der Groß- und Kleinschreibung. Mit leerer Eingabe werden alle sichtbaren Treffer geladen.

## Prüfstatus verstehen

| Anzeige | Was Sie tun können |
| --- | --- |
| Geprüft und abgelegt | Datei herunterladen oder eine Textdatei in der begrenzten Textvorschau lesen. |
| Prüfung ausstehend | Unter **Gesperrte Uploads** den Stand aktualisieren. Bei einer unterbrochenen Übertragung zunächst die Ablage und diese Liste prüfen. |
| Prüfung oder Ablage nicht verfügbar | Der Inhalt bleibt gesperrt. Nach Behebung der Störung **Erneut prüfen** wählen. Dieselbe Datei behält ihre ID. |
| Datei gesperrt | Die Prüfung hat die Datei abgelehnt. Kein Abruf. Bei Bedarf die Herkunft klären und eine separat geprüfte neue Datei ablegen. |

Die Ablage zeigt Dokumente nur mit Zugriff auf alle verknüpften Datensätze. Eine Projekt- oder Teamfreigabe ersetzt keine Leseberechtigung für eine Anlage. Nach einem Rechteentzug kann ein zuvor sichtbares Dokument auch aus der Kundenmappe verschwinden.

## Wiedervorlagen

Bei einem geprüften eigenen Dokument **Dokumentklasse**, **Belegdatum** und **Zuständig** wählen. Die Mandantenleitung kann weitere Mitglieder anhand der Konto-ID auswählen. Sonst ist die Zuweisung an sich selbst möglich. Die zugewiesene Person benötigt weiterhin die Dokument- und Datensatzrechte.

| Klasse | Termin ab Belegdatum |
| --- | ---: |
| Protokoll | 7 Kalendertage |
| Rechnung | 14 Kalendertage |
| Vertrag | 30 Kalendertage |

Das sind interne Bearbeitungstermine für den ersten Anwendungsstand. Sie legen keine Zahlungs-, Kündigungs- oder Aufbewahrungsfrist fest. Ein Beleg vom 1. Dezember mit der Klasse Protokoll erscheint ab 8. Dezember unter **Meine Wiedervorlagen**. Maßgeblich ist das UTC-Datum. Die Liste enthält den Fälligkeitstag und eine Schaltfläche zum Öffnen. Änderungen der Klasse oder Zuständigkeit ersetzen die bisherige Wiedervorlage.

Die zuständige Person prüft das Original und wählt **Als erledigt markieren** und **Abschluss bestätigen**. Dadurch endet die Wiedervorlage. Das Dokument bleibt erhalten. Ohne Klasse gibt es keinen automatischen Abschluss.
