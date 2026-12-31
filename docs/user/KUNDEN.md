# Kundenstamm

**Mandant auswählen → Kundenstamm**. Verwenden Sie in der lokalen Testumgebung nur erfundene Angaben. [Adressen und Geschäftsrollen pflegen](ADRESSEN.md). [Immobilien verwalten](IMMOBILIEN.md). [Aktivitäten und Vertrieb](VERTRIEB.md). [Dokumente ablegen und wiederfinden](DOKUMENTE.md). [Daten übernehmen und Dubletten zusammenführen](DATENAUSTAUSCH.md).

## Kunden erfassen und finden

1. **Kunde anlegen** öffnen. Für Personen **Privatkunde**, für Firmen **Geschäftskunde** auswählen. **Interessent** bezeichnet eine mögliche spätere Geschäftsbeziehung. Die Art lässt sich später im Profil ändern.
2. Einen Namen eingeben. Im Standardmodus **Manuell** eine im Mandanten eindeutige Nummer vergeben, etwa `KD-41`; bei automatischer Vergabe wird die Nummer erst beim Speichern zugeteilt. Es sind bis zu 32 Zeichen erlaubt. Verwenden Sie A–Z, Ziffern, Punkt, Bindestrich oder Unterstrich. Die Nummer muss mit einem Buchstaben oder einer Ziffer beginnen. Kleinbuchstaben werden beim Speichern in Großbuchstaben umgewandelt.
3. Bei Bedarf mehrere Ansprechpartner eintragen und **Kunde speichern** wählen. Das Profil zeigt den gespeicherten Stand.
4. Über **Zur Kundenliste** nach Namen oder Nummer suchen. Kundenart und Bestand lassen sich kombinieren. **Weitere Kunden laden** ergänzt bei Bedarf die nächsten 25 Einträge. Den Namen auswählen, um ein Profil zu öffnen.

Eine bereits vergebene Nummer bleibt auch nach dem Archivieren gesperrt. Bei einem Konflikt die Eingabe prüfen. Hat jemand das Profil zwischenzeitlich geändert, den Entwurf abbrechen, **Profil aktualisieren** wählen und die Änderung mit den aktuellen Daten wiederholen.

## Projektakte ansehen

Öffnen Sie im **Kundenstamm** das Profil und wählen Sie **Projekte des Kunden**. Die Liste zeigt die bereits freigegebenen Projekte dieses Kunden mit Nummer, Name und Gesellschaft. Wählen Sie das gewünschte Projekt für die Leseansicht aus. **Zum Kundenprofil** lädt dasselbe Profil neu. Ihre Suchfilter für die Kundenliste bleiben erhalten.

Der Einstieg setzt Projektleserecht voraus. Schließen Sie eine laufende Kundenbearbeitung oder einen Dublettenvergleich zuerst ab. Änderungen an der Akte sind weiterhin über [Projekte & Aufträge](PROJEKTE.md) möglich.

## Kontakte pflegen

Unter **Kunde bearbeiten** zuerst mit **Kontakte finden** nach Name, E-Mail oder Telefonnummer suchen. Ein Treffer lässt sich mit **Verknüpfen** übernehmen. Sonst **Neuer Kontakt** auswählen und einen Namen eingeben. E-Mail und Telefon sind freiwillig. Bis zu 32 Kontakte können gleichzeitig einem Kunden zugeordnet sein. Beim Bearbeiten einer Zuordnung wird erst mit **Kunde speichern** geschrieben.

- **Kontakt bearbeiten** im Profil ändert die gemeinsamen Angaben bei allen zugeordneten Kunden des Mandanten.
- **Zuordnung lösen** entfernt nach dem Speichern nur diese Verbindung. Der Kontakt bleibt über die Kontaktsuche auffindbar.
- **Kunde archivieren** erfordert eine Bestätigung. Über die Auswahl **Bestand → Archiviert** und **Suchen** lässt sich das Profil wieder öffnen und reaktivieren. Das Archiv ist keine Löschfunktion.

## Wer darf was sehen?

Die Mandantenverwaltung vergibt die Rechte unter **Rollen und Rechte**. **Kunden lesen** erlaubt die Kundenliste und die Profile im gesamten Mandanten. Hinzu kommt bei Bedarf **Kunden bearbeiten** für die Stammdaten. Für Kontakte sind zusätzlich **Kontakte lesen** und zur Pflege **Kontakte bearbeiten** erforderlich. Zuordnungen erfordern beide Bearbeitungsrechte. Wer nur Kunden bearbeitet, lässt alle Kontaktzuordnungen unverändert. Die Person, die den Mandanten angelegt hat, verfügt über alle vier Rechte.

Kunden und Kontakte erhalten durch die Erfassung keinen Zugang zur Anwendung.

## Kunden- und Objektnummernkreise

In **Unternehmensstruktur → Gesellschaft → Unternehmenskonfiguration → Nummernkreise im Überblick** öffnet der Mandanteninhaber den Kundennummernkreis oder Objektnummernkreis. Beide gelten für **alle Gesellschaften des Mandanten**, getrennt voneinander. Der bisherige manuelle Modus bleibt Standard; andere Fachmodule und die Rechenbelege/Rechnungen sind davon unabhängig.

1. Vergabemodus auswählen, Format (z. B. `KD-{NR}`), Mindeststellen (z. B. 6) und gewünschten nächsten Zähler einstellen.
2. Einen Änderungsgrund angeben und **Sicheren Zähler prüfen**. Die Vorschau berücksichtigt vorhandene, archivierte und reservierte Nummern; sie vergibt noch keine Nummer. Bei einer höheren sicheren Untergrenze diese ausdrücklich übernehmen und erneut prüfen. Das Übernehmen ändert nur den gewünschten nächsten Zähler; die vorherige Vorschau gilt dann nicht mehr. Die Hilfen am Geltungsbereich und am nächsten Zähler erläutern, warum ein neuer Prüfstand erforderlich ist.
3. **CRM-Nummernkreis speichern**. Bei automatisch werden Nummern erst beim Speichern des neuen Kunden/Objekts vergeben; das angezeigte Beispiel ist unverbindlich. Bei manuell geben Sie eine gültige eindeutige Nummer selbst ein. Eine automatisch vergebene Kundennummer kann nicht nachträglich geändert werden. Bei einem manuellen Kundenwechsel bleibt die vorherige Nummer dauerhaft reserviert.

Beim bestätigten Datenimport werden Originalnummern erhalten und der sichere nächste Zähler sichtbar fortgeschrieben. Wenn sich der Zahlenstand zwischen Vorschau und Bestätigung ändert, muss die Vorschau neu erstellt werden. Bereits vergebene Nummern werden weder umnummeriert noch zurückgesetzt. Wird der maximale Zähler erreicht, muss die Fachkonfiguration geprüft werden; der Kreis springt niemals auf 1 zurück.

Vor diesem Upgrade bereits geänderte Kundennummern können nur anhand einer autorisierten alten Datenquelle vollständig ergänzt werden, da der bisherige Änderungsverlauf keine vorherigen Nummernwerte speicherte. Es findet keine automatische Rekonstruktion aus Vermutungen statt.
