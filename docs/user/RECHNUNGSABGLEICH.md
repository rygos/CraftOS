# Bestellung, Lieferung und Rechnung abgleichen

In **Rechnungen → Einkauf** prüfen Sie, ob der Lieferant die vereinbarte Ware zum vereinbarten Preis berechnet. Erst nach Ihrer Bestätigung ordnet CraftOS die Mengen den Lieferungen zu und erfasst projektbezogene Nettokosten. Eine zweite Person gibt die Kosten im Projekt frei. Der Abgleich löst keine Zahlung aus.

## Eine Rechnung prüfen

1. Wählen Sie die Gesellschaft. Fehlt die Rechnung im Einkauf, prüfen Sie unter **Eingang** den [Bestellbezug und die Übergabe](E-RECHNUNGEN.md#einkauf).
2. Suchen Sie in der Liste die Rechnungsnummer und wählen Sie **Abgleichen**. Prüfen Sie den Lieferanten, die Bestellung und die Bestellfassung. Liegt **Abgleich erfasst** vor, öffnen Sie mit **Ansehen** die gespeicherte Zuordnung.
3. Vergleichen Sie pro Artikel die bestellte Menge mit der Rechnungsmenge. **Soll zur Rechnung** ist der vereinbarte Nettobetrag für die berechnete Menge. Bei einer Teilrechnung kann er unter dem Wert der gesamten Bestellposition liegen.
4. Prüfen Sie im **Wareneingang** die Nummern und Zeilen der Lieferscheine. Die verfügbare Menge bezieht sich auf den Abgleich. Eine Lagerreservierung für den Auftrag vermindert diese Menge nicht.
5. Prüfen Sie unter **Projektkosten** den Auftrag und das Arbeitspaket. Bei einem freigegebenen Materialplan ist das Ziel vorgegeben. Bei einem freien Projektbedarf wählen Sie ein Arbeitspaket mit Auftragsbezug im angegebenen Projekt. Lagerpositionen bleiben ohne Projektkosten.
6. Bestätigen Sie Ihre Prüfung mit dem Häkchen und wählen Sie **Abgleich bestätigen**. Unter **Projekte & Aufträge → Soll und Ist → Quellen und Freigaben** erscheinen die Istkosten mit Bestellung, Rechnung, Auftrag und Lieferpositionen. Erfassen Sie denselben Beleg nicht zusätzlich von Hand.

## Was bedeutet der angezeigte Stand?

| Anzeige | Nächster Schritt |
| --- | --- |
| Klärung erforderlich | Die ganze Rechnung bleibt offen. Klären Sie die markierte Zeile und wählen Sie anschließend **Erneut prüfen**. |
| Belege stimmen überein | Mengen, Preis und Herkunft kontrollieren. Die sachliche Prüfung von Leistung und Absender bleibt Ihre Aufgabe. |
| Übernahme offen | Der Einkauf hat die Mengen zugeordnet. Prüfen Sie bei einem Konflikt die Quelle im Projekt. Nach der Klärung **Übernahme fortsetzen** wählen. Bereits erfasste Projektanteile bleiben erhalten. **Noch zu übernehmen** kennzeichnet offene Kosten. |
| Abgleich bestätigt · In Prüfung | Eine andere berechtigte Person prüft die Belege und wählt im [Projekt](PROJEKTE.md#soll-und-ist-vergleichen) **Freigeben**. Bis dahin bleibt die Istsumme für die betroffenen Kosten offen. |
| Kosten freigegeben | Der Soll-Ist-Vergleich berücksichtigt den Nettobetrag. **Ansehen** zeigt weiter die ursprüngliche Zuordnung. |

Nach einem Verbindungsabbruch zuerst **Erneut prüfen** oder die Rechnung aus dem Einkauf erneut öffnen. Wenn sich die zugrunde liegenden Lieferungen geändert haben, prüfen Sie die neuen Zeilen vor der Bestätigung. Nutzen Sie bei einem falschen Rechnungsbetrag einen korrigierten Lieferantenbeleg. Der gespeicherte Einkaufseintrag kann nicht mit **Korrigieren** im Projekt überschrieben werden.

## Abweichungen klären

- **Bestellung oder Absender**. Prüfen Sie Gesellschaft, genaue Bestellnummer, Versandstand, Rechnungsdatum und die bei der Bestellung gültige Anschrift des Lieferanten. Abschläge, geplante Lieferungen und Rechnungen mit Vorbelegen benötigen eine gesonderte Prüfung.
- **Artikel oder Einheit**. Die Artikelbezeichnung oder Nummer muss genau eine Zeile identifizieren. Eine mehrfach vorkommende Schiene mit zwei unterschiedlichen Lieferzielen ist ohne eindeutige Zuordnung gesperrt.
- **Menge**. Prüfen Sie [Teillieferungen und Lagerbuchungen](WARENEINGANG.md) sowie [Reklamationen und Retouren](RETOUREN.md). Gesperrte, abgewiesene, bereits berechnete oder reklamierte Mengen stehen nicht zur Verfügung.
- **Preis**. Vergleichen Sie die Preisbasis, den Rabatt und den verbleibenden Nettowert. Ein gleicher gerundeter Betrag reicht bei unterschiedlichem Einzelpreis nicht aus.
- **Projekt**. Prüfen Sie geänderte Planwerte, fehlende Arbeitspakete und den Projektabschluss. Fehlen die notwendigen Rechte, lassen Sie die Zuordnung von einer berechtigten Person prüfen.

## Beispiel für die Abnahme

Für **AU-207** sind zwölf Montageschienen zu je **9,25 EUR** bestellt. Die Zeilen **LS-207/1** und **LS-207/2** liefern sieben und fünf Stück. Bei **RE-207-B** ergeben 9,75 EUR je Stück **117,00 EUR**. Die Abweichung **+6,00 EUR** verhindert die Übernahme. Prüfen Sie diese Rechnung zuerst.

Bei **RE-207-A** stimmen die **111,00 EUR** netto mit Bestellung und Eingängen überein. Nach Bestätigung und Fremdfreigabe stehen im Projekt **Speicher am Kai** den geplanten **120,00 EUR** tatsächliche **111,00 EUR** gegenüber. Die Differenz beträgt **−9,00 EUR**. Die zwölf Stück sind nun vollständig zugeordnet. Eine weitere Rechnung kann diese Menge nicht noch einmal verwenden.
