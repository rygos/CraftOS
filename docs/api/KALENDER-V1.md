# Kalender · HTTP-Vertrag v1

Basis `/api/v1/tenants/{tenantId}/scheduling`. Alle Routen verlangen einen persönlichen Zugang. `GET /access` liefert Gesellschaften und getrennte Fähigkeiten für Betrieb, eigenen Kalender, Disposition und Testkanal. Leserechte sind `scheduling.company.read`, `scheduling.personal.read` und `scheduling.dispatch.read`, Änderungen verlangen zusätzlich das zugehörige `.edit`. Versand setzt `scheduling.notify`, `crm.customers.read` und `crm.contacts.read` voraus.

Für Kalenderrouten gilt auch die [Standortbegrenzung der Plantafel](PLANTAFEL-V1.md).

Unter `/companies/{companyId}/appointments` liest GET mit optionalem `from` (ISO-Datum) und `days` (1 bis 93, Standard 28) die jüngste Fassung aller überlappenden Einträge. Taggrenzen gelten in Europe/Berlin. Private Fremdbelegungen enthalten nur Beginn, Ende und Personalbezug. Eine private Absage verschwindet aus fremden Kalendern.

POST nimmt `requestId` (UUID), `count` (1–52), `everyWeeks` (1–4, bei Einzeltermin 1) und `plan` entgegen. Der Plan enthält Titel `title`, ISO-Datum `day`, Uhrzeit `at` (HH:mm), `zone` (Europe/Berlin, Europe/London oder UTC), `minutes`, optionale `branchId` und `employeeId`, `private`, `status` (planned oder confirmed) und optional `channel` mit customerId, contactId, revision und enabled. Die Anfragekennung bleibt für identische Wiederholungen desselben Akteurs stabil. Die Antwort enthält alle Vorkommen mit UTC-Intervall, ursprünglichem Datum, Serienposition und Stand.

POST auf `/{id}` erwartet `revision` und den vollständigen neuen Plan. Nur die angegebene Instanz ändert sich. Die Kennzeichnung als privat und der Kontakt sind gebunden. Zur Absage wird ausschließlich der Status auf `cancelled` geändert. Ein bestätigter Termin kann nicht wieder zur Planung werden. Unveränderte Eingaben lösen keinen neuen Versand aus. Pro Termin und Revision ist nur ein Kanalnachweis möglich. `receipt` trägt Art und Status (delivered, disabled, blocked, failed), bei erlaubter Zustellung zusätzlich Ziel und Nachricht für Versandberechtigte.

