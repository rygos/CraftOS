# P05-09 – interner zweckgebundener Sitzungsnachweis

Teilbaustein zu #348, keine tatsächliche Übergabefreigabe. Die genehmigte
genaue serverinterne Sitzungsprüfung darf ausschließlich die bereits
zum konkreten bilateralen Antrag gehörende persönliche Sitzung der jeweils
anderen gezielt berechtigten Person feststellen. Kein Passwort, Bearer-Token,
Token-Digest, keine Sitzungsübersicht oder Geräteinformation und kein neues
gewöhnliches Benutzerrecht. Bestehende Authentisierung, Sitzungsdauer und
Mandanten-/Gesellschafts-/Niederlassungsgrenzen bleiben unverändert.

Die interne reine Funktion modelliert einen von der Identity verwalteten
zufälligen, nicht als Zugangsdaten verwendbaren Credential-Generationsnachweis.
Ein getrennter Data-Protection-Zweck schützt den exakten Nachweis aus
Mandant, Gesellschaft, Niederlassung, Empfänger, Seite, Antrag, Stimm-ID,
Konto, Mitgliedschaft, Person, Sitzungs-ID, exaktem Antragsbasis- und
Arbeitsplatzstempel sowie Berechtigungsrevision. Die Generation bleibt im
undurchsichtigen Nachweis, kein allgemeiner Lookup-Schlüssel für Clients.
Nur eine aktuelle, exakt passende persönliche Generation kann einen
Nachweis erzeugen. Fremder oder geänderter Zweck, falscher Schlüsselbund,
fehlende, widersprüchliche oder in der Zukunft liegende Metadaten geben keine
positive Freigabe und sind kein Stale-Nachweis. Tatsächlicher Ablauf (exakte
Zeitgrenze), belegter Widerruf bzw. Credential-Rotation der exakten früheren
Generation ergeben einen neutralen veralteten Status. Eine nicht überprüfbare
Generation bleibt unbestimmt, nie automatisch veraltet.

Die Erzeugung des reinen verschlossenen Nachweises hat keine persistente
Nebenwirkung. Erst der künftige serverinterne Adapter darf ihn gemeinsam mit
der tatsächlichen unveränderlichen Stimme in deren Transaktion sichern. Er
muss den echten aktuellen persönlichen Aufrufer, dessen gezieltes Recht, die
exakte bestehende Stimmreferenz und die Sperren nachweisen. Nur aus dieser
vertrauenswürdigen bereits gespeicherten Stimme darf die geplante enge
Identity-Überprüfung den Nachweis öffnen. Keine öffentliche Route und kein
allgemeiner personenübergreifender Identity-Zugriff werden hier eingeführt.

## Prüfumfang

`PeriodTransferSessionProofTests` führt die echte Data-Protection-Erzeugung,
Zwecktrennung, exakte Bindung aller Antrags- und Personenfelder, fremde
Schlüssel, manipulierte/fehlende/falsche Nachweise, exakte Ablaufgrenze,
belegte Rotation/Widerruf sowie fehlende/inkonsistente Generation aus.
Ein privater temporärer Test-Schlüsselbund wird erneut geöffnet und in ein
neues Testverzeichnis kopiert; der exakte Nachweis bleibt dort lesbar, ohne
Schlüsselbund nicht. Testdateien werden entfernt; keine Produktivschlüssel.
Dies ist ein reiner lokaler Modul-/Codec-Test, kein tatsächlicher
DB-Wiederherstellungs-, Rechte-, Login- oder Berechtigungsnachweis.

## Eigene Generationshaltung als getrennte Modulgrundlage

Die additive Identity-Migration `PersonalSessionGenerations` erzeugt rein
interne, nicht öffentlich abfragbare Metadaten tatsächlicher persönlicher
Credential-Generationen. Eine Generation wird nur bei tatsächlicher
Session-Ausstellung oder Credential-Rotation erzeugt; ältere historisch
vorhandene Sitzungen besitzen keine nachträglich erfundene Generation.
Der invoker-Trigger läuft in der bereits vorhandenen Transaktion der
Session-Erstellung/Änderung. Er übernimmt ausschließlich die genaue
Ablauf-/Absolutgrenze und beendet die bisherige Generation bei tatsächlicher
Rotation/Widerruf. Ungewöhnliche Änderungen ohne Credential-Rotation oder
nicht überprüfbare Altmetadaten bleiben unbestimmt. Das ändert keine
Authentisierung, keine Sitzungsdauer und keine Gültigkeit einer bestehenden
persönlichen Anmeldung. Mandanten-API-Token und ihre Datenschutzlöschung
sind nicht Bestandteil dieser Tabelle.

Die Tabelle besitzt FORCE RLS, exakte Quellbindung, höchstens eine gleichzeitig
aktuelle Generation pro Sitzung, eingeschränkte Trigger-Schreibrechte und
nur eine interne Abfrage des eigenen tatsächlich authentisierten Aufrufers
für seine ausgewählte aktuelle Sitzung nach der bisherigen Digest-Prüfung.
Kein Zugriff auf frühere eigene oder fremde Generationen für einen Benutzer,
kein Owner-Sonderrecht und keine neue öffentliche API. Die strikte
Readiness-Katalogfunktion erkennt auch unerwartete Tabellen-, Spalten- und
Trigger-Funktionsrechte anderer Modulrollen; sie wird in einer getrennten Integration in Host und
Bootstrap eingebunden. Die Rückmigration ist ausschließlich bei wirklich
leerem Generationsbestand möglich. Vorhandene Historie wird nie gelöscht.

`IdentityGenerationChecks` führt in der tatsächlichen PostgreSQL-Testumgebung
die alte Identity-Migration mit einer real ausgegebenen synthetischen
persönlichen Sitzung, Upgrade, leere Rückmigration, Wiederanwendung,
tatsächliche normale Erneuerung und Anmeldung, Widerruf, TOTP-Änderung und
Wiederherstellung, den Passkey-Entfernungs-Dienst mit synthetischem
Passkey-Datensatz (keine echte Browser-Registrierung), API-Token-Datenschutz-
löschung mit synthetischem exaktem Mandantenport, Sperrung/Entsperrung,
Rollback, Zugriffskontrolle, Katalogabweichung einschließlich fremder
Modulrollen und eine nicht als Rotation fingierte Ablaufzeitänderung sowie eine tatsächliche
konkurrierende Credential-Erneuerung unter der eigenen Generationensperre
aus. Der getrennte logische Dump/Restore hat dieselben vollständigen
Metadaten und überprüfbare Readiness zu erhalten. Der eigentliche
fremde Sitzungsnachweis und die Abstimmung zweier Personen sind damit
nicht als PostgreSQL-/HTTP-Ablauf belegt.

Host-/Bootstrap-Readiness, exakte Migrationsinventare und vollständige
Sicherungs-/Mandantenexport-Prüfung folgen beim koordinierten gemeinsamen
Integrationsstand. Dauerhafte Stimmreferenz, atomare Relation zum
konkreten bereits gespeicherten Fremdstimmen-Nachweis, deren unabhängig
geprüfte enge Rechte, Empfänger-/Quittungsintegration und End-to-End-Abnahme
bleiben ausdrücklich offen. Keine generische fremde Lese-Policy, keine
zusätzliche Benutzer- oder öffentliche Laufzeitberechtigung, keine
produktive Datenbankmigration in diesem Entwicklungsnachweis.
