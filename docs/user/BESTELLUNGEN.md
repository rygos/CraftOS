# Vom Bedarf zur Bestellung

Unter **Einkauf → Bestellungen** sehen Sie die offenen Bedarfe und die bisherigen Bestellungen einer Gesellschaft. Auf einem großen Bildschirm stehen beide Listen nebeneinander. Auf dem Handy folgt der Bestellverlauf unter den Bedarfen. Die Schaltfläche für den Dunkelmodus befindet sich oben.

## Einen Bedarf erfassen

1. Wählen Sie die Gesellschaft und **Bedarf erfassen**. Sie brauchen einen aktiven [Lieferanten](LIEFERANTEN.md) mit einem passenden Eintrag im Artikelstamm.
2. Wählen Sie den Lieferanten. Geben Sie seine Artikelnummer ein und wählen Sie **Artikel suchen**. Die Vorschläge stammen aus den geladenen offenen Bedarfen. Sie können auch eine andere gültige Nummer eingeben. Prüfen Sie die Bezeichnung und gegebenenfalls die Variante.
3. Entscheiden Sie, wofür Sie das Material benötigen.

| Art | Was Sie eintragen oder prüfen |
| --- | --- |
| Lager | Das Lagerkürzel, etwa HH-01, die Menge und die Einheit. Die Erfassung allein ändert keinen Lagerbestand. |
| Projekt | Ein offenes Projekt dieser Gesellschaft, die Menge und die Einheit. |
| Aus Planung | Wählen Sie im Projekt eine Materialposition aus einem offenen Arbeitspaket. Prüfen Sie Stand, Menge, Einheit, Artikel und Lieferant. Bestätigen Sie ausdrücklich die Übernahme. |

4. Geben Sie den Netto-Einzelpreis **vor** Rahmenrabatt und das Bedarfsdatum an. Mit **Bedarf speichern** oder **Planmenge übernehmen** erscheint die Position in der Arbeitsliste. Ein Lieferanten- oder Nummernwechsel erfordert eine neue Artikelsuche.

Bei Planmaterial übernimmt der Einkauf die Menge aus der Projektakte. Der Einkauf ordnet den dort beschriebenen Bedarf dem passenden Lieferantenartikel zu. Bereits übernommene Zeilen sind gesperrt. Die Freigabe der Planmenge erlaubt noch keinen Versand.

## Bestellungen vorbereiten

Markieren Sie eine Position für eine Lager- oder Projektbestellung. Für eine Sammelbestellung wählen Sie mehrere Positionen desselben Lieferanten. Während der Auswahl sind andere Lieferanten gesperrt. **Auswahl aufheben** gibt die übrigen Positionen wieder frei.

Mit **Bestellung vorbereiten** prüfen Sie Artikel, Herkunft, Menge und Preis. Das Bestelldatum darf nicht nach dem frühesten Bedarfsdatum liegen. Der interne Vermerk bleibt im Betrieb. Prüfen Sie die Positionen vor **Entwurf anlegen**. Danach sind sie fest an die Bestellung gebunden.

Der Entwurf zeigt den am Bestelldatum gültigen Rahmenrabatt und den Nettobetrag. Bei 4 Stück zu 10 EUR und 12 m zu 5 EUR ergibt sich mit 7,50 % Rabatt ein Nettobetrag von 92,50 EUR. Lesen Sie auch die besonderen Konditionen. Freitext wird nicht in den Preis eingerechnet.

## Freigeben oder überarbeiten

Öffnen Sie im **Bestellverlauf** die Bestellnummer. Prüfen Sie die aktuelle Fassung und geben Sie unter **Bestellung freigeben** einen Grund an. Erst **Freigabe bestätigen** erteilt die Freigabe. Wer bis zu einer Grenze freigeben darf, kann genau diesen Nettobetrag noch freigeben. Fehlt die Grenze oder ist die Summe höher, benötigen Sie eine Person mit unbeschränkter Freigabe. Eine eigene Berechtigung erlaubt die Änderung der Grenze mit Begründung.

