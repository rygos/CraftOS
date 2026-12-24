# P06-07 · Entwurf einer internen Material-Lese-Komposition

**Entwurf, nicht registriert und nicht implementiert.** Ausgangsstand
`0cc7ce4a46b26e8aee937101504e9422c8cbd5dd`. Der bestehende Fachkern
[`MobileMaterialIntents`](../../src/Modules/Inventory/Application/MobileMaterial.cs)
sowie die synthetische Flutter-Vorschau bleiben unverändert. Kein neuer
Endpunkt, keine DI-Registrierung, Rolle, SQL-Berechtigung, RLS-Ausnahme,
Buchung, Fehlmengenübermittlung oder Offline-Queue. Dieser Entwurf ist
kein Nachweis einer realen Materialfreigabe.

## Bestehender Sperrgraph für den eigenen Auftrag

Die aktuell vorhandene interne, noch nicht registrierte Schnittstelle
[`IMobileOrderCapture.WithExactOwnAssignment`](../../src/Modules/Scheduling/Contracts/MobileOrders.cs)
ist der Ausgangspunkt, nicht der öffentliche Auftrags-DTO. Der Callback
darf ausschließlich lesen, keine Quellenmodule erneut aufrufen, keine
Schreiboperation durchführen und keinen vorläufigen Treffer veröffentlichen.

1. `TenantGate.WithActor` / `TenantService.WithOwnMembership` hält den
   gemeinsamen Mandantensperrkontext; Mitgliedschaft und Gesellschaftszugang
   bleiben stabil. Verschachtelte Benutzung desselben TenantGate verwendet
   den bereits exakt gebundenen Actor, keine fremde Identität.
2. `MobileOrderSelection.Discover` ist ein kurzer Suchlauf: shared
   `craftos.schedule` (Schlüssel `tenant:N`), danach shared
   `craftos.personnel` (Schlüssel `tenant:N/company:N`). Ermittelt
   höchstens den exakten Zeiger der eigenen Zuweisung und endet **vor**
   dem folgenden CRM-/Projects-Sperrkontext.
3. `MobileOrderSource.WithSelection` →
   [CRM ActiveSiteSets.WithActiveSiteSets](../../src/Modules/CRM/Infrastructure/ActiveSiteSets.cs):
   ReadCommitted; aktive Kundenzeile `FOR SHARE`, dann shared
   `craftos.active_sites` (`tenant:N/customer:N`), Kunden sortiert.
4. [Projects SelectedTasks.WithSelectedTasks](../../src/Modules/Projects/Infrastructure/SelectedTasks.cs):
   ReadCommitted; shared `craftos.project_plan` (`tenant:N/project:N`),
   Projekte sortiert. Aktiver Plan, konkrete sichtbare und freigegebene
   Baustelle sowie Aufgabe/Arbeitspaket/Auftrag werden geprüft.
5. [Scheduling MobileOrderSelection.Resolve](../../src/Modules/Scheduling/Infrastructure/MobileOrderSelection.cs)
   / [MobileOrders.Scope](../../src/Modules/Scheduling/Infrastructure/MobileOrders.cs):
   ReadCommitted; erneut shared schedule, danach shared personnel.
   Eindeutige aktive eigene Person (gleiches Konto/Mitgliedschaft,
   Gesellschaft und Niederlassung), Zuweisung, Buchung, Besetzung, Freigabe,
   Projektstand und Abwesenheit unter den bestehenden Quellenlocks.
6. [OrderIndex.WithCapture](../../src/Modules/Scheduling/Infrastructure/MobileOrderIndex.cs)
   führt erst dann den begrenzten Lese-Callback aus. Anschließend erneute
   Sitzungsprüfung und nicht rückwärts laufende Zeit vor dem exklusiven
   Buchungsende. Rückgabe/Commits in umgekehrter Verschachtelung.

Kein Inventar-Lesezugriff darf den Auftragskontext anhand des Barcodes,
einer Auftragsnummer, eines freien Fahrzeug-/Baustellentexts oder einer
vermuteten Niederlassung nachbauen. Insbesondere im Callback **nicht**
`WarehouseSources.Order`, Projects, CRM oder Scheduling erneut aufrufen.

