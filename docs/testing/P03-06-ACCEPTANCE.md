# P03-06 · Projektverwaltung

17.12.2026 · [Issue #97](https://github.com/rygos/CraftOS/issues/97) · [Bedienung](../user/PROJEKTE.md) · [Projekte](../api/PROJECTS-V1.md) · [Aufträge](../api/ORDERS-V1.md)

## Kundenprofil und Projektakte · [#488](https://github.com/rygos/CraftOS/issues/488)

Im Kundenstamm öffnen **Projekte des Kunden** und die Zeile mit Nummer und Name die Leseansicht in zwei Aktionen. Die Liste verwendet ausschließlich das Kundenverzeichnis des angemeldeten Mandanten. Jede Seite ersetzt die bisherige Auswahl. Die Akte muss zu Kunden-ID, Projekt-ID und Gesellschaft der angeklickten Zeile passen. Der Rückweg lädt dasselbe Kundenprofil neu. Bearbeitungen bleiben im bisherigen Projektbereich.

- [Quellenprüfungen](../../apps/web/src/customerProjects.test.ts) decken fremde oder doppelte Einträge, abweichende Baustellen, Teilansichten und verspätete Antworten ab.
- [Browserablauf](../../tests/e2e/customer-projects.spec.ts) mit Enter und Touch bei 390 CSS-Pixeln, Fokus, Filterrückkehr und verweigertem Zugriff. Ab dem offenen Profil wurden im lokalen Chromium mit synthetischer API zwei GETs bis zur Akte und ein GET zurück gemessen. Die Navigation sendete keinen POST. Die erneute Suche über **Zur Kundenliste** ist ein eigener Schritt.
- Eine synthetisch bearbeitbare Akte dient in allen sieben Projektbereichen als Gegenprobe. Über das Profil bleiben die Schreibaktionen ausgeblendet. Eine eingeschränkte Aktualisierung entfernt gesperrte Bereiche. Über **Projekte & Aufträge** lässt sich bei gleicher Testakte ein Phasenentwurf öffnen und abbrechen.
- Bei geänderten Projektzugriffsangaben verwirft die Leseansicht die bisherige Liste oder Akte. Nach Wiederfreigabe führt der Rückweg über einen erneuten Abruf des Profils. Der synthetische Wechsel bei unverändertem Komponentenschlüssel prüft nur die Oberfläche. Die Mandanten-, Konto- und Rechteprüfung im Host bleibt erforderlich.
- Die Sicht aus der globalen Suche bleibt unverändert. Dieser Einstieg verbindet weder Angebote noch Rechnungen und legt keine Verknüpfung im Speicher an.

## Lokale Prüfung

| Prüfung | Befund |
| --- | --- |
| Nummern und Bestätigung | Bestanden. REQ-M03-L404. Parallele direkte Anlage und Übernahme erhielten im Muster BW mit UTC-Jahr die Endungen 0075 und 0076. Der Formatwechsel auf N mit Jahr und Monat wirkte ab 00100 und nur in dieser Gesellschaft. Falsche Formate, Rückwärtszählung, inaktive Freischaltung und abweichende Wiederholung wurden abgewiesen. Beide ausgestellten PDFs enthielten Nummer, Empfänger und Titel. Die Übernahme enthielt 1.251,75 EUR netto. Beim direkten Auftrag blieb der Preis offen. |
| Zentrale Projektakte | Bestanden. REQ-M03-L405. Der Abruf verband zwei Teilaufträge, drei Arbeitspakete und die Leitung. Die Projektmappe erforderte Projekt- und Dokumentrechte. Ein Dokument der gesperrten Baustelle blieb ausgeblendet. Ein Entzug des Teamrechts entfernte den Eintrag aus der Mappe. |
| Projektverantwortung | Bestanden. REQ-M03-L406. Bei zwei gleichzeitigen Änderungen der Leitung wurde genau eine angenommen. Der Wechsel der Zuständigkeit für den Rohbau blieb erhalten. Fremde Kunden, Gesellschaften, Aufträge, Baustellen und unbekannte Personen führten zu keiner Änderung. |
| Soll und Ist | Bestanden. REQ-M03-L411. Eine interne Kalkulation lieferte einmalig 2 Stunden, 12 m Leitung und 130,00 EUR Kosten. Neun zunächst ungeprüfte Istwerte blieben offen. Eine Korrektur hob die Freigabe auf. Getrennte Kontorechte blendeten je nach Zuordnung Zeit, Geld, Quellen und Fremdleistungen aus. Nicht zuordenbare Werte und Eigenfreigabe scheiterten. |
| Fremdleistungen | Bestanden. REQ-M03-L412. Zwei Leistungen desselben Partners mit verschiedenen Arbeitspaketen, Auftrags- und Rechnungsreferenzen. Die Vereinbarung allein lieferte keine Istkosten. Erst die geprüften Rechnungspositionen zählten. Unbekannter Partner und unzulässige Zuordnung scheiterten. Die Partnerzuordnung erzeugte keine Portal- oder Projektberechtigung. |
| Baustellensicht | Bestanden. REQ-M03-L413. Halle und Büro lieferten getrennte Abschnitte. Ohne Bürofreigabe blieben zwei Pakete und ein Teilauftrag sichtbar. Zugriff auf das Büro und Änderungen der Gesamtakte scheiterten. Auch mit Kostenrecht erschienen nur 410,00 der 645,00 EUR. |
| Projektabschluss | Bestanden. REQ-M03-L419. Unvollständige Istwerte sperrten den Abschluss. Zwei gleichzeitige Abschlussaufrufe und eine Wiederholung lieferten denselben Bericht, genau eine Abschlusszeile und den vorherigen Datenstand. Gegenprobe über alle Quellen und drei Pakete ergab 10 zu 11,5 Stunden, 28 zu 30 m und 630,00 zu 645,00 EUR. Die Abweichungen waren +1,5 Stunden, +2 m und +15,00 EUR. Spätere Änderungen und unberechtigter Berichtsabruf scheiterten. |
| Mehrmonatiger Bauablauf | Bestanden. REQ-M03-L421. Rohbau ab 03.01., Kabelwege ab 01.02. und Leitungen ab 15.02.2027 blieben als parallele Abschnitte bis längstens 30.05.2027 erhalten. Die Einzelansichten ordneten Maurer und Sanitär der Halle und Elektro dem Büro zu. Ein Wechsel der Baustelle für ein vorhandenes Paket wurde abgewiesen. |
| Bereitstellung | Bestanden. Vor Bereitstellung, mit falschem Konto, ohne Versandrechte oder nach Entzug keine abrufbare Kopie. Wiederholung der geprüften Bereitstellung behielt den Zeitpunkt. Auftrags- und Portal-PDF stimmten im extrahierten Text überein. Ohne Kontext sah die Laufzeitrolle keine Bestätigungen und keine Projektereignisse. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/ProjectRuleTests.cs) · [Aufträge und Portal](../../tests/integration/order_document_smoke.py) · [Projektablauf](../../tests/integration/project_work_smoke.py) · [Browser](../../tests/e2e/activities.spec.ts) · [Webtests](../../apps/web/src/projects.test.ts)

