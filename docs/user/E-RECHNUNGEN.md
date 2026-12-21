# Elektronische Rechnungen prüfen

**Nur synthetische Testdateien verwenden.** Die lokale Vorschau nutzt eine isolierte Dateiprüfung mit einem künstlichen Prüfmerkmal. Sie schützt nicht für den Betrieb mit fremden Originalen. Die Beispiele enthalten keine Zahlungsaufforderung.

## Zwei Formate für dieselbe Rechnung

1. **Rechnungen → Ausgang** öffnen und die ausstellende Gesellschaft wählen. Für einen [Unternehmensauftrag](RECHNUNGEN.md) die Käuferreferenz und die tatsächliche Bestellnummer hinterlegen. Eine Einzelrechnung prüfen und ausstellen.
2. Unter **Ausgestellte Belege** das **Original als XML** herunterladen. Die XRechnung behält ihre Rechnungsnummer, auch wenn sich die Adresse später ändert.
3. Im Abschnitt **ZUGFeRD 2.5.2 · EN 16931** die zusätzliche Ausfertigung bestätigen und **ZUGFeRD erstellen** wählen. Über **ZUGFeRD als PDF** herunterladen. Die Zusatzdatei wird nicht automatisch versandt. Sie gehört zu derselben Forderung.
4. Im PDF-Betrachter mit Anhangsfunktion die Datei `factur-x.xml` suchen. Nummer, Ausstellungsdatum, Empfänger, Leistungen und Beträge mit dem XML-Original vergleichen. Bei Anzahlungen steht das geplante Datum im Leistungszeitraum. Ein leeres Lieferfeld kann hier einen Prüfhinweis auslösen.

Privatbelege bleiben PDFs ohne Rechnungsanhang. Beim Bundesempfänger ist die XRechnung mit geprüfter Leitweg-ID vorgesehen. In der Testumgebung wird nur ins lokale Postfach zugestellt.

## Rechnung empfangen

1. Als empfangender Betrieb **Rechnungen → Eingang** wählen. Der Name der ausgewählten Gesellschaft muss dem Rechnungsempfänger entsprechen. Dieser Abgleich allein beweist die Identität des Lieferanten nicht.
2. Unter **E-Rechnung einlesen** die Testdatei auswählen. Unterstützt wird ein [Ausschnitt der Formate](../api/ELECTRONIC-INVOICES-V1.md#unterstützte-daten) XRechnung 3.0.2 als UBL-XML bis 512 KiB und ZUGFeRD 2.5.2 im Profil EN 16931 als PDF bis 4 MiB. Ein gewöhnliches PDF enthält keine auswertbare Rechnung in diesem Profil.
3. Gesellschaft kontrollieren, Ablage bestätigen und **Prüfen und archivieren** wählen. Ein Dateitausch setzt die Bestätigung zurück. Die Anwendung zeigt den Bericht und bei erfolgreicher Prüfung die strukturierten Daten an. Auf dem Handy folgen auf den Bericht die Positionen, Summen und die Übergabe.
4. Lieferant, Leistung, Rechnungs- und Bestellnummer, Bankverbindung und offene Summe unabhängig prüfen. Bei ZUGFeRD auch die sichtbaren PDF-Angaben mit der Ansicht abgleichen. Abweichungen vor einer Übergabe mit dem Lieferanten klären. Keine der Aktionen veranlasst eine Überweisung.
5. Mit **Zurück zum Rechnungseingang** die Liste öffnen. Die Suche findet Lieferanten, Nummern, Formate und Prüfgründe. Bei mehr als 25 Einträgen weitere Eingänge laden.

| Anzeige | Was zu tun ist |
| --- | --- |
| Technisch geprüft | Die von CraftOS unterstützten Daten wurden gelesen. Vor der Weitergabe sachlich prüfen. |
| Gesperrt | **Prüfgrund ansehen** wählen und eine korrigierte oder passende Datei anfordern. Die Übergabe bleibt gesperrt. |
| Übergeben | Der Bestellbezug liegt dem Einkauf vor. Die Rechnungsnummer und das Übergabedatum lassen sich dort abgleichen. |

Dieselbe Datei erneut einzulesen öffnet den vorhandenen Eintrag. Geht derselbe Beleg zum Beispiel zusätzlich als XRechnung ein, bleibt die zweite Fassung mit einem Duplikathinweis gesperrt. Vergleichsmerkmale sind Gesellschaft, Umsatzsteuer-ID des Lieferanten und Rechnungsnummer.

## Original und Prüfbericht

Unter **Archiv und Prüfsummen** stehen Eingangszeit, verantwortliches Konto, Regelstand und SHA-256 des Originals. Bei ZUGFeRD wird auch die Prüfsumme der eingebetteten Rechnungsdaten angezeigt. **Original herunterladen** erfordert ein gesondertes Recht. Gesperrte Dateien können Berechtigte zur Untersuchung unverändert mit der Endung `.bin` sichern. Nicht öffnen. Bei fehlender Dateiprüfung oder Abweisung vor der Archivierung entsteht kein Eintrag.

## Einkauf

Stimmt die Bestellnummer mit den Unterlagen überein, den Abgleich bestätigen und **An den Einkauf übergeben** wählen. Fehlt die Bestellnummer, ist die Übergabe gesperrt. Keine Nummer erfinden. Unter **Rechnungen → Einkauf** erhält ein berechtigtes Konto die Referenz und die Beträge mit einem Nachweis. Öffnen Sie dort den [Rechnungsabgleich](RECHNUNGSABGLEICH.md), um die Bestellung und die Lieferungen zu prüfen. Die Übergabe allein löst weder Projektkosten noch eine Zahlung aus.

## Beispiel zur Sichtprüfung

Zwei Fachbücher zusammen 50,10 EUR netto, Wartung 100,50 EUR netto. Die Steuern betragen 3,51 EUR und 19,10 EUR. Der Zahlbetrag ist **173,21 EUR**. Die beiden Formate des Beispiels nacheinander beim selben Testempfänger hochladen. Der erste Eingang lässt sich einmal weitergeben. Der zweite bleibt mit einem Duplikathinweis im Archiv. Weitere Beispiele können über die [lokale Rechnungsprüfung](../testing/TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) erzeugt werden.
