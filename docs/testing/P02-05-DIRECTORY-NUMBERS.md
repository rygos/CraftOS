# P02-05 · Artikelnummern, Hersteller- und Gruppenkürzel

26.12.2026 · [#365](https://github.com/rygos/CraftOS/issues/365) · [#368](https://github.com/rygos/CraftOS/issues/368) · [Bedienung](../user/ARTIKEL.md#katalognummern-einrichten) · [API](../api/CATALOG-V1.md#katalognummern) · [Artikelübernahme](../api/TRANSFERS-V1.md)

**Geprüfter Quellstand für #368 A** · `59dbc9dd9f68dfed8deb92799b8cc2f9abc20491` · **Keine Integrations- oder Produktionsfreigabe.** Der Einstieg im Web ist **Artikelstamm → Katalognummern**. Alle Identitäten, Dateien und Geschäftsdaten waren synthetisch.

## Abschlussprüfung auf nativem PostgreSQL 18.7

Die isolierten Läufe verwendeten den Release-Migrator, den HTTP-Host und die Katalogprüfungen auf temporären lokalen Datenbanken. Zwei unabhängige Quellprüfungen bestätigten diesen Stand.

| Prüfung | Ergebnis |
| --- | --- |
| [Frische Installation](../../tests/integration/catalog_number_series_smoke.py) | **127/127** bestanden. Die Rechteprüfung bestätigte die 49 Spaltenrechte und vier zusätzlichen Funktionen mit Aufruferrechten. |
| [Upgrade und logische Rückspielung](../../tests/integration/catalog_number_restore_smoke.py) | **151/151** bestanden. Ausgangspunkt war der mit Daten befüllte Stand von `main` bei `0cc7ce4a46b26e8aee937101504e9422c8cbd5dd`. Der Lauf umfasste 24 zusätzliche Prüfungen und alle 127 Katalogprüfungen nach `pg_dump` und `pg_restore` in einer zweiten Instanz. Wiederholte Anfragen lieferten dieselben IDs ohne Zählerfortschritt. |
| [.NET-Katalogtests](../../tests/unit/CraftOS.Host.Tests/CatalogDirectoryNumberTests.cs) | **10/10** bestanden, keiner übersprungen. Mit SDK 10.0.405 bestanden der Restore im Locked-Modus und das strikte NuGet-Audit einschließlich transitiver Pakete für die geprüften Projekte. Release-Builds ohne Warnungen oder Fehler. Der Secret-Scan meldete keine Treffer. |

Gegenüber den früheren Varianten mit 106 und 130 Prüfungen kamen jeweils 21 Prüfungen hinzu. Davon entfallen 14 auf den Aufrufkontext und den Höchstwert, sechs auf NULL-Argumente bei gültigem und ungültigem Kontext und eine auf die Erkennung eines nachträglich gesetzten `STRICT`.

Für die feste Prüfreferenz wurden alle 119 Einträge und beide bisherigen Funktionsprüfwerte aus dem Quellstand `8644a8db` reproduziert. Nur der Funktionskörper und das NULL-Verhalten von `directory_maximum` aus `81030195` änderten sich im Inventar. Die daraus berechneten Definitionen stimmten bei Neuinstallation, nach dem Upgrade und nach der Rückspielung jeweils bytegenau überein. Keine laufende Installation lieferte die Sollwerte.

**Offen für diesen Stand** bleiben Container- und Browserläufe, die verschlüsselte Format-2-Wiederherstellung, der gemeinsame Host-Test, die Exportprüfung, die kombinierte Integration und die reguläre CI einschließlich [#420](https://github.com/rygos/CraftOS/issues/420).

## Frühere Testvarianten und Containeraufrufe

Der frühere Bericht nennt als damaligen Produktstand `c8e14cc38e2f2a42ac42261738121c2d8da56866`. Die folgenden Befehle und Ergebnisse einschließlich der Browser- und Gesamttests beziehen sich ausschließlich auf frühere Varianten.

Der [separate Testaufruf](../../tests/integration/run_catalog_numbers.py) verwendet frisch gestartete PostgreSQL-Instanzen auf Loopback. Er erzeugt die Rollen über den vorhandenen Entwicklungs-Bootstrap, startet den gebauten Migrator und Kestrel und entfernt seine eigenen Testinstanzen am Ende. Er braucht Python 3, `psql`, das lokal vorliegende PostgreSQL-Image mit dem Digest aus `infrastructure/docker/compose.dev.yaml` und einen Release-Build. Voreinstellung ist lokales Rootless-Podman. Für den geprüften Lauf kam Docker 29.9.2 am lokalen Unix-Socket zum Einsatz.

```sh
dotnet restore CraftOS.slnx --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905
dotnet build CraftOS.slnx -c Release --no-restore
dotnet test --solution CraftOS.slnx -c Release --no-build
python3 -B tests/integration/run_catalog_numbers.py --engine docker
```

Für den zweiten Lauf die Lösung zusätzlich im separaten, vertrauenswürdigen Ausgangsstand als Release bauen. `VORHER` zeigt auf dessen Wurzelverzeichnis. Der Aufruf übernimmt keine fremde Datenbank und ändert keinen Checkout.

```sh
python3 -B tests/integration/run_catalog_numbers.py --engine docker --previous "$VORHER"
```

| Prüfung | Beobachtung auf PostgreSQL 18.7 |
| --- | --- |
| [Frische Installation](../../tests/integration/catalog_number_series_smoke.py) | 106 Prüfungen bestanden. Drei manuelle Vorgaben, sichere Vorschau, Bestätigung, manuelle und automatische Anlage, Musterwechsel mit Suffix, letzte zwölfstellige Nummer und Erschöpfung sowie unveränderte externe und übergeordnete Zuordnungen. |
| Konkurrenz und Wiederholung | Vier gleichzeitige Anfragen je Typ mit derselben UUID ergaben je eine ID. Zwei Bearbeiter erhielten über Gesellschaftsgrenzen hinweg 20 verschiedene fortlaufende Artikelnummern. Kollisionen, unbekannte Gruppen, Zeitüberschreitungen und widersprüchliche Wiederholungen ließen keine Teilanlage zurück. |
| Berechtigungen und Historie | Die Einrichtung erforderte die Gründungsmitgliedschaft und beide Artikelrechte. Die Direktanlage las einen Nachweis nur für den passenden Mandanten, Akteur, die aktuelle Mitgliedschaft, den Typ und die konkrete Anfrage. Beim Import, bei der Lieferantenübernahme und nach einem Wiedereintritt blieb der ursprüngliche Nachweis unzugänglich. |
| Datenbankrechte | Der direkte Vergleich der PostgreSQL-Rechte ergab ausschließlich 15 Spaltenrechte für SELECT, 32 für INSERT und zwei für UPDATE. Alle erteilte `craftos_catalog_owner` an `craftos_host_runtime` ohne Weitergaberecht. Vier zusätzliche Routinen laufen mit Aufruferrechten. Die bisherige Prüfung blieb erhalten. 25 einzeln zurückgerollte Änderungen an Eigentümern, Rechten, Vorgaben, Funktionen oder Triggern erkannte die Bereitschaftsprüfung. |
| Zählersperren | Import und Lieferantenübernahme konnten den Vorgänger per `SELECT FOR UPDATE` sperren. Direkte Änderungen an Revision oder Zähler blieben gesperrt. Nur die gebundenen Trigger schrieben den Fortschritt. Die Laufzeitrolle hatte keine Rechte zum Anlegen weiterer Trigger, Schemata oder temporärer Tabellen. |
| Datei und Lieferant | Bei zwei konkurrierenden Bestätigungen derselben Neuanlage einmal HTTP 200 und einmal 409. Eine erneute Vorschau erkannte den Bestand. Zwischenzeitliche Änderungen an Referenzen oder Zählern entwerteten die ursprüngliche Bestätigung. Für JSON und XLSX bestätigte die Suite je zwei konfigurierte Nummernkreise und lehnte geänderte Dateien und überholte Vorschauen ab. DATANORM, ELDANORM und BMEcat übernahmen die Originale. Reine Preisänderungen über eine Lieferantennummer ließen den Artikelzähler stehen. |
| Serialisierung | Nach einem PostgreSQL-Abbruch mit `40001` prüfte die Anwendung die Bestätigung beim erneuten Schreiben vollständig. CSV und DATANORM erzeugten jeweils genau einen Datensatz. Ein zwischenzeitlich geänderter Artikel oder ein zweiter Abbruch führte zu HTTP 409 ohne Teilanlage oder Zählerfortschritt. |
| [Upgrade und Rückspielung](../../tests/integration/catalog_number_restore_smoke.py) | 130 Prüfungen einschließlich der 106 Katalogprüfungen. Vier einzeln umbenannte Originalindizes und eine abweichende Standardberechtigung blockierten jeweils das Upgrade. Nach Wiederherstellung des erwarteten Zustands waren Migration und Wiederanlauf erfolgreich. Alte Daten blieben unverändert und erhielten keine erfundenen Urheber. Die ersten Vergaben waren `H-000022`, `G-000026` und `A-000053`. |
| Vollständiger PostgreSQL-Dump | Nach bestätigtem Import folgten `pg_dump -Fc` und `pg_restore --single-transaction --exit-on-error` in einer zweiten Instanz. Alle drei gespeicherten Anfragen lieferten dieselben IDs, ohne die Zähler zu erhöhen. Neue Einträge erhielten `H-000051`, `G-000061` und `A-000081`. |

Die Anwendung prüft Akteur, Mitgliedschaft und fachliche Rechte vor dem Datenbankzugriff. Transaktionslokale Einstellungen geben diesen Kontext an die Richtlinien weiter. Sie authentifizieren keinen Inhaber von Datenbankzugangsdaten.

### Frühere Gesamtsuite, Browserläufe und weitere lokale Prüfungen

- .NET 10.0.405, Release-Build ohne Warnungen und Fehler. 1.061 Tests bestanden, keiner übersprungen. Für `CatalogDbContext` meldete EF keine ausstehende Modelländerung. Der Architekturtest prüfte 49 Projekte und 153 Abhängigkeiten.
- Web und Browser-Tests bestanden die Typprüfung. Der Web-Build, 175 Vitest-Tests und die lokale Prüfung von Vite mit Entwicklungs- und Vorschau-Proxy bestanden.
- Alle drei [Katalognummerntests mit Chromium](../../tests/e2e/catalog-number-series.spec.ts) über das gebaute Web und den echten Host bestanden. Sie prüften eine verlorene HTTP-Antwort, wiederholte Anlage, Erschöpfung, CSV, DATANORM sowie Layout und Barrierefreiheit bei 320 CSS-Pixeln.
- NuGet-Audit einschließlich transitiver Pakete und npm-Audits für Web und Browser meldeten keine Treffer. Die lokale Web-Prüfung mit Trivy und Abgleich der Paketlisten meldete keine hohen oder kritischen Treffer.

Die frühere [SQL-Messung](../../tests/performance/catalog_duplicates.sql) auf dem vorherigen Entwicklungsstand verwendete zwei Millionen synthetische Artikel. Vier exakte Suchen nutzten die bestehenden eindeutigen Indizes. Für 200 Hersteller-Artikel-Paare zeigte der Plan 200 Indexsuchen und 1,469 ms Ausführungszeit. Die einmalige Ermittlung des Höchststands bei der Musterwahl brauchte 5,223 s, die erste Einstellung einschließlich erneuter Prüfung 5,301 s. Die anschließende Vergabe von `A-1000001` brauchte 6,321 ms. Nach dem Rollback blieben null Messartikel. Das sind einzelne lokale SQL-Messungen. Sie erlauben keine Zusage für Produktionslast oder HTTP-Laufzeiten.

### Frühere unabhängige Quellprüfungen

Die unabhängige Quellprüfung von `c8e14cc38e2f2a42ac42261738121c2d8da56866` und der erweiterten Rechteprüfungen fand keinen blockierenden Fehler. Auf ihren Hinweis prüft die aktuelle Testsuite beim direkten SQL-Zugriff den erwarteten PostgreSQL-Fehlercode.

Die unabhängige Prüfung von `de7b3db271ce862cb51afb18132c200a9070ed0a` bestätigte die Korrekturen zu Altindizes, Schema- und Rechteprüfung, Zeilensperren, konsistentem Wiederlesen und veralteten Beispielen. Das zweite Review von `a8a2e3f38209b416250e6c402f0d4b8a80fdee04` fand keinen blockierenden Fehler in der Wiederholung von Importen. Der Testaufruf wurde anschließend an den lokalen Docker-Socket gebunden. Abweichende Werte für `DOCKER_HOST` und `DOCKER_CONTEXT` wurden vor dem ersten Prozessstart abgewiesen. Die Suite erzwingt nun auch den zweiten Abbruch.

## Offene Integrationsschritte

1. Die Reihenfolge mit [Baugruppen und geschütztem Export in #413](https://github.com/rygos/CraftOS/pull/413) abstimmen. In der zentralen Übersicht stehen noch die bisherigen manuellen Angaben. Dort müssen die drei Einstiege mit den Baugruppen zusammengeführt werden.
2. Den gemeinsamen Host-Test um die erwartete Migrationsfolge und die neuen Prüfungen erweitern. Die Bereitschaftsprüfung muss auch eine vollständig fehlende neue Migration erkennen. Bei einer Altinstallation existiert bereits eine ältere Funktion namens `catalog.runtime_grants_ok()`.
3. Das Inventar des separaten Vollbackups und die geschützte Mandantenausgabe auf `catalog.directory_series_edition`, `catalog.directory_series_floor`, `catalog.directory_number_assignment` und `catalog.directory_create_receipt` abstimmen. Änderungsgründe, Akteure, Mitgliedschaften und Wiederholungsnachweise bleiben geschützt. Den offiziellen verschlüsselten Wiederherstellungsweg einschließlich Format 2 und die Ausschlüsse in Exporten separat prüfen. Der PostgreSQL-Rundlauf deckt diesen Weg nicht ab.
4. Vor jeder Freigabe den zusammengeführten Stand unabhängig prüfen und die reguläre CI einschließlich der externen Sicherheitsprüfung aus [#420](https://github.com/rygos/CraftOS/issues/420) bestehen. Dieser Zweig hat keine Integrations- oder Produktionsfreigabe. Die lokale Prüfung umfasst weder den vollständigen CI-Lauf noch Flutter oder einen Podman-Lauf.

Der frühere Versuch, mit EF ein Rückwärtsskript von `DirectoryNumberLedger` zu `AssemblyVersions` zu erzeugen, endete wie vorgesehen ohne SQL-Datei. Die [Migration](../../src/Modules/Catalog/Infrastructure/Migrations/20261226002500_DirectoryNumberLedger.cs) schützt die Historie vor dem Abbau. Eine ältere Sicherung enthält nur den damaligen Stand. Vor der Wiederaufnahme der Vergabe müssen alle später belegten Nummern und die zugehörige Historie vollständig abgeglichen und gesichert sein.
