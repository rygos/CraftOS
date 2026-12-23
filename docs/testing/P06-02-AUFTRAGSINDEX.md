# P06-02 · Eigene Aufträge über Projektgrenzen hinweg

[Auftrag #294](https://github.com/rygos/CraftOS/issues/294) · [Bestehende Freigabe](../api/MOBILE-AUFTRAEGE-V1.md) · [M13](../project/feature-backlog/M13.json)

Der [Fachkern](../../src/Modules/Scheduling/Infrastructure/MobileOrderIndex.cs) verarbeitet ausschließlich Nachweise aus geschützten Serverabfragen. Liste und Detail ergänzen den projektbezogenen Abruf aus [#303](https://github.com/rygos/CraftOS/pull/303). Es gelten die bisherigen Rollen, Rechte, Datenbankrichtlinien und Revisionen.

## Leseverträge

Basis ist `/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/mobile-orders`. Die neuen Wege verwenden dieselben sechs Leserechte und die persönliche Sitzung aus #303. Der Client darf weder eine Zielperson noch eine Niederlassung oder eine Projektliste vorgeben.

| Abruf | Ausgabe |
| --- | --- |
| `GET` auf dem Basispfad, optional `?after={assignmentId}` | Bis zu 25 Einträge mit `assignmentId`, `assignmentRevision`, `orderNumber`. Dazu `next` mit der Kennung der letzten sichtbaren Fassung, falls eine weitere sichtbar ist. |
| `GET /{assignmentId:guid}` | `projectRevision` der einzelnen Aufgabe und unter `assignment` genau die Felder des bisherigen persönlichen Eintrags aus #303. |

Jede Zuordnungsfassung hat eine eigene zufällige Kennung. Dieselbe Auftragsnummer kann in mehreren Einsätzen vorkommen. Nur die Kennung der Fassung darf als Auswahl und Seitenzeiger dienen. Ein veralteter Zeiger oder eine unzugängliche Detailkennung ergibt 404. Eine leere UUID ergibt 400. Eine leere erste Seite hat weder Zeiger noch Projektstand. Der Abruf enthält keine Gesamtzahl, Kunden- oder Projektkennung, Titel, Adressen, Kontakt-, Personal-, Kalender- oder Historiendaten. Antworten dürfen nicht zwischengespeichert werden.

## Schutz der gemeinsamen Seite

1. [Scheduling](../../src/Modules/Scheduling/Infrastructure/MobileOrderSelection.cs) ermittelt unter der persönlichen RLS-Richtlinie die letzten Zuordnungen je Buchung und die aktuellen Termine. Diese kurze Transaktion endet vor dem CRM-Zugriff. Sie liefert nur interne Suchschlüssel und erteilt keine Freigabe.
2. [CRM](../../src/Modules/CRM/Infrastructure/ActiveSiteSets.cs) hält aktive Kunden und ihre Standorte in stabiler Reihenfolge gesperrt. [Projects](../../src/Modules/Projects/Infrastructure/SelectedTasks.cs) schützt die betroffenen Projektpläne ebenfalls in stabiler Reihenfolge. Es prüft die Gesellschaft, den Leserkreis des Standorts einschließlich Mitgliedschaft und die offene Aufgabe mit Paket und Auftrag. Die vollständige Akte bleibt in Projects.
3. Bei weiterhin geschützten Quellen prüft Scheduling erneut den persönlichen Zugang, die Niederlassung, die Personalrevision, die jüngste Zuordnung, den Termin und seine tatsächliche Besetzung. Die Sitzung wird nach dem Warten nochmals geprüft. Nur wer die Aufgabe selbst verantwortet oder für das zugehörige Team gebucht wurde und weiterhin dazu gehört, kann den Eintrag sehen. Überlappende wirksame Abwesenheiten im verbleibenden Einsatzzeitraum sperren ihn.
4. Die Suche lädt feste Blöcke von bis zu 27 neuen Schlüsseln. Überschreiten bisherige und neue Schlüssel gemeinsam 27, prüft der Server den neuen Block vorläufig allein. Nur Schlüssel vorläufig sichtbarer Treffer werden behalten; ein nicht vollständig verbrauchter Block wird ab seinem letzten übernommenen Schlüssel erneut durchsucht. Kein vorläufiges Ergebnis verlässt die Anfrage. Der optionale Zeiger, bis zu 25 Treffer und der mögliche weitere Treffer werden vor Ausgabe gemeinsam unter den bestehenden Sperren geprüft. Ein inzwischen entzogener Treffer entfällt; der nachfolgende Treffer kann nachrücken. Ein entzogener Zeiger führt zu 404. Es gibt keinen unveränderlichen Datenstand über mehrere HTTP-Aufrufe.

## Client und weitergehende Daten

Nach bestandenem HTTP-Nachweis zuerst die persönliche Liste online laden. Für eine Auswahl das Detail frisch abrufen. Bei 401 erneut anmelden, bei 403 Auswahl und Anzeige sperren und bei ungültigem Zeiger oder Versionskonflikt die frühere Liste ausblenden und von vorn laden. Nach Wechsel von Sitzung, Mandant oder Gesellschaft auch verspätete Antworten der vorigen Sitzung verwerfen. Keine allgemeinen CRM- oder Projektverzeichnisse vorladen.

Für eine spätere Navigation wäre ein eigener, bewusst ausgelöster Abruf nur für den freigegebenen Einsatz zu prüfen. Vorab festlegen, welche Standortfelder als Ziel erforderlich sind und welcher lokale Empfänger sie erhalten darf. Für eine spätere Historie zunächst die zulässigen Ereignisarten und den Zeitraum festlegen. In diesem Schritt werden keine Ziel- oder Historiendaten ausgegeben. Es gibt keine Weitergabe an Kartendienste, keine Geräteberechtigung und keine Offline-Schreibfreigabe. Der [Konflikt vor dem ersten Abgleich](../api/MOBILE-AUFTRAEGE-V1.md#fehler-und-spätere-synchronisation) bleibt Bestandteil der späteren Geräteprüfung.

## Nachweise

Die [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/MobileOrderIndexTests.cs) prüfen die reine Auswahl. Nach lokalem Release-Build ausführen mit

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.MobileOrderIndexTests
```

Die [HTTP-Prüfung](../../tests/integration/mobile_orders_smoke.py) läuft im Host-Test mit echten Sitzungen und migriertem PostgreSQL. Sie prüft die sechs Einzelrechte, API-Token, fremde Mandanten und Gesellschaften, andere Personen, Teamaufnahme, Abwesenheit, Entzug, Wechsel der Niederlassung und Umbuchung. Für verborgene Zuordnungen müssen auch Detail und Zeiger gesperrt sein.

Der [Test über zwei Kunden](../../tests/integration/mobile_order_index_smoke.py) erzeugt 28 Buchungen mit verschiedenen Projektständen. Er erwartet 25 und 3 eindeutige Zuordnungen, prüft die exakten Detailfelder und blendet 27 Buchungen durch Standortarchivierung aus. Der erste Kunde bleibt sichtbar. Nach Wiederherstellung des Standorts und Änderung des Projektplans muss die frühere Freigabe erneut entfallen.

Die zusätzliche deterministische HTTP-Regression zu [#316](https://github.com/rygos/CraftOS/issues/316) kopiert ausschließlich synthetische Zuordnungen in die flüchtige PostgreSQL-Testdatenbank: 25 sichtbare Schlüssel, 81 verborgene und fünf weitere sichtbare Schlüssel sowie der ursprüngliche Treffer. Beide Seiten müssen vollständig, geordnet und ohne Duplikate sein. Bei exklusiver Projektsperre warten Liste, Detail und Zeiger nach ihrer ersten Suche; der Test entzieht die angefragte Fassung vor Freigabe der Sperre per HTTP. Erwartet sind die mit einem nachrückenden Treffer gefüllte Liste und zweimal 404. Danach auch den verborgenen Zeiger und die endgültigen Seitengrenzen prüfen.

Nach Sicherung und Wiederherstellung dieselben Antworten und unveränderte Zuordnungsrevisionen prüfen. Keine echten Nutzerdaten verwenden.

### Lokale Leistungsmessung (#316)

Getrennte synthetische PostgreSQL-18.7-Cluster, echte persönliche HTTP-Sitzungen und migrierte Release-Hosts. Messung bei bereits aufgewärmten Anfragen, je drei Wiederholungen und Median, 30 sichtbare Zuordnungen. Die Ausgangswerte stammen vom bisherigen Head `b8b91d99`, die neuen vom synchronisierten Stand `bfd00a3` mit der gezielten Schleifenänderung. Die SQL-Anzahl erfasst die obersten Statement-Aufrufe der Anwendungsrolle über `pg_stat_statements` einschließlich der beteiligten Module. Unterschiedliche parallele Cloud-Last begrenzt den Vergleich der Laufzeiten; keine absolute Zeitgrenze im regulären Regressionstest. Kein Client-Timeout wurde erhöht.

| Fall | Seite | Alt ms / SQL | Neu ms / SQL |
| --- | ---: | ---: | ---: |
| 1000, lange Lücke | 1 | 24.746,65 / 24.290 | 2.644,36 / 2.013 |
| 1000, lange Lücke | 2 | 1.576,33 / 1.924 | 3.704,58 / 1.871 |
| 1000, verteilt | 1 | 3.907,29 / 4.574 | 3.749,08 / 1.589 |
| 1000, verteilt | 2 | 442,71 / 652 | 1.234,99 / 546 |
| 1000, alle sichtbar (Kontrolllauf Lücke) | 1 | 62,04 / 69 | 80,56 / 69 |
| 100, Lauf Lücke | 1 | 614,47 / 440 | 667,91 / 211 |
| 100, Lauf verteilt | 1 | 658,26 / 440 | 397,25 / 211 |

Die erste Seite mit langer Lücke fällt von 458 Such-/Prüfrunden auf 37 Suchen und 38 Prüfungen; rund 92 % weniger SQL-Aufrufe. Die Folgeseite ist in den neuen Messungen trotz etwas weniger SQL-Aufrufen langsamer. Es handelt sich nicht um einen allgemeinen Leistungsnachweis. In getrennten Lastversuchen wurde während einer laufenden Anfrage der erste bereits geprüfte Treffer entzogen; die Antwort enthielt die nachrückenden Treffer 2 bis 26, Detail und Zeiger waren 404. Die Messdaten enthielten ausschließlich synthetische Zuordnungen, keine Produktivdaten.

Die mobile Darstellung, verspätete Antworten nach Profilwechsel sowie die getrennten Offline- und Gerätefälle in [#267](https://github.com/rygos/CraftOS/issues/267) bleiben offen.