## Geplanter ausschließlich lesender Resolver

Ein später separat geprüfter interner Resolver erhält das unveröffentlichte
`OwnMobileOrderCapture` aus genau diesem Callback, eine explizit ausgewählte
exakte Lager-/Platzposition und eine manuelle Barcode-/QR-Zeichenfolge.
Kein automatisches Lager, kein alternatives Lager/Platz, keine URL-Aufrufe.
Ohne exakte Position oder bei fehlendem Nachweis ergibt sich
`Unavailable`. Fahrzeug-/Baustellen-`Warehouse.Assignment` ist derzeit
ein freier Text und kein Auftrags- bzw. Fahrzeug-Fremdschlüssel.

1. Persönliche Sitzungsidentität und alle vorhandenen Auftragsleserechte
   bleiben Voraussetzung: `scheduling.mobile.read`,
   `scheduling.personal.read`, `crm.customers.read`,
   `crm.properties.read`, `projects.directory.read`,
   `projects.orders.read`. Zusätzlich ausschließlich bestehende
   `inventory.stock.read` und `catalog.products.read` und die
   Gesellschaftsbindung aus `StockBook.Scope('read')`. Keine Rechte
   aus der Auftragszuweisung, dem Barcode oder aus anderen Funktionen
   ableiten.
2. [StockBook.Scope](../../src/Modules/Inventory/Infrastructure/StockBook.cs)
   / [RunScoped](../../src/BuildingBlocks/Persistence/ModuleTransactions.cs):
   vorhandener RepeatableRead-Transaktionspfad mit exakt Mandant,
   Actor, Mitgliedschaft, Operation und Gesellschaft. Aktueller eigener
   positiver `WarehouseGrant` (genau user+membership+warehouse,
   `read` oder `book`, Revision > 0) für die konkrete Niederlassung
   des Auftrags. Kein mobiler Manager-/Owner-Bypass, kein Altbestand
   ohne strukturiertes Lager. RLS unverändert; die gezielte Überprüfung
   ist enger als allgemeines `Visible`/Lagerverzeichnis. Lager und Platz
   müssen exakt zueinander und zur Niederlassung passen.
3. Bestehende Lese-Reihenfolge Inventory → Catalog beibehalten (siehe
   [CountScan.FindLabel](../../src/Modules/Inventory/Infrastructure/CountScan.cs)
   / `StockArticles.Identify`), aber **nicht** den Inventur-Endpunkt
   verwenden: der verlangt andere Inventurrechte und liefert nicht
   den Auftragspin. Catalog-Lesetransaktion nur unter bestehenden
   `catalog.products.read`-Rechten. Alle exakten Labeltreffer innerhalb
   des Mandanten vor Lagerrechtefilterung ermitteln; Catalog erzwingt
   eindeutige tenant+barcode/QR-Indizes und tenant-bezogene RLS.
   [Variants.Identify](../../src/Modules/Catalog/Infrastructure/Variants.cs)
   mit `requiredVariant:null` prüft die Stilllegung nicht und
   `StockArticles.Identify` reduziert den Treffer ohne Produktrevision.
   Deshalb später eine kleine interne Catalog-Projektion aus einem
   einzigen Lese-Snapshot: genau `MarkView`, aktive Variante, Produkt-ID
   und Katalogrevision; keine Ersatzartikel, keine breite Produktansicht.
4. Genau ein StockAccount für den exakten Lagercode und die aktive
   Variante (bestehender Unique-Index), Produkt-ID und kanonische Einheit
   prüfen. Aktuelle Bestandsrichtlinie/Revision, Journal-Sequenz und
   Tracking-Revision (0 nur bei festgestellter Abwesenheit der Trackingregel),
   unveränderliche Serien-/Chargenreferenz entsprechend Label/Tracking.
   Freie Kontomenge = eigener Journalbestand (Konsignation/Rückgabe
   gemäß bestehenden Regeln ausnehmen) minus gebundene Mengen.
   Freie Menge des exakten Platzes/Serien-/Chargentupels = dessen eigener
   Bestand minus dessen MaterialHold-Summe (vgl.
   [MaterialTracking](../../src/Modules/Inventory/Infrastructure/MaterialTracking.cs)
   und `CheckTagBalance`, Initialplatzregel beachten). Beide aus demselben
   autorisierten Inventory-Snapshot, kein Rückschluss aus der Sequenz
   allein, keine Lieferanten-/Konsignationsdaten. Negative, widersprüchliche
   oder unklare Menge verweigern; Null nur bei vollständig nachgewiesener
   exakter Position. Keine stillen Teilmengen oder Rundung.
