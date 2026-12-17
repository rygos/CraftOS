# P02-03 · Immobilien- und Gebäudestruktur

17.12.2026 · [Issue #63](https://github.com/rygos/CraftOS/issues/63) · REQ-M01-L365, REQ-M01-L374 · [Bedienung](../user/IMMOBILIEN.md) · [API](../api/PROPERTIES-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Struktur | Bestanden. Gebäude, Geschoss und Raum angelegt, Raum umbenannt, leeren Eintrag entfernt und Objekt erneut geöffnet. Unbekannter Vorgänger, falsche Ebene, Name eines vorhandenen Geschwisters und Entfernen mit Kindern wurden abgewiesen. |
| Objektbeziehungen | Bestanden. Drei verschiedene Kunden als Eigentümer, Mieter und Hausverwaltung. Ein Wechsel schloss den ersten Zeitraum am Beginn des zweiten. Zwei konkurrierende Wechsel ergaben 200 und 409. Eine Beendigung ohne Nachfolge erhielt den Verlauf. Rückwirkende Überschneidung, fremde Zuordnung und unbekannte Rolle blieben ohne Teiländerungen. |
| Zugriff | Bestanden. Kein Objektzugriff mit reinem Kundenrecht. Ohne Beziehungsrecht enthielt die Antwort nur Objekt und Struktur. Eine Lesefreigabe erlaubte keine Änderung. In allen drei Tabellen blieb die Laufzeitrolle ohne Kontext ohne sichtbare Zeilen. |
| Referenzen | Bestanden. Angebotsbetreff und Einsatzort lieferten dieselben Kunden- und Objektkennungen. Eine zentrale Namenskorrektur erschien in beiden Ansichten. Unpassende Kombination, unbekanntes und fremdes Objekt, Entzug und Archiv wurden in beiden Kontexten abgewiesen. |
| Upgrade | Bestanden. Nur `20261217035903_PropertyDirectory` angewendet. Der Vergleich umfasste Firmendaten, Revisionen, Mitgliedschaften, Konto- und Zugangsdaten, Kundennummer, Kontakt, Rechnungsadresse, Auswahl und Auftraggeber. Vor und nach der Migration identisch. Der vorherige Host blieb bereit. |

## Nachstellen

[Vorbereitung und Kommandos](TEST-INFRASTRUCTURE.md). Release-Build und Modellabgleich, dann `python3 -B tests/integration/host_smoke.py --browser --providers --recovery` und `bash tests/integration/pitr_smoke.sh`. Der Ausgangstest gegen den Vorgänger zeigte HTTP 404 für die Objektliste. Nur synthetische Daten.

[Regeln](../../tests/unit/CraftOS.Host.Tests/PropertyRuleTests.cs) · [PostgreSQL und API](../../tests/integration/properties_smoke.py) · [Chromium](../../tests/e2e/properties.spec.ts) · [Modulgrenzen](../../tests/architecture/check_dotnet_boundaries.py)

## Ergebnis und Grenzen

63 .NET-Tests und 423 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 18 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, acht Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 48 Tabellen, 29 Mandanten und 3 Objekte.

Im Browser wurden alle drei Ebenen und ein Mieterwechsel mit Verlauf sowie zwei Vorschauen geprüft. Die automatisierte Prüfung der Barrierefreiheit war erfolgreich. Bei manueller Bedienung wurden die Immobilie mit Raum, ein Eigentümer und der Einsatzort geprüft. Kein horizontaler Überlauf bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung. Keine Konsolenfehler.

Pro Objekt und Rolle ist eine Zuordnung zur selben Zeit möglich. Die beiden Verbraucher lesen den zentralen Bestand für ihre jeweilige Vorschau. Angebotserstellung, Kundendienstauftrag, Raumgeometrie und technische Gebäudeplanung gehören zu späteren Arbeitspaketen.
