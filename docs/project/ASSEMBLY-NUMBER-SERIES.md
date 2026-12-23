# P02-05 · Nummernkreis für Baugruppen und Leistungen

Teilaufgabe von [#368](https://github.com/rygos/CraftOS/issues/368), noch keine nutzbare Konfiguration und keine Datenbankmigration. Die erste isolierte Stufe präzisiert Format, Zuordnung und Vorschau; sie reserviert, schreibt und übermittelt keine Nummer. Der bestehende Create-/Revise-Pfad bleibt unverändert.

## Fachliche Grenzen

Der bestehende `assembly_head` hat je Mandant und Nummer genau einen eindeutigen, unveränderlichen Kopf. `service`, `kit` und `package` teilen sich diesen Nummernkreis; eine zusätzliche Gesellschafts- oder Typtrennung würde mit der tatsächlichen Eindeutigkeit kollidieren. Neue Versionen eines Kopfs erhalten keine neue Nummer. Bestehende Köpfe bleiben unverändert und belegen ihre Nummer weiterhin; wir erfinden keine historische Zuteilung.

- Ohne Konfiguration: bisherige zwingende manuelle Nummer, gleiche `CatalogNumber.Normalize`-Semantik. Katalog erlaubt 48 ASCII-Zeichen einschließlich Schrägstrich, nicht die kürzere CRM-Grammatik.
- Konfiguriert: genau einmal `{NR}`, Mindestpadding 1–12, positive Nummer bis 999999999999, Format muss auch für die größte Nummer der vorhandenen Kataloggrammatik entsprechen. Keine freien Ausdrücke oder Kalender-Reset. Eingabemuster werden in ASCII-Großbuchstaben normalisiert.
- Alt-/manuelle Nummern erhöhen den Zähler ausschließlich bei exakt kanonischer Format-Rückprüfung. Andere Nummern bleiben dennoch durch die bestehende Kopf-Eindeutigkeit belegt. Der aus dem Altbestand abgeleitete Wert muss aus dem tatsächlich gesperrten Mandantenbestand kommen, nicht aus HTTP-Feldern.
- Neuer Vorschlag: Maximum aus aktuellem geschütztem Floor, optionalem expliziten Start und erkanntem Bestandsmaximum plus eins. Bei Muster-/Moduswechsel niemals rückwärts. 1000000000000 ist der erschöpfte Zustand, niemals eine Nummer. Ein Wechsel zu manueller Zuteilung anderer freier Nummern bleibt möglich; ein erschöpfter Auto-Kreis lässt sich nicht durch Umbenennung oder Startwert zurücksetzen.
- Auto verlangt fehlende Nummer und eine explizite stabile Request-ID; manuell bleibt der bisherige Aufruf ohne Request-ID kompatibel. Ein Vorschlag enthält Nummer, Einstellungsrevision und geplanten nächsten Floor, jedoch keine erfolgreiche Vergabe, kein Receipt und keine Kollisionsfreigabe. Wiederholung desselben Vorschlags selbst verändert keinen Bestand.

## Nächste Laufzeitstufe (nicht implementiert)

Modul-eigene unveränderliche Einstellungseditionen und Vergaben, monotone Floor-Zeile und minimale private Request-Quittierung: exakter Mandant, Konto, Mitgliedschaft, Request-ID, kanonischer Eingabedigest, zugehöriger Kopf und erste Edition. Alle bisherigen Kopfnummern sind dauerhaft geschützt; Altbestand ohne künstliche Vergabehistorie. Neue Zuordnungen müssen durch tatsächliche Kopf- und Erstversionsreferenzen geschützt sein. Ein identischer berechtigter Retry erhält die ursprüngliche Edition, niemals die inzwischen neueste Version. Falsche Request-ID, geänderter Inhalt oder Mitgliedschaft werden nicht übernommen.

- Konfiguration: Eigentümer mit den bereits vorhandenen gezielten Rechten zum Lesen von Produkten/Baugruppen **und** Bearbeiten von Baugruppen `catalog.assemblies.edit` und Leistungsansätzen `catalog.installation.edit`. Keine neue Standardrolle. Anlage unverändert getrennte vorhandene Rechte für `compose` bzw. `measure`, Konfigurationsrecht ersetzt diese nicht.
- Ein tenantweiter Baugruppen-Typlock vor Einstellungs-/Floor-/Kopfprüfung; dieselbe Reihenfolge für Konfiguration und alle Create-Pfade. Ein tatsächlicher historischer Maximalwert wird set-basiert aus allen exakt passenden Köpfen ermittelt, kein Laden des gesamten Katalogbestands und keine unbeschränkte Nummernsuche. Die eindeutige Kopfnummer bleibt zusätzliche Datenbankgrenze. Konkrete Isolation/Domainprüfung unter parallelen Anlegen/Revisionen und Variante-/Graphänderungen nachweisen.
- Aktuelle Rechte zuerst, Request-Quittierung vor neuer Vergabe, exakte erwartete Einstellungsrevision, bestehende Graphprüfung, Kopf, Version, Teile/Ansätze, Floor, Zuordnung und Quittierung in einer Transaktion. Keine automatische Wiederbelegung, kein Löschen von Historie. Robuste SQL-Zuordnung, erzwungene Zeilenisolierung und minimale vorhandene Rollenrechte. Leer-only Rückmigration: nur wenn keine Einstellung/Floor/Zuordnung/Quittierung oder neuer Marker existiert; andernfalls verweigern, niemals Daten löschen.
- Vollständige Sicherung und Wiederanlauf einschließlich Konfiguration, Floor, Zuordnung, Quittierung; relevanter selektiver Export muss explizit geprüft werden, keine Markerentfernung oder automatische Übernahme fremder Zähler. Erst nach echter PostgreSQL-Migration, Recovery, Kestrel- und Rechteprüfungen, UI sowie vollständiger CI ableitbar.

Die weiteren getrennten internen Produkt-, Hersteller- und Artikelgruppenkreise benötigen koordinierte Anlage/Artikelimport/Lieferantenfeed-Transaktionen. Diese Stufe verändert weder diese Bereiche noch externe Hersteller-/Lieferantennummern, SKU/Barcode, Varianten- oder Positionscodes.

## Prüfplan

Die neuen xUnit-Tests prüfen die katalogeigene Zeichen-/Längengrammatik, Zahlenformat einschließlich 48 Zeichen, sämtliche Paddingbreiten und Ziffernliterale, exakten Rücklauf, fremde/übergepolsterte Werte, Altbestand-/Floor-/Modusfortschritt, Erschöpfung, ungültige Zustände und das deterministische, nicht mutierende Vorschauergebnis. Der alte manuelle Create- und Revise-Pfad bleibt unberührt. Tatsächliche Laufzeit-/Migrations-/Berechtigungs- und Wiederanlaufprüfungen stehen aus; diese Stufe schließt #368 nicht.
