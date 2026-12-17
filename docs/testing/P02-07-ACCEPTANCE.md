# P02-07 · Stücklisten und Leistungen

17.12.2026 · [Issue #71](https://github.com/rygos/CraftOS/issues/71) · REQ-M06-L507 und L512 · [Anleitung](../user/LEISTUNGEN.md) · [API](../api/ASSEMBLIES-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Stücklisten | Bestanden. Ein Paket aus zwei Sätzen zu zwei Ringen mit jeweils 12,5 m und weiteren 0,5 m ergab 50,5 m. Zwei Pakete ergaben 101 m und genau eine Materialsumme. Direkte und indirekte Kreise über ältere Stände sowie die eigene Ausgabeverwendung scheiterten ohne zusätzliche Version. |
| Montagezeiten | Bestanden. 30 Personenminuten für 2 m und 90 für 8 m ergaben 12 Minuten je Meter. Im Paket wurden 606 und beim doppelten Bedarf 1.212 Personenminuten berechnet. Eine Änderung auf 15 Minuten je Meter ließ die alte Paketfassung unverändert. Die neue Fassung mit beiden Zeitansätzen ergab 1.215 Personenminuten. |
| Mengen und Grenzen | Bestanden. Dreimal ein Drittel pro Einheit bei doppeltem Bedarf ergab exakt 2 Minuten. Zwölf Ebenen zulässig, dreizehn gesperrt. Wiederholte Unterbäume über der Positionsgrenze, ungenaue Mengen, Nullwerte und mehr als vier Nachkommastellen bei Messminuten abgewiesen. |
| Rechte und Historie | Bestanden. Artikelpflege allein berechtigt zu keiner Einsicht. Zeitpflege und Paketpflege sind voneinander getrennt. Leserecht reicht zur Auflösung ohne Einblick in Preise aus. Fremde Referenzen und nicht zugehörige Fassungen abgelehnt. Die Datenbank lieferte ohne Kontext keine Zeitmessungen. |
| Konkurrenz | Bestanden. Bei zwei gleichzeitigen Änderungen einer Fassung genau ein Erfolg und ein Konflikt. Nach Auslauf einer Komponente blieb die historische Berechnung möglich, eine neue Fassung damit wurde verworfen. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/AssemblyRuleTests.cs) · [Hostprüfung](../../tests/integration/assemblies_smoke.py) · [Browserablauf](../../tests/e2e/catalog.spec.ts)

131 .NET-Tests und 584 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 24 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 87 Tabellen, 36 Mandanten und 3 Objekte.

Vor dem Upgrade antwortete die Übersicht mit HTTP 404. Nach Bootstrap und AssemblyVersions waren die verglichenen Organisations-, Kunden-, Objekt-, Vertriebs- und Artikeldaten einschließlich Einkaufspreis, Gebinde, Rabatt und Begründung unverändert. Alle elf abgefragten Rechteprüfungen lieferten wahr. Der laufende Host meldete Bereitschaft.

Im Browser wurden nach einer Mengenänderung die alte und neue Fassung getrennt berechnet. Die Ergebnisansicht bestand die automatisierten A/AA-Prüfungen bei 320 CSS-Pixeln. Beim manuellen Durchlauf ergaben zwei Heizkreis-Sets mit je sechs Ventilen und 14,5 Minuten je Ventil zwölf Stück und 174 Personenminuten. Kein horizontaler Überlauf bei 320, 390, 1440 oder 1920 CSS-Pixeln in heller und dunkler Darstellung. Keine Konsolenfehler.

## Grenzen und Rückfall

Die Zeitbasis dient der Bedarfsermittlung. Einsatzplanung, Lagerverfügbarkeit und Preisbildung von Angeboten werden separat geprüft. Manuelle Screenreader- und Produktionsfreigabe bleiben offen.

Vor dem Upgrade den Ausgangsstand vollständig sichern. Bootstrap und Migrator ausführen. Für den Rückfall Anwendung und Sicherung aus demselben Ausgangsstand isoliert wiederherstellen. Eine Rückwärtsmigration würde die vier neuen Tabellen mit Historie, Positionen und Messwerten löschen.
