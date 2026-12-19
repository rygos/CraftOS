# Lieferantendienste und Kataloge

Öffnen Sie **Artikelstamm**, wählen Sie einen Artikel und dann **Lieferantendienste**. Oben sehen Sie Gesellschaft, Lieferant und dessen Artikelnummer. Bei mehreren Zuordnungen wählen Sie zuerst den passenden Eintrag. Ein Wechsel verwirft die bisherige Antwort.

Der Hinweis **Testbetrieb** gilt für alle Online-Dienste dieser Seite und den EDIFACT-Testversand. **Lokale Simulation** arbeitet mit Musterdaten. Eine **externe Testgegenstelle** erhält die angezeigte Anfrage. Nutzen Sie dort ausschließlich freigegebene Testdaten. Bestätigte Importe, Bedarfe und Versandnachweise bleiben im gewählten Mandanten gespeichert.

## Unterlagen finden

1. Wählen Sie **Open Masterdata** und **Daten abrufen**. Vergleichen Sie die Lieferanten- und Herstellerartikelnummern mit dem Artikel.
2. Lesen Sie das Datenblatt direkt oder wählen Sie **Datenblatt speichern**. In der Explosionszeichnung stehen Nummern neben den Bauteilen. Die **Ersatzteilliste** nennt zu jeder Position Bezeichnung, Bestellnummer und Stückzahl.
3. Im lokalen Test wechseln Sie auf **Zeichnung fehlt** und rufen die Daten erneut ab. Das Datenblatt bleibt verfügbar. **Unbekannter Artikel** stoppt die Zuordnung und entfernt die vorherige Antwort.

Eine Auskunft von **SHK-Connect** oder **Open Connect** zeigt Verzeichnis, Unternehmens-ID und übermittelte Anschrift. Prüfen Sie die Angaben vor einer Änderung in [Lieferanten](LIEFERANTEN.md). Der Abruf selbst ändert keine Adresse und legt keine Dokumente im Archiv ab.

## Aus einer Rückgabe einen Bedarf machen

| Dienst | Auswahl am Beispielartikel `V-22` | Ergebnis der lokalen Simulation |
| --- | --- | --- |
| UGL | Preisangebot abrufen | Drei Stück für insgesamt 12,60 EUR netto |
| OCI | Warenkorb abrufen | Vier Stück zu 32,50 EUR je zehn Stück ergeben 13,00 EUR netto |
| xi:opd | Variante **WAND · Wandmontage** wählen | Zwei Stück zu je 8,25 EUR ergeben 16,50 EUR netto |

Prüfen Sie **alle** Positionen, Einheiten, Varianten und Preisbasen. Die Referenz verbindet die Rückgabe mit der späteren Bedarfszeile. Ein Rahmenrabatt wird auf die Nettopreise kein zweites Mal angewendet. UGL und OCI benötigen bei mehreren aktiven Varianten die Standardvariante `STD`. Bei xi:opd muss die gewählte Variante in der Antwort enthalten sein.

Tragen Sie **Lagerkürzel** und **Benötigt bis** ein. Bestätigen Sie Ihre Prüfung und wählen Sie **Bedarfe übernehmen**. Unter [Bestellungen](BESTELLUNGEN.md) finden Sie die offenen Positionen mit Herkunft und Referenz. Eine Bestellung wird erst nach weiteren Schritten angelegt und freigegeben.

Die Vorschau gilt zehn Minuten. **Erneut prüfen** behält Lager und Termin bei und löscht den Prüfhaken. Bei einer Unterbrechung prüfen Sie die offenen Bedarfe, bevor Sie die Übernahme wiederholen. Dieselbe Rückgabe mit identischen Eingaben erzeugt keine zweite Position. Fehlt eine Zuordnung, korrigieren Sie Artikelnummer, Variante oder Preisbasis im Artikelstamm und rufen die Daten erneut ab. Ein inaktiver Anschluss benötigt eine passende [Testfreigabe](../operations/LOCAL-BACKEND.md#lieferantendienste).

## Eine Katalogdatei einlesen

Öffnen Sie als Mandanteninhaber **Datenaustausch**. Wählen Sie das Datenprofil, den aktiven Lieferanten, den Hersteller und die Artikelgruppe. Sie können für beide Profile direkt eine Beispieldatei laden.

| Datei | So prüfen Sie die Vorschau |
| --- | --- |
| **ELDANORM 0196** (`.001` bis `.999`) | In der Beispieldatei steht `EL-12`, Druckschalter 12 V, 8,45 EUR je Stück ab 01.01.2027. Das Preisdatum kommt aus der Datei. |
| **BMEcat 1.2** (`.xml`) | Setzen Sie **Preise gültig ab**. Der Beispielkatalog enthält `BM-210`, Eckventil 1/2 Zoll, 7,90 EUR je Stück und `BM-211`, Dichtring 21 mm, 4,80 EUR je zehn Stück. `C62` bezeichnet hier ein Stück. |

Wählen Sie **Preisliste prüfen**. Vergleichen Sie insbesondere **Absender laut Datei** mit dem gewählten Lieferanten. Beide Muster verwenden den fiktiven Absender „Musterhandel“. Ohne feste Kundenzuordnung in der Datei legen Sie selbst den Ziellieferanten fest. Prüfen Sie vor einem echten Dateiimport die Herkunft und die Nutzungsrechte.

- **Artikel suchen** grenzt nur die Anzeige ein. **Import bestätigen** verarbeitet nach Ihrer Bestätigung die gesamte geprüfte Datei. Über die interne Artikelnummer öffnen Sie danach den Artikel.
- Bei Fehlern nennt die Vorschau die betroffene Zeile oder einen Dateifehler. Korrigieren Sie die Quelle und prüfen Sie erneut. Bei einem Konflikt bleiben bestehende Artikel und Preise erhalten.
- Unveränderte Daten müssen Sie nicht erneut übernehmen. Nach zehn Minuten oder bei einer zwischenzeitlichen Änderung benötigen Sie eine neue Prüfung.

## Eine Bestellantwort testen

1. Öffnen Sie in **Bestellungen** eine freigegebene Testbestellung. Wählen Sie **Testversand** und das Nachrichtenformat **EDIFACT D.01B · ORDERS**. Prüfen Sie Empfänger und Betrag und wählen Sie **An Testpostfach senden**.
2. Unter **Elektronischer Sendebeleg** finden Sie die Nachricht, die Bestellfassung und ihre Referenz. **Gesendet** bezieht sich auf das Testpostfach. Der Lieferant hat damit noch nichts bestätigt.
3. Wählen Sie **EDIFACT-Antwort testen**. Erst bei **Antwort abrufen** geht die Bestellnachricht an die angezeigte Simulation oder Testgegenstelle. Bestätigen Sie dies ausdrücklich.
4. Probieren Sie lokal zuerst **Unbekannte Bestellreferenz**. **Klärung erforderlich** lässt die Bestellung gesendet. Wählen Sie danach **Bestätigt**. Der Verlauf zeigt beide Antworten und die Bestellung ist bestätigt. Für **Abgelehnt** benötigen Sie eine andere gesendete Testbestellung.

Wenn der Dienst fehlt, prüfen Sie Gesellschaft, Rechte, aktiven Lieferanten und die Lieferantenartikelnummer. Ein Lesekonto darf keinen Testversand auslösen. Über den [technischen Vertrag](../api/LIEFERANTENDIENSTE-V1.md) und das [Prüfprotokoll](../testing/P04-13-ACCEPTANCE.md) lassen sich Umfang und Grenzen je Profil nachvollziehen.
