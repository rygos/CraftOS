# Dokumentablage v1

[Verträge](../../src/Modules/Documents/Contracts/Documents.cs) · [HTTP-Routen](../../src/Api/DocumentEndpoints.cs) · [Bedienung](../user/DOKUMENTE.md) · [Betrieb](../operations/DOCUMENT-STORAGE.md)

Alle Pfade unter `/api/v1/tenants/{tenantId}` verlangen persönliche Anmeldung und aktive Mitgliedschaft. Listen liefern höchstens 25 sichtbare Einträge und `next` für die Fortsetzung mit `after`. Der Server prüft pro Datensatz die Mitgliedschaft, Dokumentrechte und alle verknüpften Quellen. Die ID einer ausgeblendeten Zeile wird auch nicht als Cursor ausgegeben.

| Route | Vertrag |
| --- | --- |
| GET und POST `/projects/customers/{customerId}/projects` | Projektverzeichnis für zugängliche Gesellschaften des Kunden. Anlage mit `companyId`, `number` und `name`. Erfordert Kundenleserecht, `projects.directory.read` und für die Anlage zusätzlich `projects.directory.edit`. |
| GET `/documents` | Nur freigegebene, indizierte Fassungen. Die optionalen Filter `customerId`, `propertyId`, `projectId` und `equipmentId` gelten gemeinsam. `subject` sucht nach dem normalisierten vollständigen Titel. Mit `intake=true` stattdessen eigene gesperrte Uploads ohne Titelfilter lesen. |
| POST `/documents` | `title`, `fileName`, `format` (pdf, png oder txt), Base64-`content`, `team` und `links` mit `customerId` und optional `propertyId`, `projectId` und `equipmentId`. Anlagen erfordern ihr Objekt. Die Antwort enthält den aktuellen Prüfstatus. |
| GET `/documents/{id}` | Geprüfte Zuordnungen mit Bezeichnungen, Dateimetadaten, Versions-ID, Bearbeitungsstand und erlaubte Aktionen. Ungeprüfte Inhalte und deren Prüfsumme sind nicht abrufbar. |
| GET `/documents/{id}/content` | Unverändertes Original als privater Download mit geprüftem SHA-256-Wert. Keine Speicheradresse im Client. |
| GET `/documents/{id}/preview` | Nur freigegebener UTF-8-Text. Bis zu 4.000 UTF-16-Codeeinheiten und `truncated`. Die Webansicht gibt den Text ohne HTML-Auswertung wieder. |
| POST `/documents/{id}/retry` | Erneute Prüfung eines eigenen ausstehenden oder vorübergehend nicht prüfbaren Uploads. |
| POST `/documents/{id}/classification` | `revision`, `category` (report, invoice, contract), `documentDate`, optional `responsibleUserId` eines anderen Mitglieds. Ohne Angabe ist die eigene Mitgliedschaft zuständig. |
| GET `/documents/reminders` | Aktuell fällige Wiedervorlagen der eigenen Mitgliedschaft. Nur Nachrichten-ID, Dokument-ID und Fälligkeit. Zustellung im persönlichen Eingang, kein externer Versand. |
| POST `/documents/{id}/complete` | Zuständige Person bestätigt mit aktueller `revision`. Nur offene klassifizierte Vorgänge. |

## Berechtigungen und Lebenszyklus

- `crm.customers.read` und `documents.files.read` sind Voraussetzung. Die anlegende und die konkret zugewiesene Mitgliedschaft können ein privates Dokument lesen. Die Markierung `team` erlaubt zusätzlich `documents.team.read` im jeweiligen Fachkontext. Die Mandantenleitung erhält keinen pauschalen Zugriff auf fremde private Dateien.
- `documents.files.edit` erlaubt das Hochladen und die erneute Prüfung eigener Uploads. Für die Teamfreigabe ist zusätzlich das Teamrecht erforderlich. `documents.classify` erlaubt das Klassifizieren des eigenen geprüften Dokuments. Nur die Mandantenleitung kann es einem anderen Mitglied zuweisen. Beim Austritt verfällt die bisherige Berechtigung auch bei späterem Wiedereintritt.
- Der [Host](../../src/Host/Web/DocumentTargets.cs) prüft Kunden, aktive Objektbezüge, Projekte und Anlagen über deren Modulverträge. Ein Entzug des Leserechts in einer dieser Quellen sperrt auch Einzelsicht, Mappe und Erinnerung. Die Berechtigungen der Ablage werden in eigenen, kurzen Transaktionen geprüft. Es gibt keine verteilte Transaktion über die Fachmodule und den Objektspeicher.
- Bei einer Klassifikation entstehen Stand und Termin in einer Transaktion. Je Dokument und Revision existiert höchstens ein Termin. Ein identischer Auftrag mit aktueller Revision ist wirkungslos. Nur die aktuelle, noch offene Revision erscheint ab Fälligkeit. Das Belegdatum reicht vom 01.01.1900 bis heute in UTC.

HTTP 400 bei Eingabefehlern, 403 bei fehlendem Recht, 404 bei nicht sichtbarer Zuordnung oder fehlender Freigabe, 409 bei Konkurrenz oder nicht zulässigem Zustandswechsel, 413 bei Überschreitung der HTTP-Grenze von 5.700.000 Byte. Ein Speicherfehler beim Abruf führt zu 503. Ein Upload kann trotz HTTP 200 gesperrt sein. Maßgeblich ist ausschließlich `file.state == "ready"`.
