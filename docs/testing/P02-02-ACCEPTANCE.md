# P02-02 · Ansprechpartner und Adressen

17.12.2026 · [Issue #61](https://github.com/rygos/CraftOS/issues/61) · REQ-M01-L364, REQ-M01-L366 · [Bedienung](../user/ADRESSEN.md) · [API](../api/ADDRESSES-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Adressen | Bestanden. Rechnung, Lieferung, Objekt und Baustelle hatten vier getrennte Adressen. Auswahl und Korrektur erhielten die führende Null in der Postleitzahl. Ein Wechsel der Rechnungsadresse ließ die anderen Zwecke unverändert. Eine gelöste Auswahl entfernte keine Stammdaten. |
| Geschäftsrollen | Bestanden. Auftraggeber, Eigentümer und Empfänger wurden mit verschiedenen Kundenkennungen gespeichert und erneut abgerufen. Ein archivierter und ein mandantenfremder Empfänger waren nicht zuweisbar. Ein Fehler ließ die gesamte vorige Auswahl und die Revision unverändert. |
| Kontext | Bestanden. Unzulässig waren eine Adresse des Nachbarkunden, ein falscher Zweck, ein fremder Mandant und unbekannte Kennungen. Die Laufzeitrolle sah ohne konkreten Kunden keine Adresse und nach dem Kundenwechsel nur die passende Teilmenge. Reine Kundenrechte reichten nicht. Lesezugriff gestattete keine Änderung. |
| Revision | Bestanden. Veraltete Anfragen und Änderungen an einem archivierten Kunden schlugen fehl. Nur gespeicherte Änderungen erhöhten die Kundenrevision und erreichten das Journal. Doppelte Rollen, ungültige Adressarten und zusätzliche Datenbankrechte wurden abgewiesen. |
| Upgrade | Bestanden. Auf einer befüllten P02-01-Instanz wurde nur `20261217034428_CustomerAddresses` angewendet. Die Zuordnung zwischen Kunde und Kontakt, Nummer, Name, Art und Revisionen sowie die geprüften P01-Daten blieben erhalten. Der alte Host meldete sich weiterhin bereit. |

## Nachstellen

[Vorbereitung und Kommandos](TEST-INFRASTRUCTURE.md). Zuerst Release-Build und Modellabgleich. Dann `python3 -B tests/integration/host_smoke.py --browser --providers --recovery` und `bash tests/integration/pitr_smoke.sh`. Der Ausgangstest gegen den Vorgänger zeigte HTTP 404 für das Adressbuch. Nur synthetische Daten.

[Regeln](../../tests/unit/CraftOS.Host.Tests/AddressRuleTests.cs) · [PostgreSQL und API](../../tests/integration/addresses_smoke.py) · [Chromium](../../tests/e2e/addresses.spec.ts) · [Sicherung](../../tests/integration/recovery_smoke.py)

## Ergebnis und Grenzen

55 .NET-Tests und 397 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 17 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, acht Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 45 Tabellen, 27 Mandanten und 3 Objekte einschließlich der befüllten Adress- und Rollentabellen.

Im Browser wurden zwei Zwecke ausgewählt, drei verschiedene Parteien zugewiesen, erneut geladen und die Straße bei gleichbleibender Verwendung korrigiert. Die automatisierte Prüfung der Barrierefreiheit fand im Adressbuch keine Verstöße. Manuelle Bedienung und Sichtprüfung bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung ohne horizontale Überläufe oder Konsolenfehler.

Die Rollen sind Voreinstellungen des Kunden. Sie erzeugen keine Mitgliedschaft, Vollmacht, Rechnung oder Lieferung. Die Zustellbarkeit wird nicht extern geprüft. Die Objektbeziehungen mit zeitlichem Verlauf folgen in P02-03.
