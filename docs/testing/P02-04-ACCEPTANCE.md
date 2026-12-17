# P02-04 · CRM und Vertriebspipeline

17.12.2026 · [Issue #65](https://github.com/rygos/CraftOS/issues/65) · REQ-M01-L367, L368, L369, L371, L372 und REQ-M26-L1106 · [Bedienung](../user/VERTRIEB.md) · [API](../api/ACTIVITIES-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Historie | Bestanden. Auftrag und Nachricht am richtigen Kunden, erneutes Öffnen über die Original-ID, unveränderter Zeitstempel bei Wiederholung und stabile Reihenfolge. 29 Ereignisse auf zwei Seiten. Ohne Quellrechte keine Zähler. Fremde Gesellschaften und private Nachrichten fehlen auch in der Summe. Mandantenweiter Lesezugriff separat erteilt, Schreibrecht nicht impliziert und gespeicherter Geltungsbereich geprüft. |
| Konditionen | Bestanden. Private und geteilte Notizen getrennt, Zugriffswechsel geprüft. Datierte Gruppenzuordnung, Gruppenpreis, individueller Preis, Rabatt und Rückfall auf die Gruppe am Enddatum. Schreibversuche eines Preislesers abgelehnt. Zwei gleichzeitige überlappende Konditionen ergaben genau eine erfolgreiche Anlage. |
| Pipeline | Bestanden. Qualifizierung, Folgetermin einschließlich Stichtag und erfolgreicher Abschluss. Ungültiger Sprung, fehlende Qualifizierung, fremde Mitgliedschaft und veraltete Revision ohne Teiländerung. |
| Bonitätsadapter | Technischer Test bestanden. Ein aufzeichnender Testadapter erhielt bei fehlender Freigabe, ausgeschalteter Integration oder ungültiger Eingabe keinen Aufruf. Der lokale Entwicklungsadapter bestätigte ausschließlich das Feld reference. Ausfall lieferte HTTP 503. Ein erfolgreicher Prüfvermerk, keine Bonitätsauskunft. Eine reale Anbieter- und Datenschutzfreigabe bleibt offen. |
| Rückmeldung | Bestanden. Skala 1 bis 5, korrekte Zuordnung, Kommentar, Summe und Anzahl. Wiederholung desselben Aufrufs ohne Doppelzählung. Ungültiger Wert und fremde Kundenreferenz abgelehnt. |
| Portal | Bestanden. Zwei unabhängige Konten ohne interne Mitgliedschaft, explizite Auftragsfreigabe und nur die eigene Projektion. Fremde, ungültige und doppelte Abgabe abgewiesen. Widerruf, auch gleichzeitig mit Bewertung, und Auswertung mit Gesellschaftsfilter geprüft. |
| Migration | Bestanden. Vier neue Migrationen auf einer befüllten P02-03-Instanz. Vorher und nachher identische Vergleichsdaten für Gesellschaft, Niederlassung, Revisionen, Konten, Mitgliedschaften, Kunde, Kontakt, Rechnungsadresse, Auftraggeber, Objekt, Eigentümer und Raumstruktur. Frühere Anwendung weiter bereit. |
| Modulgrenzen | Bestanden. Ausgewerteter Build und Assembly-Referenzen mit 20 Projekten und 43 Kanten. Alle sieben Modelle ohne ausstehende Änderungen. Zusätzliche Datenbankrechte an den neuen Quelltabellen und der CRM-Sicht werden bei Bereitschaft und Bootstrap zurückgewiesen. |

## Nachstellen

[Vorbereitung und Kommandos](TEST-INFRASTRUCTURE.md). Mit einem Release-Build die [Modellprüfung](../operations/LOCAL-BACKEND.md) ausführen, anschließend `python3 -B tests/integration/host_smoke.py --browser --providers --recovery` und `bash tests/integration/pitr_smoke.sh`. Das Ausgangssystem antwortete auf die Historienabfrage mit HTTP 404. Alle Tests nutzen synthetische Daten.

[Regeltests](../../tests/unit/CraftOS.Host.Tests/SalesRuleTests.cs) · [PostgreSQL und API](../../tests/integration/activities_smoke.py) · [Browser](../../tests/e2e/activities.spec.ts) · [Modulgrenzen](../../tests/architecture/check_dotnet_boundaries.py)

81 .NET-Tests und 479 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 20 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, acht Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 62 Tabellen, 30 Mandanten und 3 Objekte.

In Chromium wurden Nachricht, Notiz, Qualifizierung und Preise sowie die Freigabe, Bewertung und Auswertung in getrennten Sitzungen geprüft. Die automatisierte Prüfung der Barrierefreiheit fand nach Korrektur der Vorlesebezeichnung keinen Verstoß in den geprüften Ansichten. Manuell wurde ein Auftrag erfasst, die Nachricht aus der Historie geöffnet und die Chance qualifiziert. Kein horizontaler Überlauf bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung. Keine Konsolenfehler. Eine manuelle Screenreader-Prüfung bleibt offen.

## Reichweite und Rückfall

Erstregistrierung von Aufträgen und dokumentierten Nachrichten. Kalkulation und Versand folgen in ihren jeweiligen Fachpaketen. Das Portal liefert ausschließlich die explizite Bewertungsprojektion. Keine öffentliche Veröffentlichung. Ein formaler Prüfschlüssel ersetzt keine Freigabe. REQ-M01-L371 bleibt für den Echtbetrieb auf `WAITING_FOR_EXTERNAL_APPROVAL`.

Vor dem Upgrade den gesicherten Stand prüfen, die lokalen Rollen über den Bootstrap ergänzen und den Migrator ausführen. Für einen Rückfall Anwendung und Sicherung vom gemeinsamen Ausgangsstand in eine getrennte Umgebung zurückspielen. Eine Rückwärtsmigration würde die neuen Daten entfernen.
