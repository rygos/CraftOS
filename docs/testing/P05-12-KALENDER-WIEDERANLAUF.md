# P05-12 · Wiederanlauf nach unterbrochenem Kalenderabruf

Für die [dedizierten Testkalender](P05-12-KALENDERABGLEICH.md) gilt auch nach einem Neustart die [API-Regel für fehlgeschlagene Abrufe](../api/KALENDER-V1.md#dedizierte-testkalender). Eine leere Belegungsliste ohne geprüftes Zeitfenster ist keine Freimeldung. Erst ein vollständiger neuer Abruf kann die Belegung wieder bestätigen.

## Erwartetes Verhalten

- Der Host verwirft das vorige Zeitfenster in derselben Transaktion, in der er den neuen Abruf reserviert. Solange die Verbindung beschäftigt ist, meldet sie `working`.
- Bleibt bei einer verbundenen Sitzung nach einer Unterbrechung eine abgelaufene Reservierung zurück, liefert die Abfrage `unavailable` ohne Prüfzeitpunkt, Starttag oder Belegtzeiten. Das gilt auch für ältere Datensätze mit gespeichertem Zeitfenster.
- Die verantwortliche Person kann die Belegung für den ausgewählten Testkalender erneut abrufen. Die Bestätigung einer zuvor unklaren Zustellung allein stellt kein Zeitfenster wieder her. Ohne neuen Abruf bleiben die Belegtzeiten unbekannt.

## Regression prüfen

Die [Ausführung des Kalenderabgleichs](P05-12-KALENDERABGLEICH.md#ausführen) umfasst diese Prüfungen für Google und Outlook auf Loopback.

1. Der [Unit-Test](../../tests/unit/CraftOS.Host.Tests/DedicatedCalendarTests.cs) prüft laufende, abgelaufene und zeitlich unbestimmte Reservierungen mit einer unklaren Zustellung.
2. Der [Host-Test](../../tests/integration/dedicated_calendar_smoke.py) simuliert in der wegwerfbaren Datenbank den Altbestand mit abgelaufener Reservierung und startet den Host neu. Der reine Statusabruf löst keinen Anbieteraufruf aus. Beim ausdrücklichen Abruf bleiben die andere Verbindung, Zuordnungen, Konflikte, ausstehenden Zustellungen und internen Termine unverändert. Eine zuvor verlorene Antwort wird anhand des bestehenden Schlüssels geklärt, ohne einen zweiten Termin anzulegen.
3. Während die zweite Google-Seite noch aussteht, muss das alte Fenster bereits aus der Datenbank entfernt sein. Das Zeitlimit darf anschließend keine Teilansicht freigeben.

Die künstliche Ablaufzeit ist ausschließlich Teil der isolierten Prüfung. Im Betrieb keine Sperren oder Zustellschlüssel manuell ändern. [#296](https://github.com/rygos/CraftOS/issues/296) bleibt für die gesondert freizugebende Prüfung mit dedizierten Testkonten offen.
