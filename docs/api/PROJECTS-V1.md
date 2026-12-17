# Projekte V1 · Akten, Bauablauf und Nachkalkulation

[Bedienung](../user/PROJEKTE.md) · [Vertrag](../../src/Modules/Projects/Contracts/ProjectWork.cs) · [Prüfung](../testing/P03-06-ACCEPTANCE.md)

## Akte öffnen

Die Basis ist `/api/v1/tenants/{tenantId}/projects`. Alle Aufrufe erfordern einen im Mandanten gültigen Zugang, `crm.customers.read` und die Freigabe für die Gesellschaft. Leserechte für Projektverzeichnis (`projects.directory.read`) und [Aufträge](ORDERS-V1.md) gelten getrennt.

| Weg unter der Basis | Ergebnis |
| --- | --- |
| `GET /overview` | Bis 25 Projektakten, absteigend nach ID. Mit `orders=true` stattdessen Aufträge. Optionale Filter `companyId` und `term` für Nummer oder Bezeichnung, höchstens 160 Zeichen. Für die nächste Seite `next` als exklusives `after` übergeben. `completed` kennzeichnet bei Projekten den Abschluss, bei Aufträgen die ausgestellte Bestätigung. |
| `GET /customers/{customerId}/projects` | Bestehendes Kundenverzeichnis mit 25 Einträgen je Seite, aufsteigend, ebenfalls mit `after`. |
| `POST /customers/{customerId}/projects` | Mit `projects.directory.edit` für einen aktiven Kunden anlegen. `companyId`, `number` (1–32 Zeichen, beginnt alphanumerisch, zusätzlich Punkt, Bindestrich und Unterstrich) und `name` (1–160 Zeichen). |
| `GET /customers/{customerId}/projects/{projectId}/file` | Projekt, Revision ab 0, Leitung, Teilaufträge, Baustellen, Arbeitspakete, Quellen, Fremdleistungen, Vergleich, Abschluss und Rechte. `siteId` grenzt die Auswahl auf eine sichtbare Baustelle ein. |
| `GET …/file/people` und `GET …/file/orders` | Für die Bearbeitung aktive Personen der Gesellschaft und mit Auftragsrecht die Aufträge dieses Kunden in dieser Gesellschaft. Für weitere Aufträge nach 25 Zeilen `after` verwenden. |

Mit `crm.properties.read` sind die verknüpften Immobilien als Baustellen sichtbar. Eine gesetzte Zugangsliste verlangt zusätzlich die beim Speichern ermittelte Kombination aus Konto und Mitgliedschaft. Für den Mandantenersteller gilt diese zusätzliche Einschränkung nicht. Bei eingeschränkter Sicht fehlen fremde Baustellen und deren Arbeitspakete, Quellen, Fremdleistungen und Anteile an Summen. In der Teilansicht erscheinen nur die dort verwendeten Teilaufträge. `partial` sperrt Änderungen. Die Auswahl einer einzelnen sichtbaren Baustelle über `siteId` wird separat zurückgegeben. Ein Abschlussbericht ist nur in der vollständigen Gesamtansicht mit Zeit- und Kostenrecht erhältlich.

[Dokumente](DOCUMENTS-V1.md) werden mit `projectId` über die Dokumentenablage abgefragt. Für eine zusätzliche Immobilienbindung prüft der Host auch die Sichtbarkeit der zugehörigen Projektbaustelle. Allgemeine Projektunterlagen ohne Baustellenbindung bleiben projektweit sichtbar. Eine Mitgliedschaft, Projektleitung oder Zuordnung als Partner erteilt kein Dokumentrecht.

## Änderungen

`POST …/file` erwartet bis zu 65.536 Byte mit der aktuellen ganzzahligen `revision` und genau einer der folgenden Angaben. IDs sind UUIDs. Eine erfolgreiche Änderung liefert die aktuelle Gesamtansicht. Die Datenbank speichert je Änderung Mandant, Projekt, Kunde, Gesellschaft, Folgenummer, Zeitpunkt, Konto, Vorgang und Inhalt. Das Verzeichnis und die fortlaufenden Einträge in `projects.project_revision` ergeben zusammen den Stand der Akte.

