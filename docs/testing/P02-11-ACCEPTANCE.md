# P02-11 · Volltextsuche

17.12.2026 · [Issue #79](https://github.com/rygos/CraftOS/issues/79) · REQ-M28-L1137 und REQ-M35-L1362 · [Anleitung](../user/SUCHE.md) · [API und Betrieb](../api/SEARCH-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Volltext | Bestanden. Ohne Erkennung kein erfundener Text. Nach der OCR lieferte „halle 472“ den Ausschnitt des ersten Scans. Nach der nächsten Freigabe und OCR erschien 835 aus Fassung 2 und 472 verschwand. TXT-Treffer wechselten mit dem Original. Ein abgelehnter Nachfolger verdrängte den gültigen Treffer nicht. Ein Begriff nach 68.000 Zeichen war auffindbar, mehrere passende Abschnitte zählten nur einmal. |
| Globale Suche | Bestanden. Die Suche nach „Nord“ lieferte im Test genau einen sichtbaren Kunden und ein Teamdokument. Beide Bereiche separat gefiltert. Ein entzogener Kontaktzugriff entfernte den betroffenen Namen und Treffer. Nach Entzug des Teamrechts fehlten sofort OCR-Ausschnitt, Dokumenttreffer und Anzahl. Ohne Kundenleserecht blieben beide Bereiche leer. Die zweite Seite überquerte die Modulgrenze bei 21 Kunden und einem Dokument ohne Dubletten. |
| Zugriff | Bestanden. Private und abgewiesene Dateien sowie der Bericht zu einem nicht freigegebenen Firmenprojekt fehlten in der Antwort. Anderer Mandant ohne Treffer. Kein direkter Zugriff auf Textabschnitte ohne Kontext. Keine Vorschlagsliste und kein Suchcache. |
| Altbestand | Bestanden. Der bisherige Host legte ein freigegebenes TXT-Original ohne Suchzeilen ab. Der neue Host fand „Lastprobe“ in den verifizierten Bytes. Die identische Suche lieferte denselben Ausschnitt und hinterließ genau einen Abschnitt. „Rügen“ traf Kunde und Dokument gemeinsam. |

[Segmenttests](../../tests/unit/CraftOS.Host.Tests/SearchSegmentTests.cs) · [HTTP- und OCR-Prüfungen](../../tests/integration/search_smoke.py) · [Browserablauf](../../tests/e2e/activities.spec.ts) · [Wiederherstellung](../../tests/integration/recovery_smoke.py)

166 .NET-Tests und 706 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 28 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 97 Tabellen, 44 Mandanten und 24 Objekte.

Vor dem Upgrade lieferte die Suchroute HTTP 404. Nach Bootstrap und DocumentSearch blieben die verglichenen Stammdaten, Vertriebsdaten, Preise, Stücklisten, beide Protokollversionen, Terminvorlage sowie das freigegebene Telefonfeld erhalten. Alle 17 geprüften Rechtefunktionen lieferten wahr, der Host war bereit.

Im Browser beide Ziele über dieselbe Suchmaske geöffnet, zum Ergebnis zurückgekehrt, den Bereich gefiltert und eine leere Suche nach einem unbekannten Begriff geprüft. Automatisierte A/AA-Prüfung bei 320 CSS-Pixeln bestanden. Manuell das Kundenprofil „Werkstatt Nord GmbH“ und das Montageprotokoll über „Werkstatt“ erreicht. Kein horizontaler Überlauf bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung. Keine Konsolenfehler.

## Grenzen und Rückfall

Aktive Kunden, freigegebene Kontaktnamen, letzte freigegebene Dokumentversion. Keine allgemeine Office-Inhaltssuche oder Freigabe für beliebige Datenmengen. Der 4-MiB-Test belegt die verlustfreie Aufteilung im Speicher. Die HTTP-Prüfung verwendet kleinere Dokumente. Manuelle Screenreader- und Produktionsabnahme bleiben separat.

Vor dem Upgrade den vollständigen Stand sichern. Bootstrap und Migrator ausführen. Die erste berechtigte Suche benötigt bei älteren Textdateien Zugriff auf den Objektspeicher. Im Rückfall vorherige Anwendung und gemeinsamen Sicherungsstand isoliert wiederherstellen. Der Suchindex ist aus den Originalen und Erkennungstexten ableitbar.
