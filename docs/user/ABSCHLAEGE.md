# Vom ersten Abschlag bis zur Schlussrechnung

Unter **Vertrieb → Rechnungen** wählen Sie eine Gesellschaft und öffnen einen Auftrag. Für einen neuen Vorgang beginnen Sie mit **Neue Rechnung**. Einrichtung und Freigabe sind in der [Anleitung zum Rechnungsausgang](RECHNUNGEN.md) beschrieben. Die Beispielrechnung bleibt im Testbetrieb. Verwenden Sie erfundene Namen und Referenzen.

## Welche Rechnungsart passt?

| Auswahl | Was Sie eingeben | Was im Beispiel passiert |
| --- | --- | --- |
| Anzahlungsrechnung | Vereinbarte Vorauszahlung netto, Beschreibung und geplanter Leistungstag | Erster Beleg vor Ausführung. Ein geplanter Termin erscheint als solcher auf dem Beleg. |
| Abschlagsrechnung | **Gesamter** bis heute erbrachter Leistungsstand netto, Datum und Beschreibung | Der neue Stand löst frühere Zahlungsanforderungen im offenen Abschnitt ab. Die bereits eingegangenen Beträge werden abgezogen. |
| Teilrechnung | Gesamtstand bis zum Abschluss der getrennt vereinbarten und abgenommenen Teilleistung | Dieser Abschnitt erhält eine eigenständige Rechnung. Ein offener Rest bleibt ihr zugeordnet. |
| Schlussrechnung | Beschreibung und Tag der vollständig erbrachten Leistung | Der aktuelle Vertrag bestimmt den Endstand. Bereits separat abgeschlossene Teile sind ausgenommen. Anschließend ist die Reihe geschlossen. |

Die **Einzelrechnung** rechnet den Auftrag auf einmal ab. Der wiederkehrende Abrechnungsplan ist für regelmäßig neu erbrachte Leistungen vorgesehen. Entscheiden Sie sich vor der ersten Ausstellung für die passende Vorgehensweise.

## Beispiel mit zwei offenen Beträgen

Vereinbart sind ein Waschplatz im Erdgeschoss für 800,00 EUR sowie weitere Arbeiten für 408,00 EUR. Alle Beträge in der folgenden Tabelle sind in Euro angegeben. Für den Test gilt ein gemeinsamer Steuersatz von 19 Prozent.

| Beleg | Angefordert bzw. Stand netto | Netto auf dem Beleg | Steuer | Angerechnete Zahlungen | Zahlbetrag bei Ausgabe | Danach eingegangen |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Anzahlung | 200,00 | 200,00 | 38,00 | 0,00 | 238,00 | 238,00 |
| Abschlag | 600,00 | 600,00 | 114,00 | 238,00 | 476,00 | 238,00 |
| Teilrechnung | 800,00 | 800,00 | 152,00 | 476,00 | 476,00 | 400,00 |
| Schlussrechnung | 1.208,00 | 408,00 | 77,52 | 0,00 | 485,52 | 0,00 |

1. Tragen Sie für den Abschlag **600,00** ein. Die zuvor eingegangenen 238,00 EUR werden automatisch angerechnet. Addieren Sie die Zahlbeträge der Belege nicht.
2. Nach Ausführung des Waschplatzes wählen Sie **Folgerechnung erstellen → Teilrechnung**. Bestätigen Sie den vereinbarten Abschnitt. Die 476,00 EUR an bisherigen Zahlungen bestehen aus 400,00 EUR netto und 76,00 EUR Steuer.
3. Erfassen Sie bei der Teilrechnung einen Eingang von 400,00 EUR. Es bleiben 76,00 EUR offen.
4. Zum Schluss wählen Sie **Folgerechnung erstellen → Schlussrechnung**. Prüfen Sie die Positionen und die früheren Zahlungen. Vom gesamten Auftrag entfallen 800,00 EUR netto auf den abgeschlossenen Abschnitt. Die restlichen 408,00 EUR netto ergeben 485,52 EUR brutto.
5. Unter **Zahlungsstand** sehen Sie für den gesamten Auftrag 876,00 EUR bezahlt und **561,52 EUR offen**. Davon gehören 76,00 EUR zur Teilrechnung. Wählen Sie bei jeder weiteren Zahlung den passenden Beleg aus.

Ohne separate Teilrechnung würden bei gleichem Vertragswert und 476,00 EUR eingegangenen Abschlägen 961,52 EUR auf der Schlussrechnung verbleiben. Der gesonderte Ausweis pro Auftrag und pro Beleg hilft, beide Fälle auseinanderzuhalten.

## Zahlungseingang erfassen

Ein berechtigtes Konto wählt **Zahlung erfassen**. Tragen Sie Bruttobetrag, Datum und eine im Betrieb eindeutige Referenz wie `TEST-001` ein. Die Referenz benötigt lateinische Buchstaben oder Ziffern am Anfang. Danach sind auch Punkt, Unterstrich, Schrägstrich und Bindestrich möglich. Groß- und Kleinschreibung unterscheiden keine Zahlungen. Vergleichen Sie Beleg und Eingang vor der Bestätigung. Der Eintrag bleibt im Verlauf erhalten.

- Bei **Abgelöst** ist die frühere Anforderung in einer späteren Abrechnung enthalten. Buchen Sie das Geld auf den aktuellen offenen Beleg des Abschnitts.
- Bei **Zahlung offen** kann eine vollständige oder anteilige Zahlung erfasst werden. Die Vorschau lehnt einen höheren Betrag als die Restforderung ab.
- Nach einer unterbrochenen Antwort zuerst **Vorgang aktualisieren** wählen und die Liste **Zahlungseingänge** prüfen. Eine neue Referenz steht für einen neuen Zahlungsvorgang.
- Ändert sich nach dem Entwurf ein Eingang, den Entwurf mit dem aktualisierten Stand bearbeiten und erneut prüfen. Eine frühere Freigabe erfasst den neuen Stand nicht.

Die Steuer wird je Beleg aus der Nettosumme auf Cent gerundet. Bei einem halben Cent wird aufgerundet. Bei 0,50 EUR netto und 19 Prozent ergeben sich 0,10 EUR Steuer und 0,60 EUR brutto. Zwei Eingänge von 0,21 und 0,39 EUR decken diesen Beleg vollständig ab. Die Schlussrechnung führt die 0,60 EUR mit ihrer Netto- und Steueraufteilung.

**Grenzen der Vorschau.** Die Erfassung dokumentiert den Testeingang. Es gibt keine Geldbewegung und keine Buchung in einer Finanzbuchhaltung. Der Betrieb muss die Vereinbarung, die Leistung und ihre steuerliche Behandlung prüfen. Wechselnde Steuersätze innerhalb eines offenen Abschnitts, Überzahlungen und Erstattungen erfordern eine gesonderte Klärung.

[Schnittstelle und Rechenweg](../api/PROGRESS-BILLING-V1.md) · [Prüfprotokoll](../testing/P03-10-ACCEPTANCE.md)
