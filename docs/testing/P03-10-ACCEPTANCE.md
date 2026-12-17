# P03-10 · Abschlags- und Schlussrechnungen

17.12.2026 · [Issue #105](https://github.com/rygos/CraftOS/issues/105) · [Bedienung](../user/ABSCHLAEGE.md) · [Schnittstelle V1](../api/PROGRESS-BILLING-V1.md)

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Vier Belegarten und Ausstellungen | Bestanden. REQ-M04-L428. Ein Auftrag über 1.208,00 EUR netto führte zu vier getrennten Ausgaben mit Freigabe- oder Bearbeitungshistorie. Anzahlung 238,00 EUR brutto, Abschlag 476,00 EUR zahlbar, Teilrechnung 476,00 EUR zahlbar, Schlussrechnung 485,52 EUR zahlbar. Zwei gleichzeitige Ausstellungen des Abschlags und die Wiederholung lieferten einen Nachfolger. Nach dem Abschluss war keine neue Fassung möglich. |
| Kumulativer Zahlungsstand | Bestanden. REQ-M04-L429. Zahlungen von 100,00, 138,00, 238,00 und 400,00 EUR ergaben 876,00 EUR. Die offene Teilrechnung über 76,00 EUR und der verbleibende Schlussbetrag ergaben 561,52 EUR. Die beiden letzten Eingänge reduzierten die Summe auf null. Nummern, Dateiprüfwerte und frühere Fassungen blieben unverändert. |
| Berechtigungen und Zuordnung | Bestanden. Das Prüfkonto konnte keine Zahlung erfassen. Ein fremder Betrieb fand den Vorgang nicht. Vorbelege eines anderen Auftrags, doppelte und fehlende Referenzen sowie eine Zahlung auf einen abgelösten Stand wurden abgewiesen. |
| Parallelität und Freigabe | Bestanden. Zwei gleichzeitige Eingänge mit gleicher Anforderungs-ID erzeugten einen Journaleintrag. Ein abweichender Inhalt, ein veralteter Kontostand und die wiederverwendete Referenz wurden abgewiesen. Ein neuer Eingang nach Freigabe sperrte die Ausstellung bis zur Überarbeitung. |
| Rundung und Grenzen | Bestanden. Die beiden Teilbeträge 0,21 und 0,39 EUR decken 0,50 EUR netto und 0,10 EUR Steuer vollständig ab. Bei voller Anzahlung kann der Schlussbetrag null sein. Zu hohe und negative Beträge, ein rückläufiger Stand und eine neue Steuergruppe im offenen Abschnitt wurden zurückgewiesen. |

[Backendtests](../../tests/unit/CraftOS.Host.Tests/ProgressTests.cs) · [HTTP und Datenbank](../../tests/integration/progress_smoke.py) · [Webtests](../../apps/web/src/billing.test.ts) · [Chromium](../../tests/e2e/billing.spec.ts)

## Browser und Aktualisierung

Eine bestehende lokale Testkopie wurde von `InvoiceLedger` auf `ProgressInvoices` aktualisiert. Der Abruf der fünf älteren Vorgänge einschließlich der früheren Ausgaben und Prüfwerte gelang. Hinzu kamen drei separate Aufträge für Abschlag, Teilabschluss und private Schlussrechnung.

Beim Auftrag „Waschplätze im Kontor“ wurde ein überhöhter Eingang im Formular gesperrt. Nach 400,00 EUR Eingang war der Restbetrag der Teilrechnung 76,00 EUR. Das zweite Konto prüfte mobil den Entwurf der Schlussrechnung. Nach der Freigabe und der Ausstellung zeigte das Auftragskonto vier Belege und zwei offene Forderungen. Ein weiterer Durchlauf prüfte den direkten Sprung ins Konto, die Wahl des offenen Belegs und die Bedienung bei 320, 390, 820 und 1.440 CSS-Pixeln. Es gab in den untersuchten Ansichten keinen seitlichen Überlauf und keine automatisiert erkannten A/AA-Verstöße. Bei angeschnittenen Elementen blieben einige Kontraste für das Werkzeug unentscheidbar.

Die Eingabe zeigt jetzt auch bei 320 Pixeln die vollständige Belegnummer und den offenen Betrag getrennt an. Der erste neue Browser-Test fand die Rechnungsauswahl mit dem Text der umgebenden Beschriftung nicht. Der korrigierte Test verwendet die Rolle und den zugänglichen Namen der Auswahl. Er hat die Erfassung einer Anzahlung, eine abgewiesene Überzahlung, das Zurücksetzen der Bestätigung und die Anrechnung von 20,00 EUR auf 119,60 EUR erfolgreich geprüft.

## Dateinachweis

Beim ersten Vergleich gab der [offizielle Validator](P03-09-ACCEPTANCE.md#originaldateien-und-format) zu einer Anzahlung die Information `BR-DE-TMP-32` aus. Die XML-Fassung nennt den geplanten Tag jetzt als Zeitraum. Das tatsächliche Lieferdatum bleibt bei dieser Vorauszahlung leer. Die erneute [Formatprüfung](TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) akzeptierte alle vier Stufen mit bestandener Schema- und Schematronprüfung. Im privaten PDF wurden Vorbeleg, Steueranteil, anrechenbarer Bruttobetrag und verbleibende 1.436,92 EUR geprüft. Die interne Zahlungsreferenz erschien in keiner der Ausgaben.

## Abschlusslauf

Die beiden Personen haben auch eine nachträgliche Zahlung von 100,00 EUR nach der Freigabe erprobt. Die bisherige Fassung ließ sich danach nicht mehr ausstellen. Bei der Überarbeitung sank der angeforderte Schlussbetrag von 961,52 auf 861,52 EUR. Der Vorgang brauchte eine erneute Freigabe.

Beim ersten Gesamtlauf hatte der neue Rechnungstest den Dunkelmodus für das gemeinsam genutzte Testkonto eingeschaltet gelassen. Zwei spätere Tests fanden dadurch eine andere Voreinstellung vor. Der Rechnungstest stellt das vorgefundene Farbschema jetzt im Abschlussblock wieder her und wartet auf die bestätigte Änderung. Im zweiten Lauf bestanden alle drei Browsergruppen mit 1, 39 und 1 Testfällen. Die 1.074 erfolgreichen Prüfschritte umfassen auch die Testanbieter und die Wiederherstellung von 124 Tabellen, 57 Mandanten und 27 Dateien. Die Wiederherstellung in der lokalen Testumgebung dauerte 18,505 Sekunden.

Die Release-Prüfung bestand mit 278 .NET-Tests, zwölf EF-Modellvergleichen und vier kompilierten Architekturproben. Typprüfung, 38 Webtests, Webbuild, acht Designprüfungen und die Flutter-Prüfungen waren erfolgreich. Der separate Dateilauf lieferte acht vom Referenzvalidator akzeptierte XML-Dateien ohne Meldungen und zwei mit qpdf geprüfte PDF-Dateien. Die vier XML-Dateien der Grundfälle waren bytegleich mit den Vergleichsdateien aus P03-09.

## Grenzen

Die Proben decken den dokumentierten inländischen EUR-Fall mit einem Steuersatz im offenen Abschnitt ab. Keine VOB-Abnahme, Bankbewegung, Finanzbuchung oder Steuerfreigabe. Die Prüfung mit echten Mobilgeräten, Screenreader und unabhängiger fachlicher Freigabe bleibt separat. Keine Produktionszulassung.
