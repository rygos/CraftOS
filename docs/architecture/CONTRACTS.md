# Modulübergreifende Verträge

P00-04 · Die unten aufgeführten Verträge sind Entwürfe. Ab P01-01 verwendet die [Mandanten-API](../api/TENANCY-V1.md) die separaten [Tenancy-Verträge v1](../../src/Modules/Tenancy/Contracts/Tenants.cs). Die API kennt keine Tenancy-Entities. Der Host registriert die Implementierung und liefert pro Anfrage den geprüften Akteur.

## Form des Vertrags

Provider veröffentlichen schmale Commands und Queries in `Contracts` mit namentlicher Version, stabilen IDs und transportneutralen DTOs. Der Empfänger verwendet seinen verifizierten Mandantenkontext und prüft Objekt-/Feldrechte und Gesellschaft. Aufrufe liefern einen eindeutig typisierten Erfolg oder Fehler; keine EF-Entities, `IQueryable`, Lazy-Loading-Objekte, Verbindung, Transaktion oder Storage-Schlüssel über die Modulgrenze geben. REST wird später in OpenAPI angegeben, nicht aus Tabellen und nicht durch unverarbeitete Innenmodelle generiert.

Die erste produktübergreifende [CRM-Referenzabfrage](../api/PROPERTIES-V1.md#gemeinsamer-stammdatenbezug) verbindet Vertrieb und Kundendienst unabhängig über `IPropertyReferenceReader` mit Kunden und Immobilien. Die Assembly-Prüfung begrenzt beide Konsumenten auf `CraftOS.CRM.Contracts`.

Die [Kundenhistorie](../api/ACTIVITIES-V1.md) wird im Host über versionierte Abfragen aus CRM, Projects und Communication zusammengestellt. Das Kundenportal liest vor jeder Freigabe die Auftragsreferenz aus Projects und prüft den Kunden über CRM. Alle drei Fachmodule führen eigene Schemata. Die Auswertung im CRM-Client nutzt das Portal-Lesemodell. Keine direkte Abhängigkeit des CRM von den Quellen.

Die [Projektakte](../api/PROJECTS-V1.md) liest Immobilien und Geschäftspartner aus CRM und übernimmt Kostenquellen über Sales.Contracts. Der Host verbindet Mitgliedschaften, Anzeigenamen und die Unternehmenskonfiguration über `IProjectSources`. Für Projektdokumente prüft der Host zusätzlich die Baustellensicht über das Projektverzeichnis. Die Dokumente bleiben in Documents. Eine ausdrücklich zugestellte [Auftragsbestätigung](../api/ORDERS-V1.md#bestätigung-und-bereitstellung) liegt als eigene an die einzelne Freigabe gebundene Kopie bei CustomerPortal. Druck und Zugang laufen über Verträge.

Projects führt [Phasen, Vorgänge und Fristen](../api/PROJECTS-V1.md#terminplan) im Journal der Projektakte. Der [Vertrag für interne Aufgaben](../../src/Modules/Communication/Contracts/InternalTasks.cs) gehört Communication. Der Host ermittelt über `ITaskDirectory` die aktiven Personen aus Tenancy und Identity. Die Nachricht verbleibt in Communication. Eine Zuweisung überträgt keine Leserechte und erzeugt keinen Projektvorgang.

Für die [Auftragsumwandlung](../api/ORDERS-V1.md) liest Projects ausschließlich den V1-Vertrag [IAcceptedOffers.OrderSource](../../src/Modules/Sales/Contracts/AcceptedOffer.cs) aus Sales. Er verlangt Mandant, Gesellschaft, Angebots-ID und Revision. Die aktuelle Umsetzung liefert die annehmende Entscheidung als Referenz, eine gewählte Variante, Kundendaten, Anschriften und Nettobeträge. Unterschrift und interne Kalkulation bleiben bei Sales. Die Steuerangaben aus dem weitergehenden Entwurf unten sind noch offen. Das CRM liefert nur den geprüften Kundenkontext. Die Auftragsanlage schreibt ausschließlich in Projects.

Der [Artikelstamm](../api/CATALOG-V1.md) gehört Catalog. Documents führt die Mediendateien und AssetManagement die Einbaupositionen. Die Version der Vertragsobjekte liegt jeweils im Namensraum Contracts.V1. Der Host verbindet diese über die Katalog-ID. AssetManagement liest die Immobilienreferenz aus dem CRM-Vertrag. Der gemeinsame Kontext in BuildingBlocks enthält ausschließlich geprüfte Akteure, Rechteprüfung, Fehler und Transaktionsrahmen. Jede Transaktion bleibt einem Modul zugeordnet.

| Entwurf (nicht implementiert) | Consumer → Provider | Schlüssel und lesbares Ergebnis | Invariante |
| --- | --- | --- | --- |
| `Sales.GetAcceptedRevision.v1` | Projects → Sales | `quotationId` plus exakte `revisionId`; unveränderliche fachliche Angebotsgrundlage inkl. Währung, Preis-/Mengen-/Steuer-Snapshots und Annahmenevidenz im erlaubten Umfang | Nur angenommene, zum Event und Scope passende Revision; keine Auflösung auf „neueste Revision“. |
| `Projects.GetBillableBasis.v1` | Billing → Projects | `projectId` und konkrete freigegebene Abrechnungsgrundlage; Basisversion, Leistungen und Prüfreferenzen | Billing entscheidet und versioniert eigene Rechnung, Projects besitzt die Leistung und Freigabe. |
| `Billing.GetIssuedInvoice.v1` | Accounting → Billing | `invoiceId`; unveränderliche Beleggrundlage im erforderlichen Umfang, u. a. Gesellschaft, Belegnummer, Bewertungsbeträge, Steuerinformationen und Belegreferenz | Keine Entwürfe. Accounting prüft die Buchungsregeln, Konten, Zeit und die bereits vorhandene Belegbuchung. |
| `Catalog.GetArticleSnapshot.v1` | Sales/Purchasing/Inventory → Catalog | Konkreter Artikel mit Version oder für den Abruf zulässigem Gültigkeitsstichtag; identifizierende Einheiten/Produktdaten als Snapshot | Bestände bleiben in Inventory, historische Belege behalten ihre eingefrorenen Werte. |

Die Berechtigungsprüfung setzt keinen frei übergebenen Scope voraus. Wenn der Katalog noch keinen passenden versionierten Vertrag bietet, wird keine neue Abhängigkeit durch einen Tabellenzugriff „überbrückt“. Cross-Context-Reads sind schmal, zeitlich begrenzt und bei großen Selektionen stapelbar. Paginierung oder projektübergreifende Aggregation folgt einer autorisierten Projektionsstrategie, nicht beliebigen Browser-IDs.

## Writes, Fehler und Versionierung

- Beispielkette: Der Host ruft nach serverseitiger Prüfung `Sales.AcceptQuotation.v1` auf. Sales registriert genau diese Annahme mit einer lokalen Transaktion. Ein späterer Projects-Handler verarbeitet das [Faktum](../api/events/catalog.v1.json), lädt ggf. den freigegebenen Snapshot und führt eine **eigene** Transaktion aus. Bei unterschiedlichen Zuständen ist der Prozess „Angebot angenommen, Auftrag noch nicht übernommen“ sichtbar.
- Eingabe- und Geschäftsfehler sind unterschieden, ebenso konkurrierende Versionskonflikte und temporäre Infrastrukturfehler. Ein abgelehnter Scope darf für einen unberechtigten Aufrufer keine zusätzliche Existenzinformation über andere Mandanten verraten. HTTP-Fehlerabbildung und Timeout-Policy werden mit dem ersten Host konkretisiert.
- Ein wiederholbarer oder finanziell wirksamer Command arbeitet mit einer stabilen fachlichen Kennung und aussagekräftigem Wiederholungsverhalten. Scope, Operation und Request-Inhalt sind Teil der Idempotenzprüfung; dieselbe Kennung für abweichende Eingaben wird nicht als bereits erfolgreicher Command akzeptiert. Automatische Retries nur für idempotente Operationen und klar definierte technische Fehler, niemals für fachliche Ablehnungen.
- Inkompatible Änderungen benötigen einen neuen Versionsvertrag, Kompatibilitätszeitraum, Verbraucherplan und Tests. Geld und Mengen bleiben semantisch dezimal mit festgelegter Rundung und expliziter Einheit/Währung; das Transportformat wird getrennt entschieden. Dokumente erhalten Referenzen statt Byte-Inhalt oder global nutzbarer Links.

## Vertragsänderungen am Auftrag

[Projects](../api/CONTRACTS-V1.md) führt Vertragsstände und Einbehalte als fortlaufendes Journal je Auftrag. Sales liefert bei der Anlage aus einem Angebot die angenommene Variante. CustomerPortal prüft die aktive Zuordnung zum Empfängerkonto und hält während der Verarbeitung eine geteilte Sperre auf die Freigabe. Der fachliche Schreibvorgang bleibt bei Projects. Die Portalantwort belegt exakt den vorgelegten Vergleich. Interne Prüfungen, Freigaben und Zahlungsnachweise gehen nicht in das Portal. Die Abstimmung mit der [Projektplanung](../api/PROJECTS-V1.md#terminplan) bleibt ein eigener Vorgang.

## Ausgangsrechnungen

[Billing V1](../api/BILLING-V1.md) verwendet für den aktuellen Auftragsfall `IOrderContracts.Contract` und die bestätigten Positionen des letzten Vertragsstands. `ICustomers.Read` und `ICustomers.Addresses` bestimmen den Rechnungsempfänger und die ausgewählte Anschrift einschließlich ihrer Revisionen. Der Host übergibt die Gesellschafts-IDs und Namen aus der geprüften Mitgliedschaft. Die Billing-Anwendung hat ausschließlich Verträge als Referenzen. Ihre Infrastruktur verwaltet die eigenen Tabellen und stellt den Beleg aus. Der PDF-Drucker im Host erhält den fachlichen Beleg über `IInvoicePrinter`.

Abfragen der fremden Module und der Schreibvorgang in Billing erfolgen über getrennte Modultransaktionen. Der Vorgang vergleicht den geladenen Quellstand mit dem Entwurf und prüft unmittelbar vor der Übernahme den im Rechnungsmodul freigegebenen Empfänger- und Regelstand. Die Sperre der Nummernvergabe erstreckt sich auf Billing. Eine verteilte Transaktion über alle Fachmodule besteht nicht. Der spätere Accounting-Vertrag und eine weitergehende projektbezogene Abrechnung bleiben getrennte Aufgaben.

[Teil- und Schlussrechnungen](../api/PROGRESS-BILLING-V1.md) bleiben innerhalb derselben Billing-Akte. Das Zahlungsjournal bindet einen belegten Eingang über Gesellschaft und Mandant an genau eine Ausgabe. Die API trennt den veränderlichen Stand des Auftragskontos von den zum Ausstellungszeitpunkt eingefrorenen Werten. Änderungen an Kundendaten, Verträgen und Eingängen dürfen keine bereits ausgestellte Rechnung umschreiben. Einbehalte und Sicherheiten aus Projects bleiben getrennt. Es wird keine Buchung an Accounting gesendet.

Die [Steuerprüfung V1](../api/TAX-RULES-V1.md) ergänzt die bestehenden Regel- und Belegverträge in Billing. Neue Angaben sind bei Altbelegen ausgelassen, damit vorhandene Prüfwerte und Wiederholungskennungen stabil bleiben. Der Vertrag bestimmt die Positionen, Billing berechnet die Steuergruppen. Weder CRM noch der Auftragsdienst verändern die steuerliche Zuordnung.

[Elektronische Rechnungen V1](../api/ELECTRONIC-INVOICES-V1.md) trennt den unveränderlichen Beleg vom zusätzlichen Dateiformat und dem Eingang beim Käufer. Billing hält die Geschäftsdaten und archivierten Bytes. Der Host verbindet über `IElectronicFiles` die Dateiprüfung und die isolierte Dokumentverarbeitung. Der Einkauf erhält nur die explizit übergebenen Bestellbezüge. Eine automatische Buchung und ein direkter Tabellenzugriff auf fremde Module sind nicht vorgesehen.

[Rechnungskorrekturen](../api/CORRECTIONS-V1.md) bleiben innerhalb der Billing-Akte. Referenzen verknüpfen die neuen Belege mit ihren unveränderten Quellen. Korrigierte Positionsbeträge wirken nur auf die Rechnung. Das Vertragsmodul und der Kundenstamm bleiben unverändert. Die Übergabe an die Buchhaltung nutzt getrennte Belege und ihren nachvollziehbaren Zusammenhang.

[Zahlungskonto V1](../api/PAYMENTS-V1.md) trennt den ausgestellten Betrag vom offenen Rest. Billing führt bestätigte Zahlungsvorgänge und Mahnstufen. Die Host-Komponente erzeugt den QR-Code aus dem geprüften Zahlungsauftrag. Testantworten beziehen sich auf einen bestimmten Beleg und eine einzelne Anfrage. Finanzbuchhaltung, Kundengeld und produktiver Kassenbetrieb bleiben außerhalb dieses Vertrags.

[Leistungsverzeichnisse V1](../api/GAEB-V1.md) liegen bei Sales. Vorschau, bestätigter Import, fortgeschriebenes Aufmaß und Ausgabe verwenden dieselbe geprüfte Gliederung. Das Dashboard übernimmt die Positionen nur auf ausdrückliche Auswahl in eine neue Variante. Ein gespeicherter Angebotsstand bleibt vom weiteren Aufmaß unabhängig.

## Projektabnahmen

[Projects](../api/ABNAHMEN-V1.md) verantwortet Umfang, Protokoll, Mangelverlauf und Fristbezug. Der Host löst die aktuelle Teamversion über den Vertrag von Documents auf und schützt die Unterschrift. Die Verbindung zur Ablage erfolgt über Kunde, Immobilie, Projekt, Dokument, Version und Prüfsumme. Die Fachmodule schreiben weiterhin ausschließlich ihre eigenen Daten.

## Lieferanten und Artikelnummern

[Purchasing V1](../api/PURCHASING-V1.md) führt die mandantenweite Nummer, Stammdaten und die je Gesellschaft getrennten Vertrags- und Bewertungsverläufe. Das öffentliche Katalogformat `CatalogNumber` normalisiert Lieferantenschlüssel und Artikelnummern. Über `IProductCatalog.Find` liest Purchasing nach eigener Berechtigungsprüfung genau den Treffer für Schlüssel und Lieferantenartikelnummer. Der Katalog prüft den Zugriff erneut. Die beiden Modultransaktionen sind getrennt. Es gibt weder einen schemaübergreifenden Fremdschlüssel noch eine Kopie der Artikelpflege.

## Bedarfe, Bestellungen und Testpostfach

[Bestellungen V1](../api/BESTELLUNGEN-V1.md) liest Lieferantenartikel über Catalog und offene Projektmaterialien über `IProjectWork`. Bei der Übernahme hält Purchasing die ausgewählte Position mit Projektstand, Artikelzuordnung, Lieferant, Menge und Einheit fest. Ein Bedarf kann nur einer Bestellung zugeordnet sein. Die Betragsfreigabe bezieht sich auf eine konkrete Fassung. Der lokale Testadapter legt den Sendebeleg und das zugehörige Ereignis in derselben Transaktion an. Integrationsanbieter, Lagerbewegungen und Verbindlichkeiten führen ihren jeweiligen Fachstand getrennt.

## Bestandsführung und Bedarfsermittlung

[Inventory](../../src/Modules/Inventory/Contracts/StockLevels.cs) führt Schwellenfassungen und das Mengenjournal je Mandant, Gesellschaft, Lager und Variante. Die Artikelreferenz stammt aus Catalog. [Purchasing](../../src/Modules/Purchasing/Contracts/Replenishment.cs) ermittelt über `IStockBook` den Saldo und ergänzt ausschließlich Mengen aus eigenen Bedarfen und Bestellständen. Die Mengenregel liegt bei Inventory. Das Modul erhält keine Preise oder Lieferantenkonditionen.

Beide Seiten nutzen dieselbe transaktionsgebundene Sperre pro Mandant und Gesellschaft für Bestandsänderungen, die Ermittlung und die Bedarfsübernahme. Beim verschachtelten Leseaufruf bleibt die bereits geprüfte Mitgliedschaft für denselben Benutzer und Mandanten aktiv. Der aufgerufene Dienst prüft seine eigenen Berechtigungen und setzt den Datenbankkontext in seiner eigenen Transaktion. Die gespeicherte Bedarfsherkunft verweist auf Lagerkonto, Bewegungssequenz und Schwellenfassung. [Schnittstelle und Rechenweg](../api/BEDARFSERMITTLUNG-V1.md).

## Lagerstruktur

[Inventory](../../src/Modules/Inventory/Contracts/Warehouses.cs) führt Lager, Orte, Plätze, Zuordnungen und Mengen. Der [Host](../../src/Host/Web/WarehouseSources.cs) liest Niederlassungen über Tenancy, aktive Gesellschaftsmitglieder über Tenancy und Identity und den Lieferanten über Purchasing. Ein Konsignationszugang gleicht dessen Nummer mit dem Artikel im Catalog ab. Änderungen am Lieferanten und die Buchung teilen die Lieferantensperre. Bei Bedarf beider Sperren wird zuerst der Gesellschaftsbestand gesperrt. Die Standortangabe für Fahrzeug oder Baustelle ist eine Bezeichnung.

Ältere Buchungen bleiben unverändert. Die Abfrage ordnet sie dem Erstplatz des registrierten Kürzels zu. Der Lagerbestand entsteht aus den eigenen Mengen, Lieferantenware wird getrennt geführt. Ein Eigentumswechsel hat genau eine Quelle im Journal. Die [Lager-API](../api/LAGERSTRUKTUR-V1.md) trennt Lagerzuordnung, Rollenrechte, Lieferantensicht, Pflege des Gefahrstoffeintrags sowie Entscheidungen über Information und Platz.

### Materialbewegungen

Projects prüft den Auftrag beim Kunden, der Host die Gesellschaft. Inventory speichert am Vorgang die Kennungen und die damalige Auftragsnummer. Der [Journalvertrag](../api/BESTANDSBEWEGUNGEN-V1.md) liefert Lager- und Auftragsbezüge entsprechend den aktuellen Rechten. Er hält die Bestandsbewegungen, Mengenbindungen und Einstandspreise getrennt. Umlagerungen und Rücknahmen tragen die Mengenanteile der Ursprungsbelege weiter. Preisrevisionen werden über diese Belege aufgelöst. Die Stichtagsabfrage bewertet ausschließlich Eigenbestand. Reine Reservierungen ändern die verfügbare Menge und damit die Bedarfsermittlung.

[Reservierung und Bereitstellung](../api/RESERVIERUNGEN-V1.md) führen zwei Mengen auf demselben Lagerkonto. Inventory prüft bei jedem Schritt den aktuellen Auftrag über Projects. Die Ausgabe schreibt den Abgang, seine Herkunftsanteile, den Auftragsbezug und die Verringerung beider Teilmengen in einer Transaktion. Eine spätere Restmaterialrücknahme ist ein eigener Vorgang.

Beim [Wareneingang](../api/WARENEINGANG-V1.md) führt Purchasing Zusagen, angelieferte Mengen und Prüfergebnisse je Bestellposition. Über [IInboundStock](../../src/Modules/Inventory/Contracts/InboundStock.cs) liefert Inventory passende Plätze und bereits gebuchte Zugänge. Eine endgültige Freigabe erlaubt einen eigenen Aufruf mit stabiler Buchungskennung. Purchasing beendet vor diesem Aufruf seine Transaktion. Inventory prüft Ziel und Bestandsregeln erneut und führt je Kennung höchstens eine Bewegung aus. Nach einem Verbindungsabbruch kann der Beleg erneut gelesen und ein ausstehender Zugang mit denselben Daten übernommen werden.

Bei der [Inventur](../api/INVENTUR-V1.md) löst die Anwendungsschicht von Inventory den Code über die Katalogschnittstelle zu einer Variante und gegebenenfalls einer Seriennummer oder Charge auf. Das Lager prüft die Zuordnung zum Konto und Platz bei der Erfassung erneut. `IStockCounts` liefert die Historie mit den zulässigen Aktionen. Freigabe und zugehörige Lagerbewegung werden in derselben Transaktion geschrieben.

Bei [Retouren](../api/RETOUREN-V1.md) bindet Purchasing jede Reklamation an genau eine Lieferscheinzeile. Ohne Einlagerung ist ein Schritt in Purchasing der Rücksendenachweis. Bei gebuchtem Zugang übergibt Purchasing dagegen die internen Schlüssel für Zugang und Rücksendung an [Inventory](../../src/Modules/Inventory/Contracts/InboundStock.cs). Unter der gemeinsamen Beschaffungssperre prüft Inventory über eine Rückfrage an Purchasing, ob der Vorgang noch offen ist. Erst dann darf die Bewegung die ursprüngliche Menge und deren Wertanteil vermindern. Der Abgang selbst ist der Nachweis. Nach Unterbrechung kann Purchasing den Stand erneut lesen, ohne eine zweite Bestätigung schreiben zu müssen. Gutschrift und unabhängige Entscheidung bleiben in Purchasing.

## Fahrzeug- und Baustellenlager

[Nachfüllung V1](../api/NACHFUELLUNG-V1.md) bleibt im Modul Inventory. Ein Vorschlag ist eine berechnete Ansicht ohne Buchung und ohne eigenen Datensatz. Bei der Bestätigung prüft Inventory die Quell- und Zielbestände, beide Schwellenstände, Kennzeichen und Freigaben unter derselben Sperre wie andere Umlagerungen. Die Zuordnung zu einem Fahrzeug oder einer Baustelle verleiht kein Lagerrecht. Es entsteht kein Bestellbedarf in Purchasing.

## DATANORM 4 und 5

Der [Integrationsadapter](../api/DATANORM-V1.md) liest die Dateibytes ohne Datenbankzugriff. Der Host verbindet das Ergebnis mit den gewählten Konditionen und einem zeitlich begrenzten Nachweis der Vorschau. Catalog erhält über `ICatalogTransfers.ImportSupply` die Artikel, eine Lesefunktion für den Lieferanten aus Purchasing und eine Freigabefunktion. Die Prüfung der Lieferantenfassung erfolgt unter der gemeinsamen Lieferantensperre. Catalog schreibt Artikel, Preisbasis und Preisfassungen in einer Transaktion. Purchasing erhält keine Schreibzugriffe auf den Artikelstamm.

## IDS Connect

Der [Warenkorbadapter](../api/IDS-CONNECT-V1.md) liest das XML ohne Datenbank- oder Netzzugriff. Der Host verbindet den konfigurierten Shop mit einer zeitlich begrenzten Sitzung. Die öffentliche Rückgabe kann nur einen ungeprüften Warenkorb hinterlegen. Für den Artikelabgleich verwendet Purchasing über `ICartIntake` die vorhandenen Leseverträge von Catalog. Beim Bestätigen liest Purchasing die Zuordnung erneut und speichert die offenen Bedarfe zusammen in einer Transaktion. `DemandLine.ShopSource` hält die Herkunft und ursprüngliche Preisbasis. Bestellfreigabe und Versand liegen weiterhin beim [Bestellprozess](../api/BESTELLUNGEN-V1.md).

## Preis und Verfügbarkeit

[Purchasing](../../src/Modules/Purchasing/Contracts/PriceInquiries.cs) ermittelt den offenen Bedarf der Gesellschaft oder die freie Menge. Catalog liefert Artikel, Variante, Bezugsnummern und Preisbasis. Der Host löst das Konto je Mandant, Gesellschaft und Lieferant auf. Die [Integrationskomponente](../../src/Integrations/Tabular/WholesalePrices.cs) übersetzt zwischen den Typen des vereinbarten HTTPS-Profils und der Gegenstelle. Kontodaten bleiben außerhalb der Einkaufs-API.

Die parallelen Aufrufe laufen außerhalb der Datenbanktransaktion. Vor der Antwort liest Purchasing Berechtigungen und Zuordnungen erneut. Der [Vergleich](../api/PREISABFRAGE-V1.md) verändert weder den Preisstamm noch den Bedarf, die Bestellung oder den Lagerbestand. Es gibt kein Schreibereignis.

## Lieferantendienste

Die [Integration](../../src/Integrations/Tabular/TradeAdapters.cs) besitzt die versionierten Nachrichtenprofile. Der [Host](../../src/Host/Web/TradeDesk.cs) wählt je Mandant, Gesellschaft und Lieferant die [freigegebene Testverbindung](../operations/LOCAL-BACKEND.md#lieferantendienste). Er liest Artikel, aktive Bezugsquellen und Preisbasis ausschließlich über Modulverträge. Ein kompatibler externer Adapter lässt sich unabhängig aktualisieren. Die Fachmodule erhalten weder Endpunkte noch Zugangsdaten.

Produktunterlagen und Verzeichnisauskünfte sind flüchtige Ansichten. ELDANORM und BMEcat nutzen den bestehenden [Katalogimport](../../src/Modules/Catalog/Contracts/Transfers.cs) mit Vorschau und atomarer Bestätigung. UGL, OCI und xi:opd liefern [Warenkorbpositionen](../../src/Modules/Purchasing/Contracts/ShoppingCarts.cs). Erst nach erneuter Prüfung übernimmt Purchasing die Bedarfe mit Herkunft und Referenz.

Der [Bestellvertrag](../../src/Modules/Purchasing/Contracts/PurchaseOrders.cs) kapselt den Testversand und das Anhängen eines Antwortnachweises. Nach dem Netzaufruf prüft der Einkauf Berechtigung, Fassung, Lieferantenstand und Ereignisfolge erneut. Die Leseregel für `purchasing.reply` begrenzt die Lieferantenrevision auf den Lieferanten der konkreten Bestellung innerhalb der Gesellschaft. Die [EDI-Antwort](../api/LIEFERANTENDIENSTE-V1.md#edifact-am-bestellvorgang) ergänzt den unveränderlichen Verlauf. Ein fremder Bezug bestätigt keine Bestellung.
