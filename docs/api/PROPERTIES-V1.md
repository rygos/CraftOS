# Immobilien und Objektbezug v1

[Verträge](../../src/Modules/CRM/Contracts/Properties.cs) · [HTTP-Routen](../../src/Api/PropertyEndpoints.cs) · [Bedienung](../user/IMMOBILIEN.md)

Der Pfad beginnt mit `/api/v1/tenants/{tenantId}`. Die [CRM-Regeln](CRM-V1.md) gelten auch hier. Zusätzlich erfordern die Abfragen `crm.properties.read`. Schreiben setzt `crm.properties.edit` voraus. Für die Anzeige von `relations` braucht es zusätzlich `crm.relations.read`, für ihre Änderung alle genannten Rechte und `crm.relations.edit`. Ohne Leserecht fehlen das Feld und alle Hinweise auf die Zahl der Beziehungen. Es gibt keine implizite Freigabe durch eine Objektrolle.

## Objekt und Struktur

- GET `/crm/customers/{customerId}/properties` liest den aktiven Bestand des führenden Kunden. Optional `archived=true` für das Archiv und `after` für die Fortsetzung mit dem letzten `next`. Die Seitengröße ist 25.
- POST auf denselben Pfad legt mit `number` und `name` eine Immobilie an. Nummern bleiben mandantenweit eindeutig.
- GET `/crm/properties/{propertyId}` liefert Immobilie, aktuelle Kundenbezeichnung, zugelassene Beziehungen, Rechte und Einträge der Gebäudestruktur. Die folgenden Schreibpfade beziehen sich auf dieses Objekt und benötigen die letzte Objekt-`revision`.

| Methode und Zusatzpfad | Felder und Wirkung |
| --- | --- |
| PUT am Objekt | `name` ändert die Objektbezeichnung. |
| PUT `/archive` | `archived` explizit setzen. Die Struktur und der Verlauf bleiben erhalten. |
| POST `/nodes` | `kind`, `name` und `parentId`. Ein Gebäude (building) hat keinen Vorgänger. Geschoss (floor) und Raum (room) verlangen den direkten Vorgänger der passenden Art aus demselben Objekt. |
| PUT `/nodes/{nodeId}` | `name` umbenennen. Bei Geschwistern sind doppelte normalisierte Namen unzulässig. |
| DELETE `/nodes/{nodeId}?revision={revision}` | Nur einen Eintrag ohne Kinder entfernen. |
| PUT `/relations` | `role` (owner, tenant oder manager), `customerId` und `since` im Format YYYY-MM-DD. Die explizite Angabe `customerId: null` beendet ohne Nachfolge. |

`since` ist einschließlich, `until` ausschließlich. Für die Obergrenze des Eingabedatums gilt der aktuelle UTC-Kalendertag. Pro Rolle gibt es höchstens einen offenen Zeitraum. Geänderte oder sich überschneidende Perioden verursachen einen Konflikt. Beim Wechsel schließt der Server den alten Zeitraum und schreibt den neuen innerhalb derselben CRM-Transaktion. Dazwischen erfolgt kein Commit. Die Revision und das Änderungsjournal werden zusammen mit dem Fachstand aktualisiert.

## Gemeinsamer Stammdatenbezug

POST `/sales/quotation-subject` und POST `/field-service/visit-site` nehmen `customerId` und `propertyId` an. [Vertrieb](../../src/Modules/Sales/Application/QuotationSubject.cs) und [Kundendienst](../../src/Modules/FieldService/Application/VisitSite.cs) lesen über `IPropertyReferenceReader` im [CRM-Vertrag](../../src/Modules/CRM/Contracts/Properties.cs). Das CRM prüft den Mandanten, die aktuellen Rechte, die Verbindung der beiden Kennungen und die Aktivität. Das Ergebnis enthält den jeweiligen Anzeigetext und dieselbe typisierte Referenz mit Mandant, IDs, Nummern, Bezeichnungen und Revisionen. Weder Namen aus Beziehungen noch Adressen oder Kontakte gehen an diese Vorschauen.

Eine ID ist keine Freigabe. Die Verbraucher führen keine zweite Stammdatenhaltung. Sie erhalten keinen Zugriff auf die CRM-Infrastruktur. Belege, Aufträge und Einsätze müssen bei späterer Ausgabe ihre zusätzlichen Gesellschafts-, Prozess- und Dokumentrechte prüfen.

400 bei ungültigen Daten oder Ebenen, 403 bei fehlendem Recht, 404 bei unbekanntem, fremdem oder unpassendem Bezug und 409 bei Revisions-, Zeit- und Eindeutigkeitskonflikten oder archiviertem Bezug einer Vorschau. Nach einem Konflikt zuerst neu laden.

## Betrieb

Nach einer bestätigten Sicherung [Rollen-Bootstrap und Migrator](../operations/LOCAL-BACKEND.md) ausführen. `PropertyDirectory` ergänzt `crm.property`, `crm.structure_node` und `crm.property_assignment`. [Wiederherstellung und Mandantenexport](../operations/RECOVERY.md) nehmen alle drei Tabellen auf. Die Laufzeitrolle hat bei Beziehungen nur Änderungsrecht am Enddatum einer offenen Zuordnung. Für einen Rückfall den vorherigen Host und dessen geprüften Satz getrennt wiederherstellen. Eine Rückwärtsmigration würde die neuen Daten entfernen.

Die Objektanlage unterstützt additiv `requestId` (UUID). In einem automatischen [CRM-Objektnummernkreis](CRM-V1.md#mandantenweite-kunden--und-objektnummernkreise) sind `requestId` und `number=null` verpflichtend; eine exakt wiederholte Eingabe im selben Konten-/Mitgliedschafts-/Kundenkontext liefert dasselbe Objekt. Manuelle Altclients dürfen die bisherige explizite Nummer ohne Request-ID angeben. Andere Eingabe mit derselben ID wird als Konflikt abgewiesen.
