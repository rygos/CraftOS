# Eigene Zeiten erfassen und wieder öffnen

[Issue #217](https://github.com/rygos/CraftOS/issues/217) · [P05-06](../project/BACKLOG.md#p05-06) · [V1-Entwurf](../api/EIGENERFASSUNG-V1-ENTWURF.md) · [Intervallregeln](P05-06-INTERVALLE.md)

**Zwischenstand.** Die Modulprüfung verwendet eine eigene Datenbank und synthetische Zuordnungen. Die Einbindung in den CraftOS-Host, die Navigation und die Abnahme mit den echten Mitgliedschafts- und Personalverträgen stehen noch aus.

## Bedienfolge für die Abnahme

1. Mit einem synthetischen Konto und einer aktiven, eindeutigen Personalzuordnung **Eigene Zeiten** öffnen. Bei mehreren Gesellschaften die gewünschte Gesellschaft auswählen. Das Formular enthält keine Personenauswahl.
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

Die [Hostprüfung](../../tests/integration/own_times_smoke.py) benötigt zwei synthetische Konten. Sie sieht getrennte Lese- und Schreibrechte, Zugriff auf die jeweilige Gesellschaft und eine aktuelle aktive Personalzuordnung auch für Eigentümer vor. Fremderfassung, Auftragszeiten, Änderungen, Löschung, Genehmigung, Lohn, Standort und NFC sind außerhalb dieser Abnahme.