Bei Ressourcenbuchungen kann `POST /{id}` mit zusätzlichem Auswahlrecht neben dem Plan eine [Pflichtqualifikation](PLANTAFEL-V1.md#pflichtqualifikation) setzen oder ersetzen. Die bestehende Pflicht bleibt ohne ausdrückliche Wahl erhalten. `qualificationReview: true` kennzeichnet betroffene künftige Buchungen. Die Absage mit unverändertem übrigen Plan und ohne Auswahl bleibt auch dann möglich.

Betriebliche Termine mit Personalzuordnung unterliegen auch ohne Ressourcenbuchung der [Verfügbarkeitsprüfung](RESSOURCEN-V1.md#verfügbarkeit). Bei einer Überschneidung scheitert auch die gesamte Neuanlage einer Serie. Private Termine und reine Betriebskalendereinträge bleiben eigenständig. Beim Einzel- und Listenabruf sieht die Disposition `availabilityReview: true` bei betroffenen, nicht abgesagten Terminen. Für die gespeicherte Besetzung eines Ressourceneinsatzes gilt zusätzlich das Ressourcenleserecht. Die HR-Pflege löst keine Terminänderung oder Nachricht aus.

400 kennzeichnet ungültige Daten einschließlich mehrdeutiger Ortszeiten. 403 sperrt fehlende Rechte oder eine fremde Gesellschaft, 404 verbirgt nicht zugängliche Termine. 409 bedeutet Zeitüberschneidung, geänderten Stand oder eine anders verwendete Anfragekennung. Intervalle schließen den Beginn ein und das Ende aus.

[Anleitung](../user/KALENDER.md) · [Wiederherstellung](../operations/RECOVERY.md) · [Prüfprotokoll](../testing/P05-02-ACCEPTANCE.md)

## Dedizierte Testkalender

[Teilnachweis P05-12](../testing/P05-12-KALENDERABGLEICH.md) mit expliziter [Serverkonfiguration](../operations/LOCAL-BACKEND.md#p05-12--dedizierte-testkalender). Bei einer gültigen Einrichtung erhält nur der eingetragene Mandanteninhaber zusätzlich `testCalendars: true` in `GET /access`. Seine aktive Mitgliedschaft und der Gesellschaftszugang werden bei jeder Operation, vor jedem Anbieteraufruf und vor Herausgabe des Ergebnisses geprüft. Die aktuelle Kontofreigabe und Sitzung werden nach Sperrwartezeit sowie vor Anbieteraufrufen und lokaler Bestätigung erneut geprüft. Bei Widerruf bleibt eine möglicherweise bereits abgesendete Anfrage ungeklärt; der Anbieter kann die Anlage bereits ausgeführt haben. Wiederholungen lesen nur nach und erfordern einen erneut gültigen persönlichen Zugang. Andere Kalenderrechte allein reichen nicht.

Unter `/companies/{companyId}/test-calendars` liefert GET die passenden Verbindungen oder eine leere Liste. Aktionen sind POST unter `/{provider}` mit `google` oder `outlook`. Der Client wählt weder die Ziel-ID noch Host, Scope oder Empfänger.

| Pfad | Eingabe | Ergebnis |
| --- | --- | --- |
| `/authorize` | keine | Einmaliger `state` und `url` zur Einwilligung. Eine neue Anmeldung macht den früheren offenen Vorgang ungültig. |
| `/complete` | `state`, `code` | Die Anmeldung wird einmalig verbraucht. Token und Ziel werden vor der Verbindung geprüft. |
| `/release` | `appointment`, `revision` | Bestätigter, aktueller Betriebstermin als `pending`. Keine Serie, Mitarbeiter-, Ressourcen-, Privat- oder Kundenzuordnung. Gleiche Freigabe liefert dasselbe Ticket. |
| `/send/{ticket}` | keine | Gesonderte Auslösung. Eine unbestätigte Anlage ergibt `uncertain`. Danach erfolgen ausschließlich Leseversuche. Eine bestätigte Zuordnung liefert `delivered` mit `externalId` und `version`. |
| `/poll` | `from` als ISO-Datum | Vollständiges Zeitfenster von 00:00 UTC bis ausschließlich 00:00 UTC sieben Tage später. `busy` enthält nur zusammengefasste externe Start- und Endzeiten. |
| `/review` | `ticket`, `observation` | Nur die vorliegende Konfliktfassung wird als `reviewed` markiert. Kein Schreibzugriff auf Termine. |
| `/revoke` | keine | Lokale Zugangsdaten entfernen und die Verbindungsgeneration wechseln. Zustellschlüssel und Belege bleiben erhalten. Eine bestehende Einwilligung zusätzlich beim Anbieter entfernen. |

Vor der ersten HTTPS-Anlage beim Anbieter speichert CraftOS `uncertain`. Erkennt der laufende Vorgang beim nächsten Prüfschritt eine andere Verbindungsgeneration, eine widerrufene Sitzung oder ein gesperrtes Konto, unterbleiben weitere Anbieteraufrufe und die lokale Übernahme des Ergebnisses. Eine bereits abgesendete Anlage kann beim Anbieter noch erfolgreich sein. Der Widerruf bewirkt weder eine Rückabwicklung noch eine Löschung beim Anbieter.

Nach erneuter Berechtigung kann der Client denselben lokalen `POST …/send/{ticket}` zum Nachprüfen verwenden. Bei `uncertain` liest CraftOS die bestehende Zuordnung beim Anbieter nach. Es erfolgt kein zweiter POST zur Ereignisanlage. Ein Nichtfund oder eine unvollständige Antwort belässt die Zustellung in `uncertain`.

Außer bei `authorize` liefern die Aktionen die Verbindung mit `provider`, `status`, `checkedUtc`, `from`, `busy` und `deliveries`. Der HTTP-Erfolg bestätigt die Bearbeitung der Anfrage. Maßgeblich für die Zustellung sind beide Statusangaben.

- `connected`, `disconnected`, `authorizing`, `working` beschreiben die Verbindung. `revoked`, `scope`, `calendar` oder `reconnect` erfordern eine neue Einwilligung nach Prüfung des Grundes. Bei `unavailable` oder `incomplete` ist ein erneuter Leseversuch möglich. Eine Teilansicht und ältere Belegungen werden bei einem fehlgeschlagenen Abruf verworfen.
- Der Beleg enthält den ursprünglichen Stand mit `appointment`, `revision`, `startUtc`, `endUtc`, `zone`. Bei `conflict` beschreibt `difference` die Änderung als `changed`, `free` oder `deleted` (auch bei inzwischen fehlender Zuordnung im Zielkalender). `externalVersion`, `externalStartUtc` und `externalEndUtc` beschreiben die getrennte Beobachtung, soweit verfügbar. Eine veränderte Beobachtung benötigt eine eigene Entscheidung.
- 400 weist unzulässige Eingaben ab. 403 sperrt fremde Ziele, ungültige Einmalzustände und nicht verbundene Aktionen. 404 gilt für unbekannte Tickets. 409 bedeutet konkurrierende Arbeit, fehlende Freigabefähigkeit, geänderte Fassung oder ausgeschöpftes Kontingent. 503 sperrt eine ungültige private Einrichtung. Zugangsdaten, Anbietermeldungen, fremde Betreffzeilen, Orte und Teilnehmer erscheinen in keiner Antwort.
