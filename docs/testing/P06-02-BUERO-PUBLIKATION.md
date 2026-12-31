# P06-02 / P06-12 · Auftragsunterlagen im Büro veröffentlichen

[Auftrag #349](https://github.com/rygos/CraftOS/issues/349) ·
[Phasenabnahme #267](https://github.com/rygos/CraftOS/issues/267) ·
[Vorentwurf f52bd0e1](https://github.com/rygos/CraftOS/blob/f52bd0e1b7702c7e06e903e15fea96c0fde4058b/docs/testing/P06-02-AUFTRAGSPAKET-FREIGABE-ENTWURF.md) ·
[Prüfstand daefef71](https://github.com/rygos/CraftOS/commit/daefef71d4fad1ae3a7a5b201ffae6d27eb72cf0)

**Fachlich entschieden am 31.12.2026 um 18:03 MEZ.** Der Auftraggeber hat
„Ja, eigenes begrenztes Einzelrecht (empfohlen)“ gewählt. Eine persönlich
berechtigte Bürofachkraft darf für genau eine andere, bereits ausdrücklich
zugeordnete Person derselben Gesellschaft und Niederlassung eine konkrete
Checkliste mit ihren Pflichtunterlagen veröffentlichen. Eine gleich berechtigte
Bürofachkraft darf sie bewusst entziehen. Auch nach einem Entzug braucht jede
Veröffentlichung eine neue bewusste Bestätigung.

**Stand der Umsetzung.** Die Entscheidung klärt die Zuständigkeit im
[Vorentwurf](https://github.com/rygos/CraftOS/issues/349#issuecomment-8046077714).
Die Plantafel kann heute einen Auftrag zuordnen. Eine Veröffentlichung von
Unterlagen ist dort noch nicht möglich. Der folgende Entwurf beschreibt die
technische Grenze. Er führt kein Recht ein und genehmigt keine Aktivierung.

## Nächste Entscheidung zur Rechteverwaltung

Darf die Rechteverwaltung das persönliche Einzelrecht
„Auftragsunterlagen veröffentlichen und entziehen“ (Kennungsvorschlag
`fieldservice.checklists.publish`) für die manuelle Vergabe und den Entzug
vorbereiten, ohne es bereits für eine Fachaktion zu nutzen, Datenbankrechte
zu erweitern oder jemandem automatisch zuzuweisen?

Dieser technische Schritt ist noch offen. Sein Umfang lässt sich getrennt prüfen.

- Nur die persönlich angemeldete Mandantenverwaltung darf die Zuweisung
  einer anderen Person ändern. Der [bestehende Mitgliedervertrag](../api/PERMISSIONS-V1.md)
  ersetzt die gesamte Auswahl. Aktuelle Mitgliedschaft und erwartete
  Berechtigungsrevision müssen stimmen. Auch beim Entfernen, Sperren und
  parallelen Bearbeiten dürfen andere Zuweisungen nicht verloren gehen.
  Frühere Mitgliedschaften und erneuter Eintritt übernehmen keine Freigabe.
- [MemberPolicy](../../src/Modules/Identity/Infrastructure/PermissionModel.cs)
  bindet Mandant, Mitgliedschaft und Konto. Gesellschaft und Niederlassung
  sind darin nicht enthalten. Deshalb muss jede spätere Fachaktion beide
  Personen und den Einsatz erneut örtlich abgleichen. Eine Zuweisung in
  Identity allein belegt keine Zuständigkeit für eine Niederlassung.
- Kein Rollenbündel, Standardprofil, Team, Eigentümer- oder Administratorstatus,
  keine Selbstvergabe. Ein bloßer Eintrag in
  [PermissionNames](../../src/Modules/Identity/Contracts/Permissions.cs)
  genügt nicht. [ModuleActor.Can](../../src/BuildingBlocks/Contracts/Context.cs)
  berücksichtigt sonst allgemein den Eigentümer. Auch eine generische Momentaufnahme
  der Rechte darf die spätere Fachaktion nicht erlauben.
- Vorbild für die getrennte persönliche Vergabe und den Ausschluss aus Rollen
  ist [PermissionService](../../src/Modules/Identity/Infrastructure/PermissionService.cs).
  Die vier bestehenden `DirectTransferVote`-Rechte und ihre besonderen Nachweise
  bleiben ausschließlich der Monatszeitübergabe vorbehalten. Das neue Recht bekommt
  einen eigenen Zweck. Bestehende Rechte, Zuweisungen und Standardrollen bleiben
  unverändert. Die Verwaltung darf „zugewiesen“ zeigen, keine operative Freigabe.
- Abnahme dieses Schritts über die vorhandene Rechteverwaltung mit
  synthetischen Konten, realer Sitzung, erneuter Anmeldung und Rücklesen.
  Persönliche Vergabe und Entfernung müssen nachvollziehbar sein. Rollenzuweisung,
  Selbstvergabe und überholte Revision scheitern ohne Nebenänderung. Nach
  Wiederherstellung gelten dieselben Einschränkungen. Plantafel, DMS und App
  bleiben unverändert. Wenn die vorhandenen Speicherrechte dafür nicht ausreichen,
  endet dieser Schritt vor einer Erweiterung.

## Bestehende Verträge und fehlende Nachweise

| Quelle auf dem Prüfstand | Heute belegt | Grenze für die spätere Büroaktion |
| --- | --- | --- |
| [Plantafel](../../apps/web/src/BookedDispatch.tsx) und [Auftragsvertrag](../api/MOBILE-AUFTRAEGE-V1.md) aus [#496](https://github.com/rygos/CraftOS/pull/496) und [#499](https://github.com/rygos/CraftOS/pull/499) | `IMobileOrders.Preview` prüft Buchung und Aufgabe. `Change` ändert allein die persönliche Zuordnung. | Nur `headState = current` mit passender Revision kommt in Betracht. `none`, `withdrawn` und `replacement-required` sperren. Kein automatisches Zuweisen, Ersetzen oder Veröffentlichen. |
| [Geschützte Dispositionssicht](../../src/Modules/Scheduling/Infrastructure/Migrations/20261230010000_DispatchPreview.cs) und [Vorschau](../../src/Modules/Scheduling/Infrastructure/DispatchPreview.cs) | Die Sicht liefert nur `revision`, `withdrawn`, `matches_selected`. Der Kandidat enthält Mitarbeiter, Konto, Stand und Status. | Die Vorschau liefert keine Zuordnungs-ID und keinen dauerhaften Beleg. Für die exakte Bindung fehlt ein interner Nachweis des aktuellen Einzelstands aus Scheduling im Bürokontext. Keine Öffnung der Historie. |
| [Persönlicher Auftragskontext](P06-02-EXAKTER-AUFTRAGSKONTEXT.md) und [Verträge](../../src/Modules/Scheduling/Contracts/MobileOrders.cs) | `IMobileOrderCapture.WithExactOwnAssignment` ist ein interner, noch unregistrierter Lesevertrag ausschließlich für die eigene Sitzung. | Keine fremde Akteur-ID, nachgebildete Sitzung, Schreibaktion oder erneute Quellenabfrage in diesem Rückruf. Der Empfänger bleibt Ziel der Büroaktion. |
| [SiteChecklist](../../src/Modules/FieldService/Application/SiteChecklist.cs) und [Prüfregeln](P06-12-CHECKLISTEN.md) | `ChecklistVersion` und `Sheets` binden die Definition im Speicher. | Die verbindliche Quelle für unveränderliche Vorlagen- und Listenstände fehlt. Projektprüfpunkte, PDF-Vorlagen, Clientangaben und synthetische Freigabewerte ersetzen sie nicht. |
| [DMS-Fassungen](../api/DOCUMENTS-V1.md) und [Quellprüfung](../../src/Host/Web/DocumentTargets.cs) | Lesbare freigegebene, indizierte Einzelfassungen einschließlich weiterhin zulässiger älterer Fassungen. | Es fehlt der koordinierte interne Beleg für genau diese Fassungen. Keine allgemeine Dokumentenliste, keine Freigabe durch bloße Projektverknüpfung und kein zusätzlicher Dateizugriff. |

## Spätere Veröffentlichung und Entzug

Die folgenden Anforderungen beschreiben die Abnahme einer gesondert zu
genehmigenden Integration. Sie gehören nicht zur Einführung des Einzelrechts.

**Büro.** Die handelnde Person kommt aus der aktuellen persönlichen Sitzung.
Ihre aktive Mitgliedschaft und eindeutige eigene Personalzuordnung müssen zur
gebuchten Gesellschaft und Niederlassung im selben Mandanten passen.
Die [bestehende zentrale Disposition](../../src/Modules/HumanResources/Infrastructure/MobileWorkforce.cs)
ersetzt diese örtliche Bindung nicht. Keine Veröffentlichung an sich selbst.
Zusätzlich zum persönlichen Einzelrecht gelten alle zehn Rechte der Vorschau.

- Gemeinsame Leserechte sind `crm.customers.read`, `crm.properties.read`,
  `projects.directory.read` und `projects.orders.read`.
- Die Disposition benötigt außerdem `scheduling.mobile.assign`,
  `projects.directory.edit`, `scheduling.dispatch.read`, `scheduling.dispatch.edit`,
  `scheduling.resources.read` und `scheduling.resources.book`.

**Unterlagen.** Vor der Veröffentlichung muss die Bürofachkraft jede gewählte
Fassung selbst lesen dürfen. [DocumentService](../../src/Modules/Documents/Infrastructure/DocumentService.cs)
verlangt `crm.customers.read` und `documents.files.read` sowie eigene Erstellung,
persönliche Verantwortung oder eine für das Team markierte Datei mit bereits
wirksamem `documents.team.read`. Alle verknüpften Kunden-, Objekt-, Projekt-,
Baustellen- und gegebenenfalls Anlagenrechte gelten weiter. Kein Wechsel auf die
neueste Fassung. Weder eine neue Datei noch ein Dokumentbearbeitungsrecht ist nötig.

**Empfänger.** Die Büroentscheidung prüft die aktive persönliche Zuordnung.
Sie bestätigt keine Sitzung des Monteurs und verleiht keine Dokumentrechte.
Bei einer späteren Ausgabe prüft der Server in der tatsächlichen persönlichen
Sitzung des Empfängers erneut die [eigene unveränderte Zuordnung](../../src/Modules/Scheduling/Infrastructure/MobileOrderIndex.cs),
die vier gemeinsamen Leserechte, `scheduling.mobile.read`, `scheduling.personal.read`
und für jede exakte Fassung eigenständig sämtliche DMS- und Quellenrechte.
Fehlt ein einziger Nachweis, bleibt die Ausgabe gesperrt.

### Revisionsfolge im geschützten Verlauf

1. **Auswählen.** Das Büro sieht vor Bestätigung Person, Einsatz, Aufgabe,
   Listen- und Vorlagenstand sowie jede ausgewählte Dokumentfassung.
   Die Anzeige bindet die erwartete Zuordnungsrevision und getrennt davon
   die erwartete Publikationsrevision. Eine Vorschau schreibt nichts.
2. **Veröffentlichen.** Der Server bindet Mandant, Gesellschaft, Niederlassung,
   Empfängerkonto und Mitgliedschaft, Mitarbeiter mit Revision, Termin mit
   Buchungsrevision und Zeitfenster, tatsächlich gebuchte Gruppe falls vorhanden,
   Zuordnungs-ID und Revision, Kunde, Projekt mit Revision, Aufgabe, Arbeitspaket,
   Auftrag und Standort. Hinzu kommen Typ, IDs und Revisionen von Vorlage und
   Liste, unveränderliche Felddefinitionen und die vollständige Menge der
   Pflichtunterlagen mit Dokument-ID, Fassungs-ID, Nummer, Bytezahl und SHA-256.
   Keine frei ergänzten Anlagen oder vom Client bestätigten Prüfsummen.
3. **Bestätigen.** Pro persönlicher Zuordnung und Liste erhält jede Entscheidung
   eine eindeutige Revision mit Vorgänger, Aktion, Vorgangskennung, handelndem
   Konto und Mitgliedschaft sowie Serverzeit in UTC. Nur ein Nachfolger desselben
   Stands darf gültig werden. Erst nach dauerhafter Bestätigung „veröffentlicht“
   oder „entzogen“ anzeigen. Bei unklarem Ausgang zuerst den aktuellen Stand
   prüfen. Nur ein identischer, weiterhin letzter Vorgang derselben handelnden
   Mitgliedschaft darf nach erneuter Prüfung dieselbe Bestätigung liefern.
4. **Entziehen.** Eine weiterhin gleich berechtigte Bürofachkraft derselben
   Niederlassung darf auch die Veröffentlichung einer Kollegin zurücknehmen.
   Der Entzug übernimmt die exakten Bezüge des letzten aktiven Stands als
   neue Revision. Er öffnet keine Dokumentinhalte und ändert keine
   Einsatzzuordnung. Wie beim [Zuordnungsentzug](../api/MOBILE-AUFTRAEGE-V1.md)
   darf ein ausgeschiedener Empfänger oder stornierter Einsatz den Entzug
   nicht verhindern. Dafür fehlt noch ein geschützter Bezug auf die konkrete
   Publikation unabhängig von der aktuellen Kandidatenliste.
5. **Erneut vorlegen.** Ein Entzug, eine ersetzte Zuordnung oder eine entfallene
   Voraussetzung sperrt die Nutzung. Rückkehr, Wiedererteilung von Leserechten,
   erneutes Senden oder Wiederherstellung reaktivieren keinen gesperrten Stand.
   Unterbrochene Berechtigung muss erkennbar bleiben. Ist ihre Kontinuität unklar,
   bleibt die Nutzung gesperrt. Eine neue ausdrückliche Entscheidung prüft alle
   aktuellen Quellen und erzeugt eine neue Revision. Die Historie beweist den
   damaligen Vorgang und enthält keine wiederverwendbare Zugangsberechtigung.

**Konsistenz vor Aktivierung.** Die [Modulgrenzen](../architecture/MODULES.md)
bleiben erhalten. Scheduling belegt die Zuordnung, Documents die exakten
Fassungen und FieldService die verbindliche Liste und ihre Veröffentlichung.
Der Host führt die Nachweise unter der echten Büroidentität zusammen.
Vor dem verbindlichen Speichern müssen Sitzung, Rechte, Personal, Zuordnung,
Terminende, Projekt, Definition, Dokumente und Vorgänger gemeinsam aktuell sein.
Die Reihenfolge der Sperren mit allen betroffenen Schreibwegen nachweisen.
Der heutige [Download](../../src/Modules/Documents/Infrastructure/DocumentUploads.cs)
prüft über die Dokumentbezüge erneut CRM und Projekte. Er eignet sich weder
als verschachtelter Aufruf unter diesen Sperren noch als losgelöster
Vorabnachweis. Solange ein widerspruchsfreier Stand nicht belegbar ist,
darf keine Veröffentlichung bestätigt werden.

## Abnahmefälle für die spätere Integration

Nur synthetische Daten verwenden. Die Tabelle beschreibt das erwartete Verhalten.
Der [bisherige Browserfall](../../tests/e2e/dispatch-booked.spec.ts) deckt die
persönliche Zuordnung und ihren Entzug ab.

| Prüfung | Erwartung |
| --- | --- |
| Plantafel, gebuchte Gruppe A/B | „Zuordnung prüfen“, Aufgabe wählen, nur A zuordnen. Die Buchung von B bleibt bestehen. Erst eine zweite ausdrückliche Entscheidung veröffentlicht für A. Für B entsteht kein Publikationsstand. |
| Berechtigung und Sitzung | Jedes einzeln fehlende Recht, Selbstbezug, falsches Konto, neue Mitgliedschaft, andere Gesellschaft oder Niederlassung, unklare Personalbindung, API-Token und abgelaufene Sitzung verhindern die Aktion. Ein Rollenname oder eine zentrale Disposition genügt nie. |
| Sichtbare Fassungen | Zwei Pflichtdateien. Eine ausdrücklich gewählte ältere, weiterhin lesbare Fassung bleibt trotz neuerer Fassung exakt gebunden. Eine geänderte Auswahl verlangt neue Bestätigung. Fehlende, doppelte, zusätzliche, gesperrte oder nicht indizierte Fassungen verhindern die Veröffentlichung. Fehlendes Empfängerrecht sperrt die spätere Ausgabe. |
| Parallelität und Wiederholung | Zwei Bestätigungen gegen dieselbe Revision erzeugen höchstens einen Nachfolger. Einen gleichzeitigen Entzug, Rechte-, Sitzungs-, Personal-, Aufgaben- oder Fassungswechsel vor dem verbindlichen Abschluss prüfen. Kein gemischter Stand, keine doppelte Historie und kein Erfolg aus einer alten Vorschau. |
| Verlorene Bestätigung, danach Entzug | Büro A veröffentlicht die exakte synthetische Checkliste, sieht die Bestätigung aber nicht. Das gleich berechtigte Büro B liest den aktuellen Stand und entzieht bewusst. Erst danach trifft die Wiederholung von A ein. Sie erzeugt keine neue Revision. Die frische Abfrage zeigt weiter „entzogen“. Veröffentlichung durch A und Entzug durch B bleiben historisch unterscheidbar. Die frühere Bestätigung darf nie als aktuell aktive Freigabe erscheinen. Eine neue Veröffentlichung erfordert eine eigene bewusste Entscheidung. |
| Entzug und Neuvorlage | Eine zweite berechtigte Bürofachkraft entzieht für A auch nach Ausscheiden der ersten. A bleibt bei unveränderter Einsatzzuordnung zugeordnet. B erhält nichts. Alte Bestätigung, Rückkehr und neue Zuordnung beleben die Veröffentlichung nicht. |
| [Wiederherstellung](../operations/RECOVERY.md#offline-geräte) | Im isolierten Vollbackup und bei zeitpunktbezogener Wiederherstellung Revisionskette, Anzahl, Prüfsummen, eingeschränkte Laufzeitrechte und Mandantentrennung prüfen. Liegt die Sicherung vor einem Entzug, Ziel bis zum Abgleich mit dem letzten bestätigten Stand isolieren. Keine Freigabe aus dem Backup, keine Übernahme der Autorität in den selektiven Export. |

### Getrennte spätere Abnahme

Das geschützte Journal, dessen [Datenbankrechte und Wiederanlauf](../operations/DATABASE-MIGRATIONS.md),
die fehlenden Quellnachweise und der operative Bürozugang sind vor Umsetzung
gesondert zu klären. Eine Geräteausgabe ist eine eigene Entscheidung.
[OfflineOrderPacket.Compose](../../src/Modules/FieldService/Application/OfflineOrderPacket.cs)
setzt autorisierte Eingaben voraus. [#491](https://github.com/rygos/CraftOS/pull/491)
und [#504](https://github.com/rygos/CraftOS/pull/504) prüfen
[V1-Metadaten und geschützte Rücklesung](P06-02-METADATEN-V1.md).
Auch `interpretable` erteilt keine Berechtigung.

Für [A/B aus #267](https://github.com/rygos/CraftOS/issues/267#issuecomment-7994163965)
später denselben Auftrag auf dem tatsächlich gebundenen Gerät prüfen.
Im Fall A öffnet der Monteur eine vollständig gespeicherte, nach Commit aus SQLCipher neu gelesene
und interpretierbare Generation nach Prozessneustart offline. Im Fall B fehlt vor
dem dauerhaften Speichern eine Pflichtdatei. Dann bleibt „Offline verfügbar“
gesperrt. Kein automatischer Rückgriff auf frühere Pakete. Diese beiden
Downloadfälle sind unabhängig von den zwei Personen im Plantafeltest.

Die [Gerätefrist](https://github.com/rygos/CraftOS/issues/293) beträgt standardmäßig
72 verstrichene Stunden ab vertrauenswürdiger Online-Autorisierung und ist
konfigurierbar. Es gilt die früheste exklusive Grenze aus Gerätefreigabe,
Terminende und ausdrücklicher Paketfrist. Kein Neubeginn durch Abruf,
App-Neustart oder Restore. Bei unklarer Gerätestartkontinuität, bekanntem
Entzug oder Ablauf sperren und online neu autorisieren. Noch ungesendete Arbeit
bleibt verschlüsselt erhalten. Kein Download-, Schreib-, Abschluss-, Signatur-
oder Synchronisationsrecht durch die Büroentscheidung. Der
[Drei-Tage-Nachweis auf Android und iOS](../project/P06-MEILENSTEIN.md)
mit Prozessneustart am zweiten Tag und verlust- und doppelfreiem Abgleich,
P06-17 und die Entscheidung über den Parallelbetrieb bleiben offen.
