# Technische Phasenprüfung P04

[Phasenziel](../project/BACKLOG.md#p04) · [Einzelprüfungen](ACCEPTANCE-MATRIX.md#p04--einkauf-und-lager) · [Letztes Paket](P04-15-ACCEPTANCE.md)

## Ergebnis

Für Auftrag **AU-207** ließ sich der Materialbedarf aus dem freigegebenen Plan ermitteln, bestellen, einlagern, reservieren und mit dem richtigen Nettobetrag belasten. Die [gemeinsame Prüfung](../../tests/integration/matching_smoke.py) verfolgt Bestellung, Lager und Projekt am selben Beispiel. Der Bestand blieb durch die Rechnung unverändert. Die betreffenden Liefermengen waren danach für weitere Rechnungen verbraucht.

| Schritt | Beobachtetes Ergebnis |
| --- | --- |
| [Bedarf](P04-03-ACCEPTANCE.md) und [Bestellung](P04-02-ACCEPTANCE.md) | Aus dem Arbeitspaket „Montage der Kabelwege“ im Projekt PR-52 entstanden zwölf Montageschienen zu je 9,25 EUR. Nach Freigabe und Testversand lag die Bestellnummer für den Abgleich vor. |
| [Wareneingang](P04-07-ACCEPTANCE.md) und [Einlagerung](P04-05-ACCEPTANCE.md) | Sieben Stück wurden zunächst gesperrt. Erst Qualitätsfreigabe und Buchung im Baustellenlager machten sie anrechenbar. Mit den fünf weiteren Stück waren zwölf vorhanden. |
| [Reservierung](P04-06-ACCEPTANCE.md) | Für AU-207 waren am Lagerplatz zwölf Stück der Charge K-207 reserviert. Frei verfügbar waren null. Der Bezug zu den beiden Lieferscheinzeilen blieb erhalten. |
| [Reklamation](P04-09-ACCEPTANCE.md) und [Abgleich](P04-15-ACCEPTANCE.md) | Eine offene Beanstandung blockierte die volle Rechnungsmenge. Nach Rücknahme der Beanstandung blieb die Rechnung über 117,00 EUR wegen des Preises gesperrt. Die passende Rechnung über 111,00 EUR wurde einmal zugeordnet. |
| [Nachkalkulation](../user/PROJEKTE.md#soll-und-ist-vergleichen) | Die Projektakte weist Rechnung, Bestellung, Auftrag und beide Lieferzeilen aus. Erst mit der Freigabe durch ein zweites Konto flossen die 111,00 EUR in den Vergleich mit 120,00 EUR Soll ein. Damit lag der Aufwand 9,00 EUR unter Plan. |

## Vollständigkeit

Die [Matrix](ACCEPTANCE-MATRIX.md) führt 15 Arbeitspakete mit ihren eigenen Nachweisen. Die Abfrage `python3 tools/feature_backlog.py --json` ergibt für `ownerPackage` mit Präfix `P04-` insgesamt **52 Anforderungen** mit Implementierung und ausgeführter Prüfung. Davon gehören 14 zum Einkauf (M07), 20 zu den Großhandelsschnittstellen (M08) und 16 zum Lager (M09). Die Bestellung aus der Planung (REQ-M18-L932) und die niederlassungsbezogenen Lager (REQ-M32-L1277) sind ebenfalls P04 zugeordnet. Beteiligungen an späteren Phasen zählen nicht mit.

Für die Integration gelten die [vier Prüfbereiche und das Review](../../CONTRIBUTING.md#review-und-branchschutz) des Pull Requests zu [P04-15](https://github.com/rygos/CraftOS/issues/148) und die Kontrolle auf `main`.

## Offene Freigaben

Die technische Prüfung verwendet lokale Testkonten, Lagerbuchungen, Belege und nachgestellte Lieferantensysteme. Es wurde keine echte Bestellung versandt. Für den produktiven Einsatz sind unter anderem die [Voraussetzungen der Lieferantenprofile](../operations/LOCAL-BACKEND.md#offene-voraussetzungen-je-profil), Fachprüfungen und [offenen Betriebspunkte](../project/BLOCKERS.md) zu klären. Der Status gilt für den technischen Umfang der Phase.