## Aktualisierung und Ansicht

Die getrennte Testinstallation enthielt einen vor der Aktualisierung übernommenen Auftrag AU-000001. Nach der Migration lieferte die Bestätigung die fünf Leistungen der gewählten Variante zu 653,00 EUR netto. Ein neuerer Entwurf über 678,00 EUR blieb unberücksichtigt. Nach einem weiteren Start wurden die Kopien im Betrieb und aus der persönlichen Portalansicht erneut heruntergeladen. Beide bestanden die Strukturprüfung mit qpdf. Der Textvergleich mit pdftotext zeigte dieselbe Auftragsnummer und dieselben Angaben.

Chromium prüfte unter anderem die Planung, den Baustellenfilter, die Eingabe, die Quellenauswahl, Fremdleistungen, Dokumente, die Abschlusssperre, Nummerneinstellungen und die Zustellung. Stichproben von 320 bis 1920 CSS-Pixeln umfassten helle und dunkle Ansichten. Die geprüften Bereiche liefen nicht horizontal über. Während des Farbwechsels zeigten zwei Auswahlfelder vorübergehend zu wenig Kontrast. Nach dem gleichzeitigen Wechsel von Text- und Hintergrundfarbe meldeten die gewählten axe-Regeln keine Verstöße. Bei teilweise verdeckten Texten war die automatische Prüfung stellenweise unvollständig. Der Test stellt die bisherige Profileinstellung wieder her. Keine vollständige Prüfung mit Screenreader oder physischen Mobilgeräten.

