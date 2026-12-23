# Wochenmodell einrichten und eigene Tage prüfen

Mit einem Wochenmodell vergleichen Sie Ihre erfassten Zeiten mit dem im Betrieb vereinbarten Soll. Die Personalverwaltung legt das Modell und den Zeitraum für jede Person fest. Für die Auswertung Ihres eigenen Tages genügen die [persönlichen Leserechte](RECHTE.md#wochenmodelle) und die eindeutige aktive Kontoverknüpfung in der Gesellschaft.

Die Fragezeichen bei Soll, anrechenbaren Zeitarten, Regelwarnungen und Zuordnung erklären die tatsächliche Wirkung der Eingaben mit kurzen Beispielen. Öffnen und schließen ohne Änderung des Entwurfs; das Speichern bleibt eine eigene Aktion.

## Ein Modell in der Personalverwaltung anlegen

1. Öffnen Sie **Personal & Planung → Mitarbeitende** und wählen Sie die richtige Gesellschaft.
2. Wählen Sie **Wochenmodelle → Wochenmodell anlegen**. Tragen Sie einen eindeutigen Namen und für jeden Wochentag das Soll in ganzen Minuten ein. Tragen Sie an freien Tagen ausdrücklich **0** ein.
3. Entscheiden Sie für Arbeit, Fahrt und Pause jeweils **Ja** oder **Nein**. Mindestens eine Zeitart muss zählen. **Dieselbe Auswahl bestimmt das anrechenbare Ist und die Prüfung der Höchstzeit je Schicht.** Tragen Sie die betrieblichen Werte für Höchstzeit und Mindestruhe in Minuten ein und wählen Sie **Speichern**.

## Eine Version zuordnen oder wechseln

1. Wählen Sie **Zum Verzeichnis** und bei der aktiven Person **Wochenmodell**. Öffnen Sie **Wochenmodell zuordnen** und wählen Sie die gewünschte Modellversion.
2. Tragen Sie unter **Gültig ab** den ersten Tag ein. **Ende ausschließlich** ist der erste Tag, an dem die Zuordnung nicht mehr gilt. Lassen Sie ihn für eine unbefristete Zuordnung leer. Wählen Sie **Speichern**. Alle Angaben beziehen sich auf Berliner Kalendertage.
3. Mit **Neue Version** ändern Sie die Vorgaben, ohne bisherige Zuordnungen anzutasten. Für einen Wechsel zum 11. Januar tragen Sie bei der alten Zuordnung über **Korrigieren** den 11. Januar als Ende ein. Ordnen Sie die neue Version ab 11. Januar zu. Prüfen Sie beide Zeiträume. Die Anwendung lässt keine Überschneidung zu.

**Korrigieren** ersetzt den Zeitraum oder die Modellversion auch für die erneute Auswertung vergangener Tage. **Widerrufen** entfernt die gesamte Zuordnung aus der Auswertung. Alle Stände bleiben unter **Historie** erhalten. Bei einer zwischenzeitlichen Änderung laden Sie den Stand mit **Aktualisieren** erneut.

## Den eigenen Tag auswerten

Öffnen Sie **Personal & Planung → Eigene Zeiten → Tagesauswertung** in der passenden Gesellschaft. Wählen Sie den **Kalendertag in Berlin** und dann **Tag auswerten**. Prüfen Sie Profilversion, Zuordnungsstand und Auswertungszeitpunkt. Nach einer geänderten Zuordnung oder genehmigten Zeitkorrektur werten Sie den Tag erneut aus.

Beispiel für einen Montag mit 110 Minuten Soll und 110 Minuten Höchstzeit. Die Schicht umfasst 90 Minuten Arbeit, 30 Minuten Fahrt, 15 Minuten Pause und 45 Minuten Lücken.

| Anrechnung | Ist | Differenz | Schichtprüfung |
| --- | ---: | ---: | --- |
| Arbeit und Fahrt | 120 Min. | +10 Min. | Höchstzeit überschritten |
| Arbeit und Pause | 105 Min. | −5 Min. | Höchstzeit eingehalten |

Schichtlücken zählen nie zum Ist. Die Ruhezeit läuft vom Ende der vorherigen Schicht bis zum Beginn der nächsten. Bei Nachtarbeit zählt für den Tag nur der betreffende Anteil. Die Höchstzeit gilt für die ganze Schicht. Wechselt währenddessen die Anrechnungsregel oder ein Grenzwert, bleibt die Schichtprüfung offen.

**Offen** bedeutet, dass kein verlässlicher Vergleich möglich ist. Prüfen Sie die [erfassten Zeiten](EIGENE-ZEITEN.md) und die Modellzuordnung. Auch ein Soll, das länger als der kurze Tag der Zeitumstellung ist, ergibt keinen Saldo. Ein belegter Wert von null bleibt sichtbar.

Die Anzeige rechnet weder Abwesenheiten noch Urlaubstage ein. Rechnerische Überstunden sind der positive Teil der Differenz. Der Vergleich löst keine Zeitkontobuchung oder Entgeltabrechnung aus und ändert keine [bestätigten Monatszeiten](MONATSZEITEN.md). Die betrieblichen Vorgaben und Warnungen müssen fachlich geprüft werden.

## Arbeitszeitwarnungen prüfen

**Höchstzeit überschritten** bezieht sich auf die angerechnete Dauer der ganzen Schicht. **Mindestruhe unterschritten** vergleicht die tatsächliche Zeit seit dem Ende der vorherigen Schicht mit der Vorgabe. Sehen Sie in der Tagesauswertung **Kenntnisnahme offen**, steht die Bestätigung durch eine zweite HR-Person aus.

1. Öffnen Sie als [berechtigte HR-Person](RECHTE.md#wochenmodelle) **Personal & Planung → Eigene Zeiten**. Wählen Sie bei mehreren Gesellschaften die passende Gesellschaft und dann **Arbeitszeitwarnungen prüfen**.
2. Stellen Sie **Kalendertag in Berlin** ein und wählen Sie **Warnungen laden**. Prüfen Sie Zeitraum, Messwert und Grenze. Die kurze Hinweisnummer finden Sie auch in der zugehörigen Tagesauswertung. Mit **Weitere prüfen** gelangen Sie zur nächsten Auswahl, auch wenn die aktuelle Seite leer ist.
3. Wählen Sie bei dem geprüften Hinweis **Kenntnisnahme bestätigen**. Danach steht dort **Zur Kenntnis genommen**. Die betroffene Person sieht denselben Status nach erneutem **Tag auswerten**. Eine Nachtschicht muss nur einmal je Warnung bestätigt werden.

Die Liste enthält nur Hinweise anderer aktiver Personen derselben Gesellschaft und Niederlassung. Die Kenntnisnahme ändert keine Zeiten und gibt keinen Monat frei. Bei einer geänderten Grundlage, etwa nach einer genehmigten Zeitkorrektur, kann ein neuer offener Hinweis entstehen. Laden Sie nach einer zwischenzeitlichen Änderung oder einer fehlenden Antwort die Warnungen neu und prüfen Sie den angezeigten Stand.
