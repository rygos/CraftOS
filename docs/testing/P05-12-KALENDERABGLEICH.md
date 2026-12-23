# P05-12 · Lokaler Test des Kalenderabgleichs

[Issue #264](https://github.com/rygos/CraftOS/issues/264) prüft einen Teil von
[REQ-M10-L603](../project/feature-backlog/M10.json#L84). **P05-12 und L603 bleiben offen.**
Es gibt keinen aktiven Abgleich, keine Anmeldung bei einem Anbieter und keine Bedienoberfläche.

## Ausführen

Nach dem [Backend-Build](../operations/LOCAL-BACKEND.md) in Release im Repository-Stamm ausführen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.CalendarSyncTests
```

Die [Tests](../../tests/unit/CraftOS.Host.Tests/CalendarSyncTests.cs) betreiben je eine
als Outlook und Google gekennzeichnete Instanz desselben lokalen Adapters im Arbeitsspeicher.
Sie benötigen weder Netzwerk noch Zugangsdaten oder Datenbank. Der
[interne Vertrag](../../src/Modules/Scheduling/Infrastructure/CalendarSync.cs) folgt dem
[Muster der Fahrzeitmatrix](../../src/Modules/Scheduling/Infrastructure/MatrixRouting.cs).
Es gibt keine Registrierung im Host, neuen Rechte, Tabellen oder
[Outbox-Ereignisse](../architecture/EVENTS.md). Der Test schreibt keinen fachlichen Zustand.

## Prüfablauf

1. Pro Versuch gibt der Test einen aktuellen vertrauenswürdigen Freigabestand vor.
   Mandant, Gesellschaft, Anbieter, Verbindung und Kalender müssen in Auftrag, Freigabe
   und Adapter übereinstimmen. Verbindung, Kalender und konkrete Terminfassung samt
   Zeitangaben müssen freigegeben sein. Bei Widerruf oder fehlender Freigabe endet der
   Versuch mit entsprechendem Status vor dem Austausch, auch bei Wiederholung.
2. Nur für das Beispiel erhält der Adapter Termin-ID, Revision, UTC-Beginn und -Ende
   sowie Zeitzone. Am 28. März 2027 ergibt 01:30 Uhr in Berlin mit 60 Minuten Dauer
   00:30–01:30 UTC, lokal bis 03:30 Uhr. Ungültige oder mehrdeutige Ortszeiten werden
   nach den [Kalenderregeln](../../src/Modules/Scheduling/Infrastructure/CalendarRules.cs) abgelehnt.
3. Pro Adapterinstanz bleibt der Beleg für Termin-ID und Revision gleich, auch nach
   Verlust der Antwort. Nur eine passende Bestätigung liefert `Synchronized` und eine
   externe Test-ID. Bei Zeitüberschreitung oder fehlender Antwort erscheint `Unavailable`,
   bei widersprüchlicher Bestätigung `InvalidReceipt`. Beide Ergebnisse enthalten keine ID.

## Vor dem Echtbetrieb offen

Die Testfreigabe ersetzt keine aktuelle Zugriffsprüfung. Richtung und Feldfreigaben,
Privattermine, Serien, Änderungen, Löschungen und Konfliktauflösung sind fachlich festzulegen.
Je Anbieter sind OAuth-Umfang, getrennte geschützte Ablage der Zugangsdaten, Widerruf,
Wiederverbindung, Datenschutz und echte Anbietertests zu klären. Dauerhafte externe Zuordnung,
Wiederanlauf über Prozessgrenzen, Zustellung und sichtbarer Status brauchen eine eigene Abnahme.
