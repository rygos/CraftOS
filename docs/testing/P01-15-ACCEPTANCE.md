# P01-15 · Mandantentrennung und technische Abnahme P01

17.12.2026 · [Issue #57](https://github.com/rygos/CraftOS/issues/57) · REQ-M33-L1311 · [Prüfmatrix der Kanäle](../security/TENANT-ISOLATION.md#gemeinsame-prüfung-p01-15)

## Nachweise zu den Phasenkriterien

| Prüfung | Lokaler Befund |
| --- | --- |
| Einrichtung | Bestanden. Zwei unabhängige Konten legten gleichnamige Betriebe an. Der erste hat zwei, der zweite eine Gesellschaft. Alle drei nutzten dieselbe Niederlassungskennung, Auftragskennung und Belegnummer. Stammdaten, Nummernkreise und Belege blieben getrennt. Der [Assistent](P01-12-ACCEPTANCE.md) wurde einschließlich Wiederholung und Transaktionsabbruch erneut geprüft. |
| Zugriffsschutz | Bestanden. Fehlender Zugang, fremde Auswahl und falsche Zuordnung gaben keine Daten aus. Die PostgreSQL-Rolle sah auf derselben Backend-Verbindung zuerst Wesel, dann Erfurt und dann Vreden. Zwischendurch und bei gemischten IDs war keine Niederlassung sichtbar. Erneute Prüfung nach Commit und Rollback. |
| Aufträge und Cache | Bestanden. 15 parallele HTTP-Downloads und 24 parallele Aufträge im Unit-Test. Nur identische Freigaben konnten eine zwischengespeicherte Datei wiederverwenden. Geänderte Feldsicht, Entzug, Warteschlangengrenze, Abbruch, Worker-Stopp und veraltete oder doppelte Abschlussmeldungen geprüft. |
| Suche und Export | Bestanden. Eine vorübergehende Mitgliedschaft sah nur die freigegebene Gesellschaft und nur die freigegebenen Felder. Nach der Rechteänderung verschwand der Sitz aus Suche und Export. Nach Austritt kein Zugriff auf den vorherigen Export. Die ursprünglichen Berechtigten konnten weiterarbeiten. |
| Dateien und Ereignisse | Bestanden. Drei gleichnamige Binärdateien aus drei Gesellschaften im S3-Bestand. Der Mandantenexport enthielt genau die beiden vorgesehenen Dateien. Falsche Zuordnung bei einem lokalen Abschluss lieferte keine Daten. PostgreSQL wies eine Aktivierung bei fehlendem und bei widersprüchlichem Kontext ab. |

## Nachstellen

[Vorbereitung und Kommandos](TEST-INFRASTRUCTURE.md). Nach dem Release-Build `python3 -B tests/integration/host_smoke.py --browser --providers --recovery` und `bash tests/integration/pitr_smoke.sh`. Das Prüfprogramm verwendet ausschließlich temporäre Testdaten. Die Eingangsprüfung auf der Vorgängerversion meldete den fehlenden JSON-Anhang. Die neuen Unit-Tests konnten vor der Einführung der Auftragsbindung noch nicht kompiliert werden.

[Integration](../../tests/integration/isolation_smoke.py) · [Cache und Empfänger](../../tests/unit/CraftOS.Host.Tests/ExportIsolationTests.cs) · [S3](../../tests/integration/recovery_smoke.py) · [Browser mit zwei Profilen](../../tests/e2e/organization.spec.ts)

## Ergebnis und Grenzen

Bestanden sind 37 .NET-Tests, 343 Hostprüfungen, ein Chromium-Fall vor und 15 nach der Migration, ein separater Anbieterlauf und sechs Designprüfungen. Keine offene EF-Änderung. Die Wiederherstellung verglich 37 Tabellen, 23 Mandanten und drei Objekte. Beim manuellen Chromium-Durchlauf wurde der Download für eine Gesellschaft ausgelöst. Bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung traten keine horizontalen Überläufe oder Konsolenfehler auf.

Die technische Bewertung bezieht sich auf den geprüften P01-Umfang. Die lokalen Exportaufträge und deren Zustellung haben keine externe Warteschlange. Die Outbox-Prüfung deckt Speicherung und Zugriff ab. Zustellung über einen dauerhaften Broker, externe Benachrichtigungen, verteilte Suchindizes, Plugins und KI müssen bei ihrer Einführung eigene Nachweise erbringen. Die Fachprüfung für die deutsche Rechenregel aus [P01-11](P01-11-ACCEPTANCE.md), die manuelle Screenreader-Prüfung, externe Anbieterfreigaben und die Produktionsfreigabe bleiben offen.