Beim Einrichten eines Betriebs ohne aktiviertes M36 beendete der nicht erlaubte Abruf der Angebotsstatistik zunächst die Mandantenauswahl. Der [Verfügbarkeitshinweis](../api/DASHBOARD-V1.md) behebt dieses Problem. In der Testinstallation öffneten sich die Planung mit beiden Baustellen sowie die separate Prüfansicht für den offenen Beleg bei deaktivierter Angebotsfunktion. Auch die bisherigen Einstiege in den Betrieb mit aktiven Angeboten und ins Kundenportal funktionierten. Die [Browserprüfung](../../tests/e2e/organization.spec.ts) durchläuft die Übersicht, die manuelle Gesellschaftswahl und die Projektakten. Der Test für einen tatsächlichen Rechteentzug bleibt unverändert.

## Prüfstand

- Release-Build und 246 .NET-Tests erfolgreich, elf EF-Modellvergleiche ohne ausstehende Änderungen. Architekturprüfung mit 31 Projekten, 81 Referenzbeziehungen und vier kompilierten Proben bestanden.
- 24 Webtests sowie Typprüfung von Web und Browserabläufen, Produktionsbuild und acht Designprüfungen erfolgreich.
- Der vollständige Hostlauf mit `--browser --providers --recovery --flutter` bestand nach der Ergänzung zur Modulverfügbarkeit 889 Prüfungen. Die Wiederherstellung verglich 112 Tabellen, 53 Mandanten und 27 Objekte. Im ersten Browserlauf blieb eine geänderte Profileinstellung zurück. Nach der Korrektur bestanden 1/37/1 Chromium-Fälle vor und nach der Migration sowie mit Testanbieter ohne Anpassung der Erwartungen für das Benutzerprofil.
- 79 Projekttests, 39 Architekturtests, Baseline, Backlog, Workflow und Quellscan bestanden. Die Diagnostik meldete für die geänderten TypeScript-Dateien keine Fehler.

## Betrieb und Grenzen

[Rollen, Sicherung und Migration](../operations/LOCAL-BACKEND.md) vor dem Wechsel gemeinsam vorbereiten. Der [Wiederanlauf](../operations/RECOVERY.md) muss die fortlaufenden Revisionen, Nummern, ausgestellten Schreiben und zugehörigen Freigaben berücksichtigen. Neue Buchungen und Nummern seit der Sicherung vor einem Rückfall gesondert abgleichen.

Die Partner stammen vorerst aus dem CRM. Einzeln erfasste Belege und interne Kalkulationen bilden die Quellen. Es werden keine Nachrichten an Dritte, Einkaufsbestellungen, Arbeitszeit- oder Lagerbuchungen und Rechnungen erzeugt. Eine nachträgliche Änderung des Abschlusses ist gesperrt. Aufgaben, Meilensteine, Nachträge und weitere Auswertungen haben eigene Pakete. Keine fachliche oder produktive Freigabe.
