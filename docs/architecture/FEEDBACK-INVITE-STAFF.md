# Feedbacklink: vorbereitete Mitarbeiterberechtigung

Status: **keine aktive Linkfunktion**. Die separate Berechtigung `portal.feedback.invite` ist in
der bestehenden Rechteverwaltung gezielt zuweisbar. Die Vorbereitung führt keine
automatische Zuweisung und keinen neuen Endpunkt, Datenbankzugriff, Versand oder
Einladungs-/Widerrufsweg ein.

- Die zuständige Mandantenverwaltung kann im bestehenden Bereich **Rollen und Rechte**
  ein aktuelles Mitglied auswählen und das einzelne Recht **Persönlich erlauben**.
  Eine ausdrücklich zugewiesene Rolle kann es ebenfalls enthalten; eine
  persönliche Sperre hat weiterhin Vorrang. Die Berechtigung allein ersetzt
  weder Kunden-/Auftragsleserechte noch Freigaberecht oder Gesellschaftszugriff.
- Die geschützte Mandantenersteller-Mitgliedschaft ist im bestehenden
  Zuweisungsverzeichnis ausgeschlossen. Sie ist auch im neuen vorbereiteten
  Prüfbaustein ausdrücklich ausgeschlossen, selbst wenn eine abweichende
  Datenbankzuordnung vorhanden wäre. Kein Inhaber-/Ersteller-Bypass.
- Die Host-interne, nicht registrierte `FeedbackInviteEligibility` prüft nur
  den bereits verifizierten aktuellen Mandantenakteur (keine API-Token),
  dessen exakte Mitgliedschaft und bestehende Gesellschafts-/Kunden-/Auftrags-/
  Freigaberechte. Sie prüft das neue Recht über die vorhandene wirksame
  Rechteberechnung und liest ausschließlich den exakten Auftrag über den
  vorhandenen Auftragsweg. Sie liefert nur eine Vorbedingung, keine
  Einladungsberechtigung für einen bestimmten Freigabedatensatz. Es darf keine
  Antwort wiederverwendet werden.
- Ein Mitgliedskonto ist kein Nachweis eines aktiven Personalstammdatensatzes.
  Eine etwaige Pflicht zur aktiven Mitarbeiterverknüpfung oder separate
  Zuweisung an den Mandantenersteller erfordert eine weitere ausdrücklich
  abgestimmte Lösung, ohne zusätzliche allgemeine Personaldatenrechte.

Vor Aktivierung muss die exakte freigegebene Auftragsgeneration mit aktuellen
Rechten innerhalb derselben gehaltenen Mandantensperre geprüft und mit
Ausstellung/Widerruf atomar serialisiert werden. Die bestehende Freigabe und
der Kunden-/Auftragsdatensatz bleiben dabei unverändert. Separate Rechte,
Ablauf, sichere einmalige Antwort und Wiederherstellung sind eigene Prüftore.
Der vorbereitete Baustein ist nicht mit der Host-Dienstregistrierung oder einem
Endpunkt verbunden. Die synthetische Integrationsprüfung verwendet ausschließlich
die vorhandene Rechte- und Selbstauskunfts-API; sie weist keine aktive
Linkfunktion oder tatsächliche Host-Prüfbausteinausführung nach.
