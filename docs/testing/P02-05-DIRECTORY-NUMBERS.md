# P02-05 · Artikelnummern, Hersteller- und Gruppenkürzel

26.12.2026 · [#365](https://github.com/rygos/CraftOS/issues/365) · [#368](https://github.com/rygos/CraftOS/issues/368) · [Bedienung](../user/ARTIKEL.md#katalognummern-einrichten) · [API](../api/CATALOG-V1.md#katalognummern) · [Artikelübernahme](../api/TRANSFERS-V1.md)

**Isolierter Entwicklungsstand.** Ausgangspunkt ist `0cc7ce4a46b26e8aee937101504e9422c8cbd5dd`. Der Einstieg im Web ist **Artikelstamm → Katalognummern**. Vor dem Livetest sind die unten genannten Integrationsprüfungen offen. Alle verwendeten Identitäten, Dateien und Geschäftsdaten sind synthetisch.

## Reproduzieren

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
| [Frische Installation](../../tests/integration/catalog_number_series_smoke.py) | 69 Prüfungen bestanden. Drei manuelle Vorgaben, sichere Vorschau, Bestätigung, manuelle und automatische Anlage, Musterwechsel mit Suffix, letzte zwölfstellige Nummer und Erschöpfung sowie unveränderte externe und übergeordnete Zuordnungen. |
| Konkurrenz und Wiederholung | Vier gleichzeitige Anfragen je Typ mit derselben UUID ergaben je eine ID. Zwei Bearbeiter erhielten über Gesellschaftsgrenzen hinweg 20 verschiedene fortlaufende Artikelnummern. Kollisionen, unbekannte Gruppen, Zeitüberschreitungen und widersprüchliche Wiederholungen ließen keine Teilanlage zurück. |
| Berechtigungen und Historie | Vorgaben nur mit Gründungsmitgliedschaft und beiden Artikelrechten. Andere Mandanten, fehlende Kontexte und neue Mitgliedschaften erhielten keinen Zugriff auf die ursprünglichen Wiederholungsnachweise. Geänderte Rechte, Richtlinien, Vorgabewerte und Trigger wurden in zurückgerollten Prüftransaktionen erkannt. |
| Datei und Lieferant | Bei zwei konkurrierenden Bestätigungen derselben Neuanlage einmal HTTP 200 und einmal 409. Eine erneute Vorschau erkannte den Bestand. Zwischenzeitliche Änderungen an Referenzen oder Zählern entwerteten die ursprüngliche Bestätigung. DATANORM, ELDANORM und BMEcat übernahmen die Originale. Reine Preisänderungen über eine Lieferantennummer ließen den Artikelzähler stehen. |
| Serialisierung | Ein gezielt überlappender Schreibvorgang führte vor der Korrektur dreimal zu 409, danach dreimal zu 200 mit je genau einem neuen Artikel. Bei PostgreSQL 40001 im genehmigten Schreiben wird die gesamte Prüfung höchstens einmal wiederholt. Ein zwischenzeitlich geänderter Artikel oder ein zweiter Abbruch führte zu 409 ohne weitere Anlage. |
| [Upgrade und Rückspielung](../../tests/integration/catalog_number_restore_smoke.py) | 92 Prüfungen einschließlich derselben 69. Jeder der vier einzeln umbenannten Originalindizes verhinderte das Upgrade. Nach Wiederherstellung der Namen waren Migration und Wiederanlauf erfolgreich. Alte Daten blieben unverändert und erhielten keine erfundenen Urheber. Die ersten Vergaben waren `H-000022`, `G-000026` und `A-000053`. |
| Vollständiger PostgreSQL-Dump | Nach bestätigtem Import folgten `pg_dump -Fc` und `pg_restore --single-transaction --exit-on-error` in einer zweiten Instanz. Alle drei gespeicherten Anfragen lieferten dieselben IDs, ohne die Zähler zu erhöhen. Neue Einträge erhielten `H-000051`, `G-000061` und `A-000081`. |

## Weitere lokale Prüfungen

- .NET 10.0.405, Release-Build ohne Warnungen und Fehler, 1.061 Tests bestanden, keiner übersprungen. Für `CatalogDbContext` meldete EF keine ausstehende Modelländerung. Projektgrenzen für 49 Projekte und 153 Abhängigkeiten sowie vier Prüfungen an kompilierten Assemblies bestanden.
- Web und Browser-Tests bestanden die Typprüfung. Der Web-Build, 175 Vitest-Tests und die lokale Prüfung von Vite mit Entwicklungs- und Vorschau-Proxy bestanden.
- Zehn Fälle mit Chromium über das gebaute Web und den echten Host bestanden. Die Auswahl umfasste [Katalognummern](../../tests/e2e/catalog-number-series.spec.ts), Artikel, CRM-Nummern, DATANORM und Handelsadapter. Geprüft wurden unter anderem der Verlust einer erfolgreichen HTTP-Antwort, die erneute Inline-Anlage am Zählerende, Importbestätigungen und die schmale Ansicht bei 320 CSS-Pixeln.
- Parallel zum Browserlauf bestanden 125 Prüfungen aus den vorhandenen Host-Suiten für Katalog, Preise, Transfers, DATANORM, Handelsadapter und Baugruppen. Die Medienprüfung nutzte den isolierten ClamAV-Entwicklungsdienst mit dem vorgesehenen harmlosen Testfingerabdruck.
- NuGet-Audit einschließlich transitiver Pakete und npm-Audits für Web und Browser meldeten keine Treffer. Die lokale Web-Prüfung mit Trivy und Abgleich der Paketlisten meldete keine hohen oder kritischen Treffer.

Die [SQL-Messung](../../tests/performance/catalog_duplicates.sql) verwendete zwei Millionen synthetische Artikel. Vier exakte Suchen nutzten die bestehenden eindeutigen Indizes. Für 200 Hersteller-Artikel-Paare zeigte der Plan 200 Indexsuchen und 1,469 ms Ausführungszeit. Die einmalige Ermittlung des Höchststands bei der Musterwahl brauchte 5,223 s, die erste Einstellung einschließlich erneuter Prüfung 5,301 s. Die anschließende Vergabe von `A-1000001` brauchte 6,321 ms. Nach dem Rollback blieben null Messartikel. Das sind einzelne lokale SQL-Messungen. Sie erlauben keine Zusage für Produktionslast oder HTTP-Laufzeiten.

## Unabhängige Prüfung und Integrationsgrenzen

Die unabhängige Prüfung von `de7b3db271ce862cb51afb18132c200a9070ed0a` bestätigte die Korrekturen zu Altindizes, Schema- und Rechteprüfung, Zeilensperren, konsistentem Wiederlesen und veralteten Beispielen. Das zweite Review von `a8a2e3f38209b416250e6c402f0d4b8a80fdee04` fand keinen blockierenden Fehler in der Wiederholung von Importen. Der Testaufruf wurde anschließend an den lokalen Docker-Socket gebunden. Abweichende Werte für `DOCKER_HOST` und `DOCKER_CONTEXT` wurden vor dem ersten Prozessstart abgewiesen. Die Suite erzwingt nun auch den zweiten Abbruch.

1. Die Reihenfolge mit [Baugruppen und geschütztem Export in #413](https://github.com/rygos/CraftOS/pull/413) abstimmen. In der zentralen Übersicht stehen noch die bisherigen manuellen Angaben. Dort müssen die drei Einstiege mit den Baugruppen zusammengeführt werden.
2. Den gemeinsamen Host-Test um die erwartete Migrationsfolge und die neuen Prüfungen erweitern. Die Bereitschaftsprüfung muss auch eine vollständig fehlende neue Migration erkennen. Bei einer Altinstallation existiert bereits eine ältere Funktion namens `catalog.runtime_grants_ok()`.
3. Das Inventar des separaten Vollbackups und die geschützte Mandantenausgabe auf `catalog.directory_series_edition`, `catalog.directory_series_floor`, `catalog.directory_number_assignment` und `catalog.directory_create_receipt` abstimmen. Änderungsgründe, Akteure, Mitgliedschaften und Wiederholungsnachweise bleiben geschützt. Den offiziellen verschlüsselten Wiederherstellungsweg einschließlich Format 2 und die Ausschlüsse in Exporten separat prüfen. Der PostgreSQL-Rundlauf deckt diesen Weg nicht ab.
4. Vor jeder Freigabe den zusammengeführten Stand unabhängig prüfen und die reguläre CI einschließlich der externen Sicherheitsprüfung aus [#420](https://github.com/rygos/CraftOS/issues/420) bestehen. Dieser Zweig hat keine Integrations- oder Produktionsfreigabe. Die lokale Prüfung umfasst weder den vollständigen CI-Lauf noch Flutter oder einen Podman-Lauf.

Die [Migration](../../src/Modules/Catalog/Infrastructure/Migrations/20261226002500_DirectoryNumberLedger.cs) lehnt eine Rückwärtsmigration ab. Bei einem Rückfall den zusammengehörigen vorherigen Stand von Anwendung und vollständiger Sicherung isoliert wiederherstellen und prüfen. Belegte Nummern und Historie dürfen dabei nicht verloren gehen.
