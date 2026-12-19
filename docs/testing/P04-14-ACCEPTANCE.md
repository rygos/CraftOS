# P04-14 · Preis- und Verfügbarkeitsabfragen

[Issue #144](https://github.com/rygos/CraftOS/issues/144) · [Anleitung](../user/PREISABFRAGE.md) · [HTTP-Vertrag](../api/PREISABFRAGE-V1.md) · [Konten einrichten](../operations/LOCAL-BACKEND.md#lieferantenabfragen)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Drei getrennte Angebote für dieselbe Bedarfsposition vergleichen | Bestanden. REQ-M07-L534. Für zwölf Meter ergaben sich 37,20 EUR mit nur acht Metern Bestand sowie zwei vollständige Angebote für 41,98 und 39,00 EUR. Die günstigste vollständige Lieferung betrug 39,00 EUR. Jeder Anbieter erhielt eine eigene Anfrage-ID und ausschließlich seine Artikeldaten. Die Antwort mit fremdem Bezug blieb ohne Preis und Bestand. |
| Preis und verfügbare Menge mit Konto, Quelle, Einheit und Datenstand neu abrufen | Bestanden. REQ-M08-L553. Die erneute Abfrage lieferte einen neueren Zeitstempel, 36 MTR Bestand und 35,40 EUR netto für zwölf Meter. Bei Zeitüberschreitung blieben die übrigen Anbieter vergleichbar. Falsche Konten, alte Stände und unberechtigte Zugriffe ergaben keine nutzbaren Werte. Nach zwei Minuten verschwanden die Angebote im geöffneten Browser. |

Der [Hosttest](../../tests/integration/inquiry_smoke.py) fragt für denselben Bedarf drei unterschiedliche Artikelnummern bei aktiven Lieferanten an. Ein Vergleich mit der Arbeitsliste vor und nach den Abrufen ergab keine Änderung. Ein bereits bestellter Bedarf sowie ein gesperrter oder fremder Lieferant wurden zurückgewiesen. Auch bei zwei gleichzeitigen Anfragen derselben Variante blieben Mengen, Summen und Referenzen getrennt.

### Preisbasis und Verfügbarkeit

| Testfall | Beobachtung |
| --- | --- |
| 87,45 EUR je 25 MTR | Je Meter 3,498 EUR. Die zwölf Meter kosten nach einmaligem Runden 41,98 EUR. |
| 32,50 EUR je zwei Bund zu je fünf Metern | Die Preisbasis beträgt zehn Meter. Zwei Bund als Bedarf werden zu zehn Metern und ergeben 32,50 EUR. |
| Unbekannte Einheit, unzulässige Preisbasis oder zu viele Nachkommastellen | Keine verwendbare Antwort. |
| Teilmenge, Bestand null oder fehlende Antwort | Nur vollständige Angebote werden als günstigste Lieferung gewertet. Eine gemeldete Null bleibt von einer fehlenden Angabe unterscheidbar. |
| Antwort aus der Zukunft, Datenstand an der Zweiminutengrenze oder älter | Preis und Bestand verworfen. Ein getrenntes Angebot kann weiterhin aktuell sein. |

[Rechen- und Gültigkeitstests](../../tests/unit/CraftOS.Host.Tests/InquiryTests.cs) · [Anzeigelogik](../../apps/web/src/inquiries.test.ts)

### Konten und Übertragung

- Der [Adaptertest](../../tests/unit/CraftOS.Host.Tests/WholesalePricesTests.cs) prüft die sieben ausgehenden Datenfelder und den Bezug zur ursprünglichen Anfrage. Falsche Konto-, Mengen- oder Artikelwerte, unbekannte, doppelte und fehlende Felder sowie ungültige Datumsangaben führten zu keiner Übernahme.
- Für den lokalen HTTPS-Versuch liefen zwei Testkonten mit getrennten Zugangsdaten an einer ausschließlich lokal erreichbaren Gegenstelle. Die 14 POST-Aufrufe enthielten jeweils nur die eigenen Daten. Ein falscher Bezug, ein falsches Konto, HTTP 307, mehr als 16 KiB Antwortinhalt und eine Überschreitung der Drei-Sekunden-Frist ließen das zweite Angebot für 37,68 EUR erhalten. Bei einer Sperrung während der Abfrage erhielt die betroffene Zeile den Status `changed` ohne Preis und Bestand. Im Hostprotokoll waren die geprüften Konto-, Token- und Artikelwerte nicht enthalten.
- In einem zusätzlichen Browserlauf mit demselben HTTPS-Profil waren zwei Konten eingerichtet. Das dritte stand auf **Kein Zugang**. Unter **Direktabfrage** erschienen 27,12 EUR für die vollständige Menge und 37,68 EUR für den Bedarf mit nur vier Metern Bestand. Beim zweiten Abruf wurde das erste Angebot wegen einer falschen Kundennummer verworfen. Die verbleibende Teilmenge erhielt keine Bestpreismarkierung.
- Ohne Leserecht auf Einkaufspreise und außerhalb der gewählten Gesellschaft verweigerte der Host den Zugriff. Fremde Artikel, Bedarfe und Kontoauswahlen blieben verborgen. Weder Testkennung noch eine vom Client eingesandte URL, Kundennummer oder Preisangabe erlaubten einen Aufruf an einen anderen Empfänger.

## Bedienung im Dashboard

Der [Browserfall](../../tests/e2e/price-inquiries.spec.ts) prüft einen frei gewählten Artikel sowie eine markierte Bedarfsposition. Er vergleicht aktualisierte Werte, bricht eine laufende Abfrage ab und zeigt nach einem Teilausfall nur die noch gültigen Preise an. Auch bei unterbrochener Netzwerkverbindung blieben der erneute Abruf und die Fehlermeldung im sichtbaren Bereich. Die Einkaufsposition behielt ihren bisherigen Einzelpreis.

- Geprüfter Web-Build `index-9eRRv1GA.js` auf Vite mit ASP.NET Core und PostgreSQL. 193 Zustände mit 304 Aufnahmen sowie 22 Vorher-nachher-Paaren. Desktop bei 1.440 und 1.920 Pixeln, mobile Breite 390 und ergänzend 320 Pixel, Hell und Dunkel, Tastatur und 200 % Browserzoom mit Textauswahl.
- Auf dem schmalen Bildschirm sind Beträge und Eingaben 17 px, ergänzende Beschriftungen 15 px groß. Die gemessenen Auswahlflächen bei 390 px Breite waren 332 × 70 px groß und hatten 8 px Abstand. In beiden Farbmodi blieben Auswahl, Fokus und ein simulierter unterer Sicherheitsabstand von 46 px erkennbar. Kein seitlicher Seitenüberlauf und keine gemeldeten axe-Verstöße in den dokumentierten Zuständen.
- Der verzögerte Abruf hielt Fokus, Menge, Textmarkierung, Lieferantenauswahl und Scrollposition vor, während und nach der Anfrage. Wiederholte Tastendrücke ergaben einen Abruf. Bei Abbruch kehrte der Fokus zu **Preise abrufen** zurück. Nach Ablauf der gesamten Verbindungsfrist von zwölf Sekunden zeigte die Anwendung eine Meldung an der Auswahl. Die Messung ergab nach der Korrektur keine unerwartete Layoutverschiebung in der Preisabfrage.
- Nach 120,048 Sekunden echter Wartezeit enthielt die geöffnete Tabelle weder alte Summen noch Bestandswerte. Der nächste Abruf lieferte neue Zeitstempel. Nach erneuter Anmeldung blieb der Bedarf erhalten. Die Preise mussten neu abgerufen werden. Der Browser speicherte keine Angebote im lokalen oder sitzungsbezogenen Webspeicher.

## Lokale Prüfungen am 19.12.2026

- Release-Build ohne Warnungen, 544 bestandene .NET-Tests, 40 Projekte und 120 Referenzkanten, 14 EF-Modellabgleiche und vier Prüfungen kompilierter Modulgrenzen. Keine Schemaänderung.
- Beide Web-Typprüfungen, 83 Vitest-Fälle, acht Designfälle, Release-Build und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 58 Browserfällen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Wiederherstellung mit 161 Tabellen, 83 Mandanten und 32 Objekten. PostgreSQL-, Monitoring- und Zeitpunktwiederherstellungstests. Flutter-Analyse, zwölf Tests und Linux-Release-Build. Die Hostanbindung wurde gesondert geprüft.

## Grenzen

Alle Lieferanten, Zugangsdaten und Angebote sind synthetisch. Für einen produktiven Abruf sind das [vereinbarte Profil und die Freigabe je Anbieter](../project/BLOCKERS.md#weitere-externe-freigaben-für-spätere-pakete) erforderlich. Der Vergleich begründet keine Bestellung, keine Reservierung und keine verbindliche Lieferzusage. Eine Abnahme auf physischen Geräten und die manuelle Screenreader-Prüfung stehen aus. Die lokalen Ergebnisse belegen keinen grünen GitHub-Lauf. Siehe [BL-005](../project/BLOCKERS.md).
