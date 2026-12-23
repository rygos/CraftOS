# P06-06: Fachlicher Kern manueller Material- und Geldkonflikte

[Issue #341](https://github.com/rygos/CraftOS/issues/341) · M13 L721–724/729

Die bestehende verschlüsselte lokale Warteschlange besitzt terminale,
unveränderliche Konfliktantworten. Dieser isolierte FieldService-Kern
modelliert ausschließlich die manuelle Entscheidung zu einem bereits
vertrauenswürdig festgestellten Konflikt am eigenen, ausdrücklich zugeordneten
Auftrag. Er enthält **keinen** Produktiv-Endpunkt, Datenspeicher, keine UI und
keine automatische Synchronisierung oder Material-/Geldbuchung.

## Ein exakter Prüfstand

Der ursprüngliche Befehl und die terminale Konfliktquittung bleiben auch
nach einer Entscheidung unverändert. Kind (Material oder Geld), Ziel-ID,
Original-Operation-ID, erwartete Revision und SHA-256-Fingerprint des
kanonischen Fachpayloads sind gebunden; die Quittung enthält ihre eigene ID,
die genaue historische Serverrevision und deren Fingerprint. Ein späterer
Serverstand kann als neuer Vergleich angezeigt werden, aber derselbe
Revisionswert darf nie anderen Inhalt repräsentieren. Der Kern führt keine
fachliche Payload-Interpretation oder Betragsberechnung aus; er liefert
gebundene Identitäten/Fingerprints, keine Inhalte für eine Benutzeransicht.
Der künftige Fachdienst muss die verglichenen kanonischen Bytes separat aus
autorisierten Quellen laden und ihren Fingerprint verifizieren.

Ein Zugriff setzt vertrauenswürdig aktuell bestätigte persönliche
Online-Sitzung, Geräteberechtigung, Zuordnung und gezielte Vergleichsrechte
voraus. Entscheiden und neue Absicht vorbereiten sind getrennte zusätzliche
Berechtigungsprüfungen, keine neuen produktiven Rechte. Der eigene Kontext
bindet Mandant, Gesellschaft **und** Niederlassung, Konto, Mitgliedschaft,
Person, Gerät, Auftrags-/Projekt-/Task-/Baustellenbezug, Termin,
Zuordnungs-/Ressourcenrevisionen und den bestehenden opaken HR-
Arbeitsplatzstempel (auch bei Transfer zurück). Der aktuelle Kontext muss
exakt übereinstimmen. Die vertrauenswürdige per-attempt Zugangsentscheidung
ist zusätzlich an **diese** vollständige Original-Konfliktquittung
gebunden: Art (Material/Geld), Ziel-ID, Original-Operations-ID,
Quittungs-ID und ihre unveränderlichen Fingerprints. Ein Zugang für eine
andere Ressource der selben Zuordnung gilt nicht, auch nicht bei Replay.
Andere Entscheider, gemeinsam bearbeitete Konflikte
und geänderte historisch zugeordnete Arbeitsplätze sind nicht enthalten.

## Manuelle Entscheidungen

- **Verwerfen:** Nur die Entscheidung quittieren, nicht die ursprüngliche
  Operation löschen, erneut öffnen oder deren terminalen Zustand ändern.
- **Unverändert erneut vorbereiten:** Neuer Operationsschlüssel, gleicher
  Payload-Fingerprint, ausdrücklich verglichene aktuelle Serverrevision.
- **Geändert erneut vorbereiten:** Neuer Operationsschlüssel, anderer
  Fingerprint, ausdrücklich verglichene aktuelle Serverrevision. Keine
  automatische fachliche Gültigkeitsannahme für den neuen Inhalt.

Bei einer zwischenzeitlichen Änderung ist erneut zu vergleichen und zu
entscheiden. Eine exakte Wiederholung einer bereits gespeicherten
Entscheidungs-ID liefert nach erneuter aktueller Rechteprüfung nur die
historische Entscheidung, auch wenn der Serverstand inzwischen fortgeschritten
ist; keine weitere neu vorbereitete Absicht. Rücksprung oder anderer Inhalt
bei gleicher Revision wird abgewiesen. Dieselbe Konfliktquittung/Original-ID
kann nur einmal entschieden werden. Anders belegte Entscheidungs- oder
Operations-IDs werden nicht wiederverwendet. Neue Entscheidungs- oder
Operations-IDs dürfen auch nicht mit einer bereits bekannten historischen
Quittungs-ID kollidieren, selbst wenn deren Konflikt noch nicht entschieden
ist. Die vertrauenswürdige Ledger-Ansicht umfasst passende Reservierungen
für Operationen und Quittungen einschließlich der Original-ID; bereits
gespeicherte Entscheidungen werden ebenfalls auf solche ID-Kollisionen
geprüft.

Die Identitätsmenge im Journal gilt für das bestehende lokale Profil
(Mandant/Gesellschaft/Konto/Gerät) über alle Aufträge und historischen
Arbeitsplätze hinweg, nicht je aktuelle Niederlassung oder Auftragsrevision.
Fremde Profilzeilen sind kein gültiger Entscheidungsinput.

## Nachweisgrenze

Interne reine Fachlogik mit vertrauenswürdig gelieferten, vollständigen
Input-Snapshots. Kein dauerhafter Zugriff, keine heutige serverseitige
Rollenprüfung, API-/RLS-/Migrationsänderung, Quittung an die mobile Queue,
Bestandsbewegung, Zahlung oder sonstige automatische fachliche Aktion.
Kein Nachweis produktiver oder zeitgleich konkurrierender Transaktionen.
Ein künftiger Integrationsdienst muss aktive Sitzung, Arbeitsplatz, Gerät,
Auftragszuordnung, Ressource und Rechte unter eigenen aktuellen
Domänen-/Scope-Sperren prüfen; eindeutige ID-Reservierung, unveränderliche
Quittung und optionale neue Absicht in genau einer Transaktion sichern.
Der zurückgegebene neue Kandidat ist **keine** Buchung, kein bestätigter
Serverabgleich und kein Ausführungsbefehl. Zwei Aufrufe mit demselben noch
leeren Ledger-Snapshot dürfen nicht getrennt gespeichert werden.

Die Akzeptanztests verwenden rein synthetische GUIDs und SHA-256-Fingerprints.
Gezielte Regression: Verwerfen/erneut vorbereiten (Material/Geld), aktueller
Serverstand und Rücksprung, unveränderlicher Originalbeleg, aktueller Scope
einschließlich HR-Stempel, ungültige terminale Quittungen/doppelte IDs,
separate Profilidentitäten und exakte Wiederholung ohne neuen Kandidaten.
P06-06 bleibt offen bis zur autorisierten Ende-zu-Ende-Entscheidung mit
echter Persistenz, UI, Synchronisation und Wiederholungsnachweis.

## Lokaler technischer Nachweis

Exakter Ausgangsstand `02e1237e5c16081e4762906a52f734c424df355a`
(alle 2.070 vorhandenen Dateiblobs/Modi überprüft). .NET SDK 10.0.405:
FieldService-Restore mit `--locked-mode`, Release-Build ohne Warnungen
oder Fehler. Derselbe neue Testquelltext gegen das echte FieldService-Projekt
im fokussierten xUnit-v3.4.0.4-Runner: **10/10** bestanden, 0 Fehler,
0 übersprungen; 17 Paketversionen und Inhaltshashes entsprechen dem
Host-Test-Lockfile. Beide Release-Builds ohne Warnungen/Fehler.
Projektbaseline, Tracked-Secret-Scan und Diff-Whitespace erfolgreich.
Der zusätzliche vollständige Projekt-Python-Testlauf (153 Tests) hatte
12 Workflow-Untertestfehler und einen Fehler wegen des nicht vorhandenen
Ruby/Psych im lokalen Container; keine CI-Freigabe behauptet. Diese
Workflow-Checks und die gesamten vier regulären CI-Jobs müssen in der
vorgesehenen CI-Umgebung erfolgreich sein. Keine Tests entfernt.