Mit **Neue Fassung** können Sie vor dem Versand das Datum und den Vermerk ändern oder geänderte Lieferantendaten und Vertragsbedingungen übernehmen. Geben Sie den Grund an. Die alten Fassungen bleiben im Verlauf und die neue Fassung braucht eine eigene Freigabe. Bei einem Konflikt laden Sie den Stand erneut und vergleichen ihn vor der nächsten Aktion.

## Versand im Testpostfach

**Es wird kein echter Lieferant kontaktiert.** Das Testpostfach steht nur in der lokalen Entwicklungsumgebung mit Testkonten zur Verfügung.

1. Wählen Sie nach der Freigabe **Testversand**. Prüfen Sie den Empfänger. Für eine Übung mit fehlender Empfangsbestätigung markieren Sie zusätzlich die entsprechende Option. Bestätigen Sie mit **An Testpostfach senden**.
2. Bei **Versand unklar** wählen Sie **Versand klären → Eingang abgleichen**. CraftOS prüft den bereits gespeicherten Beleg. Kein zweiter Auftrag geht heraus. Wenn der Abgleich fehlschlägt, vergleichen Sie den Verlauf und die Referenz mit der zuständigen Person. Legen Sie dafür keine zweite Bestellung an.
3. Bei **Gesendet** kann das berechtigte Testkonto unter **Lieferantenantwort testen** eine Bestätigung oder Ablehnung mit Mitteilung speichern. Öffnen Sie **Elektronischer Sendebeleg**, um den Inhalt der Übertragung zu prüfen. Die Antwort bleibt mit der versandten Fassung verknüpft.

Nach einem Verbindungsabbruch zuerst die Arbeitsliste oder die Bestellung erneut öffnen. Eine gespeicherte Änderung mit fehlgeschlagenem Folgeabruf lässt sich erneut lesen. Kontrollieren Sie die vorhandene Bestellung, bevor Sie einen neuen Bedarf erfassen.

## Ware zuordnen

Über **Wareneingang** direkt an der versandten oder bestätigten Position gelangen Sie zur [Lieferung und Qualitätsprüfung](WARENEINGANG.md). Die gleichnamige Schaltfläche auf der Arbeitsliste zeigt alle Zielorte der Gesellschaft. Heben Sie zuvor eine laufende Bedarfsauswahl auf. Nach dem ersten Eingang ist die nachträgliche Ablehnung der gesamten Bestellung durch den Testlieferanten gesperrt.

Für die [Prüfung der Lieferantenrechnung](RECHNUNGSABGLEICH.md) öffnet der Einkauf die übergebene Rechnung unter **Rechnungen → Einkauf**. Halten Sie die Nummer der versandten Bestellung und die zugehörigen Lieferscheinzeilen bereit.

## Warenkorb aus dem Shop

Über [IDS-Warenkorb](IDS-CONNECT.md) können Sie mehrere Positionen desselben Lieferanten als offene Lagerbedarfe erfassen. Heben Sie zuvor eine laufende Bedarfsauswahl auf. Die Liste zeigt bei übernommenen Positionen die IDS-Positionsnummer und das Warenkorbdatum. Ein Rahmenrabatt gilt nur für die übrigen Positionen. Prüfen Sie in der Bestellakte den Gesamtbetrag, bevor Sie die Bestellung freigeben.

## Preis und Verfügbarkeit vor einer Bestellung

Mit genau einem markierten Bedarf öffnet **Preisabfrage** den [Vergleich für die offene Menge](PREISABFRAGE.md). Ohne Markierung können Sie einen Artikel suchen und die Menge selbst eingeben. Der Vergleich lässt Lieferant und Preis an der Bedarfsposition unverändert. Prüfen Sie vor der Freigabe die Angaben in der Bestellung.

## Lieferantendienste und EDIFACT

Bei Bedarfen aus UGL, OCI oder einer Herstellerkonfiguration stehen Verfahren, Position und Referenz an der Bedarfszeile. Öffnen Sie für einen neuen Abruf die [Lieferantendienste am Artikel](LIEFERANTENDIENSTE.md). Eine freigegebene Testbestellung können Sie im [EDIFACT-Testpostfach](LIEFERANTENDIENSTE.md#eine-bestellantwort-testen) prüfen. Die Anzeige **Klärung erforderlich** bedeutet, dass die Bestellreferenz der Antwort nicht zum Versand passt.
