# Projekte V1 · Akten, Bauablauf und Nachkalkulation

[Bedienung](../user/PROJEKTE.md) · [Vertrag](../../src/Modules/Projects/Contracts/ProjectWork.cs) · [Prüfung](../testing/P03-06-ACCEPTANCE.md)

## Akte öffnen

Die Basis ist `/api/v1/tenants/{tenantId}/projects`. Alle Aufrufe erfordern einen im Mandanten gültigen Zugang, `crm.customers.read` und die Freigabe für die Gesellschaft. Leserechte für Projektverzeichnis (`projects.directory.read`) und [Aufträge](ORDERS-V1.md) gelten getrennt.

| Weg unter der Basis | Ergebnis |
| --- | --- |
| `GET /overview` | Bis 25 Projektakten, absteigend nach ID. Mit `orders=true` stattdessen Aufträge. Optionale Filter `companyId` und `term` für Nummer oder Bezeichnung, höchstens 160 Zeichen. Für die nächste Seite `next` als exklusives `after` übergeben. `completed` kennzeichnet bei Projekten den Abschluss, bei Aufträgen die ausgestellte Bestätigung. |
| `GET /customers/{customerId}/projects` | Bestehendes Kundenverzeichnis mit 25 Einträgen je Seite, aufsteigend, ebenfalls mit `after`. |
| `POST /customers/{customerId}/projects` | Mit `projects.directory.edit` für einen aktiven Kunden anlegen. `companyId`, `name` (1–160 Zeichen), bei konfiguriertem Kreis `seriesRevision` und die unten beschriebenen Angaben für die Nummernvergabe. |
| `GET /companies/{companyId}/project-series` | Eigene Projektnummern der Gesellschaft mit `revision`, `mode`, `pattern`, `digits`, `first`, `next`, `example`, `canChange` und `licensed`. |
| `POST /companies/{companyId}/project-series/preview` | Sichere Untergrenze prüfen. Keine Reservierung. |
| `PUT /companies/{companyId}/project-series` | Geprüfte Einstellungen nach Bestätigung als neue Revision speichern. |
| `GET /customers/{customerId}/projects/{projectId}/file` | Projekt, Revision ab 0, Leitung, Teilaufträge, Baustellen, Arbeitspakete, Terminplan, Quellen, Fremdleistungen, Vergleich, Abschluss und Rechte. `siteId` grenzt die Auswahl auf eine sichtbare Baustelle ein. |
| `GET …/file/people` und `GET …/file/orders` | Für die Bearbeitung aktive Personen der Gesellschaft und mit Auftragsrecht die Aufträge dieses Kunden in dieser Gesellschaft. Für weitere Aufträge nach 25 Zeilen `after` verwenden. |

Mit `crm.properties.read` sind die verknüpften Immobilien als Baustellen sichtbar. Eine gesetzte Zugangsliste verlangt zusätzlich die beim Speichern ermittelte Kombination aus Konto und Mitgliedschaft. Für den Mandantenersteller gilt diese zusätzliche Einschränkung nicht. Bei eingeschränkter Sicht fehlen fremde Baustellen und deren Arbeitspakete, Quellen, Fremdleistungen und Anteile an Summen. In der Teilansicht erscheinen nur die dort verwendeten Teilaufträge. `partial` sperrt Änderungen. Die Auswahl einer einzelnen sichtbaren Baustelle über `siteId` wird separat zurückgegeben. Ein Abschlussbericht ist nur in der vollständigen Gesamtansicht mit Zeit- und Kostenrecht erhältlich.

[Dokumente](DOCUMENTS-V1.md) werden mit `projectId` über die Dokumentenablage abgefragt. Für eine zusätzliche Immobilienbindung prüft der Host auch die Sichtbarkeit der zugehörigen Projektbaustelle. Allgemeine Projektunterlagen ohne Baustellenbindung bleiben projektweit sichtbar. Eine Mitgliedschaft, Projektleitung oder Zuordnung als Partner erteilt kein Dokumentrecht.

## Projektnummern je Gesellschaft

Vor der ersten Einstellung gilt `manual` mit Revision 0. Die Einrichtung und ihre Vorschau verlangen die aktuelle Gründungsmitgliedschaft, Zugang zur gewählten Gesellschaft, `crm.customers.read`, `projects.directory.read`, `projects.directory.edit` und aktives M36. Projektbearbeiter dürfen unter den bisherigen Bedingungen anlegen. Änderungen am Nummernkreis sind davon getrennt. Die Übersicht liefert `manageProjectNumbers` für den Einstieg. Den Lizenzstand prüft der Dienst in der jeweiligen Gesellschaft.

