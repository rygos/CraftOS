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
4. Jede Runde prüft höchstens 27 Zuordnungen gemeinsam. Dazu zählen der optionale Zeiger, 25 Treffer und ein möglicher weiterer Treffer. Bei ausgeblendeten Zeilen sucht der Server weiter und prüft die bisher sichtbaren Schlüssel samt Zeiger erneut. Ein inzwischen entzogener Treffer entfällt. Ein entzogener Zeiger führt zu 404. Es gibt keinen unveränderlichen Datenstand über mehrere HTTP-Aufrufe.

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

Für eine zusätzliche Prüfung mit parallelen Sitzungen die Projektsperre exklusiv halten, bis Liste, Detail und Zeiger nach ihrer ersten Suche dort warten. Anschließend die angefragte Fassung per HTTP entziehen und erst danach die Sperre lösen. Liste ohne den entzogenen Eintrag sowie zweimal 404 erwarten. Nach Sicherung und Wiederherstellung dieselben Antworten und unveränderte Zuordnungsrevisionen prüfen. Keine echten Nutzerdaten verwenden.

Die mobile Darstellung, verspätete Antworten nach Profilwechsel sowie die getrennten Offline- und Gerätefälle in [#267](https://github.com/rygos/CraftOS/issues/267) bleiben offen.
