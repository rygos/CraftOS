# P04-15 · Bestell-, Liefer- und Rechnungsabgleich

[Issue #148](https://github.com/rygos/CraftOS/issues/148) · [Anleitung mit Beispiel](../user/RECHNUNGSABGLEICH.md) · [HTTP-Vertrag](../api/RECHNUNGSABGLEICH-V1.md) · [Migration](../operations/LOCAL-BACKEND.md#rechnungsabgleich) · [Phasenprüfung](P04-ACCEPTANCE.md)

## Ausgeführte Fachprüfungen am 21.12.2026

| Prüfung | Befund |
| --- | --- |
| Rechnung mit Bestellung und Wareneingang abgleichen | Bestanden. REQ-M07-L531. Zwei geprüfte und gebuchte Zeilen zu sieben und fünf Stück deckten die zwölf bestellten Schienen. Für 117,00 EUR statt 111,00 EUR sah der Einkauf eine Differenz von +6,00 EUR. Die Bestätigung wurde abgewiesen. |
| Projektkosten einmalig übernehmen | Bestanden. REQ-M07-L536. Zwei gleichzeitige Bestätigungen und ein erneuter Aufruf ergaben für AU-207 genau eine neue Projektrevision mit 111,00 EUR Istkosten. Beleg, Position, Auftrag und beide Lieferscheinzeilen blieben sichtbar. Nach Fremdfreigabe betrug die Differenz zum Soll von 120,00 EUR genau −9,00 EUR. |
| Absender und Bezug | Ohne Übergabe war der Abgleich nicht verfügbar. Falscher Lieferant, unbekannte Bestellnummer, uneindeutige Position und eine unbekannte zweite Rechnungszeile verhinderten die Übernahme. |
| Menge und Herkunft | Gesperrte und noch ungebuchte Eingänge blieben unberücksichtigt. Eine zwischenzeitliche Reklamation verringerte die verfügbare Menge von zwölf auf elf. Eine gleich große Ersatzlieferung nach Retoure erforderte eine erneute Prüfung der Lieferscheinzeile. |
| Teilmengen und Lagerrechnung | Nach einer Rückgabe von zwei aus acht Stück konnten zwei konkurrierende Rechnungen über je vier Stück nur einmal bestätigt werden. Die letzte Teilrechnung über zwei Stück verbrauchte den Rest. Die Projektakte blieb unverändert. |
| Einheit und Preisbasis | Abweichende Einheit und abweichender Einzelpreis trotz gleicher gerundeter Summe wurden erkannt. Preisbasis, Rahmenrabatt und ein bereits rabattierter Shoppreis wurden getrennt geprüft. |
| Zuordnung ohne Materialplan | Ohne Arbeitspaket blieb die Übernahme gesperrt. Eine fremde Paket-ID wurde abgewiesen. Die gewählte zulässige Position verwies nach der Übernahme auf AU-207. |
| Unterbrochene Übernahme | Bei einem Konflikt mit einer bestehenden Quelle blieben die erfassten Mengen gebunden. Nach Klärung konnte die Übernahme fortgesetzt werden. Bei zwei Projekten blieben 18,50 EUR in AU-207 erhalten. Nur die fehlenden 12,50 EUR kamen in AU-208 hinzu. Der nächste Aufruf änderte keine der Akten. |
| Rechte und Freigabe | Fremde Gesellschaft, anderer Mandant, fehlende Kostenrechte und entzogener Lagerzugriff erlaubten keine Einsicht in die Zuordnung. Leseberechtigung allein reichte nicht zur Bestätigung. Eigenfreigabe und manuelles Überschreiben des übernommenen Betrags wurden abgewiesen. |

## Nachweis und Wiederholung

Die [Regeltests](../../tests/unit/CraftOS.Host.Tests/MatchingTests.cs) prüfen Artikel, Mengen, Einheiten und Rechenweg. Der [HTTP-Fall](../../tests/integration/matching_smoke.py) führt gegen den lokalen Host und PostgreSQL die [synthetischen Einkaufsfälle](../../tests/integration/matching_fixture.py) aus. Er verwendet ein strukturiertes UBL-Original mit Übergabe aus dem Rechnungseingang. Der Test sendet auch falsche Prüfsummen, Fassungen und Lieferzuordnungen sowie ein unzulässiges Betragsfeld. Keiner dieser Aufrufe speicherte Kosten.

Bei der ersten Erprobung konnte die Laufzeitrolle die benötigte historische Lieferantenfassung nicht lesen. Die [Migration](../../src/Modules/Purchasing/Infrastructure/Migrations/20261221131236_InvoiceMatching.cs) erlaubt im Abgleich das Lesen der an die gewählte Bestellung gebundenen Fassung. Der erneute Abgleich mit der Laufzeitrolle gelang. Die Zuordnung bleibt je Gesellschaft und Rechnung eindeutig. [Wiederanlauf](../operations/RECOVERY.md#bestellungen) und die Kontrolle der Projektquellen berücksichtigen beide Schreibschritte.

Der [Browserfall](../../tests/e2e/matching.spec.ts) öffnet den Eingang im Einkauf, prüft die Abweichung und beide Lieferscheine, bestätigt per Tastatur und liest die Quelle nach erneutem Öffnen. [Webtests](../../apps/web/src/matching.test.ts) prüfen die Anzeigezustände. Für den vollständigen Lauf die [Testumgebung](TEST-INFRASTRUCTURE.md) einrichten und aus dem Projektstamm ausführen.

```sh
python3 -B tests/integration/host_smoke.py --browser --providers --recovery
```

## Manuelle Bedienprüfung

Desktop und mobile Browseransichten wurden mit beiden Farbschemata bei 320, 390, 768, 1.440 und 1.920 CSS-Pixeln sowie mit 200 Prozent Browserzoom geprüft. Bei 320 Pixeln standen nach der Korrektur von Wortumbrüchen die Beschriftung „Wareneingang“ und der Wert untereinander. Die gewählte Paketbezeichnung blieb auch bei schmaler Auswahlliste vollständig lesbar. Auf dem Telefon blieb die optisch ausgeblendete Tabellenkopfzeile für assistive Technik erhalten. Die Karten hatten eigene sichtbare Beschriftungen.

Bei einer gehaltenen Aktualisierung blieben Auswahl, Häkchen, Fokus und Scrollposition gleich. Ein Verbindungsabbruch nach gespeichertem POST ließ sich durch erneutes Lesen auflösen. Drei Tastenbetätigungen während des Fortsetzens führten zu einem einzigen Schreibaufruf. Ein verspätetes Ergebnis erschien nach dem Wechsel der Gesellschaft nicht im neuen Einkauf. Mit einem zweiten Testkonto ließ sich der Projektwert freigeben. Die Ansicht der gespeicherten Rechnung zeigte danach **Kosten freigegeben**.

## Grenzen

Die technische Prüfung betrifft synthetische Belege im unterstützten Rechnungsprofil. Sie ersetzt weder die sachliche Rechnungsprüfung noch eine fachliche Freigabe. Automatische Zahlungen, Finanzbuchungen, nachträgliche Gutschriften und die Verrechnung späterer Retouren sind nicht Teil dieses Ablaufs. Partnerfreigaben, physische Mobilgeräte und manuelle Screenreader-Prüfung bleiben gesonderte Nachweise. Die vier Prüfbereiche und das Review zum Integrationsstand stehen im verknüpften Pull Request.
