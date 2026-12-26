# Daten übernehmen und Dubletten prüfen

[Mandantenverwaltung](MANDANTEN.md) · [Kunden](KUNDEN.md) · [Artikel](ARTIKEL.md) · [Felder und API](../api/TRANSFERS-V1.md)

Für Artikeldateien mit Einkaufspreisen verwenden Sie das [DATANORM-Profil](DATANORM.md).

## Erst prüfen, dann bestätigen

Die gründende Person öffnet den gewünschten Mandanten und **Datenaustausch**. Prüfen Sie den Mandantennamen oben. Verwenden Sie für die Erprobung ausschließlich erfundene Daten. Sichern Sie vor einer Migration den bisherigen Bestand und bewahren Sie die Quelldatei getrennt auf.

1. Wählen Sie **Kunden und Kontakte**, **Artikel und Hersteller** oder **ToolTime · zugeordnete Kunden**. Das letzte Profil ist für die Übernahme vorgesehen. Für die eigenen Profile liefert **Bestand exportieren** eine Beispieldatei mit der richtigen Reihenfolge. Speichern Sie bei großen Beständen alle angebotenen Teile. Halten Sie den Quellbestand währenddessen unverändert.
2. Wählen Sie CSV mit Semikolon und UTF-8, Excel mit einem Blatt und Textzellen oder JSON mit einer Liste von Objekten. Pro Datei sind höchstens 200 Datenzeilen und 1 MiB möglich. Die Dateiendung muss passen. Eine Kundenakte mit mehreren Kontakten gehört vollständig in denselben Teil. Übernehmen Sie die Bezüge unverändert und formatieren Sie Nummern als Text.
3. Über **Importdatei** und **Vorschau prüfen** erhalten Sie die Mengen. Vergleichen Sie getrennt, wie viele neue und bereits vorhandene Kunden, Kontakte und Zuordnungen die Datei beschreibt. Bei Artikeln zählen auch neue Hersteller und Gruppen. Ein Kontakt für zwei Kunden ergibt einen Kontakt und zwei Zuordnungen.
4. Eine Fehlermeldung nennt die Zeile oder betrifft die gesamte Datei. Die erste Datenzeile ist Zeile 2. Korrigieren Sie die Quelle und wählen Sie sie erneut. **Auswahl verwerfen** beendet die Vorschau ohne Übernahme.
5. Bestätigen Sie nach dem Abgleich innerhalb von zehn Minuten die Mengen und klicken Sie **Import bestätigen**. Gleiche Einträge werden beim nächsten Lauf wiedererkannt. Bei Verbindungsabbruch zuerst dieselbe Datei erneut prüfen. Eine veränderte Zuordnung bleibt bis zur Klärung gesperrt.

Bei **Artikel und Hersteller** bleiben interne Artikelnummern, Hersteller- und Gruppenkürzel aus der Datei erhalten. Für jeden eingerichteten [Katalognummernkreis](ARTIKEL.md#katalognummern-einrichten) zeigt die Vorschau den aktuellen und den nächsten sicheren Zähler. Prüfen Sie beide Werte vor der Bestätigung. Wird zwischenzeitlich eine Nummer vergeben oder eine Einstellung geändert, kann eine neue Vorschau erforderlich sein. Eine Kollision stoppt die gesamte Übernahme. Fehlende interne Nummern müssen Sie in der Quelldatei ergänzen.

Der Export umfasst aktive Kunden mit ihren verknüpften Kontakten oder den Artikelstamm mit Hersteller und Gruppe. Preise, Varianten neben der neuen Standardvariante, Dokumente, Vorgänge und historische Akten gehören nicht in diesen Austausch. Für eine vollständige Sicherung gilt [Sicherung und Wiederanlauf](../operations/RECOVERY.md).

## Beispiel für eine zugeordnete ToolTime-Datei

Aus dem [Kundendatenexport](https://support.tooltime.app/de/articles/4538822-datenexporte-aus-tooltime) die benötigten Spalten in die gezeigte Vorlage übernehmen. Die Überschriften hier sind die Eingabespalten in CraftOS. Prüfen Sie insbesondere führende Nullen und entscheiden Sie bei mehreren Ansprechpartnern vorab über die getrennten Kontaktbezüge im Kundenprofil.

```csv
Kundennummer;Firma;Vorname;Nachname;E-Mail;Telefon
K-012;"Büro; Süd";Eva;Frost;frost@example.test;+49 123
K-016;;Uwe;Stein;stein@example.test;1234
```

Der erste Eintrag ergibt einen Geschäftskunden, der zweite einen Privatkunden. Beide erhalten je einen Kontakt. Ein identischer zweiter Lauf meldet zwei bestehende Kunden, zwei Kontakte und zwei Zuordnungen. Es wurde kein externes Kundenkonto verbunden.

## Zwei Kundenakten zusammenführen

Öffnen Sie im **Kundenstamm** zuerst die Akte, die aktiv bleiben soll. Über **Dubletten prüfen** erscheinen Vorschläge derselben Kundenart mit gleichem Namen oder einem gemeinsam verknüpften Kontakt. Gleiche Namen sind kein Identitätsnachweis. Prüfen Sie im Zweifel zuerst die Adressen und die Geschäftsvorgänge beider Akten.

Mit **Vergleichen** sehen Sie, welche Kundennummer erhalten bleibt und welche ins Archiv wechselt. Bei Unsicherheit hilft **Vergleich abbrechen**. Erst die genaue Nummer der früheren Akte und **Zusammenführung bestätigen** führen die Verknüpfung aus. Erscheint ein Konflikt, laden Sie beide Profile neu und prüfen Sie die Auswahl.

Die Kontakte werden gemeinsam verknüpft. Frühere Adressen, Objekte, Dokumente und Vorgänge bleiben unter ihrer bisherigen ID erreichbar. **Frühere Akten anzeigen** führt vom Hauptprofil ins Archiv, **Zum Hauptprofil** wieder zurück. Eine so verknüpfte Akte lässt sich nicht einzeln reaktivieren. Eine irrtümliche Zusammenführung benötigt eine gesondert geprüfte Datenkorrektur.
