# P05-06 – persönlicher Online-Stempelvorgang (interner Plan)

Bezug: #297. Kein aktivierter Endpunkt, keine Signaturprüfung, kein neuer
Berechtigungsschlüssel, keine Speicherung, kein Terminal und keine
Anwesenheitsbuchung. Der [gemischte PostgreSQL-Test](P05-06-STATIONAERES-ENDE.md)
verbindet den Plan über synthetische Ausgabenachweise mit dem Journal.

* Der eng typisierte künftige Aufruf enthält Vorgangs-/Ereignis-ID, `start`,
  `pause` oder `resume`, Geräte-ID und aktuelle Geräte-Revision. Keine Clientzeit,
  Position, Kartenreferenz, Personenkennung oder Empfangsbestätigung.
* Die interne Projektion verlangt bereits autoritativ festgestellte Person,
  Gesellschaft, Niederlassung, Konto, Mitgliedschaft, aktuelle persönliche
  Sitzung und registrierte native Geräte-Revision. Kein aus dem JSON abgeleitetes
  Vertrauen und kein Sitzung-ohne-Gerät-Fallback.
* Unter einem künftigen exklusiven Personen-Lock muss der Adapter das konkrete
  Ereignis personenweit, den Vorgang samt unveränderter Historie und weitere
  ungelöste Vorgänge lesen. Ein Beginn ist nur ohne weiteren offenen Vorgang
  erlaubt; Pause/Fortsetzen folgen dem bestehenden chronologischen Kern. Keine
  zweite Geräte-ID im selben Verlauf; gültige neue Session/Revision desselben
  Geräts dürfen neue Ereignisse liefern, nie alte Ereignisse umdeuten.
  Der vollständige geordnete Online-Verlauf wird auch bei Wiederholung geprüft:
  eindeutige IDs, keine sinkende Revision, gleiche Revision bindet dieselbe
  ursprüngliche Sitzung, höhere Revision eine neue, zuvor nicht verwendete
  Sitzung. Nach höherer Revision ist die alte Quelle nicht mehr aktuell.
* Nur für ein neues zulässiges Ereignis wird unter Lock die exakte serverseitige
  UTC-Zeit gelesen; Gleichstand/Rücklauf verweigern statt künstlich erhöhen.
  Identische Wiederholung liefert die ursprüngliche UTC-Zeit ohne neue Uhrabfrage.
  Abweichende Aktion, Vorgang, Sitzung oder Revision wird verweigert; alte
  Berechtigung wird nicht automatisch wiederhergestellt.
* Erworbene Zeitintervalle, Monatswerte und Manifest bleiben unverändert.

## Offene Laufzeitnachweise

Der spätere Adapter benötigt die bestehende Autoritäts-/Lock-Reihenfolge
(Personal, aktuelle Identity-Sitzung und registrierter Gerätebeweis, dann
Person), einen eigenen fest typisierten Signierzweck und abschließende
Revalidierung. Es gibt noch keine Signatur- oder Sitzungsprüfung in diesem
reinen Plan. Historische Session des exakten Geräte-Revisionsstands muss aus
unveränderbarer Quelle nachgewiesen werden; bei fehlendem Beweis verweigern.
Das geplante UTC-Timestamping und die eindeutige offene Case-/Event-Lesung
müssen atomar mit der bestehenden Journalaufnahme durchgeführt werden,
nicht als detached Vorabprüfung. Der bestehende Journal-Limitwert 1024 bleibt
erhalten. Auch Abbruch sowie eigener Status, echte PostgreSQL-Parallelität,
widerrufene Sitzung im Lock-Wartefenster, Monats-Invalidierung, Dump/Restore und
unveränderte bestehende Manifest-/NFC-Regressionen sind vor Aktivierung
nachzuweisen. Das feste USB-NFC-Terminal, Kartenregistrierung/-widerruf,
optionale Standortfreigabe und Hardwareabnahme bleiben eigene Schritte.

Unit-Testquelle: `PersonalOnlineStampPlanTests` (Server-Tick, Replay ohne
Uhrabfrage, Scope-/Geräte-/Sitzungswechsel, Zustand und fremde JSON-Felder).
Die integrierte Testfolge steht in `PersonalOnlineMixedStampChecks`.
