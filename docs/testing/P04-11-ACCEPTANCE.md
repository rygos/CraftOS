# P04-11 · DATANORM

[Issue #139](https://github.com/rygos/CraftOS/issues/139) · [Anleitung und Rechenbeispiele](../user/DATANORM.md) · [Satzarten und HTTP-Vertrag](../api/DATANORM-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Artikel und Einkaufspreise mit DATANORM 4 und 5 prüfen und übernehmen | Bestanden. REQ-M08-L542. Version 4 lieferte DN-401 mit 10,9375 EUR je STK und DN-402 mit 0,275 EUR je STK. Version 5 lieferte DN-501 mit 3,498 EUR je MTR, DN-502 mit 5,04 EUR und DN-503 mit 0,324 EUR je PCE. Unbekannte Versionen und fehlerhafte Satzlängen blieben mit Zeilenangabe ohne Übernahme. Die zweite Lieferung änderte nur den betroffenen Einkaufspreis. |

Die [Vorlage 4](../../apps/web/public/vorlagen/datanorm-4.001) enthält einen Listenpreis je zehn Stück und einen Nettopreis je hundert Stück. Mit 12,5 % Rabatt auf den Listenpreis stimmen beide Einzelpreise im gespeicherten Verlauf. Bei [Version 5](../../apps/web/public/vorlagen/datanorm-5.001) ersetzten 20 % für Gruppe B2 den allgemeinen Satz von 10 %. Die Nettokondition je 25 Meter blieb ohne Abschlag.

Im [Hosttest](../../tests/integration/datanorm_smoke.py) wurden auch 3.000 Artikel mit je eigener Rabattgruppe bis zur letzten Nummer geprüft. Bis zur Bestätigung blieb der Katalog leer. Ungültige Länge, Version, Preisart, Rabatt, doppelte Nummer und falscher Endesatz lieferten einen Zeilenfehler ohne Rohinhalt. Eine abweichende Einheit sperrte auch die übrigen Positionen. Bei verändertem Lieferanten, überholter Preisrevision, anderem Mandanten, ausgetauschter Datei oder geändertem Rabatt schlug die Bestätigung fehl. Von zwei gleichzeitigen Bestätigungen schrieb genau eine. Wiederholte Daten erzeugten keine überflüssige Fassung. Fehlende Anmeldung, unzureichende Rechte, fremde Gruppe, fremder oder gesperrter Lieferant und zu große Eingabe blieben gesperrt.

## Abgleich mit Herstellerdateien

Am 18.12.2026 wurden die öffentlich angebotenen Artikeldateien nur in einer isolierten Vorschau mit Testkonditionen ausgewertet. Für die Dateien von [Thermokon](https://www.thermokon.de/download) stimmten Artikelnummer, Einheit und Betrag bei jeweils 2.116 Artikeln in Version 4 und 5 mit dem jeweiligen Eingang überein. 25.333 bzw. 45.398 Begleitsätze wurden separat gezählt. Bei [Romutec](https://www.romutec.de/service/downloads/preislisten/) blockierte das Profil beide Dateien. Jeweils zwölf Einheiten, sechs Mehrfachnummern, drei Preise und ein fehlender Kurztext wurden beanstandet. Das ist eine Aussage über die hier unterstützte Teilmenge. Es wurden weder Herstellerkataloge eingecheckt noch reale Konditionen übernommen.

## Web und Bedienung

Der [Browserfall](../../tests/e2e/datanorm.spec.ts) hat eine Vorlage heruntergeladen, die falsche Version erkannt, die Prüfung abgebrochen, die Eingaben beibehalten, die Gruppe korrigiert und bei 320 Pixeln den Pressbogen übernommen. Die Preisansicht im Artikelstamm zeigte 5,04 EUR je PCE. Das gespeicherte Fehlerprotokoll der Zusatzprüfung enthielt alle zwölf fehlerhaften Zeilen. Der Treffer GT-3999 ließ sich unter 3.000 Artikeln finden.

In der ersten unabhängigen Prüfung fehlte die Möglichkeit, eine laufende Vorschau abzubrechen. Nach der Korrektur blieben die Daten erhalten und der Tastaturfokus kehrte zur Prüftaste zurück. Das Speichern kann nach der Bestätigung nicht abgebrochen werden. Beide unabhängigen Nachprüfungen bestanden auf `index-DcCBinOm.js`. Die 160 Zustände mit 244 Aufnahmen und 40 Vergleichspaaren umfassen Hell und Dunkel, Desktop, Handy, 200 % Browserzoom, Tastatur, Verbindungsfehler und das zweite Konto. Keine automatischen axe-Verstöße oder seitlicher Seitenüberlauf. Die Hinweise zur Kopfzeile betreffen die optisch ausgeblendete Tabellenüberschrift in der Kartenansicht. Die Feldnamen stehen dort direkt bei den Werten.

Ein erneutes Laden während der Vorschau hinterließ alle drei Artikel als neu. Bei einem zweiten Versuch wurde das Fenster nach dem Schreiben und vor der Anzeige der Antwort geschlossen. Nach erneuter Anmeldung zeigte die Prüfung alle drei Artikel unverändert und bot keine weitere Übernahme an.

## Lokale Prüfungen am 18.12.2026

- Release-Build, 489 .NET-Tests einschließlich der [Parserfälle](../../tests/unit/CraftOS.Host.Tests/DatanormFileTests.cs), 14 Modellabgleiche und vier Prüfungen kompilierter Modulgrenzen.
- Web-Build, beide Typprüfungen, 80 Vitest-Fälle, acht Designprüfungen und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 56 Browserfällen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Wiederherstellung mit 161 Tabellen, 78 Mandanten und 32 Objekten. Flutter-Analyse, Tests und Linux-Release-Build. Prüfungen der Abhängigkeiten, Entwicklungsimages, Datenbanken und Überwachung.

## Grenzen

Nur das beschriebene Artikelprofil mit Kennzeichen N. Keine Löschungen, eigenständigen Rabattdateien, Übernahme von Langtexten oder vollständige Normzertifizierung. Die Prüfung umfasst weder physische Mobilgeräte noch eine manuelle Screenreader-Abnahme. Die lokalen Nachweise belegen keinen erfolgreichen Lauf auf GitHub. Siehe [BL-005](../project/BLOCKERS.md).
