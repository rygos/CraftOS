# P06-02 / P06-05 / P06-12 — interner exakter Auftragskontext

Teilstand zu [#349](https://github.com/rygos/CraftOS/issues/349), aufbauend auf
[Auftragsindex](P06-02-AUFTRAGSINDEX.md) und [Download-Kern](P06-02-OFFLINE-DOWNLOAD.md).

`IMobileOrderCapture.WithExactOwnAssignment` ist ein interner,
noch nicht registrierter Lesevertrag. Das bereits vorhandene öffentliche
Einzeldetail verwendet denselben finalen Validator und gibt unverändert nur
die bisher freigegebenen Felder aus. Die Liste bleibt unverändert.
Kein neuer API-Pfad, kein Recht, keine Datenbankänderung und keine
Geräte-/Dokument-/Abschlussfreigabe. Der interne Snapshot bindet Mandant,
Gesellschaft, Konto/Mitgliedschaft, Mitarbeiter-/Niederlassung und Revision,
Termin, tatsächliche Zuteilung, optionales explizites Team, Zuordnung und
Revision, Kunde, Projekt/Planrevision, Aufgabe/Paket/Auftrag/Standort und
exakte UTC-Terminzeit. Keine Ableitung aus Titel, Auftragsnummer, Teamliste
oder Standort. Die Zuteilungs- und Projektbelege kommen unverändert aus
dem finalen persönlichen geschützten Abruf; keine neuen SQL-Zugriffe.

Die Quellen bleiben während des kleinen, rein lesenden Callbacks in der
bestehenden Sperrreihenfolge (CRM, Projekt, Disposition, Personal und
Mandantenbindung) geschützt. Der aktuelle persönliche Zugang und die
UTC-Grenze des Termins werden vor und nach dem Abruf geprüft; ein Rückgang
der Zeit während des Callbacks, Ende, Sitzungssperre oder Abbruch lässt
kein Ergebnis zurück. Ein Callback darf keine Schreibaktion, externe
Freigabe oder rekursive Quellenanfrage durchführen. Auch ein kopierter
Snapshot ist ausschließlich ein Datenstand, niemals eine dauerhaft
wiederverwendbare Autorität.

Die vorhandene Dokumentablage kann konkrete freigegebene, indizierte und
geprüfte Fassungen liefern, wenn die aktuelle Person bereits die normalen
Dokument-/verknüpften Leserechte besitzt. Eine Projektverknüpfung allein ist
keine Pflichtunterlagenfreigabe. Die Checklistenbasis ist bisher rein
fachlich im Speicher; die tatsächlich veröffentlichte Vorlagen-/Listen-
und Pflichtunterlagenquelle, explizite gerätegebundene Manifestfreigabe,
verschlüsselte dauerhaft atomare Pakete, erneute Freigabe alter Stände und
physische Geräte-/Offline-Abnahme bleiben getrennte offene Arbeit. Keine
Änderung an der privaten Medienablage oder Zeitqueue.

## Testanforderungen

Die bestehenden `MobileOrderIndexTests` und echte HTTP-Prüfungen
`mobile_orders_smoke.py` / `mobile_order_index_smoke.py` bleiben vorgesehen.
Zusätzliche Fälle prüfen vollständigen internen Kontext, exakten
Auftrags-/Terminbezug, Callback-Ausschluss bei Entzug, blockierte Antwort
bei Ablauf (auch vor Beginn des Callbacks), rückläufige Uhr, entzogene
Sitzung oder Abbruch, sowie eine absichtlich abgelaufene synthetische
Termin-Kopie in einer tatsächlich migrierten Wegwerf-Datenbank. Die
bestehenden echten Konkurrenz- und Widerrufstests bleiben unverändert.

Der lokale Rechnerzustand ging vor Abschluss des Release-Builds/Tests
verloren. Dieser rekonstruierte Teilstand ist noch **nicht** als gebaut oder
getestet nachgewiesen; vollständige reale Prüfungen, unabhängiger Review und
exakte vier CI-Jobs sind erforderlich. Keine realen Kundendaten.
