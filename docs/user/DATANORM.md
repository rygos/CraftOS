# Artikel und Einkaufspreise aus DATANORM

[Datenaustausch](DATENAUSTAUSCH.md) · [Lieferanten](LIEFERANTEN.md) · [Preise](PREISE.md) · [Dateiformat](../api/DATANORM-V1.md) · [Prüfung](../testing/P04-11-ACCEPTANCE.md)

## Die Zuordnung vorbereiten

Öffnen Sie als gründende Person den richtigen Mandanten und **Datenaustausch → Datenprofil → DATANORM 4 und 5**. Auf dem Handy öffnen Sie zuerst das Menü. Wählen Sie den aktiven Lieferanten, den Hersteller und die Artikelgruppe. Fehlende Stammdaten lassen sich unter **Lieferanten** bzw. **Artikelstamm → Artikel anlegen** ergänzen.

Hersteller und Artikelgruppe gelten für alle neuen Artikel einer Datei. Nutzen Sie getrennte Lieferungen, wenn Hersteller oder Gruppen unterschiedlich sind. CraftOS verwendet die Artikelnummer des Lieferanten als interne Nummer. Eine fehlende Herstellerartikelnummer wird durch dieselbe Nummer ersetzt. Bei bekannten Lieferantenartikeln bleibt die bestehende Zuordnung maßgeblich. Eine abweichende Bezeichnung steht zum Vergleich in der Vorschau.

Auch bei automatischer Vergabe behalten neue importierte Artikel ihre ursprüngliche interne Nummer. Ist ein [Artikelnummernkreis](ARTIKEL.md#katalognummern-einrichten) eingerichtet, vergleichen Sie vor der Bestätigung die angezeigten Zähler vor und nach der Übernahme. Nur neu angelegte interne Artikelnummern können den Zähler erhöhen. Eine reine Preisänderung bei einer schon bekannten Lieferantennummer lässt ihn unverändert.

## Eine Preisliste prüfen

1. ZIP-Archive vorher entpacken. Wählen Sie eine Artikeldatei mit Endung `.001` bis `.999` in DOS-Codierung CP850. Die Grenzen liegen bei 4 MiB, 65.000 Zeilen und 3.000 Artikeln. Das Profil verarbeitet neue Artikelsätze mit Kennzeichen N. Begleittexte und B-Sätze werden gezählt und bleiben außerhalb des Artikelstamms.
2. Geben Sie unter **Preise gültig ab** den Beginn der Kondition an. Dieser Tag kann vom Ausgabedatum der Datei abweichen. Ein neuer Preis mit demselben Gültigkeitsbeginn erzeugt eine weitere Fassung.
3. Tragen Sie für Listenpreise den allgemeinen Rabatt ein. Verwenden Sie **0**, falls kein Rabatt vereinbart ist. Wählen Sie **Preisliste prüfen**. Mit **Prüfung abbrechen** können Sie die Vorschau stoppen. Datei, Zuordnung und Rabatte bleiben erhalten. Ein fehlender Rabatt lässt sich über **Rabatte eintragen** ergänzen. Ein Gruppenrabatt ersetzt den allgemeinen Satz. Auf Nettopreise gibt es keinen weiteren Abschlag.
4. Vergleichen Sie Artikelnummern, Einheit, Preis je Bezugsmenge, Rabatt und Netto je Einheit mit der Datei. Suchen Sie nach Bezeichnung, Nummer oder Rabattgruppe. Zehn Einträge passen auf eine Seite. Unter **Angaben ändern** bleiben Datei und Zuordnung erhalten. Beim Wechsel der Datei werden bisherige Rabatte zurückgesetzt.
5. Kontrollieren Sie den Lieferanten und die Anzahl neuer, geänderter und unveränderter Artikel. Das Häkchen und **Import bestätigen** gelten für die gesamte Datei, einschließlich der ausgefilterten Zeilen. Die Vorschau gilt zehn Minuten. **Auswahl verwerfen** lässt den Katalog unverändert.

Öffnen Sie nach der Übernahme eine Artikelnummer und anschließend **STD · Standard → Preise und Einheiten**. Prüfen Sie im Lieferantenvergleich den passenden Stichtag. Bei einer erneuten Prüfung derselben Preise zum gleichen Datum sind die Artikel unverändert. Eine Bestellung wird dabei nicht ausgelöst.

## Zwei Beispiele zum Nachrechnen

Laden Sie die Dateien über **Beispiel 4 laden** bzw. **Beispiel 5 laden** im Formular. Verwenden Sie einen Testbetrieb mit freien Artikelnummern, etwa mit Lieferant WH-22, Hersteller NORD und Gruppe INST. Prüfen Sie zuerst ohne Rabatt, um die Gruppen einzusehen.

| Datei und Artikel | Betrag laut Datei | Kondition | Netto je Einheit |
| --- | --- | --- | --- |
| [Version 4](../../apps/web/public/vorlagen/datanorm-4.001) · DN-401 Montageschiene | 125,00 EUR je 10 STK | Liste, 12,5 % | 10,9375 EUR je STK |
| Version 4 · DN-402 Rohrschelle | 27,50 EUR je 100 STK | Netto | 0,275 EUR je STK |
| [Version 5](../../apps/web/public/vorlagen/datanorm-5.001) · DN-501 Kupferrohr | 87,45 EUR je 25 MTR | Netto | 3,498 EUR je MTR |
| Version 5 · DN-502 Pressbogen | 6,30 EUR je PCE | Gruppe B2, 20 % | 5,04 EUR je PCE |
| Version 5 · DN-503 Dichtungsring | 36,00 EUR je 100 PCE | Liste, 10 % | 0,324 EUR je PCE |

Bei Version 5 tragen Sie **10** als Listenrabatt und **20** für B2 ein. Lassen Sie B3 frei. PCE und STK bezeichnen Stück, MTR steht für Meter. Beim Abgleich verlangt CraftOS denselben Einheitencode wie im Stamm.

## Einen Fehler beheben

- Bei Datei- oder Zeilenfehlern bleibt die gesamte Übernahme gesperrt. **Fehlerprotokoll speichern** lädt die Textdatei mit allen gemeldeten Zeilennummern und Gründen herunter. Beheben Sie zuerst Fehler im Dateiaufbau. Danach kann CraftOS die fachlichen Zuordnungen prüfen.
- Bei einer bereits vergebenen Nummer prüfen Sie den Lieferanten und die Zuordnung im [Artikelstamm](ARTIKEL.md). Prüfen Sie bei abweichender Einheit, Währung oder inaktiver Standardvariante den Artikel vor einem weiteren Versuch.
- Prüfen Sie nach einer unterbrochenen Verbindung den Katalog und den Preisverlauf. Laden Sie bei einer abgelaufenen oder inzwischen überholten Vorschau die aktuellen Daten erneut und prüfen Sie die Datei nochmals.
