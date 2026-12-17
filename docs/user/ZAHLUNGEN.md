# Zahlungsstand und Mahnwesen

Öffne **Rechnungen → Ausgang**. Die Ansicht zeigt in getrennten Spalten den Bruttobetrag und den offenen Rest. Über **Zahlungsstand** findest du offene, teilbezahlte, überfällige und bezahlte Einzelrechnungen. Der Filter **Erinnerung oder Mahnung fällig** beschränkt die Auswahl auf aktuell zustellbare Vorgänge. Bei mehreren Seiten lädt **Weitere Vorgänge laden** die nächste Seite.

Öffne die Rechnung und wähle **Zahlungen und Mahnwesen**. Oben siehst du die Rechnungssumme, die Zahlungseingänge, den offenen und den überfälligen Betrag. **Zum Beleg** führt zur Originaldatei. Nach Änderungen in einem zweiten Fenster wähle **Zahlungsstand aktualisieren**.

> Die Vorschau arbeitet mit erfundenen Testdaten. Es gibt keinen echten Bankabruf, keine Kartenverarbeitung und keinen echten Mahnversand. Keine echte Zahlung auslösen und keine Kunden-, Karten- oder Zugangsdaten eingeben.

## Zahlungsziel, Skonto und Raten vereinbaren

Bei einer neuen [Einzelrechnung](RECHNUNGEN.md) wählst du unter **Zahlungsvereinbarung** eine von drei Möglichkeiten.

- **Zahlungsziel der Gesellschaft** übernimmt die Frist der gültigen Rechnungsregel.
- **Skonto** gilt vom Ausstellungstag bis einschließlich des angezeigten letzten Tages. Grundlage ist der vollständige Bruttobetrag. Der Abzug wird einmal kaufmännisch auf Cent gerundet. Bei 1.437,52 € und 2 % sind das 28,75 €. Wenn genau 1.408,77 € als einziger Zahlungseingang bis zum Stichtag eingehen, ist die Rechnung ausgeglichen. Ein späterer Eingang über diesen Betrag lässt 28,75 € offen. Maßgeblich ist der bestätigte Zahlungstag. Bei mehreren Teilzahlungen erfolgt kein automatischer Skontoabzug.
- **Ratenzahlung** verteilt den Betrag auf 2 bis 24 Raten. Die Vorbelegung verteilt ganze Cent gleichmäßig und legt den Rest auf die letzte Rate. Du kannst Betrag und Tag jeder Rate ändern. Fristen zählen ab Ausstellung und müssen aufsteigen. Eine geänderte Ratenzahl oder **Gleichmäßig aufteilen** setzt die Vorschläge zurück. Die Summe muss centgenau stimmen.

Die Prüfung vor der Ausstellung zeigt die gewählten Konditionen. Das PDF führt Beträge und Termine auf. Die elektronische Rechnung behält den vollen Zahlbetrag und enthält die vereinbarten Zahlungsbedingungen. Raten sind Teilzahlungen auf einen Beleg. Für die Abrechnung unterschiedlicher Leistungsstände verwende [Anzahlungen und Abschläge](ABSCHLAEGE.md).

Eine spätere Vereinbarung erfasst ein berechtigtes Konto über **Zahlungsweg → Vereinbarung ändern** mit Grund und Bestätigung. Sie gilt ab dem ursprünglichen Ausstellungsdatum und bleibt mit der vorherigen Fassung im Verlauf. Das Original wird nicht umgeschrieben. Nach dem ersten Zahlungseingang oder der ersten Erinnerung ist diese Änderung gesperrt.

## Zahlungen erfassen

