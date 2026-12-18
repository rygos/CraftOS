# P04-12 · IDS Connect und Warenkorbübernahme

[Issue #141](https://github.com/rygos/CraftOS/issues/141) · [Anleitung](../user/IDS-CONNECT.md) · [Profil und HTTP-Vertrag](../api/IDS-CONNECT-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Eine IDS-Sitzung öffnen und einen Lieferantenwarenkorb sicher empfangen | Bestanden. REQ-M08-L543. Der Browser übergab vier Formularfelder ohne Zugangsdaten an den simulierten Shop. Die Rückgabe führte zur neutralen Bestätigung. Zwei gleichzeitige Rückgaben ergaben einmal HTTP 204 und einmal 404 im Testshop. Falsche Herkunft, Lieferant, Konto, Mandant, Gesellschaft und abgelaufene oder beendete Sitzung ergaben keinen nutzbaren Entwurf. |
| Warenkorb mit zwei Artikelzuordnungen prüfen und als offene Bedarfe übernehmen | Bestanden. REQ-M08-L554. IDS-15 ergab 5,5 MTR × 87,45 EUR je 25 MTR = 19,24 EUR. IDS-22 ergab 2 PCE × 6,30 EUR = 12,60 EUR. Fehlender Preis, unbekannter Artikel und falsche Einheit blockierten die Übernahme. Die Bestätigung erzeugte genau zwei Bedarfe und keine Bestellung. Eine getrennt erstellte Bestellung blieb bei 31,84 EUR trotz 10 % Rahmenrabatt. |

Im [Hosttest](../../tests/integration/ids_smoke.py) lieferte die Prüfung für IDS-15 den Artikel K-15 und für IDS-22 den Artikel V-22. Die Arbeitsliste blieb bis zur ausdrücklichen Bestätigung leer. Die identische Wiederholung lieferte dieselben zwei IDs. Ein nachträglich geändertes Lagerziel wurde abgewiesen. Erst eine weitere Aktion erzeugte einen Bestellentwurf. Nach eigener Freigabe und ausdrücklicher Übermittlung an das lokale Testpostfach blieben die Preisbasen 25 und 1 erhalten. Der interne Hinweis zum Rohr war nicht im Versandinhalt enthalten.

### Sitzung und Eingabe

Die [Tests für XML, Preisberechnung und Sitzungen](../../tests/unit/CraftOS.Host.Tests/IdsBasketTests.cs) prüfen unter anderem das Ende der 15 Minuten, den Wechsel der Anmeldung und Mitgliedschaft, einmalige Schlüssel, parallele Übernahme, Rundung aus der ursprünglichen Preisbasis und die Grenze von 100 Positionen. Pflichtfeldfehler, andere Version, Rückgabe mit Bestellung, DTD, ungültige Zahlen, andere Währungen und fehlerhafte Positionen werden abgewiesen. Die synthetische Rückgabe sowie das veröffentlichte Empfangsbeispiel wurden separat gegen das [IDS-2.5-Schema](https://itek-branchenwissen.atlassian.net/wiki/spaces/DKB/pages/584253523/IDS-Connect%2BVersion%2B2.5%2BSchema%2Bund%2BBeispiele) validiert. Eine gültige XML-Datei ohne Nettopreis bleibt fachlich gesperrt.

Eine unvollständige Formularübertragung ergab bei der ersten Prüfung einen internen Serverfehler. Nach der Korrektur antwortet die Schnittstelle mit HTTP 400 ohne Daten. Der [Regressionstest](../../tests/integration/ids_smoke.py) sendet im Anschluss über denselben Rückgabepfad den richtigen Warenkorb. Mehrfache Felder, Parameter in der URL, unpassende Herkunft, ein fremder Lieferant und ein unbekannter Schlüssel blieben ohne Entwurf. Der Server verwarf nachträglich eingeschleuste Preise, eine fehlende Bestätigung, eine veraltete Prüfsumme und den Übernahmeversuch nach Deaktivierung des Lieferanten.

### Zweiter Tab und Rückgabe

Ein zweiter lokaler Host war für einen Testlieferanten freigeschaltet. Chromium öffnete über HTTPS einen simulierten Shop auf einer reservierten `.invalid`-Adresse. Das Testgegenstück antwortete innerhalb des isolierten Browserkontexts. Die Formularübertragung enthielt ausschließlich `action`, `version`, `hookurl` und `target`. Kein Authorization-Header, kein Cookie und kein Zugriff des neuen Tabs auf das Ausgangsfenster. Das Testgegenstück gab die XML-Daten per Formular an den Host zurück. Die Antwort war HTTP 303 mit `Referrer-Policy: no-referrer` und dem Ziel `/ids/rueckgabe`. Erst der authentifizierte Abruf im Ausgangsfenster zeigte die Positionen. Das wurde in der Desktop- und Handyansicht geprüft.

## Oberfläche

Der [Browserfall](../../tests/e2e/ids-connect.spec.ts) legt Gesellschaft, Lieferant und zwei Artikel an. Er prüft gesperrte Positionen, Fortsetzen, Zurückkehren aus dem Verwerfen-Dialog, Übernahme und die weiterhin leere Bestellliste.

Die beiden unabhängigen Prüfungen am 18.12.2026 ergaben nach der Korrektur keine offenen Befunde. Die erste Runde beanstandete die identischen Schaltflächen bei **Warenkorb verwerfen** und **Zurück zum Warenkorb**. Die destruktive Aktion verwendet jetzt die Warnfarben des Themes. Der Browserfall prüft den Unterschied. Die zweite Runde bestätigte die Gestaltung. Für das Verhalten wurden Neuladen und die unveränderte Position während einer verzögerten Abfrage zusätzlich gemessen und unabhängig nachgeprüft.

- Geprüfter Web-Build `index-DC8-3RUV.js` auf Vite mit ASP.NET Core und PostgreSQL. 134 Zustände, 181 Aufnahmen und 12 Vorher-nachher-Vergleiche. Desktop bei 1.440 und 1.920 Pixeln, mobile Ansicht bei 390 und ergänzend 320 Pixeln, Hell und Dunkel, Tastatur und 200 % Browserzoom mit Textauswahl.
- Keine festgestellten axe-Verstöße oder seitlichen Seitenüberläufe. Die Hinweise zur Kopfzeile betrafen die in der mobilen Kartenansicht optisch ausgeblendete Tabellenüberschrift. Die Werte blieben einzeln beschriftet.
- Vor, während und nach dem Abruf blieben Fokus, markierter Text im Lagerkürzel, Termin und Bildschirmposition gleich. In der schmalen Ansicht blieb der Hauptinhalt bei 122 Pixeln Scrollversatz. Zweimaliges Drücken löste eine Anfrage aus.
- Nach Neuladen und erneuter lokaler Anmeldung ließ sich dieselbe Sitzung mit beiden Positionen und der Summe fortsetzen. Ziel und Bestätigung waren zurückgesetzt. Bei verlorener Antwort nach erfolgreichem Schreiben fand **Erneut prüfen** die gespeicherten Bedarfe, ohne weitere anzulegen. Im Prüferkonto fehlte der Zugang zur Übernahme.

## Lokale Prüfungen am 18.12.2026

- Release-Build, 518 bestandene .NET-Tests, 40 Projekte und 120 Referenzkanten, 14 EF-Modellabgleiche und vier Prüfungen kompilierter Modulgrenzen.
- Beide Web-Typprüfungen, 80 Vitest-Fälle, acht Designfälle, Release-Build und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 57 Browserfällen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Wiederherstellung mit 161 Tabellen, 80 Mandanten und 32 Objekten. PostgreSQL-, Monitoring- und Zeitpunktwiederherstellungstests. Flutter-Analyse, Tests und Linux-Release-Build einschließlich gesondert ausgeführter Hostanbindung.

## Grenzen

Die technische Prüfung gilt für das beschriebene WKE-Profil. Der Zugriff auf einen produktiven Lieferantenshop, eine vollständige IDS-Zertifizierung, physische Mobilgeräte und eine manuelle Screenreader-Prüfung sind nicht nachgewiesen. Die kurze Sitzung liegt in einem einzelnen Hostprozess. Die externe Lieferantenkommunikation und die Produktivfreigabe bleiben offen. Lokale Prüfergebnisse belegen keinen grünen GitHub-Lauf. Siehe [BL-005](../project/BLOCKERS.md).
