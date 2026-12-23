# Immobilien und Gebäudestruktur

Im [Kundenprofil](KUNDEN.md) **Immobilien** öffnen. Das Profil bestimmt den führenden Kunden des Objekts. Andere Kunden können Eigentümer, Mieter oder Hausverwaltung sein. Die [Geschäftsrollen](ADRESSEN.md) des Kunden werden dafür nicht automatisch übernommen.

## Objekt erfassen

1. **Immobilie anlegen** auswählen und Objektnummer und Namen eingeben. Die Nummer muss im Mandanten eindeutig sein, auch gegenüber dem Archiv. Es gelten dieselben Zeichenregeln wie für die Kundennummer.
2. **Gebäude hinzufügen** wählen. An einem Gebäude lassen sich Geschosse anlegen, an einem Geschoss Räume. Die Namen müssen innerhalb derselben Ebene unter demselben direkten Vorgänger eindeutig sein. Ein Raum „Bad“ darf also in mehreren Geschossen vorkommen.
3. Über **Umbenennen** die Bezeichnung korrigieren. **Entfernen** ist nur bei leeren Einträgen verfügbar und muss bestätigt werden. Es entfernt den Eintrag dauerhaft. Die Immobilie selbst lässt sich mit ihren Beziehungen und ihrer Struktur archivieren. Im **Immobilienarchiv** ist eine Reaktivierung möglich.

## Mieterwechsel dokumentieren

1. Im Objekt **Beziehung ändern** öffnen und als Objektrolle **Mieter** wählen.
2. Unter **Gültig ab** den ersten Tag des neuen Mietverhältnisses angeben. Bereits eingetretene Wechsel sind möglich. Eine Terminplanung für künftige Wechsel gibt es hier nicht.
3. Nach dem neuen Kunden suchen, **Wählen** und **Beziehung speichern**. Der bisherige Eintrag endet unmittelbar vor dem gewählten Tag. Bei einem Wechsel am 1. Juni ist also der 31. Mai der letzte Tag der bisherigen Zuordnung.
4. Über **Bisherige Beziehungen** den Verlauf prüfen. Bei einem Leerstand **Ohne Nachfolge beenden** wählen und den ersten Tag ohne Zuordnung eintragen. Das gleiche Verfahren gilt für Eigentum und Hausverwaltung.

Das Modell führt pro Immobilie und Rolle eine aktuelle Partei. Mehrere gleichzeitig aktive Mietparteien in einzelnen Räumen oder Eigentumsquoten sind nicht abgebildet. Der Verlauf verweist auf den Kundenstamm und zeigt dessen aktuellen Namen. Er ist kein Vertragsarchiv.

## Verwendung und Rechte

**Angebotsbetreff anzeigen** und **Einsatzort anzeigen** lesen die aktuellen Stammdaten aus Sicht von Vertrieb und Kundendienst. Beide verwenden den führenden Kunden und dieselbe Immobilie. Die Vorschau erstellt keinen Auftrag und kein Angebot. Änderungen werden beim nächsten Abruf sichtbar.

**Kunden lesen** ist Voraussetzung. **Immobilien lesen** erlaubt die Objektstruktur. **Immobilien bearbeiten** erlaubt die Pflege. Für die Rollen und den Verlauf ist zusätzlich **Objektbeziehungen lesen** erforderlich. Zum Ändern der Beziehungen werden beide Lese- und Bearbeitungsrechte benötigt. Bei einem Konflikt den Entwurf abbrechen, **Objekt aktualisieren** wählen und den aktuellen Stand prüfen.

Bei konfiguriertem [Objektnummernkreis](KUNDEN.md#kunden--und-objektnummernkreise) und automatischer Vergabe wird die Nummer erst beim Speichern zugeteilt. Im manuellen Standard bleibt eine eindeutige Objektnummer erforderlich. Der Objektnummernkreis ist mandantenweit und unabhängig vom Kundennummernkreis.
