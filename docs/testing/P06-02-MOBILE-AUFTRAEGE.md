# P06-02 · Gebuchte Aufträge einer Niederlassung

[Issue #294](https://github.com/rygos/CraftOS/issues/294) · [Vorarbeit #285 und #286](P06-02-EINZELAUFTRAEGE.md) · [M13, Zeilen 689–691, 708 und 717](../project/feature-backlog/M13.json) · [HTTP-Vertrag](../api/MOBILE-AUFTRAEGE-V1.md) · [Gesamtabnahme #267](https://github.com/rygos/CraftOS/issues/267)

**Serverseitiger Teilnachweis.** Die Freigabe vom 23.12.2026 verlangt die explizite Verbindung mit einem gebuchten Einsatz derselben Gesellschaft und Niederlassung. Der projektbezogene Abruf setzt einen bekannten Kunden und ein bekanntes Projekt voraus. Die [persönliche Liste mit Detail](P06-02-AUFTRAGSINDEX.md) ist auch ohne diese Kennungen verfügbar. Die Niederlassung stammt aus der belegten Buchungsrevision und der geprüften Zuordnung. Bestehende Projektakten, CRM-Daten und Kalender bleiben unverändert.

## Reproduzierbare Prüfung

Nach dem [Release-Build](../operations/CI.md) im Repository-Root ausführen. Für den zweiten Befehl gelten die Voraussetzungen der [Host-Prüfung](../../tests/integration/host_smoke.py).

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.MobileOrdersTests -class CraftOS.Host.Tests.AssignedOrdersTests
python3 -B tests/integration/host_smoke.py --browser --providers --recovery
```

Die [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/MobileOrdersTests.cs) variieren Buchungsschlüssel, Besetzung, Aufgabe und Einzelverantwortung. Die [HTTP-Prüfung](../../tests/integration/mobile_orders_smoke.py) verwendet synthetische Personen, aktivierte Sitzungen und die echte Laufzeitrolle. Im Mandanten **Montage · Gebuchte Aufträge** richtet die Disposition drei Aufgaben und voneinander getrennte Einsätze ein.

| Fall | Erwartung |
| --- | --- |
| Bestehende Aufgabe, gleicher Titel oder Termin ohne Zuordnung | Leere Auswahl ohne Revision. Auch ein Termin ohne Besetzung oder ohne Niederlassung genügt nicht. |
| Zwei explizite Einzelzuordnungen | Nur A-01 und A-02, ausschließlich die dokumentierten Felder. Ein fremder Seitenzeiger ist unbekannt. |
| Gebuchte Gruppe | A-03 erscheint erst mit ausdrücklicher Freigabe für die gebuchte Person. Ein späterer Zugang zum Team sieht nichts und kann für diese Besetzung keine Freigabe erhalten. |
| Berechtigungen und Scope | Jedes einzelne fehlende Recht sperrt den Vorgang. Lokaler Zugang und API-Token, andere Gesellschaft, anderer Mandant, fremde oder unbekannte Niederlassung und unpassende Kennungen bleiben gesperrt. |
| Entzug und Wiederholung | Vier gleichzeitige Wiederholungen ergeben einen Stand. Konkurrierende neue Befehle auf demselben Stand ergeben einmal 200 und einmal 409. Geänderter Inhalt und andere Aussteller können die Quittung nicht übernehmen. Ein alter Befehl öffnet einen entzogenen Auftrag nicht erneut. |
| Umbuchung, Team- oder Niederlassungswechsel | Die neue Termin- oder Personalrevision verlangt eine ausdrückliche Zuordnung. Das gilt auch bei Rückkehr. Eine wartende Leseanfrage berücksichtigt den inzwischen bestätigten Wechsel. Eine wartende Anfrage nach Kontosperre endet mit 401. |
| Abwesenheit und Projektfreigabe | Ein wirksamer Ausfall verbirgt nur den betroffenen Einsatz. Archivierte Objekte, entzogene Standortrechte und neue Projektstände verhindern die alte Freigabe. |
| PostgreSQL | Ohne gültigen Kontext keine Zeilen. Keine Einsicht in Aussteller und Zeit, keine Änderung oder Löschung. Falsche Zielmitgliedschaft, Einfügen im Lesekontext und veränderte Bezüge beim Entzug werden durch RLS abgewiesen. |
| Browser und Sicherung | [Chromium](../../tests/e2e/mobile-orders.spec.ts) vergibt und entfernt beide Rechte unabhängig voneinander. Die [Wiederherstellungsprüfung](../../tests/integration/recovery_smoke.py) verlangt ein befülltes Zuordnungsjournal im Gesamtsatz. |

## Dispositionsvorschau #486

Der bestehende Host-Lauf prüft die Vorschau im selben synthetischen Mandanten. Erwartet werden ein unveränderter Verlauf nach dem GET, alle zehn Rechte einzeln, direkte Verantwortung oder tatsächlich gebuchte Gruppe, aktuelle Gesellschaft, Niederlassung, Verfügbarkeit und Projektfreigabe. Die Tests ändern Personal und Sitzung während einer wartenden Anfrage und prüfen die erneute Validierung im POST. Der Unit-Test deckt den Ausschluss des Gründers und die Grenze von 50 Personen ab.

Die [Datenbankprüfung](../../tests/integration/dispatch_preview_smoke.py) verwendet die Laufzeitrolle nach Freigabe, Entzug und erneuter Freigabe. Fehlender Kontext sperrt die Sicht. Ein anderer Zielbezug liefert die echte Revision mit negativem Vergleich. Die Prüfung setzt abweichende FORCE-, LOGIN-, BYPASSRLS- und ACL-Einstellungen ausschließlich in zurückgerollten Transaktionen der flüchtigen Testdatenbank. Für den Paralleltest blockiert je eine Änderung der Sicht beziehungsweise der Eigentümerrichtlinie einen echten GET. Der Test weist über `pg_locks` nach, dass die gemeinsame Katalog- und Kopfabfrage wartet. Nach dem Commit der absichtlich leeren Projektion muss der GET mit 503 ohne Nutzdaten scheitern. Der Test stellt die geprüfte Definition jeweils wieder her und vergleicht den ursprünglichen Kopfstand. Auch eine vorübergehend fehlende Sicht muss zu 503 führen.

Der lokale Dump-Vergleich setzt innerhalb einer Testtransaktion `SET LOCAL ROLE craftos_host_runtime`. Der Neustart des Hosts an der wiederhergestellten Datenbank gehört zur vollständigen Wiederherstellungsprüfung. Der [Wiederherstellungstest](../../tests/integration/period_recovery_smoke.py) vergleicht Anzahl und SHA-256 über den vollständigen synthetischen Verlauf und prüft dieselbe Sicht mit der Runtime-Rolle. In den Bericht gelangen keine Kennungen oder Journalinhalte.

## Zusätzliche isolierte Prüfungen

Mit PostgreSQL 18.7, dem echten Migrator und Kestrel wurde die Vorversion `f43b334` mit einer synthetischen Teambuchung aufgebaut. Ein absichtlich belegter Indexname führte nach dem Anlegen der Tabelle zu SQLSTATE `42P07`. Tabelle und Journaleintrag wurden zusammen zurückgerollt. Nach Umbenennen des Testobjekts und erneutem Lauf blieb die Besetzung unverändert und die Zuordnungstabelle leer. Der zweite Lauf meldete den aktuellen Stand. Alter und neuer Host wurden nacheinander gegen das aktualisierte Schema gestartet. Zusätzliche Lösch- oder Audit-Leserechte, fehlendes `FORCE ROW LEVEL SECURITY` und eine falsche Richtlinienrolle ergaben jeweils 503, die Korrektur wieder 200.

Ein vollständiger `pg_dump` mit drei Freigaben und einem Entzug wurde mit `pg_restore` in eine zweite Datenbank mit den gleichen eingeschränkten Rollen eingespielt. Zeilenzahl und Prüfsumme über alle Felder stimmten überein. Beide Hosts lieferten auch in Chromium dieselbe persönliche Auswahl mit `no-store`. Ein weiterer HTTP-Lauf ergab für 28 Zuordnungen zwei Seiten mit 25 und 3 Einträgen. Nach Entzug oder Ersetzung war der bisherige Zeiger ungültig. Diese Zusatzprüfungen liefen direkt gegen lokale, flüchtige Datenbanken im Cloud-Testverzeichnis. Die reguläre Podman- und PITR-Prüfung gehört zum CI-Job `backend`.

## Offene Abnahme

Für [#293](https://github.com/rygos/CraftOS/issues/293) und P06-17 auf einem echten Gerät vor der ersten Synchronisation die Zuordnung entziehen und mit derselben Anfrage erneut synchronisieren. Beide Versuche müssen die [aktuelle Zuordnung prüfen](../api/MOBILE-AUFTRAEGE-V1.md#fehler-und-spätere-synchronisation). Es darf kein veralteter Schreibvorgang oder falscher Synchronisationsstatus entstehen. Die lokale Arbeit muss geschützt und als Konflikt erkennbar bleiben. Diese Geräteprüfung, der mobile Client, weitergehende Auftragsdaten, Verlauf, Navigation und Offline-Nutzung stehen noch aus. P06 bleibt offen.
