# Lieferanten und Rahmenverträge

Öffne **Einkauf → Lieferanten**. Auf dem Handy findest du den Bereich über **Menü öffnen**. Das Verzeichnis durchsucht die Nummer, den aktuellen Firmennamen und den Ort. Mit **Alle anzeigen** setzt du die Suche zurück. Ab dem 26. Treffer gibt es **Weitere Lieferanten laden**.

## Einen Lieferanten anlegen

1. Wähle **Lieferant anlegen**. Gib eine dauerhafte Lieferantennummer ein. Im Beispiel ist das `HH-104`. Wenn du bereits Lieferantenartikel im Artikelstamm gepflegt hast, übernimm genau deren Lieferantenschlüssel.
2. Trage Firma, Straße, Postleitzahl, Ort und Länderkürzel ein. Kontaktperson, Telefon und E-Mail sind freiwillig. Speichere den Eintrag.
3. Über **Stammdaten bearbeiten** kannst du Angaben berichtigen und die Änderung begründen. Eine Sperre gilt für alle Gesellschaften des Mandanten. Der Verlauf bleibt lesbar. Bei gesperrten Lieferanten gibt es keine anwendbaren Rabatte, neuen Verträge oder Bewertungen. Die Aufhebung eines bestehenden Vertrags bleibt möglich.

Die Lieferantennummer wird in Großbuchstaben gespeichert. Sie beginnt mit einem Buchstaben von A bis Z oder einer Ziffer. Danach sind zusätzlich Punkt, Bindestrich, Unterstrich und Schrägstrich möglich. Die Nummer ist höchstens 48 Zeichen lang und bleibt fest.

## Einen Einkauf prüfen

Öffne den Lieferanten. Bei genau einer zugeordneten Gesellschaft ist sie bereits ausgewählt. Andernfalls wähle den Betrieb. Setze das **Bestelldatum** und wähle **Stand anzeigen**. Nach einem Wechsel verschwinden die vorherigen Ergebnisse bis zum neuen Abruf. **Aktualisieren** lädt denselben Stichtag erneut.

**Bewerten** erfasst die Erfahrung an einem bestimmten Tag. Ein Punkt bedeutet mangelhaft, zwei schwach, drei ausreichend, vier gut und fünf sehr gut. Qualität, Termintreue und Service zählen gleich. Fünf, vier und fünf Punkte ergeben 4,67 von 5. Halte den Anlass kurz in der Begründung fest. Der Bewertungstag darf höchstens heute sein. Maßgeblich ist das Datum in Deutschland.

Das Profil zeigt die letzte Bewertung bis einschließlich Bestelldatum. Bei mehreren Bewertungen am selben Tag zählt der zuletzt gespeicherte Eintrag für diesen Tag. Eine später erfasste ältere Lieferung verdrängt keine neuere. **Alle Bewertungen** zeigt auch Einträge außerhalb des Stichtags.

## Rahmenvertrag und Rabatt

Mit **Neuer Vertrag** erfasst du Nummer, Anfang, Ende, Rabatt in Prozent, Sonderkonditionen und Grund. Beide Grenztage gelten mit. Für Tage ohne Rabatt kannst du `0,00` eingeben. Derselbe Lieferant darf bei derselben Gesellschaft keine überlappenden Vertragslaufzeiten haben.

| Bestelldatum | Beispiel bei einem Vertrag vom 1. bis 30. Juni mit 7,50 % |
| --- | --- |
| 31. Mai | Noch kein gültiger Vertrag |
| 1. und 30. Juni | 7,50 % und die vereinbarten Konditionen |
| 1. Juli | Kein Rabatt aus diesem Vertrag |

**Vertrag ändern** ersetzt die gültige Fassung derselben Vertragsnummer. Unter **Alle Vertragsfassungen** findest du auch künftige und abgelaufene Vereinbarungen. **Aufheben** erfordert einen Grund und eine Bestätigung. Es entwertet den Vertrag für seine gesamte Laufzeit, ohne frühere Fassungen wieder in Kraft zu setzen. Für eine Verkürzung der Laufzeit ändere stattdessen das Enddatum. Die Anzeige am Stichtag verwendet immer den heutigen Kenntnisstand. Sie rekonstruiert keine damals gespeicherte Bestellung.

Wenn zwei Personen gleichzeitig ändern, prüfe den Stand vor einem erneuten Speichern. Bei einer unterbrochenen Verbindung kann der Server die Änderung bereits übernommen haben. Eine bestätigte Änderung mit fehlgeschlagenem Profilabruf kannst du mit **Profil erneut laden** nachsehen.

## Artikelnummer nachschlagen

Bei der Lieferantensuche kannst du eine Nummer aus der angezeigten Liste als Vorschlag auswählen. Das Verzeichnis durchsucht auch Namen und Orte.

Gib unter **Artikel nachschlagen** die Artikelnummer des Lieferanten ein. Wenn der Katalog bei Lieferant `HH-104` die Nummer `D-140` kennt, erhältst du den internen Artikel und die aktiven Varianten. Die Kombination aus Lieferant und Nummer entscheidet. Allein eine interne Artikelnummer reicht hier nicht. Das Eingabefeld bietet die letzten fünf gefundenen Nummern dieses offenen Profils wieder an. Beim Wechsel zu einem anderen Lieferanten verschwinden die Vorschläge. Der Browser speichert dafür keinen dauerhaften Suchverlauf in CraftOS.

## Wer sieht was?

Die Verwaltung vergibt [getrennte Rechte](../api/PURCHASING-V1.md). Das Verzeichnis und die Kontaktdaten gelten im gesamten Mandanten. Bewertung und Vertrag gelten für eine zugeordnete Gesellschaft. Wer nur Lieferanten lesen darf, sieht bei seiner Gesellschaft Bewertungen, aber keine Vertragsinhalte. Ohne Gesellschaft bleiben die Stammdaten erreichbar. Die Artikelsuche setzt Leserechte am Artikelstamm voraus.

Die Lieferantenverwaltung allein löst keine Bestellung, Nachricht, Zahlung oder Lagerbewegung aus. Verwende in der lokalen Vorschau ausschließlich erfundene Daten.

Die [DATANORM-Übernahme](DATANORM.md) verwendet die Nummer eines aktiven Lieferanten zur Zuordnung der Artikel. Prüfe deshalb zuerst die Lieferantennummer im Stamm.

Für einen [IDS-Warenkorb](IDS-CONNECT.md) muss der Lieferant aktiv sein. Die Zuordnung zum Artikelstamm verwendet die Nummer des Lieferanten und dessen Artikelnummer. Bei einer Änderung am Lieferanten prüfe den aktuellen Stand und starte bei Bedarf eine neue Sitzung.

Für die [Preisabfrage](PREISABFRAGE.md) braucht jeder aktive Lieferant seine eigene Artikelnummer am selben Artikel und einen Zugang für die ausgewählte Gesellschaft. Eine Änderung der Lieferantendaten während der Anfrage macht die zugehörige Antwort ungültig.

Über die [Lieferantendienste am Artikel](LIEFERANTENDIENSTE.md) lassen sich Unternehmens-ID und Anschrift aus SHK-Connect oder Open Connect vergleichen. Eine Auskunft im Testbetrieb ändert die gespeicherte Adresse nicht.
