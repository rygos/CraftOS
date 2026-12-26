# P05-12 · Kalenderabgleich im Testbetrieb

[REQ-M10-L603](../project/feature-backlog/M10.json#L84), [P05-12 und die Betriebsabnahme](https://github.com/rygos/CraftOS/issues/267) bleiben offen.

## Ausführen

Nach dem [Backend-Build](../operations/LOCAL-BACKEND.md) im Repository-Stamm ausführen. Für die Integrationsprüfung gelten zusätzlich die Voraussetzungen der regulären [CI](../../.github/workflows/ci.yml) für PostgreSQL, Provider, Web und Browser.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.DedicatedCalendarTests
/usr/bin/python3 -B tests/integration/host_smoke.py --browser --providers --recovery
```

Der [Host-Test](../../tests/integration/dedicated_calendar_smoke.py) verwendet getrennte [HTTPS-Testanbieter](../../tests/integration/calendar_provider.py) auf Loopback. Er startet den echten Host mit einer neuen PostgreSQL-Datenbank aus dem Integrationslauf. Er prüft die HTTP-Anfragen, den OAuth-Rücksprung, den Neustart nach Antwortverlust und die Speicherung. Die [Browserprüfung](../../tests/e2e/dedicated-calendar.ts) bedient beide Einwilligungen mit Tastatur und prüft die schmale Ansicht. Die [Gesamtsicherung](../operations/RECOVERY.md#p05-12--kalenderverbindungen) prüft beide Tabellen. Das Labor benötigt keinen Kontakt zu einem echten Kalenderanbieter.

[Bedienung](../user/KALENDER.md#dedizierte-testkalender) · [API](../api/KALENDER-V1.md#dedizierte-testkalender) · [Betrieb](../operations/LOCAL-BACKEND.md#p05-12--dedizierte-testkalender)

## Anbietergrenzen für dedizierte Testkalender

[Issue #296](https://github.com/rygos/CraftOS/issues/296) betrifft ausschließlich isolierte Testkonten. Für echte Konten fehlen die separate Freigabe und der Betriebsnachweis. Ein regulärer Host und das Testlabor enthalten keine Kalenderzugänge. Automatische Umbuchungen, der Import privater Inhalte oder die Nutzung als Arbeitszeitnachweis sind ausgeschlossen.

| Thema | Google Calendar | Outlook über Microsoft Graph |
| --- | --- | --- |
| Freigabe | Nur [`calendar.app.created`](https://developers.google.com/workspace/calendar/api/auth). Ein von derselben App erzeugter sekundärer Kalender ist Voraussetzung. Die ID endet in `@group.calendar.google.com`. | Nur delegiertes [`Calendars.ReadWrite`](https://learn.microsoft.com/en-us/graph/api/calendar-post-events?view=graph-rest-1.0) und `offline_access` im festgelegten Verzeichnis. Kein Application Grant, kein Zugriff über `/users`, keine Freigabe von Shared-Kalendern. Das delegierte Recht ist technisch weiter als der gewählte Kalender. Deshalb ein eigenes Testkonto ohne andere Inhalte verwenden. |
| Zielprüfung | [Kalender lesen](https://developers.google.com/workspace/calendar/api/v3/reference/calendars/get) mit genau der freigegebenen ID, dem Namen `CraftOS Test` und UTC. | Konkreter bearbeitbarer Kalender unter `/v1.0/me/calendars/{id}`, Name `CraftOS Test`, `isDefaultCalendar=false`. Bei jedem Terminaufruf [unveränderliche IDs](https://learn.microsoft.com/en-us/graph/outlook-immutable-id) anfordern. |
| Erstmalige Übertragung | [Einfügen](https://developers.google.com/workspace/calendar/api/v3/reference/events/insert) mit stabiler, kleingeschriebener ID aus dem Zustellschlüssel, `sendUpdates=none` und ausgeschalteten Erinnerungen. | [Erstellen](https://learn.microsoft.com/en-us/graph/api/calendar-post-events?view=graph-rest-1.0) mit [`transactionId`](https://learn.microsoft.com/en-us/graph/api/resources/event?view=graph-rest-1.0) und deaktivierter Erinnerung. Keine Annahme zur Aufbewahrungsfrist der Transaktions-ID. |
| Wiederanlauf | Nach unklarer Antwort nur [unter derselben ID nachsehen](https://developers.google.com/workspace/calendar/api/v3/reference/events/get). Konflikt oder Nichtfund rechtfertigen keine weitere Anlage. | Nur die vollständige [Kalenderansicht](https://learn.microsoft.com/en-us/graph/api/calendar-list-calendarview?view=graph-rest-1.0) für das ursprüngliche Zeitfenster und den gewählten Kalender auswerten. Nur genau eine passende Transaktions-ID bestätigt die Zuordnung. Wenn der Termin verschoben wurde oder eine Seite fehlt, bleibt der Versand ungeklärt. |
| Serien und Ausnahmen | [Ereignisliste](https://developers.google.com/workspace/calendar/api/v3/reference/events/list) mit `singleEvents=true`, `showDeleted=true`, festen Zeitgrenzen und unverändertem Filter bei jeder Folgeseite. Gelöschte oder transparente Vorkommen sperren keine Zeit. | `calendarView` liefert einzelne Vorkommen, Ausnahmen und Einzeltermine. [Folgeseiten](https://learn.microsoft.com/en-us/graph/paging) nur am ursprünglichen Ziel mit unveränderten Parametern abfragen. Keine [Ereignis-Deltas des primären Kalenders](https://learn.microsoft.com/en-us/graph/api/event-delta?view=graph-rest-1.0). |
| Abgleich | `etag` und UTC-Intervall je Zuordnung. Nur vollständige Zeitfenster, kein gespeichertes `syncToken`. | `changeKey` und UTC-Intervall je Zuordnung. Außerhalb des Fensters nur das [bereits zugeordnete Objekt](https://learn.microsoft.com/en-us/graph/api/event-get?view=graph-rest-1.0) im freigegebenen Kalender nachlesen. |

### Einwilligung und Wiederverbindung

Der [Google-Webfluss](https://developers.google.com/identity/protocols/oauth2/web-server) und der [Microsoft-Autorisierungscodefluss](https://learn.microsoft.com/en-us/entra/identity-platform/v2-oauth2-auth-code-flow) verwenden getrennte App-Registrierungen, Rücksprungadressen, Schlüssel und Ziel-IDs. Ein Einmalzustand und PKCE S256 binden die Rückgabe an die gestartete Anmeldung. Die Browseroberfläche erhält keine Zugriffs- oder Erneuerungstokens. Die Empfehlungen aus [RFC 9700](https://www.rfc-editor.org/rfc/rfc9700.html) gelten auch für begrenzte Tests.

Bei Google können Erneuerungstokens einer externen App im Teststatus mit Kalenderrecht [nach sieben Tagen ablaufen](https://developers.google.com/identity/protocols/oauth2#expiration). Neue Microsoft-Erneuerungstokens [ersetzen die gespeicherten Werte](https://learn.microsoft.com/en-us/entra/identity-platform/refresh-tokens). Bei verweigerter Erneuerung ist eine neue Einwilligung erforderlich. Bereits vorliegende Zuordnungen, offene Zustellungen und Konflikte bleiben an dieselbe Verbindung gebunden.

Eine lokale Trennung sperrt weitere Vorgänge und entfernt die örtlichen Zugangsdaten. Eine erteilte Einwilligung beim Anbieter muss im berechtigten Testkonto gesondert entfernt werden. [Microsofts Widerruf sämtlicher Sitzungen](https://learn.microsoft.com/en-us/graph/api/user-revokesigninsessions?view=graph-rest-1.0) hätte zusätzliche Rechte und Auswirkungen über den Testkalender hinaus. Die Anwendung fordert dieses Recht nicht an.

### Prüffälle für Wiederanlauf und Änderungen

1. Outlook übernimmt einen neutralen Termin und die Verbindung bricht vor der Antwort ab. Vor dem zweiten Versuch wird das Ereignis aus dem ursprünglichen Zeitraum verschoben. Eine ergebnislose Suche und der Abbruch auf einer Folgeseite führen jeweils zu einem ungeklärten Versand. Beim Testanbieter bleibt es bei genau einer Anlage. CraftOS behält die ursprüngliche Fassung.
2. Google weist eine Erneuerung mit `invalid_grant` zurück. Die erneute Einwilligung für dasselbe Ziel erhält offene Vorgänge, die Zuordnung, den Versionsstand und die Konfliktentscheidung. Eine bestehende Übertragung wird nach einem Neustart anhand der ursprünglichen ID abgefragt.
3. Ein externes Vorkommen, eine verschobene Ausnahme und eine abgesagte Instanz einer Serie ergeben nur die bestätigten belegten Intervalle. Die Änderung oder Löschung eines zugeordneten Objekts behält die ursprüngliche Bestätigung und eine getrennte Beobachtung für die manuelle Prüfung.
4. Eine fremde Folgeseite, ein abweichender Kalender, zu weitgehende Rechte oder ein zwischenzeitlich entzogener Zugang brechen den Vorgang ab. Keine Teilansicht und keine alten Belegtzeiten veröffentlichen.


### Betriebsgrenzen im Test

Nur die eingetragene Person mit Inhaberzugang kann einzelne bestätigte Betriebstermine ausdrücklich freigeben. Pro Verbindung sind bis zu 32 verschiedene Termine mit je einer Fassung vorgesehen. Der feste Titel lautet „CraftOS Test“. CraftOS bewahrt die Zeitzone als IANA-Name mit dem UTC-Zeitpaar auf. Für zugeordnete Termine gibt es keine automatischen Änderungen, Löschungen, Einladungen oder Erinnerungen. Der Abgleich läuft nur auf Anforderung. Die Abfrage umfasst sieben UTC-Tage, höchstens vier Seiten und 128 Ereignisse. Eine einzelne HTTPS-Anfrage ist auf vier Sekunden begrenzt, die gesamte Operation auf 25 Sekunden. Eine Arbeitssperre läuft nach 40 Sekunden ab.

Ein abgebrochener Versuch kann bereits vor dem Absenden einen ungeklärten Status hinterlassen. Zum Schutz vor Doppelanlage wird auch dann ausschließlich nachgesehen. Eine inzwischen geänderte interne Fassung sperrt den Versand. Der Status einer externen Abweichung ist eine Momentaufnahme. Die manuelle Bestätigung hält die Entscheidung zu genau dieser Beobachtung fest. Weder der externe Termin noch die CraftOS-Buchung wird dabei geändert.

### Widerruf nach bereits abgesendeter Anlage

Der [Integrationstest](../../tests/integration/dedicated_calendar_smoke.py) hält die Antwort eines lokalen HTTPS-Testanbieters zurück, nachdem dieser das Ereignis gespeichert hat. Drei getrennte Fälle prüfen das Trennen der Verbindung, den Widerruf einer CraftOS-Sitzung und die Sperre des synthetischen CraftOS-Kontos. Die letzte Antwort des alten Vorgangs darf keine erfolgreiche Zustellung veröffentlichen. Der lokale Zustellschlüssel und der Status `uncertain` bleiben erhalten. Die Rückmigration muss die Löschung des Journals verweigern.

Der Widerruf kann die bereits abgesendete Anlage beim Anbieter weder zuverlässig verhindern noch rückgängig machen. Nach erneuter Berechtigung prüft der Test die ursprüngliche Referenz. Die Anzahl der externen Ereignisanlagen bleibt gleich. Bei den beiden Sitzungsprüfungen simuliert der Test den Ablauf der lokalen Bearbeitungssperre in seiner Wegwerfdatenbank. Es gibt keinen Eingriff in echte Kalender oder produktive Datenbanken.

### Gesonderte Abnahme

Für jeden Anbieter stehen die getrennte Freigabe eines eigenen Testkontos und ein tatsächlicher Probelauf aus. Zu prüfen sind insbesondere die im Token bestätigten Rechte, die Erzeugung und Identität des Zielkalenders, externe Verschiebungen und Löschungen, Folgeseiten, Entzug, erneute Einwilligung, Datenbereinigung und Wiederanlauf. Laufzeit über mehrere Erneuerungen, Verfügbarkeit, späterer Umgang mit geänderten Freigaben und ein möglicher Produktivbetrieb sind offen. Keine realen Zugänge für die synthetischen Tests hinterlegen.

## Ursprüngliche Vertragsprüfung aus [#264](https://github.com/rygos/CraftOS/issues/264)

Nach dem [Backend-Build](../operations/LOCAL-BACKEND.md) in Release im Repository-Stamm ausführen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.CalendarSyncTests
```

Die [Tests](../../tests/unit/CraftOS.Host.Tests/CalendarSyncTests.cs) betreiben je eine
als Outlook und Google gekennzeichnete Instanz desselben lokalen Adapters im Arbeitsspeicher.
Sie benötigen weder Netzwerk noch Zugangsdaten oder Datenbank. Der
[interne Vertrag](../../src/Modules/Scheduling/Infrastructure/CalendarSync.cs) folgt dem
[Muster der Fahrzeitmatrix](../../src/Modules/Scheduling/Infrastructure/MatrixRouting.cs).
Diese ältere Probe nutzt keine Registrierung im Host, Datenbanktabellen oder
[Outbox-Ereignisse](../architecture/EVENTS.md). Der Test schreibt keinen fachlichen Zustand.

### Prüfablauf des lokalen Vertrags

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
