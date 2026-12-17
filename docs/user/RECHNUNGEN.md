# Rechnungen erstellen und prüfen

Unter **Vertrieb → Rechnungen** finden Sie die Einzelrechnungen und Abrechnungspläne Ihrer Gesellschaft. Die Vorschau arbeitet ausschließlich mit lokalen Testpostfächern. Verwenden Sie erfundene Daten. Keine Datei geht an eine echte Person oder Behörde.

Unter **Ausgang** liegen die ausgestellten Originale. Für die zweite Ausfertigung einer Firmenrechnung, den **Eingang** und den **Einkauf** siehe [Elektronische Rechnungen prüfen](E-RECHNUNGEN.md).

## Vor dem ersten Entwurf

1. Prüfen Sie unter **Projekte & Aufträge → Aufträge → Vertrag** die aktuell vereinbarten Leistungen. Ein noch offener [Nachtrag](NACHTRAEGE.md) zählt erst nach der Annahme. Der Nettobetrag gilt jeweils für die komplette Position.
2. Wählen Sie im **Kundenstamm** unter **Adressen und Geschäftsrollen → Auswahl bearbeiten** eine deutsche Rechnungsadresse. Bei einem abweichenden Rechnungsempfänger zählt dessen eigene ausgewählte Anschrift. Beide Kunden müssen aktiv sein. Ein Interessent benötigt zunächst eine passende Kundenart.
3. Öffnen Sie **Rechnungen** und bei mehreren Gesellschaften den gewünschten Betrieb. Unter **Rechnungsregeln** erfassen Sie eine Bezeichnung, Gültigkeitsbeginn, Absenderanschrift, USt-IdNr., Kontakt, IBAN, Steuersatz, Zahlungsziel und Prüfvermerk. Kontrollieren Sie den Firmennamen einschließlich der notwendigen Rechtsform am Betriebsstamm.
4. Entscheiden Sie, ob eine zweite Person jede Einzelrechnung freigeben muss und ob die Ausstellung die Testzustellung auslöst. Kontrollieren und bestätigen Sie die Einstellungen, dann wählen Sie **Regel speichern**.

Für die [Steuerregeln](STEUERREGELN.md) wählen Sie zusätzlich das Enddatum, die Grundlage und die Art der Besteuerung. Die Regeln bleiben im Verlauf erhalten. Für ein Leistungsdatum zählt die Regel mit dem jüngsten bereits erreichten Beginn. Bei gleichem Beginn gewinnt die zuletzt gespeicherte Fassung. Nach Ablauf einer befristeten Regel ist eine neue Fassung erforderlich. Bereits ausgestellte Belege bleiben unverändert.

## Einen Auftrag abrechnen

Wählen Sie **Neue Rechnung**. Suchen Sie nach Auftragstitel oder Nummer. **Auftrag übernehmen** lädt die vereinbarten Positionen, die Währung und den Empfänger. Hat die Bearbeitung schon begonnen, öffnet sich der zugehörige Vorgang.

Prüfen Sie Anschrift, Empfängerart und Ziel anhand der Kundenvorgaben. Geben Sie einen Nachweis an, etwa die Fundstelle der schriftlichen Mitteilung. Die Anwendung prüft die Angaben technisch. Ob sie tatsächlich zum Vertragspartner gehören, muss die berechtigte Person bestätigen.

| Fall | Ergänzende Angaben | Original und Testziel |
| --- | --- | --- |
| Unternehmen (B2B) | Geschäftskunde, E-Mail, Käuferreferenz und bei Vergabe Lieferanten- und Bestellnummer | XRechnung im UBL-Format, lokales Postfach für die bestätigte E-Mail |
| Privatperson (B2C) | Privatkunde, E-Mail, bei einschlägiger Grundstücksleistung den Aufbewahrungshinweis wählen | PDF, lokales Postfach für die bestätigte E-Mail |
| Öffentlicher Auftraggeber im unterstützten Bundesfall (B2G) | Geschäftskunde, ausdrücklich geprüfte Bundesstelle, E-Mail, Leitweg-ID einschließlich Prüfziffer sowie erteilte Lieferanten- und Bestellnummer | XRechnung im UBL-Format, lokales Postfach für die Leitweg-ID |

Die Empfängerprüfung gilt für diesen Auftraggeber in der gewählten Gesellschaft. Die **Bestellnummer gehört zum einzelnen Auftrag**. Eine neue Empfängerprüfung kann die Bearbeitung anderer offener Rechnungen desselben Kunden betreffen. Gleichen Sie deren Entwürfe danach neu ab.

Ergänzen Sie Betreff, Leistungsdatum und bei Bedarf den Text für den Empfänger. Für eine Einzelrechnung bleibt der Rhythmus **Einmalig**. Vergleichen Sie die Beträge mit der Vereinbarung und wählen Sie **Entwurf speichern**. Bei einer mehrteiligen Leistung sieht die Rechnung beispielsweise so aus.

| Position | Menge | Netto |
| --- | ---: | ---: |
| Waschplätze mit Armaturen montieren | 3 Stück | 837,50 EUR |
| Trinkwasserleitung verlegen | 12 m | 288,00 EUR |
| Dichtheitsprüfung und Inbetriebnahme | 1 pauschal | 82,50 EUR |
| Nettosumme | | 1.208,00 EUR |
| Umsatzsteuer im Rechenbeispiel | 19 % | 229,52 EUR |
| **Bruttobetrag** | | **1.437,52 EUR** |

## Freigeben und ausstellen

