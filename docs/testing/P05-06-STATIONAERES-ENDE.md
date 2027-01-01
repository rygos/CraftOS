# P05-06 und P06-03 · Stationäres Ende einer mobilen Schicht

[Auftrag #297](https://github.com/rygos/CraftOS/issues/297) ·
[Stempeljournal](P05-06-STEMPELJOURNAL.md) ·
[Persönlicher Online-Plan](P05-06-ONLINE-PERSONAL-STAMP-PLAN.md)

**Interner Eingang, im Host deaktiviert.** Ein stationäres Ende lässt sich mit
einem mobilen Verlauf im vorhandenen PostgreSQL-Journal zusammenführen.
Das allein reicht für den Terminalbetrieb noch nicht aus.

## Verhalten bei verspäteten Ereignissen

Für beide Prüfungen gilt der 4. Januar 2027 in Berlin. Das Mobilgerät hat um
08:00 begonnen, um 09:30 die Pause erfasst und um 09:45 die Arbeit fortgesetzt.
Der Server erhält das stationäre Ende um 10:15. Erst um 10:20 kann das Telefon
seine ursprünglichen Nachweise erneut zustellen.

| Serverstand vor dem Ende | Nach dem Ende und vor dem Abgleich | Nach dem bestätigten Abgleich |
| --- | --- | --- |
| Kein mobiles Ereignis | Nur das Ende ist belegt. Der Beginn ist offen. | Eine Schicht mit 120 Minuten Arbeit und 15 Minuten Pause |
| Nur der mobile Beginn | Beginn und Ende belegen keine ununterbrochene Arbeitszeit. | Dieselbe Aufteilung, der bereits bekannte Beginn zählt einmal |

Beide Fälle bleiben zunächst mit `Blocked = Stamp` ungeklärt. Der Monat hat
keine freigabefähige Vorschau. Das Ende erzeugt weder ein Zeitblatt noch eine
Summe von 135 Minuten Arbeit. Der Abgleich benötigt einen unabhängigen
vollständigen Nachweis der vier Ereignis-IDs in fachlicher Reihenfolge.
Ein bereits genehmigter Vormonat bleibt unverändert. Eine erneut zugestellte
Bestätigung verweist auf denselben Beleg und dieselbe Schicht.

## Anzeige im persönlichen Webzugang

Unter **Eigene Zeiten** und **Eigene Monatszeiten** zeigt die Monatsansicht
bei `Blocked = Stamp` den Klärungsbedarf. Ohne abgeschlossene Abschnitte
erscheinen keine Nullsummen. Bereits erfasste Zeiten werden getrennt mit
dem Hinweis angezeigt, dass die offene Stempelung in diesen Summen fehlt.
Ein offener eigener Monatsantrag kann weiterhin zurückgenommen werden.
Die Einreichung bleibt bis zur Klärung gesperrt. Vorherige Entscheidungen
bleiben im Verlauf sichtbar. Die Darstellung nutzt den vorhandenen Status und enthält
keine Karten- oder Terminaldaten.

**Monatsstand prüfen.** Bei **Ungeklärte Stempelung** bestätigt das Laden
nur den Abruf. Wählen Sie nach der Klärung für denselben Monat erneut
**Monatsstand laden**. Prüfen Sie im obigen Beispiel für Januar 2027 die
2 Stunden Arbeit und 15 Minuten Pause. Unter **Abschnitte ansehen** können
Sie Beginn, Pause und Ende vergleichen. Bleibt der Hinweis stehen oder
schlägt das Laden fehl, ist die Klärung in dieser Ansicht nicht bestätigt.

## Vertrauensgrenze

- `PendingStampJournal.StationaryEnds` bindet serverseitig genau einen Prüfer
  und die Uhr an einen separaten Eingang. Dessen einzige Operation nimmt
  Mandant, Gesellschaft, Ereignis-ID und den Verweis auf einen serverseitigen
  Versuch entgegen. Sie gestattet weder die Wahl der Person oder Startzeit
  noch eine andere Stempelaktion, eine Klärung oder einen Rückzug.
- Der persönliche Schreibzugriff mit aktueller Konto-, Mitgliedschafts-,
  Personal- und Niederlassungsbindung bleibt Voraussetzung. Ein festes
  Terminal erhält daraus weder eine persönliche Sitzung noch API-Rechte.
  Die Produktivsoftware registriert keinen Prüfer und keinen neuen Endpunkt.
  Datenbankschema, Rollen, Grants und Zeilenisolierung bleiben unverändert.
- Nach den bestehenden Personal- und Personensperren muss der Prüfer eine
  frische, einmalig nutzbare Anfrage verbrauchen, Terminal und Karte unabhängig
  prüfen und den konkreten Fall sowie das Ereignis bestätigen. Die Sitzung
  des Terminals, die beiden Zuordnungen mit ihren Revisionen und der aktuelle
  Geltungsbereich müssen zusammenpassen. Eine unabhängige Registrierung
  wird vor dem ersten Zugriff auf die Fallhistorie geprüft. Bei Widerruf
  ergibt sich für freie und belegte Ereignis-IDs dieselbe Ablehnung.
  Auch eine Wiederholung benötigt einen frischen Versuch. Der Verweis auf
  einen Versuch genügt allein nie.
- Ein neuer Eingang bei einem zweiten offenen Fall, einer schon anderweitig
  belegten Ereignis-ID oder einem weiteren Ende scheitert. Der Server liest
  die UTC-Uhr erst unter der bestehenden Personensperre. Gleichstand oder
  Rücklauf gegenüber dem letzten Ereignis wird abgewiesen. Eine passende
  Wiederholung liest nur die ursprünglichen UTC-Ticks.
- Vor dem Commit werden Versuch, aktuelle Zuordnung und Sitzung erneut
  geprüft. Ein Widerruf rollt auch die Änderung am Monatsstand zurück.
  Eine echte Prüfstelle muss konkurrierende Änderungen bis zum Commit
  absichern. Zwei Einzelabfragen ohne diese Absicherung reichen nicht.
  Der Empfangsbeleg enthält nur Ereignis-ID, Zeitpunkt und den Hinweis,
  ob das Ereignis neu war. Standort und Roh-UID werden nicht erfasst.

## Nachweis und Grenzen

`StationaryEndBindingTests` prüft die Bindungen und die schmale Schnittstelle.
`ReferenceMigrationTests.TimeTrackingMigrationPreservesCompleteShifts`
führt über `PendingStampChecks` die PostgreSQL-Prüfungen aus. Der Aufruf
entspricht dem [Backend-Job](../../.github/workflows/ci.yml) mit dem
[isolierten PostgreSQL-Teststarter](../../tests/integration/CraftOS.PostgreSql.Tests/run-podman.sh).

- `PersonalOnlineMixedStampChecks` verbindet den bestehenden Online-Plan für
  Beginn, Pause und Fortsetzung mit dem stationären Eingang. Die historischen
  Geräte- und Sitzungsnachweise liefert hier eine synthetische Zuordnung.
  Der Test verwirft die erste Antwort nach dem Commit. Ein neuer Empfänger
  auf einer zweiten PostgreSQL-Verbindung liefert den ursprünglichen
  Zeitpunkt ohne Uhrabfrage. Ein Prozessabsturz wird dabei nicht ausgelöst.
- `StationaryEndChecks` prüft beide Zustellfolgen, identische Wiederholungen,
  konkurrierende Eingänge über zwei PostgreSQL-Verbindungen, einen durch
  `pg_locks` beobachteten Sperrfall, eine gesperrte Karte, abgelaufene
  Nachweise, geänderte Revisionen und einen Widerruf vor dem Commit.
  Die Testzeitpunkte enthalten zusätzlich sieben 100-ns-Ticks.
  `PendingStampChecks` zeigt bei einer offenen Monatseinreichung den
  Unterschied zwischen Rollback und bestätigtem Eingang. Nur nach dem
  erfolgreichen Commit ist die Einreichung veraltet.
- `SimulatedStampReader` gehört nur zum Testprojekt. Zwei flüchtige
  Schlüsselpaare signieren unabhängig voneinander eine zufällige
  Einmalanfrage. Fremde Schlüssel oder der Verweis eines anderen Prüfers
  werden abgewiesen. Diese Simulation legt weder ein Kartenformat noch
  einen Treiber oder ein Produktionsprotokoll fest.

## Vor dem Terminalbetrieb

Der nächste Geräteentscheid betrifft den Nachweis, den USB-Leser und Karte
tatsächlich liefern können. Eine reine Tastaturausgabe der UID reicht nicht.
Benötigt werden ein gesondert authentifiziertes, sperrbares Terminal und ein
unabhängiger frischer Kartennachweis. Die sichere Ausgabe, Sperrung und
Rotation der Nachweise sowie getrennte Verwaltungsrechte sind noch offen.

Für ein Telefon ohne zugestellten Beginn braucht der Server eine verlässliche
Zuordnung zum konkreten Fall. Im Test ist dieser Fall vorab bekannt.
Die Zuordnung darf weder vom Terminal frei gewählt noch aus dem zuletzt
gesehenen Beschäftigten geraten werden. Die Autorisierung ohne persönliche
Sitzung am Terminal muss vor der Aktivierung gesondert geklärt werden.

Offen bleiben die echte mobile Warteschlange, die Bestätigung ihrer
Vollständigkeit, der USB-Hardwaretest und die fachliche Abnahme. Standort
bleibt ausgeschaltet. Für einen späteren einmaligen Nachweis sind gesonderte
Freigabe, Zweck und Aufbewahrung erforderlich. Stempeln bleibt ohne
Standort möglich. P05-06 und P06-03 bleiben offen.
