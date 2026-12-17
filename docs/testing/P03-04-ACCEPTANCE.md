# P03-04 · Angebotsfreigabe und Kundenannahme

17.12.2026 · [Issue #88](https://github.com/rygos/CraftOS/issues/88) · [Bedienung](../user/ANGEBOTE.md#im-kundenportal-freigeben) · [Schnittstelle](../api/QUOTES-V1.md#freigabe-und-annahme)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Freigabe | Bestanden. REQ-M02-L388. Nur der letzte gültige Stand mit passendem Kunden, aktivem Konto sowie Freigabe- und Druckrecht wurde veröffentlicht. Freigabe und Rücknahme hinterließen Konto, Zeitpunkt und eigene Begründung. Stand 1 ließ sich nach Rücknahme weder annehmen noch erneut freigeben. Stand 2 blieb nach der Annahme gegen Änderung und Rücknahme gesperrt. |
| Kundenannahme | Bestanden. REQ-M02-L389. Persönliche Anmeldung, zugeordnete Veröffentlichung, Wahl der englischen Variante „Comfort“ mit 1.640,00 EUR netto, ausdrückliche Erklärung und Unterschrift. Kunde und Betrieb erhielten dieselbe Kennung, Revisionsnummer, Prüfsumme, Auswahl, Zeichnung und UTC-Zeit. Separat Name und Bestätigung ohne Zeichnung geprüft. |
| Berechtigungen | Bestanden. Eine lokale Entwicklungsanmeldung konnte nicht als Kunde unterschreiben. Fremdes Konto, falsche Gesellschaft und fehlendes Nachweisrecht führten zu keiner Offenlegung. Der interne Grund, Lieferanteninformationen und interne Kosten blieben aus der Kundenausgabe. Bei gesperrtem Vorlagenfeld blieb die Rücknahme ohne Öffnen des Angebotstexts möglich. |
| Grenzen | Bestanden. [Regeltests](../../tests/unit/CraftOS.Host.Tests/QuoteApprovalTests.cs) und [HTTP-Probe](../../tests/integration/quote_approval_smoke.py) prüfen Frist, Konto, Revision, Währung, Preis, Prüfsumme, Variante, fehlende Bestätigung und ungültige Zeichen und Linien. Die Annahme wurde erst gespeichert, nachdem der Nachweis im Arbeitsspeicher druckbar war. |
| Parallelität | Bestanden. Von zwei gleichzeitigen Annahmen erhielt eine 200 und eine 409. Bei Rücknahme gegen Annahme gab es genau eine abschließende Entscheidung in der Datenbank. Bei Freigabe gegen Folgefassung erhielt genau eine Anfrage 200. |
| Wiederanlauf | Bestanden. Vor dem Wechsel fehlten Freigaberoute und Tabelle. Auf einer getrennten lokalen Installation stimmten die verglichenen Inhalte, Prüfsummen, Zeiten, Konten und Vorgänger aller 108 Fassungen nach der Migration überein. Nach Neustart und erneuter Anmeldung lieferten beide Zugänge denselben Nachweis zu Stand 2, Variante „Komfort“, 653,00 EUR netto und drei gezeichneten Linien. |

## Nachrechnung und Browser

Beim Angebot „Kupferleitung im Werkraum“ ergeben 12 m zu 18,50 EUR, drei Stunden zu 87 EUR, 26 km zu 0,70 EUR, zwölf Meter Dämmung zu 5,40 EUR und eine weitere Stunde zu 87 EUR zusammen 653,00 EUR. Die andere Variante über 709,40 EUR ging nicht in diesen Nachweis ein.

Die [Browserprüfung](../../tests/e2e/activities.spec.ts) verwendete getrennte Kontexte für Betrieb und Kunde. Die Variante „Basis“ mit 241,00 EUR und die Variante „Erweitert“ mit 286,00 EUR unterscheiden sich um 45,00 EUR für die Prüfung. Der Wechsel löschte die frühere Bestätigung und den Namen. Annahme mit Leertaste und Eingabetaste, erneuter Aufruf, PDF-Download und Rücknahme eines zweiten Angebots aus der Übersicht gelangen.

Zusätzlich in Chromium mit simulierten Berührungen gezeichnet, letzte Linie entfernt und den Wechsel der Variante sowie Änderungen am Namen und an der Zeichnung geprüft. Bei 320, 390, 820 und 1366 CSS-Pixeln kein horizontales Überlaufen. Die sieben Ansichten des erneuten Durchlaufs mit axe-core einschließlich heller und dunkler Darstellung und vergrößerten Textabständen ergaben keine gemeldeten Verstöße. Bei gescrollter Ansicht war der Farbkontrast außerhalb des sichtbaren Bereichs zunächst nicht ermittelbar. Mit sichtbarer Überschrift und Rücksprung prüfte axe diese Stellen vollständig. Die reine Browserprüfung ersetzt keine Geräte- oder Screenreader-Abnahme.

## Technische Nachweise

- Der vollständige Hostlauf mit `--browser --providers --recovery --flutter` bestand 824 Prüfungen, darunter den Wiederherstellungsvergleich mit 106 Tabellen, 53 Mandanten und 25 Objekten. In Chromium bestanden ein Fall vor Migration, 36 danach und ein Fall mit dem Testanbieter. 79 Projekt- und 38 Architekturtests sowie Workflow- und Backlogprüfung bestanden.
- 220 .NET-Tests, 31 Projekte und 80 Architekturbeziehungen, vier kompilierte Gegenproben und alle elf EF-Modellvergleiche bestanden.
- 19 Webtests, beide TypeScript-Prüfungen, Release-Build und acht Designprüfungen bestanden. Vite hatte den konkurrierenden Start der Sichtprüfung und der Designprüfung zunächst abgewiesen. Anschließend beide Prüfungen nacheinander ausgeführt.
- 45 Prüfungen der isolierten Angebotsprobe bestanden. Ein früher Versuch zeigte einen Übersetzungsfehler der Datenbankabfrage für Gesellschaften ohne Angebote. Die Übersicht prüft den leeren Fall und ermittelt abgeschlossene Fassungen getrennt.
- Bei der ersten PDF-Prüfung meldete `qpdf` unvollständige komprimierte Datenströme. Die gemeinsame Ausgabe verwendet für [PDFsharp 6.2.4](https://github.com/empira/PDFsharp/blob/v6.2.4/src/foundation/src/PDFsharp/src/PdfSharp/Pdf.Filters/FlateDecode.cs) unkomprimierte Daten einschließlich der eingebetteten Bitmap. Dadurch können die Dateien größer sein. Mit und ohne Firmenlogo lief `qpdf --check` anschließend ohne Warnung. Poppler las bei Kunde und Betrieb denselben Text. Beide Seiten der deutschen Probe wurden zusätzlich als Bild geprüft.

## Betrieb und Grenzen

Vor dem Einspielen von `QuoteApprovals` Datenbank, Konfiguration, Schlüsselbund und Objekte gemeinsam sichern. Das [Wiederherstellungsverfahren](../operations/RECOVERY.md) schließt `sales.quote_release` und `sales.quote_decision` ein. Bei einem Fehler Schreibzugriffe sperren und den passenden Anwendungssatz mit Daten und Schlüsseln isoliert wiederherstellen. Seit der Sicherung erfasste Entscheidungen vor der Wiederaufnahme gesondert abgleichen. Eine Rückmigration würde Nachweise entfernen.

Die Freigabe erfolgt durch eine berechtigte Person. Die Zuordnung des Kundenkontos und dessen Vertretungsberechtigung sind außerhalb von CraftOS zu klären. Der technische Nachweis erfasst eine einfache elektronische Unterschrift ohne Identitätsdienst, Zertifikat, qualifizierten Zeitstempel oder biometrische Auswertung. Für die elektronische Form nach [§ 126a BGB](https://www.gesetze-im-internet.de/bgb/__126a.html) bietet diese Ausbaustufe keine qualifizierte elektronische Signatur. Keine Aussage über die im Einzelfall vorgeschriebene Form. Vertrags-, Steuer-, Aufbewahrungs- und Datenschutzprüfung sowie Produktivfreigabe bleiben offen. Die weitergehende Portalintegration folgt in [P14-10](../project/BACKLOG.md#p14-10).