Die Vorschau erwartet `revision`, `mode` (`manual` oder `automatic`), `pattern`, `digits` (1–12), `first` (1–999999999999) und `reason` (1–240 Zeichen). Das Muster enthält einmal `{NR}` und optional `{JJJJ}` oder `{JJ}` sowie `{MM}`. Maßgeblich ist UTC. Die Untergrenze berücksichtigt bestehende Nummern in beiden Mustern, frühere Folgenummern und bestätigte Startwerte. Überzählige führende Nullen, falsche Monate und andere Gesellschaften beeinflussen sie nicht. Ein Jahreswechsel setzt die Folge nicht zurück.

Die Antwort enthält `minimum`, `next`, `example`, `canApply` und `digest`. Für PUT dieselben Angaben mit `confirmed: true` und dem unveränderten `digest` als `preview` senden. Nach einer zwischenzeitlichen Anlage oder Änderung, beim Wechsel des UTC-Monats oder bei einer anderen Gesellschaft ist die Bestätigung erneut zu prüfen. Für nicht mehr passende Bestätigungen gilt 409. Der Änderungsgrund und interne Akteurs- und Mitgliedschaftsdaten sind keine Ausgabefelder.

## Projektanlage und Wiederholung

Im manuellen Modus enthält `number` die gewünschte Nummer mit 1–32 Zeichen. Sie beginnt alphanumerisch und erlaubt zusätzlich Punkt, Bindestrich und Unterstrich. Ohne `requestId` bleibt eine belegte Nummer ein Konflikt. Bei Revision 0 dürfen Altanfragen die Revision weglassen. Im automatischen Modus entfallen manuelle Nummern, `requestId` muss eine UUID ungleich der Null-UUID sein und M36 muss aktiv sein. `next` ist ein Hinweis. Erst die Anlage vergibt verbindlich. Nach 999999999999 kennzeichnet 1000000000000 die Erschöpfung. Dieser Wert kann ausschließlich bei erschöpfter Folge zur manuellen Fortsetzung bestätigt werden.

Bei einer Wiederholung prüft der Dienst den aktuellen Zugang sowie Mandant, Gesellschaft, Konto, Mitgliedschaft, Anfragen-ID, Kunde, Namen, normalisierte Nummer und ursprüngliche Revision. Unveränderte Anfragen liefern die ursprüngliche Projekt-ID auch nach einem Moduswechsel. Abweichende Angaben oder eine überholte Revision bei einer neuen Anlage ergeben 409. Die Projektakte und die Dokumentablage behalten die ID beim erneuten Speichern desselben Formulars. Auftragsnummern, Angebotsreferenzen und Verträge bleiben unabhängig.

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

Nach einem [Rechnungsabgleich](RECHNUNGSABGLEICH-V1.md) enthält ein übernommener Istwert in `purchase` den Eingang, die Rechnungsnummer und -position, Bestellung und Position, Auftrag und Lieferzeilen. Die Quelle bleibt unveränderlich und unterliegt der Fremdfreigabe. Die Zuordnung erfolgt je Arbeitspaket und Nettobetrag.

Beim Abschluss einer Fremdleistung entsteht genau eine zu prüfende Ist-Kostenzeile. Die Vereinbarung selbst zählt nicht als Aufwand. Direkte Quellverweise und CRM-Geschäftspartner dienen der Erfassung bis zur Anbindung von Lieferanten, Lager und Zeiterfassung. Es entstehen keine Bestellung, Lagerbuchung, Lohnbuchung oder Rechnung.

Für den Abschluss braucht die Akte eine Leitung, mindestens ein erledigtes Paket je Teilauftrag, ausschließlich erledigte Pakete, abgeschlossene oder stornierte Fremdleistungen und vergleichbare Soll- und freigegebene Ist-Werte aller drei Messgrößen je Paket. `closure` enthält den verwendeten Stand `dataRevision`, die Abschlussrevision, Zeitpunkt, Konto, Notiz und den Bericht. Ein erneuter berechtigter Abschluss liefert den vorhandenen Stand. Weitere Änderungen der Planung und Werte sind gesperrt. Spätere Kosten zur Klärung festhalten, Belege separat ablegen und die Nachkalkulation unverändert lassen. Eine Wiedereröffnung ist hier nicht vorgesehen.

