# P06-02 · Eigene Aufträge über Projektgrenzen hinweg

[Auftrag #294](https://github.com/rygos/CraftOS/issues/294) · [Bestehende Freigabe](../api/MOBILE-AUFTRAEGE-V1.md) · [M13](../project/feature-backlog/M13.json)

Der [Fachkern](../../src/Modules/Scheduling/Infrastructure/MobileOrderIndex.cs) verarbeitet ausschließlich Nachweise aus geschützten Serverabfragen. Dieser Zwischenstand hat keine neue HTTP-Route, Datenbankabfrage, Berechtigung oder Clientfunktion. Er setzt den geprüften Stand von [#303](https://github.com/rygos/CraftOS/pull/303) voraus. Er trifft keine Aussage zur Geräte- oder Offline-Abnahme.

## Vorgeschlagene Leseverträge

Basis ist `/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/mobile-orders`. Die neuen Wege verwenden dieselben sechs Leserechte und die persönliche Sitzung aus #303. Der Client darf weder eine Zielperson noch eine Niederlassung oder eine Projektliste vorgeben.

| Vorgeschlagener Abruf | Ausgabe |
| --- | --- |
| `GET` auf dem Basispfad, optional `?after={assignmentId}` | Bis zu 25 Einträge mit `assignmentId`, `assignmentRevision`, `orderNumber`. Dazu `next` mit der Kennung der letzten sichtbaren Fassung, falls eine weitere sichtbar ist. |
| `GET /{assignmentId:guid}` | `projectRevision` der einzelnen Aufgabe und unter `assignment` genau die Felder des bisherigen persönlichen Eintrags aus #303. |

Jede Zuordnungsfassung hat eine eigene zufällige Kennung. Dieselbe Auftragsnummer kann in mehreren Einsätzen vorkommen. Nur die Kennung der Fassung darf als Auswahl und Seitenzeiger dienen. Ein veralteter Zeiger oder eine unzugängliche Detailkennung ergibt 404. Eine leere UUID ergibt 400. Eine leere erste Seite hat weder Zeiger noch Projektstand. Der Abruf enthält keine Gesamtzahl, Kunden- oder Projektkennung, Titel, Adressen, Kontakt-, Personal-, Kalender- oder Historiendaten. Antworten dürfen nicht zwischengespeichert werden.

## Reihenfolge der Serverintegration

1. Zuerst den Detailabruf mit der bestehenden Prüfung für eine Projektakte anbinden. Über [TenantGate](../../src/Host/Web/TenantGate.cs) und den persönlichen [Scheduling-Kontext](../../src/Modules/Scheduling/Infrastructure/MobileOrderPage.cs) die aktuelle Person und ihre Niederlassung aus der Sitzung bestimmen. Unter `mobile_self` nur den eigenen Zuordnungsstrom lesen. Vor dem Filtern nach Kennung, Projekt oder Entzug den letzten Stand je Termin bestimmen. Nur die bereits lesbaren Spalten projizieren. Die erste kurze Scheduling-Transaktion liefert intern die Suchschlüssel und endet vor dem Zugriff auf CRM.
2. Mit diesen Schlüsseln [WithActiveSites](../../src/Modules/CRM/Infrastructure/PropertyService.cs), [WithCurrentPlan](../../src/Modules/Projects/Infrastructure/ProjectActivities.cs) und [WithReleasedTasks](../../src/Modules/Projects/Infrastructure/DispatchTasks.cs) im vorhandenen Nutzerkontext anwenden. Dabei müssen Kunde und Standort aktiv, Projekt, Paket und Aufgabe offen sowie Konto und Mitgliedschaft für den Standort zugelassen sein. Die vollständige Akte verbleibt in Projects. Für eine Einzelbuchung muss die gebuchte Person selbst verantwortlich sein. Für eine Gruppe muss sie im konkreten Besetzungsstand und weiterhin im selben Team derselben Niederlassung stehen.
3. Die CRM- und Projektsperren bis zur abschließenden Prüfung halten. Danach Scheduling und Personal wie in [#303](../../src/Modules/Scheduling/Infrastructure/MobileOrders.cs) gemeinsam sperren. Nach dem Warten Sitzung, aktuelle Mitgliedschaft, Betrieb, Niederlassung, Personalrevision, jüngste Zuordnung und Termin einschließlich Besetzung erneut prüfen. Erst jetzt den Zeitpunkt für die verbleibende Einsatzzeit bestimmen und wirksame Abwesenheiten lesen. Alle Eingaben des Fachkerns entstehen im Server. Ein fehlender Nachweis sperrt den Eintrag. Technische Fehler und fehlende Rechte dürfen nicht als erfolgreiche leere Liste erscheinen.
4. Erst anschließend die Liste ergänzen. Eigene Kandidaten in aufsteigender UUID-Reihenfolge in begrenzten Blöcken lesen, den Seitenzeiger einschließen und unzugängliche Einträge aussortieren. Nach 26 sichtbaren Treffern endet die Suche. Die ersten 25 werden ausgegeben. Bei zu wenigen Treffern intern weiterlesen. Keine versteckte Zuordnung als öffentlichen Zeiger verwenden.
5. **Offener Integrationspunkt** ist die gemeinsame Schlussprüfung einer Seite. Die vorhandenen Einzelrückrufe geben die Lesesperren nach jeder Akte frei. Eine bloße Verkettung kann daher einen inzwischen entzogenen ersten Treffer ausliefern. Für höchstens 25 Treffer, den weiteren Treffer und gegebenenfalls den Zeiger einen schmalen Lesevertrag für mehrere Akten vorsehen. Erst die betroffenen Kunden und Standorte in stabiler Reihenfolge durch CRM schützen, dann die Projektpläne durch Projects, anschließend die persönliche Scheduling- und Personalprüfung aus Schritt 3 für den gesamten Satz durchführen. Die Module behalten ihre eigenen Transaktionen und RLS-Kontexte. Keine verschachtelten Transaktionen desselben DbContext und keine SQL-Verknüpfungen über Modulgrenzen. Bei zwischenzeitlicher Änderung den Satz erneut bilden oder den Abruf mit 409 beenden. Ein nicht mehr sichtbarer Zeiger bleibt 404.

## Client und weitergehende Daten

Nach bestandenem HTTP-Nachweis zuerst die persönliche Liste online laden. Für eine Auswahl das Detail frisch abrufen. Bei 401 erneut anmelden, bei 403 Auswahl und Anzeige sperren und bei ungültigem Zeiger oder Versionskonflikt die frühere Liste ausblenden und von vorn laden. Nach Wechsel von Sitzung, Mandant oder Gesellschaft auch verspätete Antworten der vorigen Sitzung verwerfen. Keine allgemeinen CRM- oder Projektverzeichnisse vorladen.

Für eine spätere Navigation wäre ein eigener, bewusst ausgelöster Abruf nur für den freigegebenen Einsatz zu prüfen. Vorab festlegen, welche Standortfelder als Ziel erforderlich sind und welcher lokale Empfänger sie erhalten darf. Für eine spätere Historie zunächst die zulässigen Ereignisarten und den Zeitraum festlegen. In diesem Schritt werden keine Ziel- oder Historiendaten ausgegeben. Es gibt keine Weitergabe an Kartendienste, keine Geräteberechtigung und keine Offline-Schreibfreigabe. Der [Konflikt vor dem ersten Abgleich](../api/MOBILE-AUFTRAEGE-V1.md#fehler-und-spätere-synchronisation) bleibt Bestandteil der späteren Geräteprüfung.

## Nachweise

Die [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/MobileOrderIndexTests.cs) prüfen die reine Auswahl. Nach lokalem Release-Build ausführen mit

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.MobileOrderIndexTests
```

Vor der API-Freigabe sind folgende Prüfungen am echten PostgreSQL- und HTTP-Pfad noch offen.

- Zwei Kunden und zwei unterschiedlich versionierte Projekte, eine direkte Freigabe und eine gebuchte Teamfreigabe, unsichtbare dritte Aufgabe. Antwortfelder, Seitengrenzen, `no-store`, leere und fremde Zeiger, gültige Übergänge zwischen Projekten sowie gleiche Auftragsnummern prüfen.
- Andere Gesellschaft, andere Niederlassung, neue Mitgliedschaft, fehlendes Einzelrecht, falscher Sitzungszugang, spätere Teamaufnahme, Wechsel und Rückkehr. Sichtbare Details dürfen keine alte Fassung wiederbeleben.
- Während die letzte Akte einer Seite wartet, die erste Freigabe entziehen, die Person versetzen, den Termin umbuchen oder ein Objekt archivieren. Die Seite und der Detailabruf müssen den gewinnenden Stand berücksichtigen. Zusätzlich einen ungültig gewordenen Zeiger, eine wirksame Abwesenheit und den Ablauf des Termins während der Wartezeit prüfen.
- Datenbank nach Sicherung wiederherstellen, identische Auswahl und Entzüge prüfen. Im Client eine verspätete Detailantwort nach einem Profilwechsel verwerfen. Die getrennten Offline- und Gerätefälle in [#267](https://github.com/rygos/CraftOS/issues/267) bleiben offen.
