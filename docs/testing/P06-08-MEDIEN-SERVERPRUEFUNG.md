# P06-08 — DMS-Scan- und Objektnachweis, geplante Empfängertransaktion

Fortführung von #344 auf dem integrierten Medienannahmekern (#351),
Übertragungsvertrag (#312), verschlüsselter Ablage (#314), aktueller
Auftragszuweisung und Gerätefreigabe. **Dieser Teil implementiert die
interne Scanner-/Objektvorbereitung, noch nicht die Laufzeittransaktion,
Migration, API, mobile Synchronisation oder produktive Fotoabnahme.**
Keine echte Medienaufnahme, kein neuer Scanneranbieter, keine neue Rolle.

## Implementierter interner Arbeitsschritt

`MediaDocumentReview.Prepare` erhält den bereits geprüften, exklusiv
reservierten Originalstand und die konkreten, aktuell berechtigten
DMS-Quarantänezeilen. Der bestehende `MediaAcceptance`-Kern prüft alle
Zuordnungs-, Reservierungs-, Geräte- und Dateiversionsbindungen. Nur
`pending` oder `unavailable` mit exakt verifizierbaren Originalbytes
dürfen den Arbeitsschritt vorbereiten. Eine defensive Kopie verhindert
Veränderung durch den Aufrufer während der späteren I/O.

`Inspect` verwendet ausschließlich die bestehenden DMS-Ports
`IUploadScanner` und `IDocumentObjects`. Keine frei wählbare Adresse,
kein URL-Parameter und kein beliebiger Datei-/Objektpfad. Scan-Ablehnung
oder Scan-Nichtverfügbarkeit schreiben kein Objekt. Bei positivem
Scanergebnis werden ausschließlich die unveränderlichen Bytes unter dem
reservierten Tenant-/Dokument-/Versionsschlüssel geschrieben und
tatsächlich über den Objekt-Port zurückgelesen. Falsche Länge, Prüfsumme
oder Bildsignatur, fehlende Objektdaten und Speicher-Nichtverfügbarkeit
sind kein positiver Nachweis. Die Bytes des Aufrufers bleiben
unverändert; unerwartete Änderungen durch einen Adapter werden abgewiesen.
Abbruch wird nicht in Erfolg verwandelt.

Die I/O muss außerhalb lang gehaltener Datenbank-/Identitäts-/Auftragssperren
laufen. Ein bereits vorbereiteter Scan darf nicht die neue Berechtigung
ersetzen: Das Ergebnis ist nur ein internes Arbeitsergebnis, kein
Berechtigungsnachweis, kein dauerhaft gespeicherter DMS-Status und kein
Empfangsbeleg. Der spätere Adapter muss die ursprüngliche Reservation
erneut laden, die aktuelle persönliche Berechtigung und exakt
unveränderten Quarantänestand prüfen und erst dann eine DMS-Freigabe
festschreiben. Ein zwischenzeitlicher Widerruf darf weder den Link noch
eine erfolgreiche Quittierung erzeugen. Das bestehende
`MediaAcceptance.ProposeLink` / `ConfirmCommittedLink` setzt darüber
hinaus echte festgeschriebene Zuordnung voraus.

## Geplanter Datenbankvertrag (vor Migration separat prüfen)

Die heutigen allgemeinen DMS-Operationen verwenden Besitzer-Mitgliedschaft,
Team-/Verantwortungsrechte und CRM-/Projektziele. Das ist **nicht** der
gleiche aktuelle Auftragsscope (Gesellschaft, Niederlassung, Arbeitsplatz,
Gerät und Zuordnungsrevisionen). Ein mobiles Dokument darf deshalb
nicht stillschweigend wie ein generisches DMS-Dokument gelistet, geöffnet,
klassifiziert, heruntergeladen, erneut hochgeladen oder freigegeben werden.
Keine Änderung an der Sichtbarkeit vorhandener allgemeiner DMS-Dokumente.
Auch ein bereits positiv gescanntes mobiles Dokument bleibt getrennt.

Vorgesehen sind additive, nicht überschreibbare fachliche Daten:

1. Eine private Reservation mit serverseitig reservierten IDs für Dokument,
   Version und expliziten Link. Ein eindeutiger Schlüssel umfasst Mandant,
   Gesellschaft, Mitgliedschaft, Gerät, Medien-ID und Originalrevision.
   Derselbe Schlüssel mit geändertem Original, Hash, Zuordnungs-,
   Geräte-, Erfassungs- oder Versionsbezug ist ein neutraler Konflikt,
   nie eine zweite Reservation. Vollständige typisierte `MediaOrder`-
   Bindung, Erfassungsfreigabe-Revision, tatsächlicher Erfassungszeitpunkt,
   Größe, Format und Prüfsumme sind unveränderlich. Keine Signaturschlüssel,
   Sitzungs-Token oder Rohbildbytes im Empfangsbeleg.
2. Exaktes serverseitig reserviertes DMS-Dokument mit unveränderlichem
   mobilem Ursprungsmerkmal (bei bestehenden generischen Dokumenten
   leer). Ausschließlich die passende Reservation und Nicht-Team-
   Originalversion dürfen dieses Merkmal verwenden. Strenge eigene
   Scope-Prädikate für Reservation, Zuordnung und Beleg: Mandant,
   Gesellschaft, Niederlassung, aktueller Actor/Member, Gerät und exakte
   Reservation, kein pauschaler Besitzer-/Team-/Firmenzugriff. Bestehende
   DMS-Abhängigkeiten für Version, Quarantäne, Index und Suche müssen die
   zusätzliche Einschränkung tatsächlich erben. Kein `SECURITY DEFINER`,
   keine alte Niederlassung als impersonierter GUC, keine breite
   Rohbild-/Historienberechtigung und keine zusätzlichen generischen
   Rollen-Grants. Die tatsächlich geprüfte persönliche Autorität bleibt
   erforderlich; transaktionslokale Scope-GUCs sind kein Ersatz.
3. Expliziter unveränderlicher Link/Empfangsbeleg mit eindeutiger
   Reservation sowie exakter gebundener freigegebener Version und SHA-256,
   atomar festgeschrieben. Composite FK/Constraints müssen den echten
   Dokument-/Versions-/Linkbezug einschließlich des kanonischen privaten
   Objektpfads `library/{tenant}/{document}/{version}` binden und den ursprünglichen Empfänger
   vor doppelter oder veränderter Zuordnung schützen. Die Eigenschaft
   `ready` alleine darf kein Linkrecht begründen. Keine Update/Delete-
   Freigabe am unveränderlichen Ledger. Erzwungene RLS, minimale
   Spaltenrechte, konkrete Migration-/Readiness-Prüfung aller Rollen,
   Policies, Constraints und Indizes; keine destruktive Rückmigration.

Die Bereichsgrenzen müssen vor der eigentlichen Migration unabhängig
reviewt und in echten Rollen-/DB-Tests nachvollzogen werden. Insbesondere
müssen allgemeiner DMS-Read/Retry/Suche/Download und direkte RLS-Negativen
nachweisen, dass mobile Originale nicht sichtbar werden und bestehende
generische DMS-Dokumente unverändert funktionieren.

## Geplanter Ablauf und Sicherheitsgrenzen

- Die bestehende Infrastruktur für die persönliche Gerätefreigabe bedarf
  einer **eigenen, typisierten und domain-separierten** Media-Capture-
  Signatur (P-256, kanonischer Hash aller Medien-/Auftrags-/Geräte-/Versions-
  Pins und des Erfassungszeitpunkts, aktueller Session-/Grantbezug). Die
  Anwesenheits-Signatur aus #346 darf nicht als Medien-Proof verwendet
  werden. Der tatsächliche Erfassungszeitpunkt und originale Erfassungsgrant
  müssen innerhalb ihrer unveränderten Freigabe liegen. Neuer Login ist
  kein Ersatz für eine explizit widerrufene Erfassung oder einen geänderten
  Arbeitsplatz-/Gerätebezug. Lokale Altzeilen ohne echte Grant-/Capture-
  Evidenz bleiben offen, nicht mit heutigen Daten nachsignieren.
- Vor Reserve/Link/Replay derselbe exakte aktuelle Auftrag, aktive Person,
  Mitgliedschaft, gleiches Unternehmen **und** Niederlassung, gebuchte
  Teamzuordnung nur wenn explizit zugewiesen, aktuelle Projekt-, Termin-,
  Allocation-/Assignment- und Arbeitsplatzrevision sowie bestehende
  gezielte Auftrags- und DMS-Rechte. Bestehende Sperrreihenfolge
  Mandant → CRM/Projekt → Disposition → HR → Identity → DMS/Reservation.
  Ein öffentlicher Read/List-Aufruf ist kein Lock- oder Schreibnachweis.
  Der zukünftige Adapter muss eine gezielte interne Callback-/Guard-
  Schnittstelle schaffen, die den Ziel-Commit innerhalb des aktuellen
  persönlichen Autoritätsbereichs trägt. Keine allgemeine Proof- oder
  Rollenvergabe-Schnittstelle.
- Die abgeschlossene, exklusiv bereitgestellte Übertragung muss den
  vorhandenen `MediaTransfer`-Vertrag tatsächlich erfüllen (Originalformat,
  Länge, SHA-256 und vollständige Bytes); der serverseitige dauerhafte
  resumable Transport-Adapter bleibt eigene Integrationsarbeit.
  Reservation, passende DMS-Pending-Zeilen und Quarantäne sind in der
  ersten autorisierten Transaktion atomar anzulegen. Wiederholung liest
  nur den exakt gebundenen vorhandenen Stand.
- Neuen autorisierten Quarantänestand laden; reale lokale Scan- und
  Objekt-I/O außerhalb der Locks, danach erneut exakte Persona/Zuordnung/
  Grant/Bytes prüfen. Ein dauerhaft abgelehntes Original bleibt abgelehnt.
  Unverfügbarkeit ist kein positiver Scan. Ein Objekt, das vor einem
  abgebrochenen Commit geschrieben wurde, bleibt am reservierten privaten
  Schlüssel; keine eigenmächtige Löschung oder öffentliche Freigabe und
  kein neuer Schlüssel/Bytewechsel während Wiederholung.
- Vor Link/Replay tatsächlich verifiziertes, exakt gebundenes Original
  zurücklesen und danach erneut aktuelle Autorität und freigegebenen
  DMS-Stand prüfen. Nur dann den einen unveränderlichen Beleg/Link
  festschreiben bzw. die bereits festgeschriebene Referenz wiedergeben.
  Keine Auskunft aus fremder oder später entzogener Zuordnung.
  Bei Antwortverlust keine zweite Verknüpfung. Nach autorisiertem
  Datenbank-Commit und noch aktueller Berechtigung darf die Quittung
  ausgegeben werden; die lokale verschlüsselte Warteschlange bleibt bis
  zu genau dieser Quittierung erhalten.
- Der vollständige Installations-Backup/Restore muss originale
  Reservationen, Quarantäne, Objektbytes, Status und Belege einschließlich
  noch nicht fertig zugestellter Arbeit exakt erhalten. Die aktuelle
  portierbare Mandanten-Ausleitung exportiert alle generisch
  freigegebenen DMS-Dateien. Mobile-origin-Dokumente dürfen dort nicht
  stillschweigend mit exportiert werden; ohne definierten separaten
  Transfer-/Rebind-Prozess ausdrücklich aus der portierbaren Ausleitung
  (Dokument, Version, Index, Bearbeitung, Link und Objekt) ausschließen.
  Vollständiges Installationsbackup ist davon zu unterscheiden.
  Recovery-/Bootstrap-/Host-Dateien werden später koordiniert integriert.
- Ein Büro-/Berichtsleserecht nach exaktem Auftrag muss gesondert aus
  der bestehenden Produktregel hergeleitet und geprüft werden. Keine
  automatische Sichtbarkeit im generischen DMS, kein Team-/Auftrags-
  Freigabe-Fallback und keine automatische Rapportfreigabe oder Unterschrift.

## Tatsächliche Prüfungen / offene Abnahme

Sechs neue xUnit-Fälle (`MediaDocumentReviewTests`) verwenden synthetische
PNG-Bytes und einen **tatsächlich** schreibenden/lesenden privaten
temporären Objekt-Dateiadapter am bestehenden Interface. Ein synthetischer
Scanner-Ausgang (kein tatsächlicher Malware-Scan) ermöglicht die
kontrollierte Prüfung von Clean/Rejected/Unavailable, Mutationsversuchen,
falschem/fehlendem zurückgelesenen Objekt, fehlender aktueller Autorität
und Abbruch. Ein positiver Readback ohne erneute Berechtigung liefert
keine DMS-Freigabe und selbst mit erneuter Berechtigung nur einen
Linkvorschlag, keinen Empfangsbeleg. 20 gezielte xUnit-Tests einschließlich
der 14 bisherigen Transfer-/Annahmetests bestanden auf einem tatsächlich
kompilierten Release-Modul (SDK 10.0.405, gelockter Modul-Restore,
keine Warnungen/Fehler). 44 Architektur- und 168 Projektprüfungen
(mit Ruby/Psych), Baseline, Tracked-Secret und Diff-Prüfung bestanden.
Keine reale S3-, ClamAV-, PostgreSQL-, HTTP- oder
Geräteabnahme in diesem Teil. Die vorgeschlagenen RLS/DB-Transaktionen,
Crash-/Race-/Restore-Tests und native Verbindung bleiben erforderlich.

Die interne Linkproposal-/Committed-Link-/Receipt-Version enthält zusätzlich
den kanonischen Objektpfad, der ausschließlich aus den reservierten typisierten
IDs abgeleitet wird. Die bestehende Host-Objektpfadbildung verwendet dieselbe
UUID-Darstellung. Gleiche IDs und SHA-256 bei abweichendem gespeicherten Pfad
sind kein gültiger Empfangsbeleg; falsche Readback-Adresse und falscher
Beleg-Pfad werden vor Link, wiederholter Quittung und Recovery abgewiesen.
Die fokussierte tatsächliche Release-Kompilierung und alle 20 xUnit-Fälle
(einschließlich dieser negativen Fälle) bestanden. Noch kein DB-FK,
Host-Adapter oder produktiver Pfad aktiviert.
