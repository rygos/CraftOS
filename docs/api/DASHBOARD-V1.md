# API v1 für Navigation und Übersicht

Alle Pfade beziehen sich auf `/api/v1/tenants`. Die [Zugangsregeln](TENANCY-V1.md) und die jeweiligen Modulrechte gelten für jeden Abruf. Die Clients halten den ausgewählten Mandanten im Arbeitsspeicher. Ein Wechsel entfernt den bisherigen Kontext und bricht laufende Anfragen der Übersicht ab. Im lokalen Browserspeicher steht für die öffentliche Farbauswahl ausschließlich `craftos.appearance` mit `light` oder `dark`. Angemeldete Konten verwenden die versionierte [Profil-API](USERS-V1.md).

## Auswahl und Navigation

- `GET /choices?after={id}` liefert `items` mit je `id` und `name` für bis zu zwölf eigene Mandanten, absteigend nach Mandanten-ID. Auf der ersten Seite entfällt `after`. `next` ist die exklusive Grenze der Folgeseite oder `null`. Der Name wird nach der Auswahl des jeweiligen Datenbankkontexts zusammen mit einer erneuten Prüfung der Mitgliedschaft gelesen. Der bisherige Listenaufruf ohne Namen bleibt unverändert. Ein gebundener API-Zugang ist für die Auswahlliste ausgeschlossen.
- `GET /{id}/workspace` liefert die Möglichkeiten der aktuellen Mitgliedschaft für die Navigation. Alle Einträge sind boolesch. Der Client verwendet daneben die Rechte der [Mandantenansicht](TENANCY-V1.md), die Plattformberechtigung des Kontos und das Vorliegen einer persönlichen Sitzung. Der Server prüft jede Fachoperation erneut.

| Feld | Erforderliche Leserechte |
| --- | --- |
| `customers` | Kunden |
| `pipeline` | Kunden und Pipeline |
| `catalog` | Artikel |
| `documents` | Kunden und Dokumente |
| `templates` | Dokumentvorlagen |
| `costs` | Kostenvoranschläge oder interne Kalkulation zusammen mit Einkaufspreisen |
| `quotes` | Angebote, Kunden, Adressen und Vorlagen |
| `projects` | Kunden und [Projektverzeichnis](PROJECTS-V1.md) |
| `orders` | Kunden und [Aufträge](ORDERS-V1.md) |
| `costSources` | Interne Kalkulation und Einkaufspreise, etwa für die Übernahme eines Sollwerts |

## Lesemodelle

Alle folgenden Pfade beginnen mit `/{id}`. Die Übersicht liest nur die freigegebenen Bereiche. Einzelne Antworten können zu verschiedenen Zeitpunkten entstehen. Eine fehlgeschlagene Abfrage erzeugt keinen erfundenen Nullwert.

| GET | Antwort und Begrenzung |
| --- | --- |
| `/crm/customers/summary` | Array aus `kind` und `count`. Nur aktive Kunden des Mandanten, gruppiert nach Kundenart. Leere Gruppen fehlen. |
| `/crm/leads/upcoming?through=YYYY-MM-DD` | `total` und bis zu fünf eigene Wiedervorlagen aktiver Kunden bis einschließlich `through`, aufsteigend nach Termin und ID. Die Zeilen enthalten `id`, `customerId`, `customer`, `title` und `due`. Die Übersicht übergibt den lokalen Kalendertag plus sechs Tage. |
| `/sales/quotes/availability?companyId={uuid}` | Liefert nach Gesellschafts- und Leserechtsprüfung ausschließlich `enabled` für die Angebotsfunktion M36. Bei deaktivierter Funktion wird keine Angebotsstatistik angefordert. Die übrigen freigegebenen Bereiche bleiben nutzbar. |
| `/sales/quotes/overview?companyId={uuid}&through=YYYY-MM-DD` | Nach Prüfung der Gesellschaft und aller Rechte der [Angebotsliste](QUOTES-V1.md) liefert eine Transaktion mit wiederholbarem Lesen die Zähler, den zeitlichen Verlauf und die fünf zuletzt bearbeiteten Angebote. |

Für Angebote ist `through` der Stichtag mit Jahr 1900 bis 9998. Je Angebots-ID wird nur die höchste Fassung der gewählten Gesellschaft einbezogen. `total` zählt alle diese Fassungen. `active` zählt offene Entwürfe und freigegebene Fassungen, deren Datumsintervall den Stichtag einschließt. Angenommene und zurückgezogene Fassungen sowie interne Folgeentwürfe mit `acceptedRevision` zählen nur in `total` und in der zeitlichen Verteilung. Der heutige Entscheidungsstand gilt auch bei abweichendem Stichtag. `expiring` zählt daraus die Intervalle, die spätestens sechs Tage nach dem Stichtag enden. `days` enthält `date` und `count` je belegtem Angebotsdatum vom ersten Tag des elften Vormonats bis einschließlich Stichtag. `recent` entspricht den Zeilen der Angebotsliste, absteigend nach Speicherzeit und ID. Weder Positionsinhalte noch Preise oder PDFs werden für die Übersicht geladen.

Die Darstellung vergleicht sieben Tageswerte, sechs Fünftageswerte oder sechs Kalendermonate bis zum Stichtag mit den jeweils vorangehenden Zeiträumen. Ein Diagramm ohne Daten zeigt einen Hinweis. Eine einzelne nicht verfügbare Teilabfrage kann wiederholt werden. Bei 401 wird die Anmeldung verworfen, bei 403 oder 404 wird der Mandantenkontext der Übersicht geschlossen. Für Details und Downloads gelten die jeweiligen Modulverträge.
