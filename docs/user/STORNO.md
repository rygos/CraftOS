# Rechnungen stornieren und berichtigen

Unter **Rechnungen → Ausgang** die Gesellschaft und eine ausgestellte Einzelrechnung öffnen. Alle Angaben gelten für den lokalen Testbetrieb. Nur erfundene Daten verwenden.

## Storno vorbereiten

1. Nummer, Ausstellungsdatum und Betrag unter **Ausgestellte Belege** kontrollieren. Bei einer erneuten Korrektur immer die letzte gültige Fassung wählen. Im Zweifel zuerst das Original herunterladen.
2. Unter **Bearbeitungsstand → Storno vorbereiten** den internen Grund eintragen, den Beleg bestätigen und **Stornoentwurf anlegen** wählen. Die Positionen erscheinen mit umgekehrtem Vorzeichen. Der Auftrag bleibt unverändert. Der Saldo enthält weiterhin die gültige Rechnung.
3. Bei vorgeschriebener Prüfung **Zur Prüfung einreichen**. Eine zweite berechtigte Person prüft die Referenz, die Beträge und den internen Grund. Mit Vermerk und Bestätigung gibt sie die Fassung frei oder lehnt sie ab. Das freigebende Konto kann diese Fassung nicht selbst ausstellen.
4. **Storno ausstellen** wählen und die Ausstellung bestätigen. Ohne vorgeschriebene Prüfung kann die ausstellende Person die Aktion direkt am Entwurf wählen. Der Stornobeleg erhält eine eigene Nummer. Der Belegsaldo sinkt auf null.

**Entwurf zurückziehen** stellt vor der Ausstellung den zuletzt ausgestellten Stand wieder her. Auch ein abgelehnter oder bereits freigegebener Entwurf bleibt mit der Entscheidung und dem Rücknahmegrund im Verlauf dokumentiert. Die Rücknahme verbraucht keine Belegnummer.

## Korrigierten Betrag neu ausstellen

1. Beim stornierten Vorgang **Korrektur vorbereiten** öffnen. Den Nettobetrag der betroffenen Position ändern. Eingabe als Gesamtbetrag der Zeile, beispielsweise `1093,65` für drei montierte Sitzbänke. Menge und Steuersatz bleiben erhalten. Mindestens eine Position muss sich ändern.
2. Den neuen Rechnungsbetrag mit dem vereinbarten Preis abgleichen. Die ursprüngliche Vereinbarung steht unter **Unveränderter Auftrag**. Eine Vertragsänderung muss gesondert nachvollziehbar sein.
3. Einen internen Grund angeben, Beträge und Steuerzuordnung bestätigen und **Korrekturentwurf anlegen** wählen. Wie beim Storno gilt die Prüfpflicht erneut. **Korrekturrechnung ausstellen** übernimmt den neuen Betrag in den Belegsaldo.
4. Unter **Belegkette** die drei Nummern und die Salden vergleichen. Nachträgliche Änderungen an der ausgewählten Empfängerroute, dem vereinbarten Auftrag oder der Steuerregel können eine Neuausstellung sperren. In diesem Fall den Vorgang zurückziehen und die abweichenden Daten fachlich klären.

| Vorgang im Beispiel | Netto | Umsatzsteuer | Brutto | Belegsaldo |
| --- | ---: | ---: | ---: | ---: |
| Rechnung | 1.208,00 EUR | 229,52 EUR | 1.437,52 EUR | 1.437,52 EUR |
| Storno | −1.208,00 EUR | −229,52 EUR | −1.437,52 EUR | 0,00 EUR |
| Korrekturrechnung | 1.100,00 EUR | 209,00 EUR | 1.309,00 EUR | 1.309,00 EUR |

Das Testpostfach führt pro Dokument einen eigenen Zustellnachweis. Ausgestellte Stornos bleiben in der Kette. Für eine weitere Betragskorrektur den zuletzt ausgestellten Ersatzbeleg stornieren. Geänderte Kontaktdaten berechtigen nicht zum Umleiten einer alten Rechnung.

## Übergabe an die Buchhaltung

Für jede Nummer unter **Ausgestellte Belege** das unveränderte Original, gegebenenfalls die Empfangskopie und den Prüfwert sichern. Im Verlauf die verantwortlichen Konten, Zeitpunkte, Freigaben und internen Gründe abgleichen. Bei XML bildet eine `CreditNote` die Rücknahme mit positiven Betragsfeldern ab. In der Belegkette wird sie einmal abgezogen. Privatbelege zeigen im Storno bereits negative Beträge. Die Korrektur ist der neue Gesamtbetrag.

Ursprungsbeleg, Gegenbeleg und Ersatz gemeinsam zur sachlichen Prüfung weitergeben. Den Saldo getrennt mit Zahlungen, etwaigen Erstattungen und dem Nebenbuch abgleichen. CraftOS erzeugt hier keine Kontenbuchung und keine Rückzahlung. Testversand, Aufbewahrung und Einordnung des Einzelfalls benötigen getrennte Prüfungen.

Die Funktion ist auf vollständige Stornos und Preisberichtigungen einzelner EUR-Rechnungen begrenzt. Für Serien und [aufeinander aufbauende Abrechnungen](ABSCHLAEGE.md) sind die abhängigen Folgebelege gesondert zu prüfen. Die Neuausstellung verwendet [XRechnung oder Privatkunden-PDF](RECHNUNGEN.md). Die zusätzliche ZUGFeRD-Ausfertigung und der [Eingangsprüfer](E-RECHNUNGEN.md) unterstützen diese beiden Korrekturtypen noch nicht. [Schnittstelle und Rechte](../api/CORRECTIONS-V1.md) · [Prüfprotokoll](../testing/P03-13-ACCEPTANCE.md).