- **Vorbereitung** · Reichen Sie die Fassung zur Prüfung ein. Die zweite Person öffnet den Vorgang über den Status **Zur Prüfung**, kontrolliert Absender, Empfänger, Leistungen und Beträge und trägt einen Vermerk ein. Wer den Entwurf vorbereitet oder eingereicht hat, darf diese Fassung nicht selbst freigeben.
- **Entscheidung** · Zwischen **Freigabe erteilen** und **Ablehnen** umschalten, die gewählte Entscheidung prüfen und bestätigen. Nach einer Ablehnung den Vermerk beachten und den Entwurf überarbeiten. Jede Bearbeitung erfordert eine neue Freigabe, sofern diese vorgeschrieben ist.
- **Ausstellung** · Im ersten Fenster **Vorgang aktualisieren** wählen. Eine berechtigte Person außer der freigebenden bestätigt **Rechnung ausstellen**. Bei erlaubter Direktausstellung kann die Person diesen Schritt schon am Entwurf wählen. Vor dem Leistungsdatum ist die Einzelrechnung gesperrt. Die Nummer wird erst bei Ausstellung vergeben.
- **Kontrolle** · Unter **Ausgestellte Belege** stehen Fälligkeit, Beträge, Originaldatei und Testzustellung. Im **Verlauf** sehen Sie die Bearbeitungsstände. Zum Auffinden helfen die Auftragsnummer, die jüngste Rechnungsnummer, der Betreff, der Empfänger und der Status. Bei langen Listen zuerst **Weitere Vorgänge laden**.

Bei einer geänderten Regel, Adresse oder Vereinbarung die Ansicht aktualisieren und den Entwurf neu prüfen. Nach einem Verbindungsabbruch zuerst den gespeicherten Stand öffnen. Änderungen am Original sind ausgeschlossen.

## Wiederkehrende Leistungen

Wählen Sie im Entwurf eine monatliche, vierteljährliche, halbjährliche oder jährliche Abrechnung. Die erste Fälligkeit ist der Bezugstag. Ein optionaler letzter Tag ist eingeschlossen. Der volle vereinbarte Leistungsbetrag fällt je Termin an. Eine Aufteilung eines Gesamtpreises erfordert einen anderen Abrechnungsweg.

Jeder Plan braucht eine unabhängige Freigabe. Danach **Plan aktivieren**. **Fälligkeiten verarbeiten** stellt die bis zum heutigen Berliner Kalendertag fälligen Belege automatisch zusammen und aus. Ein Aufruf verarbeitet höchstens zwölf Termine. Bleiben weitere Termine offen, wiederholen Sie den Lauf. In der Testumgebung stößt die berechtigte Person den Lauf an. Es gibt keinen unbeaufsichtigten Hintergrundversand.

- Für den 31. Januar 2028 folgen der 29. Februar und der 31. März. Die Monatslänge ändert den ursprünglichen Bezugstag nicht.
- Der Leistungszeitpunkt bestimmt die geltende Regel je Termin. Das Zahlungsziel zählt ab dem tatsächlichen Ausstellungsdatum.
- **Plan pausieren** sperrt neue Ausstellungen. Nach **Plan fortsetzen** holt der nächste Lauf offene Termine nach. Bereits verarbeitete Termine werden übersprungen.
- Wenn sich der Vertragsstand oder der Empfänger ändert, pausieren Sie den Plan, prüfen Sie die neue Grundlage und reichen Sie ihn erneut ein. Nach der ersten Ausstellung bleiben Bezugstag und Rhythmus fest.

## Versand prüfen

| Anzeige | Nächster Schritt |
| --- | --- |
| Noch nicht zugestellt | Bei manueller Zustellung den Empfänger prüfen und **Ins Testpostfach zustellen** wählen. |
| Testpostfach nicht erreichbar | **Zustellung wiederholen**. Die Rechnung behält Nummer und Original. |
| Empfangsbestätigung ausstehend | **Bestätigung abrufen** gleicht die vorhandene Empfangskopie ab. |
| Empfängerdaten geändert | Die abweichende Anschrift oder Zustellregel klären. Der alte Beleg wird nicht umadressiert. |
| Empfang bestätigt | Original und Empfangskopie können separat geladen werden. Unter **Belegstand und Versandverlauf** werden die Prüfwerte verglichen. |

Die Vorschau unterstützt inländische EUR-Fälle. Für gemischte Sätze, Steuerbefreiungen, Kleinunternehmer, Steuerschuld des Empfängers und private Arbeitskosten gelten die [gesonderten Voraussetzungen](STEUERREGELN.md). Die technische Probe ersetzt weder eine fachliche Prüfung der Steuerbehandlung noch eine produktive Übermittlung. Für Testzwecke gibt es keine Mahnung, Geldbewegung oder Verbuchung.

Für eine Zahlung vor Ausführung, einen verrechneten Abschlag oder eine abgeschlossene Teilleistung wählen Sie beim Entwurf die passende **Rechnungsart**. Die Anleitung [Vom ersten Abschlag bis zur Schlussrechnung](ABSCHLAEGE.md) führt durch einen Auftrag mit mehreren Zahlungen.

[Rechte und Schnittstelle](../api/BILLING-V1.md) · [Prüfprotokoll](../testing/P03-09-ACCEPTANCE.md) · [Aufträge](PROJEKTE.md)

Für ausgestellte Einzelrechnungen bleibt das Original erhalten. [Storno und Preisberichtigung](STORNO.md) erzeugen eigene Belege mit den jeweiligen Referenzen.

Für das Zahlungsziel einer Einzelrechnung stehen zusätzlich [Skonto und Ratenzahlung](ZAHLUNGEN.md) zur Verfügung. Nach der Ausstellung öffnet **Zahlungen und Mahnwesen** den aktuellen Rest, den Überweisungs-QR und den Verlauf der Testzahlungen und Erinnerungen.
