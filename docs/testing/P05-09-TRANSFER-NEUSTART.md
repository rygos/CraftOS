# P05-09 – kontrollierter Neustart eines veralteten Übergabeantrags

Fachregel freigegeben in #348: Eine gezielt zum Neustart berechtigte Person
der ursprünglichen **oder** der neuen Niederlassung derselben Gesellschaft
darf einen wirklich veralteten, ungenutzten Antrag neu beginnen. Keine
gewöhnliche Owner-Ausnahme, kein Selbstentscheid der betroffenen Person und
keine automatische neue Empfängerlieferung.

Die interne, reine Übergangsfunktion `PeriodTransferRestart` behandelt nur
das unveränderte exakte Paar aus ursprünglichem freigegebenem Monatsstand,
unmittelbarem freigegebenem Nachfolger, Empfänger, Niederlassungen und
Empfänger-Vorgängerstand. Ein geänderter Nachfolger, Version, Ziel,
Empfänger oder eine dritte Niederlassung wird nicht stillschweigend neu
verwendet. Eine neue Antragsregel ist ein eigener Folgeschritt.

## Voraussetzungen und Ergebnis

- Tatsächlicher aktueller persönlicher Aufrufer, exakter Antrag/Neustart-IDs,
  aktuelle Arbeitsplatz- und Berechtigungsbasis, eigener gezielter
  Neustartzugriff für eine der beiden Seiten. Der alte Antragsteller ist
  davon ausgeschlossen. Eine alte Freigabe ist keine aktuelle Berechtigung.
- Das bestehende unveränderliche Journal muss gültig sein. Der Server
  belegt für jede bisherige Stimme exakt deren aktuelle Sitzungs-/Personen-
  und Berechtigungsbasis. Für jede bisherige Stimme sind Sitzung und gezielte Berechtigung als
  nachgewiesen aktuell, nachgewiesen veraltet oder unbestimmt zu bewerten.
  Fehlende, nicht verifizierbare, widersprüchliche oder ausgefallene Nachweise
  sind unbestimmt und verhindern stets den Neustart, auch bei nachgewiesen
  geändertem Arbeitsplatzstempel. Ein niedrigerer aktueller Berechtigungsstand
  als der gespeicherte Stand ist widersprüchlich, nicht veraltet. Fehlt bei
  nachgewiesen beendeter Sitzung der aktuelle Signer, muss der Adapter das
  exakte frühere Mitglied, die Niederlassung und den Berechtigungsstand
  unabhängig nachweisen; aus dem fehlenden Signer folgt kein Nachweis.
  Ein clientseitiges `stale` gilt nicht als Nachweis. Tatsächlich abgelaufene/abgemeldete oder
  rotierte Sitzung, entfallenes gezieltes Recht, geänderter Arbeitsplatz-
  oder Berechtigungsstand der bisherigen Stimme bzw. geänderter aktueller
  Arbeitsplatzstempel der betroffenen Person beim selben Paar können den
  Antrag veralten lassen. Ein bloß alter Antrag oder eine fehlende zweite
  Stimme sind alleine keine Stale-Begründung.
- Beide Monatsstände bleiben wirksam freigegeben und unempfangen; die
  jeweiligen versiegelten Projektionen, aktuelle Person und alle
  bestehenden Empfängerprüfungen müssen stimmen. Keine aktive
  Übermittlungsreservierung, keine konkurrierende Autorisierung, keine
  bereits vorhandene Empfängerquittung (auch nach Antwortverlust) und keine
  explizite Ablehnung. Ein bereits empfangener Stand benötigt Abgleich
  derselben Quittung über den bisherigen Empfängerweg, **keinen Neustart**.
- Der Neustart erzeugt genau einen unveränderlichen Neustartnachweis mit
  ursprünglichem und neuem Antrag, exakten alten und neuen Reservierungs-IDs,
  Seite, aktuellem berechtigtem Signer, Serverzeit und den tatsächlich
  veralteten Stimm-IDs bzw. geändertem Arbeitsplatzstempel als Grund. Alte
  Stimmen werden nicht umgeschrieben oder übernommen.
- Der Adapter muss in einem atomaren Compare-and-Set **nur diese exakt
  ausgewiesene ungenutzte bisherige Reservierung** freigeben, die neue
  reservieren und ein leeres neues Stimmenjournal anlegen. Eine
  konkurrierende andere Reservierung oder ID darf nicht ersetzt werden.
  Zwei neue getrennte Stimmen sind danach zwingend. Verlust der Antwort
  erlaubt nur den Abgleich desselben Neustartnachweises mit derselben
  noch aktuellen Reservierung; eine wiederholte Ausführung erzeugt keine
  zweite Übertragung, keinen zweiten Neustart und setzt neue Stimmen
  nicht zurück.

## Prüfumfang und Grenzen

`PeriodTransferRestartTests` prüft beide unabhängig behandelten Empfänger,
beide Seiten, persönliche Sitzung, gezielte Berechtigung, Stale-Nachweis,
IDs, unveränderliches Paar, vorhandene Quittung/Ablehnung und erneute
zwei Stimmen. Die Konkurrenzprüfung verwendet ein explizites
Compare-and-Set-**Modell** in einem lokalen Testlock; sie ist kein Beleg
für einen funktionierenden Datenbank-, API- oder Sitzungsadapter.

Die bereits genehmigte fachliche Regel ist damit als interne reine
Entscheidungsfunktion modelliert. Runtime-Rechte, unveränderliches
Datenbankjournal, tatsächliche Lock-/CAS-Transaktion, unabhängige
Empfängerquittungs- und Sitzungsvalidierung, Benutzeroberfläche, echte
HTTP/PostgreSQL-Konkurrenz und Restore bleiben getrennte Implementierungs-
und Abnahmeschritte. Keine P05-09-Fertigmeldung, kein tatsächlicher
Niederlassungswechsel, keine Rohdatenfreigabe.
