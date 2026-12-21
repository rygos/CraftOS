# Team- und Ressourcenplanung · HTTP-Vertrag v1

Die Ressourcensicht unter `/api/v1/tenants/{tenantId}/scheduling` setzt `scheduling.dispatch.read` und `scheduling.resources.read` voraus. GET `/resources/access` nennt die zugelassenen Gesellschaften und Fähigkeiten. Für Buchungen sind zusätzlich `scheduling.dispatch.edit` und `scheduling.resources.book` erforderlich. Bestand, Freigaben und Wetterberichte erfordern `scheduling.resources.manage`. Rechte der [Standortdisposition](PLANTAFEL-V1.md) begrenzen Personen und Einsatzorte.

Unter `/companies/{companyId}/resources` gelten diese Routen.

| Methode und Zusatzpfad | Vertrag |
| --- | --- |
| GET | Optionale Parameter `day`, `at` und `minutes`. Standard heute um 09:00 Uhr für 60 Minuten. Liefert Bestand, Freigaben im eigenen Verwaltungsbereich, Auslastung und sichtbare Einsätze. |
| POST | `name`, `kind` (vehicle, tool, other), `capacity` und `sharedWith` als Liste von Gesellschaften. |
| POST `/{id}/share` | `revision` und `sharedWith` ersetzen nur die selbst verwaltbaren Freigaben im Bestand der Eigentümerin. |
| POST `/weather` | `branchId`, `window`, `issuedUtc`, `rain`, `wind`, `temperature`. Standortgebundener Testbericht, UTC-Ausgabezeit mit abschließendem Z bis sieben Tage zurück, bis sechs Stunden verwendbar. |
| POST `/preview` | `work`, `first`, `count` (1 bis 24), `intervalMinutes` (5 bis 1440). Rein lesend. `suggestions` enthält nur passende Fenster. `excluded` enthält Gründe und Wetterstatus. |
| POST `/book` | Eindeutige `requestId`, `title`, `work` und ausgewähltes `window`. Antwort ist ein Kalendereintrag. Identische Wiederholung liefert dieselbe Buchung in der aktuellen Fassung. |

Ein Fenster enthält `day` (ISO-Datum), `at` (HH:mm in Berlin) und `minutes` (5 bis 1440). `work` enthält `employeeId`, optional `branchId` sowie `requirements`. Darin stehen optional `teamId`, `requiredJob`, `weather` mit `dry`, `maxWind` und `minTemperature`, sowie stets `items` mit bis zu 32 eindeutigen Paaren aus `resourceId` und `quantity`. Beispiele im [Integrationstest](../../tests/integration/resources_smoke.py).

Die zeitlich höchste gleichzeitige Belegung wird von der Kapazität abgezogen. Das Ende eines Intervalls ist frei. Der Server übernimmt nur bekannte und aktuell freigegebene Referenzen und prüft während der Buchung unter der gemeinsamen Mandantensperre erneut. Die aktuellen Revisionen von Kalender, Team und Einheiten bilden zusammen eine Reservierung. Fehler 400 betrifft ungültige Daten, 403 fehlende Rechte, 404 unsichtbare Referenzen und 409 konkurrierende oder ungeeignete Belegungen.

[Anleitung](../user/RESSOURCEN.md) · [Wiederherstellung](../operations/RECOVERY.md) · [Prüfprotokoll](../testing/P05-04-ACCEPTANCE.md)
