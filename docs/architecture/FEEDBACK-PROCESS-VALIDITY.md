# Feedback-Link: prozessgebundene Gültigkeitsgrundlage (#431)

**Status:** nicht registrierter Kern, keine aktive Linkfunktion, kein API-/DI-/Datenbank-
oder Berechtigungswechsel. Die Entscheidung ist eine maximale Gültigkeit von 168
Stunden, wobei Neustart, Update oder Wiederherstellung ältere Links ungültig machen.
Die bisherige theoretische, allgemeinere Einladungs-Klassifikation bleibt unverändert;
dieser Kern ist enger und verwendet die konkrete Freigabe-ID statt einer erfundenen
Auftragsrevision.

`FeedbackProcessValidityV1` ist ein ausschließlich lokales, in einer einzelnen
Instanz gehaltenes Register. Es erzeugt keine Token, IDs oder Zeitbelege und speichert
keinen Rohbearer, keine Sterne, keinen Text, keine öffentliche Identität und keinen
neuen Schlüssel. Es speichert die exakt zugeordnete 32-Byte-Digest-Kopie und die
unveränderliche private Freigabe-/Einladungsbindung (Mandant, Gesellschaft, Kunde,
Auftrag, Freigabe, Einladung, Aussteller und Mitgliedschaft, genaue UTC-Zeiten).
Weder der Registereintrag noch seine Digest-Werte werden als DTO bereitgestellt.

- Vor dem dauerhaften Neuanlegen muss der Adapter die exakte Bindung samt
  Digest und einem Platz im Register reservieren. Die Reservierung allein
  berechtigt zu keiner Nutzung. Erst nach positiv bestätigtem Commit exakt
  dieser neuen Einladung und vor einmaliger Linkausgabe darf der Adapter den
  identitätsgebundenen, nicht serialisierten lokalen Reservierungsbeleg genau
  einmal bestätigen. Bei Ablehnung, unbekanntem Ergebnis oder Abbruch muss der
  Adapter die genaue Reservierung negativ bestätigen und dauerhaft verbrennen.
  Selbst wenn dieser Abbruch nicht gemeldet wird, bleibt die Reservierung
  unbenutzbar; sie kann keinen wiederholten Datenbankversuch legitimieren.
  Keine Wiederverwendung des Digests oder Belegs. Historische Daten aus
  einer Sicherung dürfen das Register niemals initialisieren. Eine neue
  Instanz startet leer; alte Belege gelten nicht in der neuen Instanz.
- UTC und monotone seit Registrierung verstrichene Zeit müssen beide innerhalb
  der exakten halboffenen ursprünglichen Gültigkeit liegen. Verzögerte Registrierung
  erhält ausschließlich die verbleibende Zeit ab Reservierung. Ein exakt
  erreichter Ablauf schließt den betreffenden Eintrag dauerhaft. Eine im
  Prozess beobachtete rückläufige oder nicht verfügbare Uhr, oder eine
  Änderung/Fehlfunktion der Monoton-Uhrfrequenz, sperrt den gesamten
  Prozessstatus bis zum Neustart; auch eine andere Registrierung darf
  diese Unsicherheit nicht für ältere Links vergessen.
- Ein ausdrücklich versuchter Erstabschluss wird im Register unwiderruflich
  verbraucht, bevor eine spätere dauerhafte Änderung ausgeführt wird. Ein
  ungewisses Ergebnis bietet keinen zweiten Schreibversuch. Nur eine exakt
  passende, aktuell überprüfte und schon vorhandene unveränderliche Quittung
  kann eine neutrale Wiederholung erlauben. Keine neue Ausgabe oder Bewertung.
  Widerruf bzw. Rücknahme der Freigabe schließt auch einen verbrauchten
  Eintrag unwiderruflich. Rücknahme der Freigabe sperrt zudem dauerhaft
  den exakten Mandanten/Freigabe-Schlüssel (auch wenn keine Einladung
  registriert ist); keine spätere Ausstellung für diese Freigabegeneration.
  Keine automatische Reservierung durch Lesen/Öffnen.
- Kapazität maximal 4096 Einträge je Instanz, einschließlich reservierter,
  verbrauchter oder ungültiger Einträge, plus ein ebenso begrenztes Register
  widerrufener Freigabeschlüssel. Keine Räumung, keine Wiederaufnahme
  derselben ID oder desselben Digests, keine zweite gleichzeitig reservierte
  oder gültige Einladung derselben Freigabe; Kapazitätsende verweigert
  Neuausstellung. Ist eine weitere Freigaberücknahme wegen begrenzter
  Kapazität nicht festzuhalten, sperrt der Kern den gesamten Prozessstatus,
  statt einen alten Freigabeschlüssel zu vergessen. Nach Ablauf oder
  einladungsspezifischem Widerruf erfordert eine bewusst neu ausgestellte,
  eindeutig andere Einladung später erneut vollständige Freigabe- und
  Historienprüfung (keine zweite kanonische Kundenbewertung); niemals nach
  Rücknahme derselben Freigabegeneration. Eine solche dauerhafte
  Wieder-Ausstellung ist noch nicht umgesetzt.

Der Kern synchronisiert ausschließlich die lokalen Entscheidungen. Er
ist **kein** Nachweis für eine Datenbanktransaktion, Rollenprüfung oder
Mandantenberechtigung. Der spätere Adapter muss bei jeder Aktion unabhängig
von diesen Werten die aktuelle tatsächliche Freigabe, Einladung, Rechte,
Quittung und kanonische Bewertung prüfen. Die bestehende Freigabe- und
Einladungssperrreihenfolge muss über die komplette DB-/Registeroperation
hinweg eingehalten werden. Die expliziten Boolean-Parameter sind ausschließlich
Beobachtungen dieses noch nicht implementierten vertrauenswürdigen Adapters,
niemals aus einem Request abzuleitende Erlaubnisse. Eine lokale Entscheidung
erteilt keine Datenbankzugriffsrechte. Kein Zugriff aus einer anonymen Route
bis zur getrennten Prüfung der tatsächlichen Implementierung.

Das erste Testprofil benötigt genau eine aktive autorisierte Serverinstanz.
Ein Neustart, Update oder Restore darf keine alte Instanz wiederverwenden.
Vor Wiederherstellen müssen alte Schreiber gestoppt sein. Kein in-place
laufender Datenbank-Klon/Restore, Mehrinstanzbetrieb oder Failover-Vertrag.

Synthetische Unit-Tests mit kontrollierter UTC-/Monoton-Uhr decken lokale
Konkurrenz um den letzten Platz bereits vor dauerhafter Ausstellung,
unbekannte Ausstellungs- und Verbrauchsergebnisse, einmalige Bestätigung,
Ablauf, prozessweiten Rücklauf/Uhrenunsicherheit, Kapazität der Einträge und
Freigabesperren, exakte Bindung, neue Instanz, dauerhafte lokale Invalidierung,
bewusste Wiederholung und Skip ab. Sie ersetzen nicht die noch erforderlichen tatsächlichen atomaren DB-,
HTTP-/TLS-, Browser-, Neustart-, Update- und Restore-Tests. Diese müssen
u.a. ein älteres vor Widerruf/Verbrauch aufgenommenes Backup prüfen,
während tatsächlich erhaltene historische Bewertungen unverändert bleiben.
Keine echten Daten, Versandwege oder Provider. Reguläre CI und die
Sicherheitsfreigabe bleiben getrennt erforderlich.
