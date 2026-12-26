# P06-02 · Folgebesuche am geplanten Beginn erkennen

**Entscheidungsvorlage zu [#425](https://github.com/rygos/CraftOS/issues/425).**
Im [aktuellen Durchlauf](P06-02-MOBILE-ANSICHT.md#zwei-folgebesuche-im-selben-auftrag)
haben beide Besuche am 03.02.2031 dieselbe Auftragsnummer, Revision 1,
denselben Kunden und dieselbe Baustelle. Ein Besuch beginnt um 08:00 Uhr,
der andere um 10:00 Uhr. Nur die Testdisposition kennt diese Zuordnung.
Die Zeilennummer ist eine vorübergehende Position. Auch ein Treffer
auf der aktuellen Seite schließt weitere auf der nächsten Seite nicht aus.

## Kleinste fachliche Entscheidung

Darf der Monteur **erst nach ausdrücklicher Auswahl** einer weiterhin für ihn
freigegebenen Zuordnung zusätzlich ihren geplanten Beginn mit Datum, Uhrzeit
und Zeitzone sehen? Vorgeschlagen ist eine einzige Angabe in Berliner
Dispositionszeit, unabhängig von der Zeitzone des Handys. Die Anzeige wäre
„Geplanter Besuch · 03.02.2031 um 08:00 Uhr (Berlin, UTC+01:00)“.
Bei gleichem Beginn und gleichen übrigen Angaben bleibt der Hinweis
„Bitte mit der Disposition klären, welcher Besuch gemeint ist.“ Die Ansicht
entscheidet nie anhand von UUID, Reihenfolge, nächster Uhrzeit oder Revision.

Der freigegebene Abruf endet bei `labels-v1` und erlaubt diese Zeitangabe
bisher nicht. Dieses Dokument ändert keinen Vertrag und aktiviert keinen
Abruf. Ohne Freigabe bleibt das bisherige Verhalten einschließlich Warnung
erhalten. Eine Anzeige **vor** der Auswahl wäre eine eigene Entscheidung
über die Ausgabe pro Zeile einer neu versionierten persönlichen Seite.
Sie würde mehrere Zeiten gleichzeitig offenlegen und ist hier ausgeschlossen.
Ein Abruf aller Details beim Laden wäre ebenfalls ausgeschlossen.

## Bereits gebundene Quelle

1. [AppointmentChanges.Build](../../src/Modules/Scheduling/Infrastructure/AppointmentChanges.cs)
   speichert den gültigen Beginn der jeweiligen Terminrevision als
   `Appointment.StartUtc`. `OriginalDay` bleibt bei Verschiebungen erhalten
   und eignet sich daher nicht. [CalendarRules.Start und Move](../../src/Modules/Scheduling/Infrastructure/CalendarRules.cs)
   validieren minutengenaue Planzeiten, verwerfen ungültige oder mehrdeutige
   lokale Eingaben und überführen eine Verschiebung vom Berliner Planbrett
   in die ursprüngliche Planzone. Pläne können auch `UTC` oder `Europe/London`
   verwenden. Die Anzeige benennt daher ausdrücklich die Dispositionszone.
2. [MobileOrderSelection](../../src/Modules/Scheduling/Infrastructure/MobileOrderSelection.cs)
   ermittelt die exakt ausgewählte Zuordnung und löst sie im bestehenden
   Zweig mit Bezeichnungen erneut unter den CRM-, Projekt-, Termin- und
   Personalsperren auf. Die persönliche Sitzung muss in derselben Gesellschaft
   des Mandanten weiterhin gültig sein. [MobileOrders.Allowed](../../src/Modules/Scheduling/Infrastructure/MobileOrders.cs)
   verlangt gemeinsam `crm.customers.read`, `crm.properties.read`,
   `projects.directory.read`, `projects.orders.read`, `scheduling.mobile.read`
   und `scheduling.personal.read`. `scheduling.read` ist in
   [RunScoped](../../src/BuildingBlocks/Persistence/ModuleTransactions.cs)
   der bestehende Datenbank-Operationskontext. Keine zusätzliche Rolle,
   Kalenderabfrage oder Ausweitung der Zeilensicht.
3. [OrderIndex.Visible und WithCapture](../../src/Modules/Scheduling/Infrastructure/MobileOrderIndex.cs)
   verlangen den neuesten nicht entzogenen Zuweisungsstand für Konto,
   Mitgliedschaft, aktive Mitarbeiterrevision und Niederlassung sowie die
   freigegebene Kunden-, Projekt-/Plan-, Aufgaben-, Paket-, Auftrags- und
   Standortbindung. `BookedFor` prüft den aktuellen nicht privaten, geplanten
   oder bestätigten Termin und die exakt passende Besetzung derselben Revision.
   Erforderlich sind der direkt gebuchte Mitarbeiter oder die tatsächliche
   Buchung im aktuellen passenden Team. Verbleibende Abwesenheitskonflikte,
   abgelaufene Termine und ungültige Sitzungen sperren die Ausgabe. Beide
   CRM-Namen und ihre positiven Revisionen müssen zu Kunde und Standort passen.
4. Der [interne Kontext](P06-02-EXAKTER-AUFTRAGSKONTEXT.md) enthält
   `BookingStartUtc` bereits aus `current.StartUtc`. Nur daraus innerhalb
   derselben geschützten Projektion die Anzeige ableiten. Die abschließende
   Sitzungs-, Abbruch- und Zeitprüfung mit Buchungsende bleibt erhalten.
   Kein Export des internen Kontexts und keine zweite Abfrage.

## Vertrag nur für den Fall einer späteren Freigabe

Ein einziger queryloser HTTPS-GET desselben Ursprungs und derselben
persönlichen Sitzung auf
`/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/mobile-orders/{canonicalAssignmentUUID}/labels-v2`
würde die ausgewählte Antwort mit `schemaVersion = 2` und **genau einem**
zusätzlichen Pflichtfeld `visitStart` liefern. Vorschlag für den Wert
`2031-02-03T08:00:00+01:00`. Die feste Bedeutung ist `Europe/Berlin`
mit dem am Termin geltenden numerischen UTC-Versatz. Sekunden sind null,
Bruchteile fehlen. Der Server muss aus dem gültigen UTC-Zeitpunkt mit
`CalendarRules.Berlin` konvertieren und den exakten Zeitpunkt erhalten.
Der Versatz unterscheidet auch wiederholte lokale Stunden. Für die Anzeige
die versetzte Uhrzeit erhalten und nie implizit in Gerätezeit umrechnen.
Die Berliner Zonenregeln prüft der Server. Der Client prüft Format,
Kalendertag, Uhrzeit und den für diesen Vertrag erlaubten Versatz
streng. Ein bloßer Aufruf von `DateTime.parse` normalisiert ungültige
Komponenten und verliert den Originalversatz. Die App hat keine eigene
Datenbank für IANA-Zeitzonen.

Die bestehenden Listen-, Einzel- und `labels-v1`-Verträge bleiben unverändert.
Kein neuer Identifikator, Titel, Terminende, Dauer, Schichtplan, Teamliste,
Adresse, Kontakt, Historie, Offline-Speicherung oder Schreibzugriff.
Die vorhandenen Zuordnungs- und Besetzungsrevisionen binden die Zeit.
Die App vergleicht weiterhin die ausgewählte Zuordnungs-ID, Revision und
Auftragsnummer. Sie verwirft fehlende, doppelte, unbekannte, unlesbare
oder veraltete Daten vollständig. Bei Fehler oder Wechsel der Auswahl,
Gesellschaft oder Sitzung alte Anzeige löschen, kein automatischer
Ersatzabruf. Die Anzeige ist eine Online-Beobachtung beim Abruf. Sie
belegt keine fortdauernde Freigabe nach einer späteren Verschiebung.

Änderungen, die vor der abschließenden geschützten Prüfung wirksam werden,
müssen in diese Prüfung eingehen. Wartet ein Entzug hinter den bereits
gehaltenen Lesesperren, kann der zuvor geprüfte Stand noch zurückkommen.
Beim nächsten Abruf nach dem Entzug darf er nicht mehr sichtbar sein.
Unabhängig davon verwirft die App Antworten einer alten Auswahl oder Sitzung.

## Verhalten und spätere Abnahme

| Szenario | Erwartung |
| --- | --- |
| Zwei ausdrücklich freigegebene Besuche desselben Auftrags | Bis zur Auswahl kein Zeitabruf. Jede Auswahl zeigt nur den zugehörigen Beginn. Auch umgekehrte Zeilenfolge, Seitenwechsel, 390 px, Tastatur und Vorlesen prüfen. |
| Identischer Beginn als defensiver Widget-Test oder unklare Zuordnung | Keine automatische Entscheidung, keine Buchung. Disposition einbeziehen. Keine Zusage über andere Seiten. |
| Tatsächliche Verschiebung auf 13:00 Uhr | Der neue Terminstand bekommt eine neue Revision. Die alte Zuweisung verschwindet. Altes Detail, Bezeichnungen und Cursor ergeben 404, Verknüpfung mit alter Revision 409. Erst ausdrückliche neue Freigabe mit neuer Zuordnungs-ID und passender Besetzung zeigt 13:00 Uhr. Unveränderte Pläne ohne neue Besetzung bleiben unverändert. |
| Entzug, Stornierung, Team- oder Niederlassungswechsel, Abwesenheit, fehlendes Einzelrecht, archivierter Standort | Keine Zeit oder Bezeichnungen. Beide Sperrreihenfolgen und verspätete Antwort nach Wechsel oder Abmeldung prüfen. |
| London- oder UTC-Plan, Tageswechsel, Sommerzeit, doppelte Stunde | Gegen den tatsächlichen Berliner Versatz am Termin prüfen. Keine Abweichung durch die Handyzone, keine Rundung und keine Ausgabe eines ungültigen Beginns. |
| Ungültige Antwort oder fremde Pfade, Query, Weiterleitung | Strikt abweisen. Keine zwischengespeicherte Anzeige und keine automatische Ausweichroute. |

[Reservation und BusyPeople](../../src/Modules/Scheduling/Infrastructure/Reservation.cs)
verhindern im regulären Buchungspfad gleichzeitig belegte Mitarbeiter
auch im Team. Den rein defensiven Fall zweier identischer Beginne deshalb
nur mit einer synthetischen Widget-Antwort abbilden. Zwei gleichlautende
Berliner Uhrzeiten mit verschiedenen Versätzen über zwei unterschiedliche
UTC-Zeitpunkte prüfen. Direkte mehrdeutige Berliner Eingaben lehnt
`CalendarRules.Start` ab.

Die [bestehende HTTP-Prüfung](../../tests/integration/mobile_orders_smoke.py)
deckt Verschiebung, alte Freigabe, Cursor, explizite Neuverknüpfung und
Stornierung für die heutigen Verträge ab. Der
[synthetische MainApp-Durchlauf](../../tests/integration/mobile_personal_https_smoke.py)
erzeugt beide echten Buchungen und entzieht eine davon. Die Anzeige des
Beginns und die Abnahme des vorgeschlagenen Vertrags stehen aus.
