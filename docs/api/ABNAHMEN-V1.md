# Abnahmen und Mängel · V1

[Projektakte](PROJECTS-V1.md) · [Anleitung](../user/ABNAHMEN.md) · [Prüfung](../testing/P03-16-ACCEPTANCE.md)

Basis ist `/api/v1/tenants/{tenantId}/projects/customers/{customerId}/projects/{projectId}/file`. Verbindlich sind die [Vertragsdatentypen](../../src/Modules/Projects/Contracts/Inspections.cs) und die [Endpunkte](../../src/Api/DocumentEndpoints.cs).

| Methode und Pfad relativ zur Akte | Ergebnis |
| --- | --- |
| `GET` mit optionalem `?siteId=` | Berechtigte erhalten in der Projektakte `inspections` mit Rechten, Protokollen, Fällen, Fristen und `today` für Europe/Berlin. Anderen fehlt das Feld. |
| `POST /inspections` | Fügt genau einen Vorgang an und liefert die aktuelle Projektakte. |
| `GET /inspections/{handoverId}/proof` | Separater Abruf von Name, optionaler Zeichnung und SHA-256 des zugehörigen Protokolls. |

## Benötigte Rechte

Vorausgesetzt sind aktive Mitgliedschaft, Gesellschaftsbezug, Kunden- und Projektzugriff, `crm.customers.read`, `crm.properties.read`, `projects.directory.read` und `projects.inspections.read`. Für Änderungen muss der Kunde aktiv und jede Baustelle sichtbar sein. Ein Baustellenfilter liefert eine Leseansicht. Die API schreibt stets gegen die Revision der ganzen Akte. Ein Gesamtprotokoll mit einem ausgeblendeten Teil erscheint auch nicht über eine zugehörige Frist oder einen Mangel.

| Recht | Zusätzliche Befugnis |
| --- | --- |
| `projects.inspections.record` | Teil- und Gesamtabnahmen hinzufügen |
| `projects.inspections.proof` | Zum sichtbaren Protokoll den geschützten Nachweis öffnen |
| `projects.defects.manage` | Mangel anlegen und offene Fälle neu zuweisen. Erfordert zusätzlich beide Dokumentenleserechte. |
| `projects.defects.report` | Als zugewiesene aktive Mitgliedschaft die Behebung melden |
| `projects.defects.verify` | Als andere Person eine gemeldete Behebung prüfen |
| `projects.warranty.manage` | Fristgrundlagen eintragen, ändern oder zurückstellen |

Für Fotometadaten und Zuordnung gelten `documents.files.read` und `documents.team.read`, für eine neue Ablage zusätzlich `documents.files.edit`. Ohne Leserechte bleibt nur `hasPhoto`. Der Download unter `/api/v1/tenants/{tenantId}/documents/{documentId}/versions/{versionId}/content` prüft die Rechte an der Version und den Fachbezügen erneut. Der Host verwendet die Dokumentenschnittstelle außerhalb der Projekttransaktion. Projects speichert IDs, Versionsnummer und Prüfsumme, keine Bildkopie.

## Schreiben

Jeder Auftrag hat eine frische UUID in `requestId`, die zuletzt gelesene `revision` und genau eine der folgenden Aktionen. Wiederholung desselben Inhalts durch denselben Akteur in dieser Akte liefert den aktuellen Stand. Eine geänderte Nutzlast unter gleicher Kennung oder eine überholte Revision ergibt 409. Bei verlorener Antwort den aktuellen Stand prüfen. Anfragen bis 128 KiB, Datumsfelder im Format `YYYY-MM-DD`.

| Feld | Inhalt und Prüfungen |
| --- | --- |
| `handover` | `kind` ist `partial` oder `final`. `date` bis heute, `packageIds` mit 1 bis 500 verschiedenen erledigten Arbeitspaketen, `scope`, optional `reservations`, `signedName`, optional `ink` und `confirmed: true`. Jede Teilabnahme betrifft nur neue Leistungen. Eine Gesamtabnahme umfasst alle Pakete und verweist für frühere Teilabnahmen auf `originalId` und `originalDate`. |
| `defect` | `handoverId`, `packageId`, `place`, `description`, `found` zwischen Protokoll und heute, `responsibleId` aus `GET /people`, `due` frühestens am Feststellungstag und `photo` aus `documentId` und `versionId`. |
| `reassign` | `defectId`, aktive `responsibleId`, `due` frühestens heute, `reason`. Nur im Zustand `open` und nur bei einer Änderung. |
| `repair` | `defectId`, `date`, `work`, optional ein weiterer Fotobeleg. Von `open` zu `reported`. |
| `review` | `defectId`, `date`, `accepted` und `note`. Von `reported` je nach Entscheidung zu `closed` oder `open`. Kein früheres Datum als beim vorangegangenen Schritt. |
| `warranty` | `handoverId` der ersten Abnahme des Pakets, `packageId`, `basis`, `reference` und `reason`. Bei `acceptance` entspricht `start` dem protokollierten Datum, bei `agreement` dem dokumentierten Beginn. `end` liegt danach. `review` verlangt einen vorangehenden Zeitraum und lässt beide Termine weg. |

Ein [Fotobeleg](../../src/Host/Web/InspectionEvidence.cs) muss exakt zum Kunden, Projekt und zur betroffenen Immobilie gehören. Nur die aktuell lesbare, freigegebene PNG-Version eines Teamdokuments ohne Anlagenbezug ist zulässig. Keine Eingangsquarantäne. Der Server vergleicht den SHA-256-Wert beim Abruf und begrenzt das Bild auf 8.192 Pixel je Achse und 20 Megapixel. Der Browser speichert neu ausgewählte Aufnahmen als verkleinerte PNG-Kopie. Ein abgelehnter Nachweis erzeugt keinen Mangel.

## Aufbewahrung und Grenzen

Die Projektchronik bleibt unter der bestehenden RLS und lässt für die Laufzeit nur Lesen und Anfügen zu. Aufeinanderfolgende Vorgänge teilen sich den Revisionszähler mit der Planung. Nach dem Abschluss dürfen nur Abnahme-, Mängel- und Fristeinträge folgen. Der gespeicherte Abschlussbericht wird dadurch weder neu berechnet noch ersetzt.

Die Zeichnung erlaubt höchstens 32 Linien, zusammen 1.600 Punkte im Bereich 640 × 200 mit mindestens zwei verschiedenen Punkten je Linie. Name und Zeichnung werden mit ASP.NET Core Data Protection zweckgebunden nach Mandant, Projekt und Abnahme geschützt. Bei nicht lesbarem oder unpassendem Nachweis gibt es keine Ersatzdaten. Schlüssel separat mit wiederherstellen und Zugriffe darauf begrenzen. Dies ist ein internes Protokoll. Weder die rechtliche Einordnung des Vorgangs noch die Wirksamkeit einer Frist werden automatisiert festgestellt.

Die Schnittstelle unterscheidet unvollständige Angaben (400), fehlende Befugnisse (403), unbekannte oder nicht zugängliche Bezüge (404), widersprüchliche Stände (409) und nicht verfügbare Nachweise oder Dienste (503).
