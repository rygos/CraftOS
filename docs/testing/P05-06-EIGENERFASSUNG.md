# Eigene Zeiten erfassen und wieder öffnen

[Issue #217](https://github.com/rygos/CraftOS/issues/217) · [P05-06](../project/BACKLOG.md#p05-06) · [V1-Vertrag](../api/EIGENERFASSUNG-V1.md) · [Intervallregeln](P05-06-INTERVALLE.md)

**Teilnachweis für [M12](../project/feature-backlog/M12.json), Zeilen 668, 670 und 677.** Die [Eigenerfassung](../user/EIGENE-ZEITEN.md) umfasst gespeicherte eigene Arbeit, Fahrt und Pause. P05-06 bleibt offen. Auftragszuordnung, Zeitmodelle, Überstunden, weitere Erfassungswege und Freigaben brauchen eigene Nachweise.

## Bedienfolge für die Abnahme

1. Mit einem synthetischen Konto und einer aktiven, eindeutigen Personalzuordnung **Personal & Planung → Eigene Zeiten** öffnen. Bei mehreren Gesellschaften die gewünschte Gesellschaft auswählen. Das Formular enthält keine Personenauswahl.
2. **Zeit erfassen** wählen. Für jeden Abschnitt Zeitart, Datum und Uhrzeit für Beginn und Ende angeben. Bei einem Wechsel über Mitternacht das Enddatum anpassen. **Abschnitt hinzufügen** übernimmt das letzte Ende als neuen Beginn.
3. **Zeit speichern** bestätigt die gesamte Aufzeichnung vom frühesten Beginn bis zum spätesten Ende. Lücken zwischen Abschnitten tragen zu keiner Summe bei. Der Zeitraum bleibt als Ganzes belegt. Direkt davor und danach darf eine weitere Aufzeichnung liegen.
4. Die Übersicht erneut öffnen und dieselbe Aufzeichnung wählen. Abschnitte in Eingabereihenfolge sowie die Gesamtdauern für Arbeit, Fahrt und Pause müssen übereinstimmen. Mit reinem Leserecht ist nur der Abruf verfügbar.

### Zeitwechsel in Berlin

| Eingabe | Erwartung |
| --- | --- |
| 31.10.2027, Arbeit von 02:30 UTC+02:00 bis 02:30 UTC+01:00 | 00:30 bis 01:30 UTC, genau eine Stunde. Beide Vorkommen müssen ausdrücklich ausgewählt werden. |
| 28.03.2027, Beginn 02:30 | Die Ortszeit fehlt. Das Formular meldet dies und sendet keine Aufzeichnung. |
| 28.03.2027, Arbeit von 01:30 bis 03:30 | Genau eine Stunde. |
| 04.01.2027 um 23:59:59,9999999 bis 05.01.2027 um 00:00 | Ein Tick zu 100 ns. Mehr als sieben Nachkommastellen ergeben einen Eingabefehler. |

Der [Browsertest](../../tests/e2e/own-times.spec.ts) verwendet die Gerätezeitzone `America/New_York`. Die Maske wertet alle Angaben in `Europe/Berlin` aus. Im HTTP-Vertrag ist pro Zeitpunkt ein expliziter UTC-Versatz oder `Z` erforderlich.

## Wiederholungen und parallele Anfragen

Die [Modulprüfung mit PostgreSQL](../../tests/integration/CraftOS.PostgreSql.Tests/OwnTimesheetChecks.cs) prüft das Upgrade mit einer bereits vorhandenen Fahrt und den erneuten Migrationslauf. Die Anfragekennung ist bei Bestandsdaten leer. Bei einer neuen Anlage wird sie mit der Aufzeichnung und deren Abschnitten in einer Transaktion gespeichert.

- Acht parallele identische Anfragen erzeugen eine Aufzeichnung. Für gleiche absolute Zeitpunkte mit anderem UTC-Versatz bleibt die Antwort gleich. Bei anderer Reihenfolge oder anderen gültigen Angaben entsteht ein Konflikt.
- Zwei sich überschneidende Anlagen mit verschiedenen Kennungen ergeben eine Bestätigung und einen Konflikt. Eine Überlappung um einen Tick genügt. Die Sperre für die Zeitaufzeichnung gilt pro Mandant, Gesellschaft und Person.
- Die Zuordnung wird bei jeder Anfrage unter der gemeinsamen Lesesperre für den Personalstand der Gesellschaft ermittelt. Die Sperre bleibt bis zum Ende der Transaktion bestehen. Beim Wechsel der Zuordnung ist die bisherige Aufzeichnungs-ID im neuen Bereich nicht verfügbar.
- Für die Übersicht liefert der [Vertrag](../../src/Modules/TimeTracking/Contracts/OwnTimesheets.cs) höchstens 20 eigene Aufzeichnungen nach Beginn absteigend. Die nächste Seite verwendet die als `next` gelieferte ID als Parameter `before`. Die Detailabfrage liefert die vollständige Aufzeichnung.

## Prüfung mit dem echten Host

Die [Hostprüfung](../../tests/integration/own_times_smoke.py) verwendet zwei synthetische Konten und den zentralen Migrator. Rollen, Gesellschaftsfreigaben und Personalzuordnungen werden über die regulären Endpunkte angelegt oder geändert.

- Ohne aktive Zuordnung ist die Erfassung auch für Eigentümer gesperrt. Eine zweite gleichzeitige Zuordnung derselben Mitgliedschaft wird im Personalverzeichnis abgewiesen. Eigentümer mit eigener Zuordnung erhalten nur ihre eigenen Aufzeichnungen.
- Ein reines Leserecht reicht zum Lesen. Ein Schreibrecht allein reicht nicht für die Anlage. Nach Entzug des Schreibrechts oder Gesellschaftszugriffs wird auch eine Wiederholung abgewiesen. Nach erneuter Freigabe ergibt sie dieselbe ID.
- Sechs gleichzeitige POSTs mit identischer Anfragekennung liefern einmal 201 und fünfmal 200. Bei zwei um einen Tick überlappenden Aufzeichnungen mit verschiedenen Kennungen erhält genau eine 201 und die andere 409. Eine angrenzende Aufzeichnung gelingt.
- Eine reguläre Deaktivierung wartet zuerst an der Sperre der Testgesellschaft. Danach wird eine Anlage eingereiht. Nach der Deaktivierung erhält sie 403. Die Reaktivierung zeigt den unveränderten Bestand. Nach einem Wechsel der Zuordnung ergibt die bisherige ID 404.
- Ohne gesetzten Transaktionskontext sieht die Laufzeitrolle keine Zeilen. Die [Wiederanlaufprobe](../../tests/integration/recovery_smoke.py) verlangt gefüllte Zeittabellen im Gesamtsatz und überprüft die Wiederherstellung. Der einzelne Mandantentransfer enthält keine persönlichen Zeiten.

Für die reguläre Abnahme der [lokalen Umgebung](../operations/LOCAL-BACKEND.md#abnahme-reproduzieren) den Release-Build, die [PostgreSQL-Tests](../../tests/integration/CraftOS.PostgreSql.Tests/README.md) und `tests/integration/host_smoke.py --browser --providers --recovery` wie in der [CI](../../.github/workflows/ci.yml) ausführen. Die Testkonten und Datenbanken sind nur für diesen Lauf bestimmt.

## Lokaler Nachweis für #217

Mit PostgreSQL 18.7 in rootless Docker, dem Release-Host, dem gebauten Webclient und Chromium 156 gelangen die Anmeldung unter `/mandanten`, beide Berliner Zeitwechsel und der Wechsel über Mitternacht. Nach der erneuten Anmeldung blieb die Herbststunde unverändert. Eine weitere Anlage im gleichen Mitternachtszeitraum ergab 409 und ließ die Fahrt von einem Tick bestehen.

Mit den [Labordaten](../../tools/test_lab.py) wurde in Nordhafen ein zusätzlicher aktiver Eintrag über die Oberfläche mit dem eigenen Testkonto verknüpft. Das [Beispiel](../user/EIGENE-ZEITEN.md#arbeit-fahrt-und-pause) ergab 3 Std. 30 Min. Arbeit, 30 Min. Fahrt und 15 Min. Pause. Nach einem vollständigen Schema-Dump in eine zweite leere Datenbank stimmten alle neun Aufzeichnungen und 17 Abschnitte des Testlaufs überein. Ein neu gestarteter Host lieferte das Beispiel unverändert und bestätigte dieselbe Anfrage mit 200 ohne weiteren Eintrag. Dieser lokale Datenbanktest ergänzt die Wiederanlaufprobe mit dem vollständigen Sicherungssatz.
