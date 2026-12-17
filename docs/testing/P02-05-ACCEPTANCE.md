# P02-05 · Artikel- und Herstellerverwaltung

17.12.2026 · [Issue #67](https://github.com/rygos/CraftOS/issues/67) · REQ-M06-L501, L502, L505, L506, L508, L509, L511 und L515 · [Bedienung](../user/ARTIKEL.md) · [API](../api/CATALOG-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Artikelstamm | Bestanden. Gemeinsame Speicherung mit Standardvariante und Merkmalen. Doppelte interne Nummer, doppelte Variantenkennung, falsche Gruppe und veraltete Revision ohne Teiländerung abgewiesen. 27 Artikel in zwei Seiten ohne Duplikate. |
| Nummernkreise | Bestanden. Interne Nummer und qualifizierte Hersteller- und Lieferantennummern lieferten dieselbe ID. Ein zweiter Hersteller und ein zweiter Lieferant konnten jeweils dieselbe Fremdnummer belegen. Ohne Partner kein mehrdeutiger Treffer. |
| Merkmale | Bestanden. Text, Dezimalwerte und Wahrheitswerte nach Gruppenvorgabe erfasst. Typfehler und Merkmale einer anderen Gruppe abgelehnt. Geänderte Werte und zusätzliche Lieferantennummer gespeichert, übrige Werte erhalten. |
| Medien | Bestanden. Bild und Datenblatt nur an der passenden Variante. Ungültiger Dateiname, unpassende Signatur, fehlende Rechteangabe, Duplikat und Übergröße abgewiesen. Originalbytes im authentifizierten Download bestätigt. Rücknahme sperrt Abruf. Kein Zugriff aus einem anderen Mandanten. |
| Ersatz | Bestanden. Einmaliger Nachfolger, Auslaufvariante mit aktiver Alternative und Kette über eine ausgelaufene Zwischenstufe geprüft. Rückkante auch über andere Beziehungsart abgelehnt. Zwei gleichzeitige Gegenrichtungen ergaben genau einmal HTTP 200 und einmal 409. Freigaberecht zusätzlich zur Artikelpflege geprüft. |
| Kennzeichnung | Bestanden. Barcode und QR-Inhalt trafen dieselbe Komponente einschließlich Charge, Serie und führender Nullen. Falsche Codeart, falsche Großschreibung, Doppelvergabe und unbekannte Kennung abgewiesen. |
| Ersatzteilposition | Bestanden. Aktive Immobilie des Kunden, eigener Anlagenzugriff und Position geprüft. Geplantes und eingebautes Teil blieben getrennt. Unzulässiger Scan ohne Änderung, identische Wiederholung ohne zweiten Einbau. Doppelte Serienbelegung gesperrt, nach Wechsel frei. Nur bestätigte Wechsel sind protokolliert. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/CatalogRuleTests.cs) · [Hostprüfung](../../tests/integration/catalog_smoke.py) · [Browserabläufe](../../tests/e2e/catalog.spec.ts) · [Wiederherstellung](../../tests/integration/recovery_smoke.py)

102 .NET-Tests und 542 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 22 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, acht Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 79 Tabellen, 32 Mandanten und 3 Objekte.

Im Vergleichsstand P02-04 lieferte die Artikelsuche HTTP 404. Nach erneutem Bootstrap und Anwendung von ProductDirectory, VariantMedia sowie EquipmentComponents blieben die verglichenen Angaben zu Organisation, Mitgliedschaften, Konten, Adressen, Objekten, Auftrag, Nachricht und Verkaufschance unverändert. Der Host war bereit. Im frischen Stack prüfte der zweite Aufruf die Wiederholbarkeit. Entzogene Kontextangaben blendeten Datensätze aus. Zusätzliche Löschrechte auf jeder der 14 neuen Tabellen machten die Bereitschaftsprüfung und den Bootstrap negativ.

In einer separaten lokalen Testinstallation wurden innerhalb einer Transaktion eine Million Artikel mit je einer Lieferantennummer eingefügt und beide Tabellen mit ANALYZE aktualisiert. EXPLAIN ANALYZE mit Mandantenkontext und Laufzeitrolle ergab für Einzelabfragen nach interner, Hersteller- und Lieferantennummer jeweils einen Index Scan auf `ux_product_number`, `ux_product_maker` und `pk_supplier_number` mit einem Treffer. Nach ROLLBACK waren für den Messmandanten null Artikel vorhanden. Keine Aussage über Antwortzeiten der Anwendung, Freitextsuche oder parallele Last.

Beide neuen Chromium-Abläufe einschließlich Vorschau, Download, Rücknahme und Zuordnung per Tastatureingabe bestanden. Die automatisierte Prüfung der ausgewählten Ansichten fand bei 320 CSS-Pixeln keine A/AA-Verstöße. Die manuell bediente Variantenansicht zeigte bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung keinen horizontalen Überlauf und keine Konsolenfehler.

## Grenzen und Rückfall

Kleine private Testmedien. Die Prüfung umfasst die Formatkennung und den gespeicherten Inhalt. Keine Schadsoftwareprüfung oder Freigabe fremder Medien. Keine physische Scanner-, Kamera-, Drucker- oder Screenreader-Abnahme. Die Anlagenzuordnung löst keine Lagerbewegung aus. Reale Lieferantenangebote und Beschaffung folgen gesondert.

Vor dem Upgrade den gesicherten Stand prüfen, die lokalen Rollen über den Bootstrap ergänzen und den Migrator ausführen. Für einen Rückfall Anwendung und vollständige Sicherung vom gemeinsamen Ausgangsstand in eine getrennte Umgebung zurückspielen. Eine Rückwärtsmigration würde die neuen Daten entfernen.
