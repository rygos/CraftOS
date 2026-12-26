# DATANORM V1

[Bedienung](../user/DATANORM.md) · [Endpunkte](../../src/Api/TransferEndpoints.cs) · [Parser](../../src/Integrations/Tabular/DatanormFile.cs) · [Katalogvertrag](../../src/Modules/Catalog/Contracts/Transfers.cs) · [Abnahme](../testing/P04-11-ACCEPTANCE.md)

Die beiden POST-Aufrufe unter `/api/v1/tenants/{tenantId}/transfers/datanorm` erfordern eine gültige Anmeldung und die Gründerrolle im gewählten Mandanten. Der Katalog prüft die Lese- und Bearbeitungsrechte für Artikel sowie die Berechtigung zum Import von Einkaufspreisen. Der Lieferant muss in diesem Mandanten aktiv sein. Die Anfragen enthalten JSON, höchstens 5.900.000 Byte. Die Dateigröße wird nach dem Dekodieren nochmals geprüft.

## Vorschau und Bestätigung

1. `/preview` nimmt `supplierId`, `manufacturerId`, `groupId` (UUID), `validFrom` (ISO-Datum von 1900 bis 9998) und `content` (Base64 der unveränderten Dateibytes) entgegen. Optional sind `listDiscount` und `rates`. Prozentwerte sind Dezimalzeichenfolgen mit Punkt und bis zu zwei Nachkommastellen von 0 bis 99.99. Für das [Beispiel 5](../../apps/web/public/vorlagen/datanorm-5.001) gilt etwa `"listDiscount":"10","rates":[{"group":"B2","discount":"20"}]`. Bis zu 3.000 Gruppen, je Schlüssel ein Eintrag. Der leere Schlüssel bezeichnet Listenpreise ohne Gruppe. Nettopreise bleiben ohne Rabatt.
2. Die Antwort enthält `version`, `issued`, `currency`, die Anzahl der Begleitsätze `supplementary`, `listGroups` mit Anzahl der Listenpreise, `issues`, `review`, `ticket` und `committed`. Jeder Eintrag in `issues` bezeichnet mit `line` und `code` die Zeile ab 1 und den Grund. 0 steht für die gesamte Datei. Keine Originalzeile in der Fehlermeldung. Bei einem Formatfehler entfällt die fachliche Prüfung.
3. `review` zeigt Lieferant, Hersteller und Gruppe. `items[]` nennt die normalisierten Eingaben unter `article`, interne Nummer und Namen, Artikel- und Preisrevision, den Nettopreis pro Einheit und `state`. `new` legt einen Artikel an, `price` fügt eine Preisfassung hinzu und `same` belässt die vorhandene Fassung. Nur vollständige, gültige Vorschauen mit Änderungen liefern ein Ticket.
   Bei einem eingerichteten [Artikelnummernkreis](CATALOG-V1.md#katalognummern) und neuen Artikeln bindet das Ticket auch `review.numberContinuation` mit `kind=product`, `revision`, `currentNext` und `proposedNext`. Dasselbe gilt für ELDANORM und BMEcat. Nur die neu übernommenen internen Originalnummern können die Untergrenze erhöhen. Bei reinen Preisänderungen entfällt das Feld. Eine geänderte gebundene Einstellung oder ein geänderter Stand erfordert eine neue Vorschau.
4. `/commit` erhält die vollständige Eingabe unter `file`, das `ticket` und `confirmed: true`. Das Ticket gilt zehn Minuten. Es ist an Mandant, Person, Mitgliedschaft und den SHA-256-Wert der typisierten Eingabe gebunden. Der Dienst liest die Datei und die Zuordnungen erneut und vergleicht den Prüfstand. Bei Erfolg liefert er `committed: true` und kein neues Ticket. Bei einem unklaren Verbindungsabbruch zuerst erneut prüfen.

Fehlerhafte Anfrage oder fehlende Bestätigung ergibt 400, fehlende Anmeldung 401, unzureichende Rechte 403, unbekannte Stammdaten 404, veraltete Bestätigung oder gesperrter Lieferant 409 und eine zu große HTTP-Anfrage 413. Zeilenfehler ergeben 200 mit Fehlerliste ohne Freigabe. Beispiele sind `version`, `length`, `character`, `action`, `unit`, `quantity`, `price`, `discount-required`, `ambiguous`, `article-conflict`, `basis`, `variant` und `older`. Die [deutschen Meldungen](../../apps/web/src/datanorm.ts) gelten auch für das herunterladbare Protokoll.

## Unterstütztes Dateiprofil

Für beide Versionen gilt CP850, LF oder CRLF, optional ein abschließendes DOS-Dateiende (1A hexadezimal). Höchstens 4 MiB, 65.000 Zeilen, 512 Byte je Satz ohne Zeilenende und 3.000 Artikel. Variable Sätze enden mit einem Semikolon. Die Feldzählung beginnt bei 1 mit dem Satzbuchstaben und schließt das leere Endfeld ein. Währungen sind EUR, CHF, USD und GBP. Unterstützt sind Artikel mit Kennzeichen N. Artikeländerungs-, Lösch- und gesonderte Rabattdateien gehören nicht zum Profil.

| Feld | Version 4 | Version 5 |
| --- | --- | --- |
| Vorlauf V | 128 Byte, `V `, Tag/Monat/Jahr ab Byte 3, `04` ab Byte 124, dann Währung. Jahre 00–49 ab 2000, übrige ab 1900. | `V;050;A;JJJJMMTT;EUR;…`, 6–16 Felder |
| Artikelsatz A | 14 Felder | 10–30 Felder |
| Lieferantenartikelnummer | 3, bis 15 Zeichen | 3, bis 15 Zeichen |
| Kurztexte | 5 und 6, je bis 40 Zeichen | 4 und 5, je bis 40 Zeichen |
| Einheit | 9, bis 4 Zeichen | 6, bis 4 Zeichen |
| Preisart | 7, 1 Liste oder 2 Netto | wie Version 4 |
| Preiseinheit | 8, Codes 0–3 für 1, 10, 100, 1.000 | 8, direkt 1–999.999 |
| Betrag | 10, positive Cent, bis 8 Stellen | 9, positive Cent, bis 10 Stellen |
| Rabattgruppe | 11, bis 4 Zeichen | 10, bis 4 Zeichen |
| Herstellerartikelnummer | aus Artikelnummer | 17, bis 35 Zeichen, ersatzweise Artikelnummer |
| Begleitdaten | B mit 17 und T mit 11 Feldern | T mit 7 Feldern |
| Ende | nach dem letzten Satz | E mit Gesamtzahl einschließlich V und E, 3–4 Felder |

B und T werden auf Aufbau, Kennzeichen N und vorhandenen Schlüssel geprüft und gezählt. Ihre Inhalte gehen nicht in den Katalog ein. Tabulator und das DOS-Steuerzeichen 1F sind ausschließlich in Textfeldern von T zulässig. Übrige nicht ausgewertete Zusatzfelder werden verworfen. Nummern und Einheitencodes beginnen mit einem ASCII-Buchstaben oder einer Ziffer, erlauben zusätzlich Punkt, Unterstrich, Bindestrich und Schrägstrich und werden in Großschreibung verglichen.

Bei der Zuordnung zählt die Kombination aus Mandant, Lieferantennummer und Lieferantenartikelnummer. Fehlende Artikel erhalten die Variante STD mit dem Faktor 1 für die Basiseinheit. Bei bestehenden Artikeln sind eine aktive STD-Variante und eine passende Preisbasis erforderlich. Eine fehlende Basis wird angelegt. Eine neuere Gültigkeit im Katalog blockiert die Datei. Unveränderte Fassung bedeutet gleicher Beginn, gleiche Menge, Einheit, Betrag und Rabatt. [Preisregeln](PRICING-V1.md) bestimmen die Beträge. Die Lieferantensperre schützt die erneute Prüfung während der Übernahme. Artikel, Einheiten, Preisimport und Fassungen werden gemeinsam in einer Katalogtransaktion gespeichert. Die Kataloghistorie enthält Importkennung, Prüfsumme, Person, Zeitpunkt und je geänderter Kondition Herkunft und Zeile. Die Datei selbst wird nicht archiviert.

## Grundlage und Grenzen

Das Profil folgt dem [Aufbau von DATANORM 5](https://www.datanorm.de/DATANORM/DATANORM5), den [Feldgrenzen](https://www.mohr-it.de/Hilfe/DatanormStudio/maximalefeldlangen.html) und dem [Aufbau von Version 4](https://hilfe.comtech.at/ce/2019/html/datanorm_datei.htm). Für Version 5 diente zusätzlich ein [nicht normativer Feldabgleich](https://github.com/mheers/datanorm-golang/blob/main/SPEC.md) als Orientierung. Beispiele und Herstellerdateien belegen die beschriebenen Teilmengen. Eine vollständige Zertifizierung ist damit nicht verbunden.
