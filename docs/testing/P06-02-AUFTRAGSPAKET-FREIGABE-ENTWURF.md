# P06-02 / P06-12 — Entscheidungs- und Abnahmeentwurf für die Paketfreigabe

Bezug: [#349](https://github.com/rygos/CraftOS/issues/349), [#267](https://github.com/rygos/CraftOS/issues/267), [exakter Auftragskontext](P06-02-EXAKTER-AUFTRAGSKONTEXT.md), [Paketkern und SQLCipher](P06-02-OFFLINE-DOWNLOAD.md), [Checklisten](P06-12-CHECKLISTEN.md).
Quellprüfstand: `0cc7ce4a46b26e8aee937101504e9422c8cbd5dd`.

**Entwurf, keine Genehmigung oder Implementierung.** Der reine
`OfflineOrderPacket.Compose`-Kern prüft schon vollständige
`SiteChecklist.Sheets`, exakte Versionen, Bytes, Scope, Revision und Zeit.
Eine weitere Übersetzung aus bloßen Test-Bools würde die fehlende reale
Autorität nicht herstellen. Deshalb kein zusätzlicher vorgetäuschter
Autorisierungsadapter, API-Pfad, Zeichenschema, Schlüsselzugriff,
Rollen-/DB-Recht oder Paket-Persistenz in diesem Entwurf.

## Tatsächliche Quellen und Lücken

| Quelle auf dem Prüfstand | Bestehende Grenze | Fehlender Beleg |
| --- | --- | --- |
| `Scheduling.Contracts.IMobileOrderCapture.WithExactOwnAssignment`, `MobileOrderSelection.cs` | Persönlicher Sitzungsakteur, aktive eigene Zuordnung, Gesellschaft UND Niederlassung, aktuelle Mitarbeiter-, Besetzungs- und Projektstände, Terminende. Autorität bleibt im internen Callback; nicht registriert; das öffentliche Einzeldetail benutzt dieselbe Prüfung. | Kein Zugriff auf einen fremden Auftrag, keine Publikation, kein Geräte- oder DMS-Recht. |
| `FieldService.Application.SiteChecklist` | Unveränderliche fachliche In-Memory-Definition mit konkreter Vorlagen-/Listenfassung, vollständig benannten Datenblättern. | Keine autoritative veröffentlichte Definition, Pflege-/Freigabehistorie oder aktuelle Zuordnung zu einem Empfänger. |
| `IDocuments`, `DocumentService`, `DocumentVersions.cs`, `DocumentUploads.cs` | Exakte freigegebene, indizierte Fassung; normale Rechte und Objektprüfung. Der bestehende exakte HTTP-Abruf ist `/api/v1/tenants/{tenantId}/documents/{id}/versions/{versionId}/content`. | Kein exakter interner, unter den benötigten gemeinsamen Sperren ausgestellter Pflichtunterlagenbeleg. Kein automatischer Dateizugriff durch Projekt-/Auftragszuordnung. |
| `Identity.OfflineAccess`, persönliche Online-Sitzung, `OfflineAttendanceAccess` | Eigenes Geräteverzeichnis und separate Sitzungs-/Workplace-/Device-Key-Kontrolle. Die tatsächliche Zustellprüfung für eigene Zeiten ist zweckgebunden. | Geräteverzeichnisstatus ist weder Besitznachweis noch Manifestfreigabe. Die Zeit-Zustellprüfung darf nicht zur allgemeinen Signatur- oder Paketberechtigung umgewidmet werden. |
| `order_package_storage.dart` | Isolierter SQLCipher-Staging-/Rücklesekern, erwartet bereits aktuelle exakte Manifestautorität und echtes Profil-/Transaktionsgate. | Kein geschützter Produktabruf, keine Freigabe bei Offline-Kaltstart allein durch einen gespeicherten Commit. |

Normale Dokumentrechte bleiben bestehen: `crm.customers.read` und
`documents.files.read` sind zwingend; das Dokument muss dem Mitglied
gehören, diesem verantwortlich zugeordnet sein oder ihm durch bestehendes
`documents.team.read` zugänglich sein. `DocumentTargets.Describe` prüft
die einschlägigen Kunden-, Standort-, Projekt- und gegebenenfalls
Anlagenrechte. Die Zuteilung zum Auftrag verleiht **keines** dieser Rechte.
Ein Dokument ohne genau diese Sichtbarkeit ist auch dann gesperrt, wenn
eine verpflichtende Checkliste darauf verweist. Kein implizites Ankreuzen
von Teamrechten, keine allgemeine DMS-Listenabfrage, kein „latest“.

## Ausstehende fachliche Entscheidung vor Aktivierung

Vorschlag für eine eigenständig berechtigte Büro-Person: ausschließlich
eine explizite Publikation (oder Entzug durch eine neue historische
Fassung) einer konkreten Listen-/Vorlagenrevision für genau einen
persönlich zugeordneten Empfänger in gleicher Gesellschaft **und**
Niederlassung. Kein Selbst-/Fremdzugriff durch bloße gemeinsame
Mandantenrolle oder Projektverknüpfung. Der bisherige
`scheduling.mobile.assign`-Weg der Disposition bleibt unverändert;
er ist allein keine Publikationsberechtigung. Der konkrete
Publikations- und Entzugsberechtigungsumfang, insbesondere Umgang mit
eigenen Publikationen, Delegation und erneuter Vorlage, ist separat
zu entscheiden. Der Host muss die aktive Büro-Person unabhängig vom
Empfänger legitimieren; die persönliche Capture-Schnittstelle darf
nicht mit dessen ID oder einer nachgebildeten Sitzung aufgerufen werden.

Der Publikationsstand soll die tatsächliche, aktuelle Zuordnung (Mandant,
Gesellschaft, Niederlassung, Empfängerkonto/Mitgliedschaft,
Mitarbeiter-/Zuordnungs-/Besetzungs-/Projektstand, Aufgabe, Paket,
Auftrag, Standort), die konkrete unveränderliche Vorlagen- und
Listennummer/-revision und die vollständige Menge von Dokument-ID,
Fassungs-ID, Versionsnummer, Länge und SHA-256 binden. Autor und Zeitpunkt
sind historische Nachweise, nicht wiederverwendbare Berechtigungen.
Ein normaler Zugriff der publizierenden Person auf die konkrete Fassung
ist ebenfalls vor Publikation erforderlich; kein Zugriff als Empfänger.
Die aktuelle Dokumentberechtigung des Empfängers ist zusätzlich und
eigenständig bei der Ausgabe zu prüfen. Ausbleibender Nachweis, Mehrdeutigkeit,
Versionswechsel oder Entzug sperrt. Historie darf einen neuen Stand nicht
ersetzen und eine ältere Paketausgabe darf nicht automatisch erneut
autorisiert sein. Keine tatsächliche Historienmigration, neue Rechte oder
Rollenvergabe ohne gesonderte Prüfung und Freigabe.

Die spätere Ausgabe ist eine weitere getrennte Entscheidung/Grenze:
explizite Freigabe für genau den bestehenden persönlichen Geräte-Grant,
die konkrete Publikation/Zuordnung und eine Paketgeneration, kein
generischer DMS-Abruf oder beliebig vom Client wählbarer Dateisatz.
Nur bereits vorhandene Leserechte, kein Abschluss-, Signatur-, Upload-
oder Schreibrecht. Der Nachweis der aktuellen persönlichen Sitzung und
des Besitzes des bestehenden Geräteschlüssels muss vor der Ausgabe für
diesen begrenzten Zweck feststehen; das Protokoll und seine eigene
Genehmigung werden hier ausdrücklich nicht vorweggenommen. Exklusive
Frist ist das Minimum aus Geräte-Grant, Terminende und ausdrücklicher
Paketfrist; kein neuer 72h-Budgetstart durch Wiederabruf.

## Integrationsreihenfolge und Sperren

1. Fachliche Publikationsautorität und minimale persistente
   unveränderliche Publikationsnachweise nach separater Entscheidung
   entwerfen; neue Runtime-Rechte, Schema, RLS, Wiederherstellung und
   Freigabe separat nachweisen. Nur exakte, serverseitig kontrollierte
   Eingaben, keine Rollenänderung, kein Download in diesem ersten
   aktivierten Schritt. Keine produktive Ausführung in diesem Entwurf.
2. Bestehende Rechte an konkreten DMS-Fassungen durch einen engen
   internen Beleg für den bereits autorisierten Akteur verwenden, nicht
   durch direkteren DB-Zugriff. Das bestehende `Download` ruft
   `Read` / `ReleasedFile`, den begrenzten Objektspeicherzugriff sowie
   das erneute `Read` / `ReleasedFile` auf und prüft Bytes/Format; es
   ruft dabei über `DocumentTargets` CRM/Projects erneut auf. Eine
   naive Verschachtelung in `WithExactOwnAssignment` ist **unzulässig**:
   diese hält bereits CRM-, Projekt-, Dispositions-, Personal- und
   Mandantenkontext. Ein vom Client mitgebrachter Hash oder ein
   losgelöster Vorababruf ist kein synchroner Nachweis. Die Architektur
   muss die tatsächlich gehaltenen Quell-/DMS-/Publikations-/Identity-
   Sperren, Sperrordnung der Schreibseiten und Rechteentzüge gemeinsam
   nachweisen; keine implizite Modultransaktion oder fremde Actor-ID.
   Ein schmaler nicht reentranter DMS-Lesebeleg muss die normale RLS,
   Quellenrechte und exakte historische Metadaten (Versionsnummer
   einschließlich bereits überholter gültiger Fassung) bewahren.
   Nicht mit `Read` des neuesten Dateistands als Beleg substituieren.
3. Den aktuellen gerätegebundenen Nachweis unter seiner tatsächlichen
   Account-/Workplace-Sperre mit den bereits gesicherten Quellständen
   verbinden, ohne die bestehende HR-/Identity-Sperrfolge doppelt zu
   betreten. Die vollständige Menge unter den bestehenden Grenzen vor
   Allokation prüfen (1–32 Dokumente, je 4 MiB, Metadaten je 256 KiB,
   insgesamt 16 MiB), danach tatsächliche Bytes und exakte Hashes.
   Nur der bestehende `OfflineOrderPacket.Compose` setzt daraus
   Manifestidentität und Ablauf zusammen. Vor Freigabe müssen alle
   aktuellen Autoritäten/Revisionen und die vertrauenswürdige Zeit
   nochmals unter den koordinierten Sperren geprüft sein. Kein Ergebnis
   im Callback vor finaler Kontrolle veröffentlichen. Solange die
   gemeinsame Sperrordnung nicht belegt ist, kein Download aktivieren.
4. Eine tatsächliche Ausgabe auf demselben vertrauenswürdigen HTTPS-
   Ursprung (keine aus Request-Headern abgeleitete Autorität) begrenzen,
   keine beliebigen Pfade/URLs, keine frei stehenden Dateirechte.
   Bei Abbruch/Teilausgabe keine „vollständig“-Quittierung. Server-
   Manifest-/Ausgabeautorität und Gerätespeicher deshalb separat testen.
   Die spätere geschützte Client-Integration muss unter realem
   Profil-/Zuweisungs-/Boot-/Zeit-/Witness-Gate exakt diese Generation
   atomar stage/commit und auf neuer SQLCipher-Verbindung vollständig
   zurücklesen. Kein Downloadstatus allein durch HTTP 200, kein Fallback,
   keine automatische Löschung ungesendeter Queue.

## Tatsächliche Abnahme vor einer Zusammenführung

Nur synthetische, gleichfalls absichtlich fremde Konten/Mandanten,
Dateien und Geräte; keine realen Daten oder Dienste.

- PostgreSQL/Production-HTTPS: neue und erneut vorgelegte Publikation,
  unzulässiger Publisher/Empfänger (auch gleiche Gesellschaft, andere
  Niederlassung), erloschene Mitgliedschaft, neue Zuordnung/Revision,
  kein allgemeines DMS-Recht durch Publikation, fehlendes einzelnes
  DMS-/Quellenrecht. Exakte Rechte und Historie nach Restore; kein
  stiller Downgrade oder Export neuer interner Autorität.
- Genaues Gerät und aktuelle Sitzung, fremdes/abgelaufenes/entzogenes
  Gerät, falscher Revisions-/Schlüssel-/Zwecknachweis, Zeitgrenze am
  exakten Tick, rückläufige Zeit, Wiederholung ohne neue Frist.
- Mindestens zwei Pflichtdateien; exakte alte zulässige Fassung trotz
  neuerer Datei, fehlender Index/Ready-Zustand, falsche Fassung, falsche
  Länge/Hash, zusätzliche/fehlende Datei, übergroßes Paket.
  Kein Byte fremden Dokuments vor der abschließenden Autoritätsprüfung
  und keine allgemeine Dateiliste. HTTP `private, no-store`, keine
  vertraulichen Bytes in Logs oder Testartefakten.
- Gleichzeitiger Entzug von Publikation, Dokumentrechten, Zuteilung,
  Projekt-/Personalstand, Gerät oder Sitzung vor Erwerb sowie während
  der begrenzten Vorprüfung; deterministisch koordinierte
  Sperr-/Wartefälle ohne DB-Kontext-Reentry oder Deadlock. Kein
  erfolgreiches Paket aus gemischten Ständen oder bloß einer zweiten
  losgelösten Momentaufnahme.
- Flutter/SQLCipher: echter unterbrochener Download, kein falsches
  Vollständig, äußerer Commit und Kaltstart mit neuer Verbindung, nur
  exaktes weiterhin autorisiertes Manifest, abgelaufene/entzogene
  Berechtigung und unsichere Boot-Kontinuität sperren; ungesendete
  Queue unverändert. Kein Abschluss-/Signaturrecht durch Paketlesung.
- Unabhängiger Review der konkreten Implementierung, reale Tests und
  reguläre CI am exakten Stand. Physische Geräte und Drei-Tages-
  Fallabnahme gemäß #267 bleiben separat.

Status dieses Entwurfs: read-only Quellprüfung und Entscheidungsvorbereitung,
keine neuen Tests ausgeführt und kein produktiver Schritt freigegeben.
