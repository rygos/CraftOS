# Aufträge V1 · Übernahme eines angenommenen Angebots

[Bedienung](../user/ANGEBOTE.md#aus-einer-annahme-einen-auftrag-anlegen) · [HTTP-Vertrag](../../src/Modules/Projects/Contracts/OrderConversion.cs) · [Prüfung](../testing/P03-05-ACCEPTANCE.md)

## Vom Angebot zum Auftrag

Alle Pfade beginnen mit `/api/v1/tenants/{tenantId}/projects`. Anmeldungen, Mitgliedschaft, Leserechte und Gesellschaft werden für jeden Aufruf erneut geprüft. Die Endpunkte verwenden das persönliche Konto im Betrieb. Eine Portalannahme erteilt keine Mitgliedschaft.

| Methode und Pfad | Wirkung |
| --- | --- |
| `GET /orders/from-quote/{quoteId}?companyId=…&revision=…` | Liest die vereinbarten Leistungen. Vor der Übernahme sind `order` und `convertedBy` leer. `canCreate` zeigt das Bearbeitungsrecht an, sofern noch kein Auftrag vorliegt. |
| `POST /orders/from-quote/{quoteId}` | Erwartet ausschließlich `companyId`, die positive ganzzahlige `revision` und die `acceptanceId` aus der Vorschau. Maximal 2048 Byte. Prüft den aktiven Kunden und speichert Eingang und Verknüpfung gemeinsam. |
| `GET /customers/{customerId}/orders/{orderId}/basis` | Ruft den verknüpften Stand zu einem Auftrag der [Kundenhistorie](ACTIVITIES-V1.md) ab. Ein Auftrag ohne Angebotsbezug hat keine solche Grundlage. |

Die Antwort enthält `terms`, `order`, `convertedBy` und `canCreate`. Der Auftragskopf führt Nummer, Gesellschaft, Kunden-ID, Titel der gewählten Sprachfassung, Zeitpunkt und Auftrags-ID. Das anlegende Konto steht in `convertedBy`. Ein gelesener Auftrag mit sichtbarem Angebotsbezug hat `fromQuote: true`.

| Teil der Auftragsgrundlage | Herkunft |
| --- | --- |
| Mandant, Gesellschaft, Kunde und Anschriften | Kunden-ID, damalige Kundennummer, Name, Kundenstand und alle damals ausgewählten Anschriften aus der genauen Angebotsrevision. Aktuelle CRM-Daten dienen der Zugriffs- und Bestandsprüfung. |
| Angebotsinhalt | Titel, Absender, Empfänger, Einleitung, Sprache, Ausstellungsdatum und Frist der freigegebenen Sprachfassung. |
| Leistungsumfang | Genau eine Variante. `items` enthält die ausgewählten Positionen in Angebotsreihenfolge mit Kennung, Art, Gruppe, Menge, Einheit, Einzelpreis, Positionssumme und ggf. Paket. `packages` sind bereits in `net` enthalten. Beträge sind Dezimalstrings mit Punkt und Nettosummen in der Angebotswährung. |
| Verbindlicher Stand | Angebots-ID, Revision, Freigabe-ID, Annahme-ID, Annahmezeitpunkt, Varianten-ID und SHA-256 der veröffentlichten Kopie. Zeitangaben in UTC. |

Das Modul Sales führt [Angebotsrevision und Kundenentscheidung](QUOTES-V1.md#freigabe-und-annahme). Vor der Übernahme und beim erneuten Lesen vergleicht es den geschützten Nachweis, die Veröffentlichung und die Positionen der Fassung. Der fachliche [Lesevertrag](../../src/Modules/Sales/Contracts/AcceptedOffer.cs) gibt weder Unterschrift noch interne Kosten und Änderungsgründe weiter. Projects führt `projects.customer_order` und speichert die maßgeblichen Referenzen, Prüfsumme, Betrag, Währung und Nummernfolge in `projects.order_origin`. Die vollständige Grundlage wird über den Vertrag gelesen. Damit bleibt sie an dieselben Feldrechte gebunden. Falls die Quelle nicht geprüft werden kann, erscheint keine Ersatzfassung.

## Rechte und Wiederholung

Vorausgesetzt sind `crm.customers.read`, `crm.addresses.read`, `documents.templates.read`, `sales.quotes.read` und `projects.orders.read`. Für POST ist zusätzlich `projects.orders.edit` nötig. Der separate Annahmenachweis benötigt weiterhin `sales.quotes.proof`. Eine Zuordnung im Kundenportal oder die Freigabe einer Vorgangsbezeichnung gewährt keinen Zugriff auf die internen Auftragsdaten.

Die Nummernfolge beginnt je Mandant und Gesellschaft mit `AU-000001`. Reservierte manuelle Nummern werden übersprungen. Für beide Anlagewege wird die Nummernvergabe je Gesellschaft mit einer [transaktionsgebundenen Sperre](https://www.postgresql.org/docs/18/functions-admin.html#FUNCTIONS-ADVISORY-LOCKS) koordiniert. Der Abruf nach dem Warten verwendet [Read Committed](https://www.postgresql.org/docs/18/transaction-iso.html#XACT-READ-COMMITTED). Eindeutige Indizes sichern Auftragsnummer, verknüpfte Fassung, Annahme und Nummernfolge ab. Ein Fremdschlüssel bindet die Herkunft an Auftrag, Kunde, Gesellschaft und Mandant.

Bei unklarer Antwort mit denselben drei Angaben wiederholen oder die Vorschau aufrufen. Erfolgreiche Erstanlage und Wiederholung antworten mit 200 und demselben Original einschließlich Konto und Zeitpunkt. 400 steht für fehlerhafte Eingaben, 403 für unzureichende Rechte, 404 für unbekannte oder nicht zugängliche Quellen. Ein abweichender Annahmebezug oder eine Fassung ohne Annahme ergibt 409. Bei einem Konflikt die Vorschau neu laden. Weder Projektanlage noch Versand oder Rechnung werden ausgelöst.