1. **Überweisung erfassen** schlägt den aktuellen Zahlbetrag vor. Prüfe Betrag und Zahlungstag. Erfasse eine in dieser Gesellschaft eindeutige Bankreferenz, bestätige den Eingang und wähle **Zahlung erfassen**. Ein Teilbetrag wird zuerst der ältesten offenen Rate zugeordnet. Überzahlungen und doppelte Bankreferenzen werden abgewiesen.
2. **Überweisungs-QR → QR-Code anzeigen** zeigt den Empfänger und seine freigegebene IBAN, den Betrag und die Rechnungsnummer als Verwendungszweck. Vergleiche diese vier Angaben vor jeder Verwendung. Bei ungültiger IBAN gibt es keinen verwendbaren Code. Nach einem Zahlungseingang oder Fristablauf den Stand aktualisieren und den Code neu erzeugen. Bei abweichenden Bankdaten den Vorgang klären. Ändere keine Originaldaten.
3. **Onlinezahlung · Test** und **Kasse · Test** senden eine Anfrage an das lokale Testsystem. Wähle anschließend im berechtigten Konto **Antwort des Testanbieters**. Bei **Ausstehend** bleibt der Betrag offen und eine zweite Zahlung ist gesperrt. **Abgelehnt** gibt die Zahlungswege wieder frei. Erst **Bestätigt** reduziert die Forderung. Eine mehrfach verarbeitete Bestätigung erzeugt keinen weiteren Zahlungseingang.
4. Bei einer unterbrochenen Verbindung den **Zahlungsstand aktualisieren** und die Vorgangsreferenz mit dem Verlauf vergleichen. Niemals eine andere Bankreferenz erfinden, um einen bereits erfassten Eingang nochmals zu speichern. Bei einer offenen Testtransaktion die Antwort auf denselben Vorgang erneut anfordern.

## Erinnerung und zwei Mahnstufen ausprobieren

Wähle **Mahnfristen festlegen** und gib zum Beispiel 2, 5 und 8 Tage ein. Alle Fristen zählen in Kalendertagen ab derselben Fälligkeit. Diese Testfristen treffen keine rechtliche Aussage über Verzug. Prüfe Vertrag, freie Tage und Zahlungsnachweise gesondert. CraftOS berechnet hier weder Zinsen noch Gebühren.

1. Teile 1.437,52 € in 400 € nach 7, 400 € nach 21 und 637,52 € nach 42 Tagen auf. Erfasse einen Eingang von 510,15 €. Die erste Rate ist bezahlt. Von der zweiten bleiben 289,85 € offen. Der gesamte Rest beträgt 927,37 €.
2. **Testdatum vorsetzen** ändert ausschließlich den Stichtag dieses Testbelegs. Am 23. Tag nach Ausstellung lässt sich eine Erinnerung über 289,85 € ins lokale Testpostfach zustellen. Vorher **Mahnsperre setzen** verhindert das. Zum Freigeben den Grund prüfen und **Mahnsperre aufheben** wählen.
3. Prüfe vor dem Versand den Empfänger und den Betrag. Ändert sich die zugeordnete Adresse, muss der Vorgang geklärt werden. Unter **Zahlungsverlauf → Testpostfach und Zustellnachweis** findest du die übermittelte Nachricht mit Ziel, Stufe und Empfangsnummer.
4. Nach weiteren 100 € Zahlung beträgt die erste Mahnung am 26. Tag noch 189,85 €. Nach weiteren 20 € sind am 29. Tag noch 169,85 € überfällig. Eine volle Zahlung auf diese Rate beendet diesen Mahnverlauf. Die nachfolgende Rate hat ihre eigene Frist.

Die Zustellung erfordert für jede Stufe eine bewusste Bestätigung. Je Fälligkeit wird höchstens eine Stufe pro Tag zugestellt. Bezahlte oder stornierte Rechnungen sowie offene Zahlungsvorgänge und Korrekturentwürfe sperren den Versand. Bei bereits eingegangenem Geld ist auch das [Storno](STORNO.md) gesperrt. Rückzahlung, Bankabgleich und Buchung sind gesonderte Vorgänge.

## Geltungsbereich

Die Ansicht gilt für ausgestellte Einzelrechnungen und deren aktive Ersatzrechnungen. Bei Abschlägen und Teilrechnungen bleibt die bisherige Zahlungszuordnung in der Vorgangsakte erhalten. Serienabrechnungen haben noch kein Zahlungskonto pro Termin. Technische Einzelheiten und Rechte stehen im [API-Vertrag](../api/PAYMENTS-V1.md).