5. Nur die vollständige exakte Belegung von `MaterialAssignment` und
   `MaterialPin` darf an `MobileMaterialIntents.Resolve` gehen.
   `MayConsume=false`, `MayReportShortage=false`; kein Verbrauchs-
   oder Fehlmengenrecht aus Lese-, Buchungs- oder Einkaufsrechten herleiten.
   Keine Speicherung, Reservierung, Bestellung, Produktivbuchung oder
   Serverquittung.

## Kohärenz- und Sperrgrenzen

Die bestehenden Inventory-Schreibpfade serialisieren mit exklusivem
`craftos.purchase` (`tenant:N/company:N`; `LockSupply`), auch die
relevanten Purchasing-Operationen verwenden diese Sperre. Der
Inventory-Lesepfad verwendet **keine** solche advisory lock. Dieser Entwurf
führt keine neue shared/exklusive gemeinsame Sperre ein und ändert keinen
Sperrpfad. Eine solche Ergänzung innerhalb der Auftragssperren benötigt
separaten vollständigen Abgleich insbesondere mit Purchasing/Inventory/
Catalog-Schreibpfaden und tatsächliche PostgreSQL-Parallelitätstests,
nicht die Annahme eines gefahrlosen Lock-Graphen.

Catalog und Inventory besitzen getrennte DB-Transaktionen. Ein
RepeatableRead-Snapshot pro Modul ist kein gemeinsamer atomarer
modulübergreifender Schreibbeleg. Wenn aus den vorhandenen aktuellen
Lese-Snapshots die exakte kohärente Bestandsrichtlinie, Label-/Katalogrevision
und Freigabe nicht hinreichend nachweisbar sind, **Unavailable** statt
eines Pins. Eine Ausgabe wäre höchstens eine begrenzte zeitgestempelte
Lese-Beobachtung, kein langlebiger Zugriffs- oder Bestandsnachweis.
Die Auftragssperren und abschließende Sitzungsprüfung dürfen nicht
umgangen werden. Kein Produktivpfad bis Kohärenz, Lock-Reihenfolge
und Rechteprüfung separat nachgewiesen sind. Keine transitive neue
DB-/RLS-Berechtigung, kein Security-Definer, kein höher privilegierter
Actor oder fremde Sitzung.

## Vorgesehene Prüfungen vor einer späteren Implementierung/Registrierung

Synthetische PostgreSQL-Fälle: exakte eindeutige Zuordnung und Barcode/QR;
fremde/entzogene Mitarbeiter-/Niederlassungs-/Auftrags-/Projektfreigabe;
fremder Lagergrant, fehlender expliziter Grant auch beim Owner/Manager,
falscher Platz oder unstrukturierter Altbestand; stillgelegte Variante,
unpassendes Produkt/Label, mehrdeutiger oder unbekannter Treffer; exakter
Serien-/Chargenbezug, Zell-/Kontofreiheiten und Reservierungsänderung ohne
Bestandssequenzwechsel; negative/unklare Mengen; parallel entzogenes Recht,
geänderte Projekt-/Personal-/Lager-/Katalog-/Bestandsrichtlinienrevision,
Sitzungsablauf, Sperrinversion und Konflikt. Keine SQL-Writes und keine
Rollen-/Rechteänderung. Die tatsächliche PG-Ausführung erfolgt erst nach
eigenständiger Implementierungs- und Sicherheitsprüfung. Die spätere
fachliche Zustellung muss den gesamten aktuellen Stand und die gesondert
freigegebenen Aktionsrechte erneut unter geeigneten Sperren prüfen.
