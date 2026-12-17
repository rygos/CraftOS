# Dokumentablage v1

[Verträge](../../src/Modules/Documents/Contracts/Documents.cs) · [HTTP-Routen](../../src/Api/DocumentEndpoints.cs) · [Bedienung](../user/DOKUMENTE.md) · [Betrieb](../operations/DOCUMENT-STORAGE.md) · [Vorlagen und PDF-Ausgabe](TEMPLATES-V1.md) · [Volltextsuche](SEARCH-V1.md)

Alle Pfade unter `/api/v1/tenants/{tenantId}` verlangen persönliche Anmeldung und aktive Mitgliedschaft. Listen liefern höchstens 25 sichtbare Einträge und `next` für die Fortsetzung mit `after`. Der Server prüft pro Datensatz die Mitgliedschaft, Dokumentrechte und alle verknüpften Quellen. Die ID einer ausgeblendeten Zeile wird auch nicht als Cursor ausgegeben.

| Route | Vertrag |
| --- | --- |
| GET und POST `/projects/customers/{customerId}/projects` | Projektverzeichnis für zugängliche Gesellschaften des Kunden. Anlage mit `companyId`, `number` und `name`. Erfordert Kundenleserecht, `projects.directory.read` und für die Anlage zusätzlich `projects.directory.edit`. |
| GET `/documents` | Nur freigegebene, indizierte Fassungen. Die optionalen Filter `customerId`, `propertyId`, `projectId` und `equipmentId` gelten gemeinsam. `subject` sucht nach dem normalisierten vollständigen Titel. Mit `intake=true` stattdessen eigene gesperrte Uploads ohne Titelfilter lesen. |
| POST `/documents` | `title`, `fileName`, `format` (pdf, png, txt oder odt), Base64-`content`, `team` und `links` mit `customerId` und optional `propertyId`, `projectId` und `equipmentId`. Anlagen erfordern ihr Objekt. Die Antwort enthält den aktuellen Prüfstatus. |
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
- Der [Host](../../src/Host/Web/DocumentTargets.cs) prüft Kunden, aktive Objektbezüge, Projekte und Anlagen über deren Modulverträge. Bei gleichzeitiger Bindung an Projekt und Immobilie gilt zusätzlich die Sichtbarkeit einer dafür eingerichteten [Projektbaustelle](PROJECTS-V1.md). Ein Entzug des Leserechts in einer dieser Quellen sperrt auch Einzelsicht, Mappe und Erinnerung. Die Berechtigungen der Ablage werden in eigenen, kurzen Transaktionen geprüft. Es gibt keine verteilte Transaktion über die Fachmodule und den Objektspeicher.
- Bei einer Klassifikation entstehen Stand und Termin in einer Transaktion. Je Dokument und Revision existiert höchstens ein Termin. Ein identischer Auftrag mit aktueller Revision ist wirkungslos. Nur die aktuelle, noch offene Revision erscheint ab Fälligkeit. Das Belegdatum reicht vom 01.01.1900 bis heute in UTC.

HTTP 400 bei Eingabefehlern, 403 bei fehlendem Recht, 404 bei nicht sichtbarer Zuordnung oder fehlender Freigabe, 409 bei Konkurrenz oder nicht zulässigem Zustandswechsel, 413 bei Überschreitung der HTTP-Grenze von 5.700.000 Byte. Ein Speicherfehler beim Abruf führt zu 503. Ein Upload kann trotz HTTP 200 gesperrt sein. Maßgeblich ist ausschließlich `file.state == "ready"`.

## Fassungen und OCR

| Route | Vertrag |
| --- | --- |
| GET `/documents/{id}/versions` | Bis 25 freigegebene Fassungen in absteigender Nummernfolge. `before` ist der exklusive Cursor für ältere Einträge. Die Ausgabe enthält `file`, `createdAt` und `recognized`. |
| GET `/documents/{id}/versions/{versionId}/content` | Unveränderte Bytes der benannten Fassung nach Prüfung von Dokument, Index, Freigabe, Größe und SHA-256. |
| POST `/documents/{id}/versions` | `revision`, `parentId` der aktuellen freigegebenen Fassung, `reason` (1–200 Zeichen), `fileName`, ursprüngliches `format` und Base64-`content`. Die Antwort ist ein Dokument mit dem neuen Prüfstand. Für ODT verlangt die Rückgabe den Namen `CraftOS-<parentId>.odt` in kanonischer UUID-Schreibweise. |
| GET `/documents/{id}?intake=true` | Jüngster sichtbarer Eingang einschließlich eines blockierten Nachfolgers im eigenen Dokument. Ohne Parameter hat die letzte freigegebene Fassung Vorrang. |
| POST `/documents/{id}/versions/{versionId}/retry` | Wiederholung genau dieser eigenen, noch nicht abgeschlossenen Prüfung. Der bisherige allgemeine Wiederholungsweg gilt nur für die Erstablage. |
| POST `/documents/{id}/versions/{versionId}/ocr` | Für indizierte und freigegebene PNG- und PDF-Fassungen. Startet die isolierte Erkennung oder liefert ein bereits gespeichertes Ergebnis. Ein konkurrierender Auftrag kann HTTP 409 erhalten. |
| GET `/documents/{id}/versions/{versionId}/ocr` | Liefert `versionId`, `digest` des Originals, `text`, `pages`, `engine`, `confidence` und `createdAt`. Bei fehlendem Ergebnis HTTP 404. Text ist reine UTF-8-Nutzlast ohne HTML-Auswertung. |

Die anlegende Mitgliedschaft benötigt `documents.files.edit` für eine neue Fassung, einen Prüflauf und die Texterkennung. Für das Lesen gelten unverändert die Rechte des Dokuments einschließlich aller verknüpften Datensätze. `canEdit` bezeichnet das Bearbeitungsrecht. `incoming` signalisiert eine laufende Folgeprüfung. Die Anwendung koppelt neue Versionen an die freigegebene Vorgänger-ID und die Dokumentrevision. Abweichende Versionen, veraltete Arbeitskopien und konkurrierende Nachfolger führen zu HTTP 409. Unveränderte Bytes oder ein Formatwechsel führen zu HTTP 400.

Die Reservierung einer Folgefassung und die Quarantäne entstehen gemeinsam. Ein bedingter Schreibzugriff schützt Revision und Reservierung. Ein eindeutiger Index erlaubt je Dokument höchstens einen offenen Nachfolger. Ein weiterer erlaubt je Vorgänger nur einen freigegebenen Nachfolger. Die Freigabe erhöht die Revision, setzt Einstufung, Termin, persönliche Zuweisung und Abschluss zurück und veröffentlicht die neue Fassung in derselben Transaktion. Frühere Versionen bleiben für die aktuell Berechtigten lesbar. Nicht freigegebene Nummern werden nicht wiederverwendet.

Der [Verarbeitungsdienst](../operations/DOCUMENT-PROCESSING.md) erhält weder Benutzer- und Mandantendaten noch Speicherzugänge. Bei nicht verwertbarem Scan HTTP 400. Bei Dienstausfall oder fehlerhafter Antwort HTTP 503. Ein fehlgeschlagener Office-Prüflauf hinterlässt ein gesperrtes Dokument mit entsprechendem Status. [Office-Übergabe und Konfliktlösung](../user/VERSIONEN.md).
