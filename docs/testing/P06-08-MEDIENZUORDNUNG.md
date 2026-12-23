# P06-08 — interner Medienannahme- und Zuordnungskern

Teil von #344. Die bestehende Übertragung (#312) und verschlüsselte lokale
Warteschlange (#314) bleiben unverändert. Dieses Dokument beschreibt **keine
freigegebene mobile API, keine dauerhafte Zuordnung in PostgreSQL und keine
abgenommene Foto- oder Auftragsfunktion**.

## Abgrenzung

- `MediaCapture` umfasst die originale PNG-Übertragungsbindung mit allen
  Auftrags-, Arbeitsort-, Personen-, Buchungs- und Revisionswerten sowie die
  tatsächliche Geräte-ID und Erfassungsfreigabe-Revision. Altbeständen der
  lokalen Warteschlange darf keine neue Erfassungsrevision stillschweigend
  zugeordnet werden. Fehlende Erfassungsnachweise bleiben ungelöst.
- `MediaReservation` bindet genau diese Erfassung an drei serverseitig zu
  reservierende IDs (Dokument, Dateiversion und expliziter Auftragslink).
  Eine vollständige erneut geprüfte Übertragung (Format, Länge und SHA-256)
  bedeutet nur **empfangen**, nicht freigegeben oder verknüpft.
- Bekannte DMS-Quarantäne bleibt ausstehend; Scan-Nichtverfügbarkeit ist kein
  Erfolg. Abgelehnt bleibt terminal. Dateibereitschaft erfordert exakte
  DMS-eigene Datensätze, Quarantäne ohne Inhalt, Freigabeindex, Originalversion
  und tatsächlich zurückgelesene Objektbytes. Nur der konkrete persönliche
  Originalupload (gleicher Kunde, Projekt, Gebäude/Objekt, ursprünglicher
  Akteur und Mitgliedschaft) ist zulässig; keine Team-/Anlagen- oder
  allgemeine Projektzuordnung.
- Ein Linkvorschlag ist kein Empfangsbeleg. Nur der tatsächlich
  festgeschriebene explizite Link für die exakte Reservation und Version
  kann den endgültigen Beleg begründen. Freigabe muss vor dem Commit liegen.
  Historische Wiederholung bleibt an dieselbe Dateiversion, Versionnummer,
  Prüfsumme und Link-ID gebunden, nicht an die neueste DMS-Version.
  Wiederholung oder Wiederanlauf benötigen eine aktuelle erneute Berechtigung.
  Kein Rohbild ist Bestandteil des typisierten Belegs.
- Ablehnung, fehlende Rechte und Konflikte löschen keine Originaldaten in
  diesem Kern. Ein späterer Client muss unbestätigte verschlüsselte Daten
  erhalten; niemals eine Transportbestätigung als Zuordnungsbestätigung
  verwenden.

## Vertrauensgrenze und noch offene Laufzeitintegration

`MediaAcceptanceAuthority`, `MediaDmsEvidence` und `MediaCommittedLink`
sind interne typisierte Eingaben eines zukünftigen vertrauenswürdigen
Adapters, **keine** Autorisierung durch Clientdaten und kein bereits
implementierter Persistenzmechanismus. Die aktuelle Zuordnung ist stets
exakt zu prüfen, einschließlich Gesellschaft **und** Niederlassung,
Mitgliedschaft, aktiver Person, Projekt-, Termin-, Zuteilungs-,
Buchungsrevision, bestehender Geräte-/Erfassungsfreigabe ohne expliziten
Widerruf sowie vorhandener CRM-Kundenlese- sowie DMS-Lese- und Schreibberechtigungen
(`crm.customers.read`, `documents.files.read` / `documents.files.edit`,
keine neue Rolle).
Eine passende höhere Freigaberevision alleine beweist keine Berechtigung.

Der Laufzeitadapter muss bei jeder Aktion und vor jeder Belegausgabe
aktuelle Autorität mit bestehender Lock-Reihenfolge
(Mandant → CRM/Projekt/Disposition → HR → Identity → DMS/Link) herstellen.
Die DMS-Freigabe benötigt die vorhandene externe Scan-/Objekt-I/O außerhalb
lang gehaltener Datenbanktransaktionen, danach erneute aktuelle Prüfung;
keine externen Anbieter oder echten Kundendaten in dieser Änderung.
Die allgemeine Dokument-Uploadfunktion enthält keine Auftrags-ID.
Der Adapter darf daraus keine Auftragszuordnung ableiten, sondern muss
reservierte IDs, Quarantäne und Zustandsübergänge revisionssicher verwalten
und die explizite Zuordnung samt unveränderlichem Beleg in derselben
fachlichen Transaktion festschreiben. Erst nach Commit und aktueller
Berechtigungsprüfung darf ein endgültiger Beleg zurückgegeben werden.
Auch nach Antwortverlust sind nur tatsächlich festgeschriebene
Zuordnungsdaten maßgeblich; die reine Rekonstruktionsmethode erzeugt keine
Datenbankzeile. Der Transportzustand ist kein Autorisierungsnachweis.

Ein späterer Rapportadapter muss aus diesem expliziten Link und der
aktuellen Zuordnung die exakt referenzierte DMS-Dateiversion (Dokument-ID,
Versions-ID, Nummer, SHA-256) liefern. Weder generischer DMS-Status,
neueste Dokumentversion noch gleiches Projekt reichen aus. Keine
automatische Freigabe, Unterschrift oder Auftragsabschluss.

## Reproduzierbare Tests

Die fünf neuen xUnit-Tests `MediaAcceptanceTests` verwenden ausschließlich
synthetische, formatgültige PNG-Dateien im temporären Verzeichnis.
Sie prüfen mehrblockigen tatsächlichen Dateitransport, unvollständige oder
veränderte Bytes, DMS-Zustände und Abweichungen aller relevanten Bindungen,
abgelaufene oder entzogene Aktionsrechte, exakte Freigabe-/Commit-Reihenfolge,
veränderte historische Version und Belegrekonstruktion nach serialisierter
synthetischer Commit-Zeile. Die neun bisherigen `MediaTransferTests` bleiben
als Regressionen Bestandteil der Testausführung. Die reine
Belegrekonstruktion ist kein tatsächlicher PostgreSQL-Neustarttest.

Die spätere Integration benötigt echte migrierte PostgreSQL-Transaktionen
mit RLS und gezielten Rollen, gleichzeitige Reservierung/Commit/Wiederholung,
Prozessabbruch an den Persistenzgrenzen, DMS-Scan-Nichtverfügbarkeit,
beschädigte/fehlende Objektdatei, Widerruf zwischen Upload und Link sowie
nach Link, Geräte-/Auftragswechsel und tatsächliche Backup-/Restore-Prüfung.
Erst danach folgen native Kamera-, verschlüsselte Spool-, Synchronisations-
und Geräteabnahmen. Diese sind mit diesem internen Kern nicht erbracht.
