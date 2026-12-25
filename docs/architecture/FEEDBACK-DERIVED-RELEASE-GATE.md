# Feedbacklink: abgeleiteter Freigabestatus (inaktive Stufe)

Status: **inaktiv**, additive Migration `20261226001000_FeedbackDerivedReleaseGate`.
Die vorausgehende, bereits getrennt geprüfte Migration
`20261225120000_FeedbackLinkHistory` bleibt unverändert. Kein Browserzugriff,
keine Ausstellung, keine neue Laufzeitfreigabe, keine Änderung an
bestehenden Portal-Richtlinien und keine Aktivierung einer neuen Herkunft.

## Abgeleiteter aktueller Status, keine neue Historie

- Die bestehende Freigabe `portal.case_grant` erhält ausschließlich
  `feedback_release_active`, gespeichert und aus `revoked_at IS NULL`
  berechnet. Dieser Wahrheitswert gibt für einen bereits lesbaren
  Freigabedatensatz keine neue Information preis. Die vorhandenen SELECT-,
  INSERT- und ausschließlich auf die Widerrufsfelder begrenzten
  UPDATE-Rechte bleiben unverändert. Die Herkunfts- und API-Verträge ändern
  sich nicht; es kommt kein privater Schlüssel in die bestehende
  laufzeitlesbare Zeile.
- Die neue private Tabelle `portal.feedback_release_gate` enthält genau
  Mandant, Freigabe, Gesellschaft, Kunde, Auftrag und abgeleiteten Status.
  Ihr zusammengesetzter Fremdschlüssel bindet die vollständige Freigabe
  einschließlich Status; `ON UPDATE CASCADE` hält nur diesen abgeleiteten
  Wahrheitswert bei einem Freigabewiderruf synchron. Die bestehende
  Freigabe bleibt maßgeblich; die vorhandene Widerrufsrichtlinie erlaubt
  dem bisherigen Laufzeitbenutzer keine Rücksetzung.
- Die Einladung behält den ursprünglichen vollständigen Freigabe-FK und
  erhält einen zusätzlichen validierten FK auf die **stabile** Gate-Relation
  ohne Status. Der Statuswechsel verändert daher keine Einladung, keinen
  Beleg und keine Bewertung. Das Gate ist kein Ersatz für geschützte
  Historie und keine nach einem Neustart weiterlebende Link-Autorität.
- Das Gate ist eigentümergebunden, ENABLE/FORCE RLS, ohne Policies,
  ohne Laufzeitrechte. Unerwartete Standardrechte anderer Principals
  führen zum Fehlschlag. Keine neue definer-Funktion, keine neue
  Rolle, keine Schreibrechte für das Gate. Die unveränderte vorhandene
  Runtime-Freigabeoperation wird in einem isolierten Produkt-Schematest
  unter der vorhandenen Role-Richtlinie geprüft; kein echter Link.
- Normaler inaktiver Vorgänger hat leere private Feedbacktabellen.
  Jede der drei früheren privaten Tabellen wird vor der neuen Struktur
  durch eine separat hinzugefügte, validierte CHECK(false)-Bedingung
  physisch auf Leere geprüft (kein unter FORCE RLS gefiltertes SELECT).
  Die temporären Bedingungen werden erst nach erfolgreicher Prüfung
  getrennt entfernt; die Transaktionssperren bleiben bis Commit.
  Ein unerwartet befüllter Vorgänger wird atomar abgewiesen, auch
  wenn der Eigentümer seine Zeilen unter FORCE RLS nicht sieht.
  Kein Rückdatieren, Erfinden von Markern, Löschen oder Überschreiben
  dieser Historie. Drei separate frische Negativ-Fixtures prüfen
  Einladung, Überspringbeleg und Widerruf mit exaktem SQLSTATE und
  Constraint-Namen sowie unverändertem Vorgängerzustand.
  Der Rückbau ist kein stiller Datenverlust.

## Strikte spätere Integration

Die Neuinstallation bzw. der Upgradepfad mit leerem inaktivem Vorgänger
muss die neue Struktur und ihre anfängliche Leere prüfen. Der genuine
vorherige Archivstand wurde getrennt geprüft; dessen alte Anwendung und
Portalmigrationsliste dürfen nicht umetikettiert werden. Die noch getrennt
zu prüfende Sicherungs-/Wiederherstellungslogik muss die bisherigen exakten
Profile (alter Portalstand ohne private Feedbacktabellen; inaktiver
Dreitabellenstand) und den neuen inaktiven Viertabellenstand
unterscheiden. Nur authentifizierter vollständiger Tabellenbestand und
passende genuine Anwendung, genaue Migrationen und Metadaten nach
isoliertem Restore. Teil-/Mischprofile und falsche Anwendung werden vor
Zielanlage abgewiesen, keine Rückfallheuristik. Das aktuelle Profil erfordert
die vollständige neue Struktur und leere private Tabellen. Kein neuer
portabler Export und keine Aussage, dass diese neue Stufe bereits einen
Sicherungs-/Restore- oder regulären CI-Nachweis hat. Die gemeinsamen
Host-/Recovery-Dateien werden getrennt mit ihren anderen Schutzänderungen
integriert und tatsächlich erneut geprüft.

Die isolierte synthetische PostgreSQL-18.7 Machbarkeitsprüfung
(`ON UPDATE CASCADE`, FORCE RLS, atomarer Widerruf/Rollback, unveränderliche
Einladungshistorie) ist von der tatsächlichen Produktmigration und deren
Tests zu unterscheiden. Die Produktprüfung nutzt keine anonymen
Laufzeitrechte und keine neuen Berechtigungen. Die später mögliche
anonyme Autorisierung muss ausschließlich die bereits prozesslokal
gebundene Einladung und einen exakt begrenzten privaten Gate-Wahrheitswert
prüfen, niemals eine Freigabezeile oder einen vorgetäuschten Account lesen.
Dafür sind weitere unabhängige Reviews, explizit eng gebundene
Laufzeit-/RLS-Änderungen und deren echte Negativtests erforderlich.

Einladungsrevisionen, sichere erneute bewusste Ausstellung durch gezielt
berechtigte Mitarbeiter, Request-Identitäten, exklusive Terminalbelege und
die Herkunfts-/Gegenbelegprüfung werden erst in getrennt reviewten Stufen
behandelt. Bereits genehmigte Prozessgültigkeit: maximal sieben Tage;
Neustart/Update/Restore macht alte Links ungültig. Das Gate allein
implementiert diese Zusage nicht. Kein Versand, keine realen Kundendaten,
keine Aktivierungs- oder Produktfreigabe.
