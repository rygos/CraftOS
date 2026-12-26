# P05-06 und P06-03 · Kartenbesitz und Zuordnung zur Schicht

[Auftrag #297](https://github.com/rygos/CraftOS/issues/297) ·
[Bisheriger Eingang](P05-06-STATIONAERES-ENDE.md) ·
[Stempeljournal](P05-06-STEMPELJOURNAL.md)

## Stand der Software

Der allgemeine interne Eingang `PendingStampJournal.Admit` akzeptiert nur
mobile Ereignisse. Auch für eine Wiederholung am Terminal führt der Weg
über `IStationaryEndReceiver.Receive`. Der Host stellt dafür weiterhin
keinen Endpunkt und keinen Prüfer bereit. Die vorhandenen Sperren, Rollen,
Datenbankregeln und Rechte bleiben unverändert.

Der [Anmeldevertrag](../../src/Modules/Identity/Contracts/Access.cs) kennt
`Development`, `Session` und `ApiToken`. Eine Passkey-Anmeldung erzeugt eine
persönliche Sitzung. Keine dieser Anmeldungen erteilt ein Terminalrecht.

| Vorhandener Nachweis | Zweck und Grenze |
| --- | --- |
| [Gerätefreigabe](../api/OFFLINE-ACCESS-V1.md) | `CraftOS offline v1` bindet Profil, Sitzung, Anfrage und Revision. P-256, SHA-256 und DER sind für diesen Zweck festgelegt. Die Standardfrist von 72 Stunden ist keine Terminalberechtigung. |
| [Anwesenheitszustellung](../api/MOBILE-ATTENDANCE-V1.md) | `CraftOS mobile own-attendance delivery v1` bindet aktuelle Sitzung, Revision und Digest einer **abgeschlossenen** eigenen Aufzeichnung. Keine Einzelstempel oder Klärung. |
| [Persönlicher Online-Plan](P05-06-ONLINE-PERSONAL-STAMP-PLAN.md) | Der reine Plan verlangt aktuellen persönlichen Bezug, Geräterevision und ursprüngliche Sitzung. Er stellt keine Signatur aus und erteilt keine Berechtigung. |
| Stationäres Ende | Der interne Empfänger setzt die autorisierte persönliche Schreibtransaktion voraus. Nur die Teststelle liefert Terminal-, Karten- und Fallnachweise. |

### Reichweite der persönlichen Sitzung

Der [Schreibzugang für eigene Zeiten](../../src/Modules/TimeTracking/Infrastructure/OwnTimeRules.cs)
verlangt `timetracking.self.read` und `timetracking.self.write`.
Das Journal ermittelt zusätzlich über den
[Host](../../src/Host/Web/TimeCorrectionScope.cs) die
[aktuelle Niederlassung](../../src/Modules/HumanResources/Infrastructure/TimeTrackingEmployee.cs).
Im eigenen Profil ohne fremde Leserechte verlangt dieser bestehende Weg
außerdem `timetracking.self.correct` oder `timetracking.self.submit`.
Eine [signierte mobile Zustellung](../../src/Host/Web/OfflineAttendanceDirectory.cs)
kann dagegen bei bestehender Offline-Freigabe auch ohne diese beiden
Zusatzrechte zulässig sein. Ein gültiger Mobilbeleg belegt daher keine
Berechtigung zum Stempeln über das Journal.

Für einen Pilot ist vorab zu entscheiden, ob nur bereits berechtigte
Profile teilnehmen. Soll ein reines Erfassungsprofil einbezogen werden,
muss der Zugriff auf die eigene aktuelle Niederlassung dafür gesondert
geprüft und genehmigt werden. Keine Vergabe von Korrektur-, Einreichungs-
oder fremden Leserechten für einen Terminalzugriff.

### Sperrfolge vor einer Host-Anbindung

Die [mobile Zustellung](../../src/Modules/Identity/Infrastructure/OfflineAttendanceAccess.cs)
hält über [WithSession](../../src/Modules/Identity/Infrastructure/AccountScope.cs)
die Kontozeile, bevor der
[Empfänger](../../src/Modules/TimeTracking/Infrastructure/OwnAttendanceReceipts.cs)
die Person sperrt. Das Journal führt `CheckSession` innerhalb der
Personensperre aus. Eine einfache Anbindung an
[ActiveSession.Check](../../src/Modules/Identity/Infrastructure/ActiveSession.cs)
würde dann erst die Kontozeile sperren. Bei gleichzeitigem Eingang kann
jeder Weg auf den anderen warten. Dies trat im isolierten Test mit
getrennten Verbindungen und signierter HTTP-Zustellung ein. Das Journal
war nur über die lokale Testanbindung erreichbar.

Vor einer Aktivierung brauchen beide Wege dieselbe Sperrfolge und einen
an die laufende Transaktion gebundenen aktuellen Sitzungsnachweis. Die
Kontrolle nach dem Warten sowie vor Commit bleibt erforderlich. Ein
Timeout ist kein Beleg. Die mobile Warteschlange muss die Operation mit
allen ursprünglichen Zeitpunkten weiter vorhalten. Ein erneuter Versuch
nach Klärung des ersten Versuchs benötigt dieselbe Operations-ID und eine
neue Autorisierungsprüfung. Ein bestätigter Mobilkonflikt rechtfertigt
weder eine zweite Buchung noch den automatischen Rückzug des Journalfalls.

## Welche Ausstattung ist vorhanden?

Vor einem Pilot genügen die Modellbezeichnungen von Leser und Karte,
der unterstützte Kartenmodus und die Information, wer die Karten ausgibt.
Es werden keine Kartenkennung, Schlüssel, PIN oder Personendaten benötigt.

- Der USB-Leser muss die nötigen Kartenbefehle bidirektional übertragen.
  Ein Beispiel ist CCID mit PC/SC für kontaktlose ISO-14443-4-Karten.
  [Die Leserbeschreibung von ACS](https://www.acs.com.hk/en/products/575/acr1552u-/)
  unterscheidet diesen Modus von der Tastaturemulation. Eine ausgegebene
  UID, ein statischer Text oder ein Zähler allein genügen nicht.
- **Bevorzugt wird eine Kartensignatur.** Eine registrierte Karte signiert
  selbst eine neue einmalige Serveranfrage mit einem geschützten Schlüssel.
  Die Prüfstelle kontrolliert die vertrauenswürdige Ausgabe, den aktuellen
  Sperrstand und die Antwort. [NIST FIPS 201-3, Abschnitt 6.2.3.2](https://pages.nist.gov/FIPS201/authentication/)
  beschreibt dieses Prinzip und seine Grenze. Eine entliehene Karte
  belegt allein nicht die Identität der vorhaltenden Person.
- **Bei vorhandener Infrastruktur** kommt eine gegenseitige Authentisierung
  mit kartenspezifischem Schlüssel infrage. [NXP beschreibt eine solche Kartenklasse](https://www.nxp.com/products/MF3DHx3).
  Die vorhandene geschützte Prüfstelle muss die frische Sitzung nachweisbar
  an genau diesen Vorgang binden. Ein lokales Lesersignal „OK“ genügt nicht.
  Kein gemeinsamer Schlüssel im Browser oder Terminalprogramm.

Die Quellen beschreiben Fähigkeiten. Die Kompatibilität der konkreten
Kombination aus Karte, Leser, Betriebssystem und Ausgabestelle ist offen.

## Bedingungen für eine spätere Aktivierung

1. Eigene sperrbare Terminalanmeldung nur für den vorgesehenen Vorgang.
   Ausgabe, Sperre, Ersatz und Rotation von Terminal und Karte getrennt
   berechtigen und revisionsfest nachweisen. Keine allgemeinen API-Rechte.
2. Je Versuch eine frische, kurz gültige, serverseitig einmalig verbrauchte
   Anfrage. Der Server bindet Zweck, Terminal und Sitzung, Kartenzuordnung,
   beide Revisionen, Geltungsbereich, Fall und Ereignis unveränderlich
   an den Versuch. Terminal und Karte müssen unabhängig nachgewiesen sein.
   Auch nach Antwortverlust braucht dieselbe Ereignis-ID einen neuen Versuch.
3. Unter den bestehenden Personal- und Personensperren die aktive Zuordnung
   vor dem Lesen der Historie und vor Commit prüfen. Die echte Prüfstelle
   muss Änderungen bis zum Commit serialisieren. Zwei getrennte Abfragen
   allein gewährleisten das nicht. Keine Roh-UID, Schlüssel oder Antworten
   im Protokoll. Standort bleibt aus.

## Offline-Telefon und Rückzug

**Empfehlung für den Pilot**

Der Server nimmt ein Ende nur mit genau einer unabhängig bestätigten
Fallbindung und aktuellem persönlichem Bezug an. Das Terminal bekommt die
persönliche Sitzung nicht.
Ein vorab gebundener Fall kann existieren, bevor ein Beginn zugestellt ist.
Ein einziger offener Fall, die letzte Schicht oder die Kartenkennung allein
reichen nicht. Ist das Telefon offline und fehlt der Nachweis, zeigt das
Terminal künftig eindeutig „Ende nicht erfasst“. Die mobile Warteschlange
bleibt erhalten. Ein Ende muss dann auf dem eigenen Gerät erfasst oder
über eine berechtigte Klärung nachgetragen werden. Ein personenbezogener
Zwischenspeicher für unzugeordnete Enden würde eine gesonderte Entscheidung
über Rechte, Aufbewahrung und Auflösung erfordern.

`StationaryCaseLinkChecks` prüft beide Eingangslagen mit einer **synthetischen**
Bindung und aktuell bestätigtem Mobilprofil. Fehlende, doppelte, fremde
oder entzogene Bindungen und Sitzungs- oder Revisionswechsel sperren den
Versuch. Auch wenn sich Profil und Zuordnung gemeinsam zwischen Eingang
und Commit ändern, muss die Prüfung gegen die ursprüngliche Bindung
scheitern. Dieser Test ersetzt keine echte serverseitige Bestätigung.
Erst ein unabhängig bestätigter vollständiger Verlauf kann nach explizitem
Abgleich ein Zeitblatt erzeugen. Auch eine spätere Zustellung der ganzen
mobilen Schicht darf keine zweite Buchung verursachen.

`WithdrawnStationaryEndChecks` belegt das aktuelle Verhalten nach Fallrückzug.
Ein erneut berechtigter Versuch mit identischer Ereignis-ID liefert nur
den historischen Eingangsbeleg mit dem ursprünglichen Zeitpunkt und
`Created = false`. Fall, Terminal, Kartenzuordnung und beide Revisionen
müssen weiterhin exakt zum gespeicherten Ereignis passen. Auch eine
inzwischen gültige neue Terminal- oder Kartenrevision führt bei dieser
Ereignis-ID zu `Conflict`.
Der Fall bleibt zurückgezogen. Neue Ereignisse und
Abgleich scheitern. Dieser Beleg bestätigt weder eine wirksame Schicht
noch eine erfolgreiche mobile Zustellung. Er darf keine Warteschlange
leeren. Vor einem Terminalbetrieb muss die Anzeige diesen Unterschied
wahren. Ohne aktuelle Berechtigung gibt es auch keinen historischen Beleg.

## Getrennte Abnahme

Für einen physischen Pilot mit freigegebenen Testkarten sind Ausgabenachweis,
Karten- und Terminalsperre während eines Versuchs, fremde und abgelaufene
Nachweise, Antwortverlust, Doppelkontakt, Abziehen des Lesers, Neustart
und die getrennte Wiederholung nach Rückzug zu prüfen. Dazu kommen beide
Offline-Reihenfolgen mit 120 Minuten Arbeit und 15 Minuten Pause, eine
fehlende Fallbindung, geschützte Monatsfreigaben und die echte App-Warteschlange.
Keine Beschaffung, Aktivierung oder Schlüsselausgabe durch diesen Stand.
Der Drei-Tage-Test, die reguläre CI und die fachliche Abnahme bleiben offen.
