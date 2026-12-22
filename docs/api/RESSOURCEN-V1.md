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

Ein Fenster enthält `day` (ISO-Datum), `at` (HH:mm in Berlin) und `minutes` (5 bis 1440). `work` enthält `employeeId`, optional `branchId` sowie `requirements`. Darin stehen optional `teamId`, `requiredJob`, `requiredQualificationId`, `weather` mit `dry`, `maxWind` und `minTemperature`, sowie stets `items` mit bis zu 32 eindeutigen Paaren aus `resourceId` und `quantity`. Beispiele im [Integrationstest](../../tests/integration/resources_smoke.py).

Die zeitlich höchste gleichzeitige Belegung wird von der Kapazität abgezogen. Das Ende eines Intervalls ist frei. Der Server übernimmt nur bekannte und aktuell freigegebene Referenzen und prüft während der Buchung unter der gemeinsamen Mandantensperre erneut. Die aktuellen Revisionen von Kalender, Team und Einheiten bilden zusammen eine Reservierung. Fehler 400 betrifft ungültige Daten, 403 fehlende Rechte, 404 unsichtbare Referenzen und 409 konkurrierende oder ungeeignete Belegungen.

## Verfügbarkeit

Die vorhandenen Rechte für Gesellschaft, Niederlassung, Disposition und Ressourcen gelten weiter. `people[].free` berücksichtigt Kalenderbelegungen und wirksame Nichtverfügbarkeiten aus HR. Schon eine Überschneidung im halboffenen Zeitfenster einer zugeteilten Person genügt. Die Vorschau schließt betroffene Zeiten mit `person` aus. Das gilt auch für Teammitglieder neben der verantwortlichen Person, Bereitschaft und Notdienst. Beim Buchen, Ändern oder Verschieben wird erneut geprüft. Ein Konflikt führt zu HTTP 409 ohne Teiländerung.

Eine später erfasste Nichtverfügbarkeit ändert die Reservierung und ihre gebundenen Mittel nicht. Bei einer Überschneidung im noch ausstehenden Teil erscheint `availabilityReview: true` auf der sichtbaren Reservierung und beim [Kalenderabruf](KALENDER-V1.md). Der Hinweis entfällt beim nächsten Abruf, wenn keine entsprechende Sperre mehr besteht. Eine Absage bleibt möglich. Die Entscheidung zur Pflichtqualifikation ist unabhängig. Es werden keine HR-IDs der Meldungen, Arten, Bearbeiter oder Historien geliefert.

## Pflichtqualifikation

Mit zusätzlichem `scheduling.qualifications.select` liefert GET `qualificationTypes` als Liste aktiver Arten mit ausschließlich `id` und `name`. Die Auswahl ist unabhängig von einer Person. Ohne Auswahlrecht entfällt das Feld. Die [HR-Verwaltung](MITARBEITENDE-V1.md#qualifikationen) bleibt getrennt.

Für `POST /preview` und `POST /book` bezeichnet `work.requirements.requiredQualificationId` die UUID einer aktiven Art. Eine explizite Wahl verlangt das Auswahlrecht, sonst folgt HTTP 403. Für `/book` gelten weiterhin beide Schreibrechte. Fehlend oder `null` lässt den bisherigen Ablauf unverändert. Die leere UUID ergibt HTTP 400. Die Prüfung ergänzt eine eventuell geforderte Tätigkeit. Sie betrifft ausschließlich die durch `work.employeeId` verantwortliche Person im zulässigen Standort-, Gesellschafts- und Mandantenkontext.

HR prüft den Zeitraum vom Beginn einschließlich bis zum Ende ausschließlich. Angrenzende und überlappende Gültigkeitsfenster derselben Qualifikation zählen zusammen. Bei fehlender Abdeckung nennt die Vorschau `conflict: "qualification"`. Gültigkeitsfenster, andere Qualifikationen und Nachweise bleiben außerhalb der Antworten. Die Vorschau reserviert nichts.

Die Anforderung bleibt in der Reservierung gespeichert. Buchung, Verschiebung und Änderungen wie Dauer oder verantwortliche Person prüfen die Abdeckung erneut. Ein Konflikt ergibt HTTP 409 ohne Teiländerung. Dieselbe `requestId` mit geänderter oder entfernter Pflicht ergibt ebenfalls HTTP 409. Eine Absage bleibt möglich. [Prüffälle](../testing/P05-05-QUALIFIKATION.md)

Bei einer sichtbaren, noch nicht begonnenen Reservierung mit fehlender Abdeckung erscheint mit Auswahlrecht `qualificationReview: true`. Andernfalls entfällt das Feld. Der Server berechnet es beim Lesen aus der tatsächlichen Abdeckung. Die [Plantafel](PLANTAFEL-V1.md#pflichtqualifikation) und der [Kalender](KALENDER-V1.md) zeigen denselben Stand nach dem Aktualisieren. Eine Korrektur oder ein Widerruf ändert keine Buchung. Ein wieder lückenlos abgedecktes Fenster verliert den Hinweis. Die Deaktivierung einer Art sperrt neue Auswahlen und lässt bestehende Pflichten sowie erteilte Zeiträume bestehen.

## Bereitschaft und Notdienst

Bei `POST /preview` und `POST /book` ist `work.requirements.dutyType` optional. `standby` bezeichnet Bereitschaft, `emergency` Notdienst. Fehlend oder `null` bedeutet regulärer Einsatz. Andere Werte ergeben HTTP 400. Die Vorschau reserviert nichts. Bei der Buchung gehört der Typ zu den gespeicherten Anforderungen. Derselbe Buchungsschlüssel mit geändertem Typ ergibt HTTP 409. Verschiebungen übernehmen den Typ, Absagen entfernen die Belegung aus der aktuellen Auslastung.

Im GET der Auslastung enthalten sichtbare Dienste unter `reservations` zusätzlich `dutyType`. Bei vollständiger Sicht zeigt `dutyGaps` die unbesetzten Abschnitte der gewählten Gesellschaft im abgefragten Fenster. Die Listen `standby` und `emergency` enthalten jeweils Paare aus `startUtc` einschließlich und `endUtc` ausschließlich. Bei einer ungeklärten Besetzung im Abfragefenster nennt `dutyGaps.uncertain` die betroffenen Diensttypen. Ohne solche Fälle fehlt das Feld. Eine leere Lückenliste belegt die Abdeckung nur, wenn dieser Typ zugleich nicht in `uncertain` steht. Eine offene Prüfung kann neben einer echten Lücke auftreten. Für eine verlässliche Auswertung sind zusätzlich zur Ressourcensicht `scheduling.dispatch.central` und Sicht auf alle betroffenen Buchungen erforderlich. Bei fehlendem oder leerem Objektwert (`null`) ist die Abdeckung unbekannt.

[Anleitung](../user/RESSOURCEN.md) · [Wiederherstellung](../operations/RECOVERY.md) · [Prüfprotokoll](../testing/P05-04-ACCEPTANCE.md) · [Dienstplanung](../testing/P05-10-DIENSTE.md)