| Angabe | Inhalt und Regel |
| --- | --- |
| `leaderId` | Aktives Konto aus der Personenauswahl. |
| `order` | `orderId` und `responsibleId` für einen bestehenden Auftrag. Erneute Zuordnung ändert die Verantwortung. |
| `site` | `propertyId` des Kunden sowie optional `readers` mit bis zu 250 verschiedenen Konten. Eine leere Liste öffnet die Baustelle für alle fachlich Berechtigten. Änderungen laden Bezeichnung und Stand des CRM-Objekts neu. Eigener Ausschluss wird abgewiesen. |
| `package` | `title`, `trade`, `orderId`, `siteId`, `responsibleId`, `start`, `end` als Kalendertage im Format YYYY-MM-DD und `done` als Pflichtfeld. Beginn spätestens am Endtag. Überlappungen sind erlaubt. Bei einer Änderung per `id` bleiben Auftrag und Baustelle fest. |
| `calculation` | `packageId` und `calculationId` einer geeigneten internen EUR-Kalkulation. Einmal je Projekt und nur für Pakete ohne bisheriges Soll. Kopiert Stunden, Materialpositionen und interne Gesamtkosten mit Quellenbezug. |
| `entry` | `packageId`, `stage` (`plan` oder `actual`), `metric` (`time`, `material` oder `cost`), `unit`, `amount` und `source`. Für Material zusätzlich `material`. Korrekturen haben dieselbe `id` und eine Begründung in `correction`. |
| `approve` | ID eines sichtbaren, ungeprüften Ist-Wertes. Nur ein anderes Konto darf freigeben. |
| `service` | `packageId`, `supplierId` eines anderen, aktiven CRM-Unternehmens im Mandanten, Umfang in `scope` und vereinbarte Nettosumme in `agreedNet`. Die Anfrage startet als `requested`. |
| `progress` | `serviceId` und `status`. Auf `requested` folgt `awarded` mit Auftragsreferenz, darauf `completed` mit Rechnungsposition in `reference` und Betrag in `invoiceNet`. Vor dem Abschluss ist `cancelled` ohne Beleg und Betrag zulässig. |
| `close` | `note` mit 1–500 Zeichen. Schließt die Akte und erzeugt die Nachkalkulation im selben Speichervorgang. |

Für die ersten vier Aktionen gilt `projects.directory.edit`, für Aufträge zusätzlich `projects.orders.read`, für Baustellen `crm.properties.read` und für Arbeitspakete beides. Zeit und Kosten erfordern jeweils `projects.time.read` und `projects.costs.read`. `projects.values.edit` erlaubt das Erfassen sichtbarer Werte, `projects.values.approve` die Fremdfreigabe. Die Kalkulationsübernahme verlangt beide Feldrechte sowie `sales.costs.read` und `catalog.purchase.read`. Fremdleistungen benötigen Kostenrecht und `projects.external.edit`. Der Abschluss verlangt `projects.close` und beide Feldrechte.

Ungültige Eingaben ergeben 400, fehlende Befugnisse 403 und unbekannte oder ausgeblendete Referenzen 404. Bei 409 die Akte erneut laden und die gewünschte Änderung mit dem aktuellen Stand abgleichen. Zwei Änderungen derselben Revision dürfen nicht beide angehängt werden.

## Auswertung und Quellen

Beträge sind nichtnegative Dezimalstrings mit Punkt, höchstens 999999999999999. Für Nettokosten gelten EUR und bis zu zwei Nachkommastellen, für Stunden (H) und Mengen bis zu sechs. Für Material zählen die genaue Bezeichnung und die großgeschriebene Einheit gemeinsam. Verschiedene Einheiten bleiben getrennt. Der Quellverweis muss pro Projekt, Wertart und Messgröße auch unabhängig von Groß- und Kleinschreibung eindeutig sein. Daher immer eine konkrete Belegposition verwenden.

Erfasste Ist-Werte tragen erst nach Freigabe zur Auswertung bei. Bei einer offenen Prüfung fehlen der Ist-Gesamtwert der betreffenden Zeile und die Differenz. Fehlende Werte bleiben `null`. Eine belegte Null ist zulässig. Ausgegeben werden Soll, Ist, Ist minus Soll, offene Prüfungen und ID-Verweise in `sources`. Alle Zeilen sind je Arbeitspaket und zusammen für die sichtbaren Pakete verfügbar. Eine Korrektur lässt Paket, Messgröße und Wertart fest, behält die frühere Fassung im Journal und hebt die Freigabe auf. Übernommene Kalkulationspositionen sind unveränderlich. Für Fremdleistungskosten bleiben Fremdleistungsrecht und dieselbe Rechnungsposition erforderlich.

Beim Abschluss einer Fremdleistung entsteht genau eine zu prüfende Ist-Kostenzeile. Die Vereinbarung selbst zählt nicht als Aufwand. Direkte Quellverweise und CRM-Geschäftspartner dienen der Erfassung bis zur Anbindung von Lieferanten, Lager und Zeiterfassung. Es entstehen keine Bestellung, Lagerbuchung, Lohnbuchung oder Rechnung.

Für den Abschluss braucht die Akte eine Leitung, mindestens ein erledigtes Paket je Teilauftrag, ausschließlich erledigte Pakete, abgeschlossene oder stornierte Fremdleistungen und vergleichbare Soll- und freigegebene Ist-Werte aller drei Messgrößen je Paket. `closure` enthält den verwendeten Stand `dataRevision`, die Abschlussrevision, Zeitpunkt, Konto, Notiz und den Bericht. Ein erneuter berechtigter Abschluss liefert den vorhandenen Stand. Weitere Änderungen der Planung und Werte sind gesperrt. Spätere Kosten zur Klärung festhalten, Belege separat ablegen und die Nachkalkulation unverändert lassen. Eine Wiedereröffnung ist hier nicht vorgesehen.
