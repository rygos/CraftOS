# Rollen, Zuweisungen und Netzregeln v1

[P01-06](../project/BACKLOG.md#p01-06) · [HTTP-Adapter](../../src/Api/PermissionEndpoints.cs) · [Identity-Vertrag](../../src/Modules/Identity/Contracts/Permissions.cs) · [Bedienung](../user/RECHTE.md)

Alle Routen verlangen eine [Anmeldung](ACCESS-V1.md). API-Lesezugänge sind ausgeschlossen. Erfolgreich ist HTTP 200 mit vollständiger aktualisierter Sicht. Keine Speicherung durch Zwischenstationen. Zusätzliche Eingabefelder sind unzulässig.

## Mandantenweite Rechte

Basis `/api/v1/tenants/{tenantId}/permissions`. Nur die Verwaltung dieses Mandanten darf lesen und schreiben. Alle IDs sind UUIDs. Die Revision der Rechte beginnt bei 0 und ist unabhängig vom Stand des Mandantenstamms.

| Methode und Pfad | Eingabe |
| --- | --- |
| GET Basis | Keine |
| POST `/roles` | `revision`, eindeutiger `name` mit 1–80 Zeichen nach Trimmen, `permissions` als Liste |
| PUT `/roles/{roleId}` | Wie bei POST. Ersetzt Name und Rollenrechte. |
| PUT `/members/{userId}` | `revision`, aktuelle `membershipId`, `roleIds` mit bis zu 64 Rollen des Mandanten, `allow` und `deny` als Rechte-Listen. Ersetzt die gesamte Zuweisung. |

Sicht mit `revision`, `roles` (jeweils `id`, `name`, `permissions`) und `members` (jeweils `userId`, `membershipId`, `roleIds`, `allow`, `deny`, `effective`). Die Verwaltung selbst fehlt in dieser Liste. Zuordnungen zu früheren Mitgliedschaften sind unwirksam. Für vollständigen Entzug alle drei Listen leer übergeben. Weder doppelte Einträge noch Überschneidungen zwischen Erlaubnis und Sperre sind zulässig.

- `tenant.rename` erlaubt das Umbenennen über die [Mandanten-API](TENANCY-V1.md).
- `groups.edit` erlaubt Anlage und Umbenennung von Gruppen über die [Organisations-API](ORGANIZATION-V1.md).
- [Eigene Zeiten](EIGENERFASSUNG-V1.md) verlangen `timetracking.self.read` und beim Speichern zusätzlich `timetracking.self.write`. Diese Rechte sind einzeln zuweisbar. Die Navigation meldet das Leserecht als `ownTimes`. Die Zeitabfrage erfordert in der gewählten Gesellschaft auch für Eigentümer genau eine aktive Personalzuordnung zur eigenen Mitgliedschaft.
- [Wochenmodelle](WOCHENMODELLE-V1.md#lese--und-schreibgrenzen) erfordern für die HR-Leseansicht `personnel.staff.read` und `personnel.workmodels.read`, für Änderungen zusätzlich `personnel.staff.edit` und `personnel.workmodels.edit`. Der eigene Tagesvergleich erfordert `timetracking.self.read` und `timetracking.self.evaluate` sowie die aktive eigene Verknüpfung in der zugänglichen Gesellschaft. Kein neues Recht ist einer Standardrolle zugeordnet.
- [Arbeitszeitwarnungen](WOCHENMODELLE-V1.md#warnungen-prüfen) anderer Personen erfordern `timetracking.self.read` und `timetracking.warnings.read`, zur Kenntnisnahme zusätzlich `timetracking.warnings.acknowledge`. Nur gezielt berechtigte zweite Personen mit eindeutiger aktiver Zuordnung in derselben Gesellschaft und Niederlassung dürfen prüfen. Weder Standardrollen noch die Eigentümerstellung geben automatisch Zugriff.
- [Zeitkorrekturen](ZEITKORREKTUREN-V1.md#zugriff) setzen `timetracking.self.read` voraus. Für den eigenen Verlauf gilt zusätzlich `timetracking.self.correct`, für Antrag und Rücknahme außerdem `timetracking.self.write`. Die Rücknahme bleibt auf dieselbe aktive Person mit ursprünglichem Konto und ursprünglicher Mitgliedschaft in derselben Gesellschaft beschränkt. Die Prüfliste erfordert zusätzlich zum persönlichen Leserecht `timetracking.corrections.read`, eine Entscheidung darüber hinaus `timetracking.corrections.decide`. Gleiche Gesellschaft und Niederlassung sowie getrennte Personen sind für Entscheidungen zwingend. Es gibt keine automatische Zuweisung.
- [Monatszeiten](MONATSZEITEN-V1.md#zugriff) setzen `timetracking.self.read` voraus. Für Einreichung, Rücknahme und eigenen Verlauf gilt zusätzlich `timetracking.self.submit`, für die Prüfliste `timetracking.periods.read` und zum Entscheiden darüber hinaus `timetracking.periods.decide`. Für die Entscheidung müssen beide Personen der Gesellschaft und der Niederlassung des Antrags angehören. Die ursprünglich einreichende Person kann einen eigenen offenen Antrag nach einem Niederlassungswechsel in der gleichen Gesellschaft zurücknehmen. Standardrollen bleiben unverändert.
- Die [interne Monatsübergabe](MONATSUEBERGABE-V1.md) verwendet je Ziel ein eigenes Recht. `payroll.periods.receive` öffnet den Lohneingang. Für `projects.periods.receive` sind zusätzlich `projects.time.read`, `projects.directory.read`, `projects.orders.read`, `crm.customers.read` und `crm.properties.read` erforderlich. Empfang und Wiederholung prüfen die aktive Niederlassung beider Seiten. Standardrollen bleiben unverändert.
- [Eigene Auftragszeiten](AUFTRAGSZEITEN-V1.md) erfordern `timetracking.self.allocate` zusammen mit `timetracking.self.read`, `crm.customers.read`, `crm.properties.read`, `projects.directory.read` und `projects.orders.read`. Die Tätigkeitsauswahl und Neuanlage erfordern zusätzlich `timetracking.self.write` und `timetracking.billability.set`. Beide neuen Rechte sind einzeln zuweisbar. Standardrollen erhalten sie nicht automatisch.
- [HR-Abwesenheiten](MITARBEITENDE-V1.md#abwesenheiten) verlangen `personnel.staff.read` und `personnel.absences.read`. Für Anlage, Korrektur und Widerruf zusätzlich `personnel.staff.edit` und `personnel.absences.edit` zuweisen. Die bisherigen Standardrollen bleiben unverändert. Die Disposition erhält ausschließlich neutrale Verfügbarkeitsangaben unter ihren bisherigen Rechten.
- [HR-Qualifikationen](MITARBEITENDE-V1.md#qualifikationen) verlangen `personnel.staff.read` und `personnel.qualifications.read`. Mit zusätzlichem `personnel.staff.edit` regeln `personnel.qualifications.edit` die Zuordnungen und `personnel.qualifications.manage` den mandantenweiten Katalog unabhängig voneinander.
- `scheduling.qualifications.select` ergänzt die [Ressourcenrechte](RESSOURCEN-V1.md#pflichtqualifikation) um aktive Arten, Pflichtauswahl und Prüfhilfe. Es vermittelt keinen HR-Zugriff. Bestehende Rollen und Zuweisungen bleiben unverändert. Der bestehende Eigentümerzugriff gilt weiter.
- `crm.customers.read` und `crm.customers.edit` erlauben Lesen bzw. Bearbeiten von Kunden. `crm.contacts.read` und `crm.contacts.edit` regeln die Kontakte separat. Zum Bearbeiten ist das zugehörige Leserecht erforderlich. Die [CRM-API](CRM-V1.md) nennt die Kombinationen.
- `crm.addresses.read` und `crm.addresses.edit` regeln [Adressen und Geschäftsrollen](ADDRESSES-V1.md) eines Kunden. Zum Lesen ist Kundenleserecht nötig. Änderungen erfordern beide Lese- und Bearbeitungsrechte.
- `crm.properties.read` und `crm.properties.edit` regeln die Immobilien. `crm.relations.read` und `crm.relations.edit` regeln [Beziehungen und Verlauf](PROPERTIES-V1.md) zusätzlich zu den entsprechenden Objekt- und Kundenleserechten.
- [Aktivitäten und Vertrieb](ACTIVITIES-V1.md) trennen Historie, Aufträge, Nachrichten, Notizen, Preise, Pipeline, Bewertungen, optionale Testprüfung und Portalfreigabe. Ein Leserecht für die Historie verleiht keine Rechte an Originalen.
- [Artikel und Ersatzteile](CATALOG-V1.md) trennen Lesezugriff und Pflege von Artikeln, Medien und Anlagen sowie die Freigabe einer Alternative oder eines Ersatzes. Die Anlagenverwaltung prüft zusätzlich Kunden und Immobilien.
- [Katalogpreise](PRICING-V1.md) haben getrennte Rechte für Verkauf, Einkauf und Listenimport. Artikelpflege berechtigt zur Anlage der Einheiten und Gebinde.
- [Stücklisten und Leistungen](ASSEMBLIES-V1.md) trennen Einsicht, Paketpflege und die Pflege von Zeitmessungen. Die Berechnung erfordert keine Einsicht in Preise.
- Die [Dokumentablage](DOCUMENTS-V1.md) verbindet Dokumentrechte mit den Rechten an allen zugeordneten Datensätzen. Teamleserecht, Klassifizierung, Projektanlage und Wiedervorlage sind getrennt. [Versionen und OCR](DOCUMENTS-V1.md#fassungen-und-ocr) prüfen auch den Dokumentbezug der angeforderten Fassung und beschränken Folgefassungen und Erkennungsaufträge auf die anlegende Mitgliedschaft mit Bearbeitungsrecht.
- [Briefvorlagen](TEMPLATES-V1.md) setzen Gesellschaftszugriff, M36 und `documents.templates.read` voraus. `documents.templates.print` erlaubt die Ausgabe, `documents.templates.fields` zusätzlich die Nutzung eingeschränkter eigener Felder. Für Sitz und Rechtsform gelten die Feldrechte an der Gesellschaft. Nur die Leitung darf veröffentlichen.
- Die [globale Suche](SEARCH-V1.md) berücksichtigt das Kundenleserecht, das gesonderte Kontaktleserecht und die Rechte an Dokumenten und allen Bezügen, bevor sie Treffer und Zahlen zurückgibt.
- [Datenaustausch und Dublettenvorschläge](TRANSFERS-V1.md) sowie das Zusammenführen von Akten verlangen die Gründungsmitgliedschaft. Bereits verknüpfte Akten bleiben unter dem jeweiligen Kundenleserecht aufrufbar.
- Die [interne Kalkulation](CALCULATIONS-V1.md) verlangt `sales.costs.read` und `catalog.purchase.read`. Vorgaben und Berechnungen verlangen zusätzlich `sales.costs.configure` bzw. `sales.costs.calculate`. `sales.estimates.read` erlaubt nur die separate Kundensicht und deren PDF.
- [Angebote](QUOTES-V1.md) verlangen `sales.quotes.read`, Lesezugriff auf Kunden, Adressen und Vorlagen sowie Zugriff auf die Gesellschaft und die verwendeten Felder. `sales.quotes.compose` und `sales.quotes.print` erlauben getrennt das Erstellen und Drucken mit `documents.templates.print`. Quellenrechte bestimmen, ob interne Stücklistenbezüge und Voranschlags-IDs sichtbar sind. Das Anlegen einer [Folgefassung](QUOTES-V1.md#versionsverlauf) verlangt zusätzlich Zugriff auf alle übernommenen Quellen. Nur die interne Historie enthält den Änderungsgrund.

Die wirksamen Rechte sind die Vereinigung der Rollen und persönlichen Freigaben abzüglich persönlicher Sperren. Die serverseitige Prüfung erfolgt für die aktuelle Mitgliedschaft. Die Hinweise `canRename` und `canEditGroups` in der Mandantenansicht gelten zum Abrufzeitpunkt.

## Netzregeln

GET und PUT `/api/v1/network-policy` sind der Plattformverwaltung vorbehalten. Sicht und Eingabe enthalten `revision`, `allow` und `deny`. Beide Listen enthalten jeweils bis zu 64 eindeutige kanonische IPv4- oder IPv6-Netze in CIDR-Schreibweise. Vollständiger Ersatz mit Konfliktprüfung. Die [Netzregeln](../operations/NETWORK-POLICY.md) stehen vor der fachlichen Berechtigung.

## Fehler

400 bei ungültigen Rechten, unzulässigen Netzen oder Ausschluss der aktuellen Verbindung, 401 ohne gültige Anmeldung, 403 bei fehlender Berechtigung oder gesperrtem Netz, 404 bei nicht zugänglichem Mandanten oder fehlendem Ziel, 409 bei belegtem Rollennamen oder geänderter Revision bzw. Mitgliedschaft, 503 bei Datenbankfehler. Vor Wiederholung den aktuellen Stand lesen.
