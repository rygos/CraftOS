# Purchasing V1 · Lieferanten

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}/purchasing`. Sie verlangen einen angemeldeten Kontozugang und eine aktuelle Mitgliedschaft. Antworten mit Fachdaten sind nicht zwischenspeicherbar. JSON mit unbekannten Eingabefeldern wird abgewiesen. Die Größenbegrenzung beträgt 32 KiB. Die exakten Felder stehen in den [Verträgen](../../src/Modules/Purchasing/Contracts/Suppliers.cs).

## Zugriffe

| Recht | Wirkung |
| --- | --- |
| `purchasing.suppliers.read` | Grundrecht für alle Aufrufe, Verzeichnis und Stammdaten im Mandanten, Bewertungen nur in zugeordneten Gesellschaften |
| `purchasing.suppliers.edit` | Anlegen, Stammdaten ändern und Sperre setzen oder lösen |
| `purchasing.reviews.edit` | Neue Bewertung für die Gesellschaft |
| `purchasing.agreements.read` | Vertragsverlauf und gültige Konditionen der Gesellschaft |
| `purchasing.agreements.edit` | Nur zusammen mit Vertragsleserecht neue Fassungen und Aufhebungen |
| `catalog.products.read` | Artikel nach Lieferantenschlüssel und Fremdnummer auflösen |

Ohne Vertragsleserecht fehlt die Eigenschaft `agreements` vollständig. Bei vorhandenem Leserecht enthält sie `history` und `effective`. Letzteres ist bei Sperre oder fehlender Gültigkeit null. Zugang und Gesellschaft werden vor jeder Abfrage erneut geprüft. Bei reinen Stammdaten gibt es auch für den Einkauf keinen Vertragsteil.

## Aufrufe

| Methode und Pfad | Verhalten |
| --- | --- |
| `GET /suppliers?term=...&after=...` | Beide Parameter optional. Bis zu 25 aktuelle Zeilen nach UUID, weiterer Cursor in `next`. Suche nach Teiltext in Nummer, Name oder Ort. Hinzu kommen `companies`, `rights` und `today` für Europe/Berlin. |
| `POST /suppliers` | `number` und `details`. Legt eindeutige Nummer und erste Stammdatenfassung gemeinsam an. |
| `GET /suppliers/{id}` | Feste Nummer und Stammdatenfassungen, neueste zuerst. |
| `POST /suppliers/{id}` | Aktuelle `revision`, vollständige `details` und `reason`. Keine Änderung der Nummer. |
| `GET /suppliers/{id}/article?number=...` | Rückgabe der internen Artikelkennung, Nummer, Bezeichnung und nicht stillgelegter Varianten. |
| `GET /companies/{companyId}/suppliers/{id}?on=YYYY-MM-DD` | Stammdaten, Bewertung bis zum Stichtag, Bewertungsverlauf und bei Berechtigung Vertragsbereich. |
| `POST /companies/{companyId}/suppliers/{id}/reviews` | Letzte Bewertungsrevision oder 0, `ratedOn`, `quality`, `punctuality`, `service` und `note`. Je Kriterium ganze 1 bis 5 Punkte. |
| `POST /companies/{companyId}/suppliers/{id}/agreements` | Letzte Revision je Vertragsnummer oder 0, `reference`, `validFrom`, `validThrough`, `discount`, `terms`, `reason` und `withdrawn`. Bei Aufhebung müssen Laufzeit, Rabatt und Konditionen der letzten Fassung entsprechen. |

Nach Erfolg liefert jeder Aufruf HTTP 200 mit der gespeicherten oder abgefragten Darstellung. Ungültige Angaben ergeben 400, fehlende Rechte oder eine nicht freigegebene Gesellschaft 403, unbekannte oder nicht sichtbare Datensätze 404. Eine belegte Nummer, Versionskonflikte, Sperren und Überschneidungen ergeben 409. Nach Verlust einer Antwort den Stand lesen und vor einem erneuten Schreiben vergleichen.

## Stand und Historie

Die Nummern folgen dem gemeinsamen [Katalogformat](../../src/Modules/Catalog/Contracts/CatalogNumber.cs). Der Rabatt ist eine Dezimalzeichenfolge mit Punkt, ohne Vorzeichen, höchstens zwei Nachkommastellen und kleiner als 100. Die Ausgabe hat zwei Nachkommastellen. `terms` ist erklärender Text. Der Rabattwert ist der einzige strukturierte Prozentsatz. Es gibt keine automatische Auswertung von Bedingungen im Freitext.

Geschäftsdaten liegen zwischen 1900 und 9998. Die Bewertung ist das gleich gewichtete arithmetische Mittel auf zwei Nachkommastellen. Ausschlaggebend sind der jüngste Bewertungstag bis zum Bestelldatum und danach die höchste Revision dieses Tages. Bei Verträgen gilt nur die höchste Revision der jeweiligen Referenz. Die Laufzeit schließt Anfang und Ende ein. Sperren und aufgehobene Verträge schließen die Anwendung aus. Die [Testanleitung](../user/LIEFERANTEN.md) erläutert den Unterschied zwischen Gültigkeit und Aufzeichnung.

Im Schema `purchasing` darf die Laufzeit nur lesen und anfügen. Jede Änderung trägt Akteur und UTC-Zeitpunkt. Schreibzugriffe sperren den Lieferanten für die Transaktion auch bei verschiedenen Gesellschaften. Ein identischer Auftrag zum Anlegen wird durch den eindeutigen Schlüssel abgewehrt. Die serverseitige Nummernauflösung ruft Catalog erst nach der abgegrenzten Lieferantenabfrage auf. Es gibt keinen direkten Lesezugriff auf fremde Modultabellen.