## Terminplan

Die Akte enthält [`schedule`](../../src/Modules/Projects/Contracts/Schedule.cs) mit Phasen in `phases`, Vorgängen samt Prognose in `items`, Verzögerungen in `delays` und der Fristgeschichte in `deadlines`. Vor der ersten Planung sind alle vier Listen leer. Die [Bedienung](../user/TERMINPLAN.md) beschreibt den Ablauf. Für `POST …/file` gelten dieselbe Revisionsprüfung und die folgenden zusätzlichen Alternativen. `phase`, `task` und `delay` benötigen `projects.directory.edit`.

| Angabe | Inhalt und Regel |
| --- | --- |
| `phase` | `title` mit 1–120 Zeichen. Mit vorhandener `id` umbenennen. |
| `task` | `phaseId`, `packageId` eines offenen Arbeitspakets, `kind` (`task`, `checklist`, `milestone`), `title` mit 1–160 Zeichen, aktives Gesellschaftskonto in `responsibleId`, `earliest`, positive ganze `days` und `done`. Optional eindeutige Vorgänger-IDs in `predecessors` und Prüfpunkte in `steps` mit `title` bis 160 Zeichen und `done`. Checklisten erfordern Prüfpunkte, Meilensteine genau einen Tag und keine Prüfpunkte. Mit `id` den vollständigen Vorgang ändern. Art und Paket bleiben fest. |
| `delay` | `taskId` eines offenen Vorgangs, Feststellungstag `on`, positive zusätzliche `days` und `cause` mit 1–500 Zeichen. Speichert bisheriges und neues Ende als `before` und `after`, auslösendes Konto und Erfassungszeitpunkt. |
| `deadline` | Mit `projects.deadlines.edit` für einen offenen Meilenstein `milestoneId`, Vertragstermin `date`, Belegverweis `reference` mit 1–160 Zeichen und `reason` mit 1–500 Zeichen angeben. Der erste Termin gilt sofort. Ein anderer Termin bleibt bis zur Entscheidung `pending`. Nur ein offener Antrag je Meilenstein. |
| `reviewDeadline` | Ein anderes Konto mit `projects.deadlines.approve` gibt die ID des offenen Antrags als `requestId` an. `approved` und `note` mit 1–500 Zeichen sind erforderlich. `approved` ersetzt die aktive Referenz. `rejected` belässt sie. Antrag, Entscheidung, beteiligte Konten und Zeitpunkte bleiben nachvollziehbar. |

Daten sind Kalendertage im Format YYYY-MM-DD. Je Vorgang ist `start` das Maximum aus frühestem Beginn und dem Folgetag des spätesten Vorgängerendes zuzüglich der eigenen `delayDays`. `end` liegt `days − 1` Tage danach. Für Meilensteine mit bestätigter Vertragsfrist gilt `varianceDays = end − contractDate`, sonst sind beide Vertragsangaben null. Ein anderer Plantermin passt die Frist nicht an. Es gibt keinen Ausschluss von Feiertagen und keine automatische Änderung des Paketzeitraums.

Der Server berechnet bei jeder Änderung die vollständige Abhängigkeitsfolge. Zyklen, offene Vorgänger oder Prüfpunkte beim Erledigen und die Erledigung während einer Fristprüfung ergeben 409. Ein bereits erledigter Vorgang muss für eine Änderung wieder geöffnet werden. Dabei dürfen keine erledigten Nachfolger zurückbleiben. Ein Paket mit offenen Vorgängen lässt sich nicht abschließen. Für Baustellenausschnitte wird die Prognose aus dem Gesamtplan übernommen, die Antwort enthält nur sichtbare Vorgänge, zugehörige Phasen, Verbindungen und Protokolle.

## Abnahmen nach der Ausführung

Die [Inspektionsvorgänge](ABNAHMEN-V1.md) verwenden dieselbe Aktenrevision. Auch nach dem Abschluss dürfen berechtigte Personen neue Nachweise und Friständerungen anfügen. Der Abschlussbericht selbst bleibt unverändert. Die Personenauswahl ist für die berechtigte Zuweisung eines Mangels auch ohne Planungsrechte verfügbar.
