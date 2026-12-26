# P03-06 · Projektnummern je Gesellschaft

26.12.2026 · [#369](https://github.com/rygos/CraftOS/issues/369) · [Bedienung](../user/PROJEKTE.md#projektnummern-einrichten) · [API](../api/PROJECTS-V1.md#projektnummern-je-gesellschaft)

Der eigene Projektschritt baut auf `65554f8f5e0223e7b34f4924f5abdbf74dd64ccb` auf. Dieser Vorgänger enthält bereits die getrennte Projektsperre und die Anfragen-ID mit Mitgliedschaft. Als veröffentlichter Ausgangsstand für den Upgrade-Test diente `0cc7ce4a46b26e8aee937101504e9422c8cbd5dd`. Die [Auftragsvergabe](P03-06-NUMBER-MODES.md) bleibt unabhängig.

## Geprüfter Ablauf

Die [Projektsuite](../../tests/integration/project_series_smoke.py) verwendet über den echten Host ausschließlich synthetische Konten und Daten. Sie verwendet dieselbe Prüfung für private Testverzeichnisse, lokale Ports und wegwerfbare Instanzen wie die [Auftragssuite](../../tests/integration/order_number_smoke.py). Die Vorbereitung einschließlich Rollen, Entwicklungskonten und getrenntem Vergleichsverzeichnis ist im [Testaufbau](P03-06-NUMBER-MODES.md#voraussetzungen) beschrieben. Der Lauf erfolgte unter PostgreSQL 18.7 am lokalen Docker-Socket.

Unter Linux aus der Wurzel des gebauten Checkouts aufrufen. Das Verzeichnis `TEST_CHECKPOINT` gehört dem ausführenden Konto, hat Modus 0700 und bleibt zwischen den drei Upgrade-Phasen erhalten. Ausschließlich lokale, wegwerfbare Testinstanzen verwenden.

```sh
PYTHONPATH=tools:tests/integration python3 -B tests/integration/project_series_smoke.py "$TEST_PHASE" \
  --disposable-synthetic-only --engine docker --container "$TEST_CONTAINER" \
  --http-port "$TEST_HTTP_PORT" --state "$TEST_STATE" --checkpoint "$TEST_CHECKPOINT"
```

## Gezielter Nachlauf auf `36868f5c4c6cad196ce6b9f9abaeb8422db5dbb4`

Der .NET-Host lief nativ unter Linux mit Kestrel. PostgreSQL 18.7 lief in getrennten Docker-Containern mit dem Image `docker.io/library/postgres@sha256:64c8b0d31e4ab6ea665e8426ea406a94bf52de3c05b3a4a8bf713704eefa9328`.

| Phase | Bestanden | Geprüfter Umfang |
| --- | ---: | --- |
| `fresh` | 58/58 | Darunter 27 einzeln zurückgerollte Driftprüfungen, außerdem Kontextbindung, manuelle und automatische Anlage sowie Wiederholung über den Host. |
| `upgrade` | 6/6 | Synthetischer Altbestand aus der früheren Sicherung über den Vorgänger `65554f8f`, Erhalt der Originale und Fortsetzung der Vergabe. |
| `restore` | 5/5 | Nativer logischer PostgreSQL-Dump mit `pg_dump -Fc` und `pg_restore --single-transaction --exit-on-error` in einen separaten Cluster. Historie, exakte Wiederholung und nächste Vergabe blieben korrekt. |

Auf der frischen Datenbank und nach dem Restore waren auf `projects.project_series` exakt sieben SELECT- und acht INSERT-Spaltenrechte von `craftos_projects_owner` an `craftos_host_runtime` ohne Weitergaberecht wirksam.

Bei gezielt verändertem Vorgängerschema griff die abschließende Prüfung innerhalb der Migration vor dem Commit. Die Vorprüfung des Vorgängers deckt nur einen Teil des Vertrags ab. Bereits ausgeführte DDL-Schritte wurden mit der Transaktion zurückgerollt. Es blieb kein teilweise migrierter Stand zurück.

Der gesperrte NuGet-Restore (`--locked-mode`, Audit aller Abhängigkeiten, NU1900 bis NU1905 als Fehler), die Prüfung einschließlich transitiver Pakete, der Release-Build ohne Warnungen oder Fehler sowie der Secret- und Trivy-Quellscan bestanden.

## Früherer Lauf auf `8d41c2930ab04c0eb456d4c83c423d86f07b015c`

Die folgenden Ergebnisse gehören ausschließlich zum früheren Stand. Auf `36868f5c` wurde nur der oben dokumentierte Nachlauf ausgeführt.

| Phase | Beobachtung |
| --- | --- |
| `fresh` | 48 Prüfungen auf einer neuen Datenbank. Sechs parallele Wiederholungen ergaben eine Projekt-ID. Zwölf unabhängige Anlagen mit zwei Bearbeitern und zwei Kunden erhielten lückenlos 102 bis 113. Zwei konkurrierende Bestätigungen ergaben einmal HTTP 200 und einmal 409. |
| `before` | Drei Prüfungen mit dem früheren Main-Stand. Manuelle Originale verschiedener Breiten, Jahre und Gesellschaften sowie ein ähnlich nummerierter Auftrag dienten als Bestand. Für Projekte gibt es keinen Dateiimport. |
| `upgrade` | Sechs Prüfungen nach dem Wechsel zu Migrator und Host von `8d41c293`. Die Untergrenze lag bei 108. Die erste bewusste Vergabe war 325. Auf eine manuelle Übernahme von `ALT-00498` folgte eine neue Konfiguration mit Mindestwert 499. Alle Altprojekte behielten Nummer, ID, Namen und Kundenzuordnung ohne nachträgliche Vergabe. |
| `restore` | Fünf Prüfungen nach `pg_dump -Fc` und `pg_restore --single-transaction --exit-on-error` in einem anderen Testcluster mit vorbereiteten Rollen. Die alte Anfrage lieferte dieselbe ID. Das nächste Projekt erhielt 499, der nächste freie Zähler war 500. |

Die ergänzende Auftragssuite bestand vor dem Upgrade 97, nach dem Upgrade 69 und nach dem Rückspielen 40 Prüfungen. Akzeptierte Angebote, Aufträge, Verträge, Bestätigungen und extrahierte PDF-Inhalte entsprachen dem alten Stand. Der erste neue Auftrag der geprüften Gesellschaft erhielt nach dem Rückspielen 326.

### Rechte, Historie und weitere Prüfungen auf `8d41c293`

- Der direkte Vergleich der Datenbankrechte ergab im Schema `projects` für `project_series` genau sieben SELECT- und acht INSERT-Spaltenrechte vom vorhandenen Eigentümer an die Laufzeitrolle, ohne Weitergaberecht. Grund, Akteur, Mitgliedschaft und Zeitstempel sind nicht lesbar. Der Grund wird mitgeschrieben. Die Datenbank leitet die drei übrigen Felder selbst ab. Auf `project` bleiben die bestehenden Rechte unverändert.
- Das Anwendungstor prüft die aktive Mitgliedschaft, die zugänglichen Gesellschaften und die Kunden- und Projektrechte. Nur das Gründungsmitglied mit den erforderlichen Rechten und aktivem M36 darf Vorschau und Konfiguration ausführen. Transaktionslokale Angaben übermitteln den geprüften Kontext an die Datenbank. Sie authentifizieren keine Inhaber von Datenbankzugangsdaten.
- Die Tests prüften die tatsächliche Laufzeitrolle, erzwungene Zeilensicherheit, verbotene Direktzugriffe und 20 einzeln zurückgerollte Änderungen am Rechte- und Strukturvertrag. Ein erneuter Beitritt mit erneut erteilten fachlichen Rechten erlaubte eine neue Anlage und verweigerte die alte Anfrage bei unveränderter Revision.
- Der Zähler bleibt über Formatwechsel und manuelle Phasen hinweg erhalten. Zwei zurückgerollte SQL-Anlagen mit UTC-Zeitpunkten beiderseits des Jahreswechsels ergaben 601 und 602. Jahreswechsel, falsche Ersetzung und übersprungene Folgenummer wurden direkt am Trigger geprüft. Nach 999999999999 bleibt manuelle Anlage möglich.
- Insgesamt vier Tests in Chromium bestanden. Der [Projekttest](../../tests/e2e/project-number-series.spec.ts) prüfte die manuelle Eingabe beim Neuladen, Bestandsprüfung, erneute Bestätigung nach einer Änderung, 320 CSS-Pixel und axe, verlorene Antwort bei `BAU-0050` und Fortsetzung in der Dokumentablage mit `BAU-0051`. Zwei vorhandene Wiederholungsfälle und der bestehende Auftragsnummernkreis bestanden ebenfalls.
- Release-Build mit gesperrter Paketauflösung und Audit, 1.068 .NET-Tests, 171 Webtests, Browser-Typprüfung, EF-Modellabgleich, 49 Projekte und 153 Abhängigkeiten bestanden. Die NuGet- und npm-Audits sowie Trivy für die Webpakete meldeten keine blockierenden Treffer.

Eine unabhängige Quellprüfung fand keinen blockierenden Fehler. Der Hinweis zum Verlust der manuellen Eingabe beim Neuladen wurde in der Oberfläche korrigiert und mit Chromium geprüft.

Ein absichtlich veränderter ursprünglicher Nummernindex blockierte die Migration ohne Teilinstallation. Der erneute Migrator-Aufruf auf dem vollständigen Stand meldete ein aktuelles Schema. EF verweigerte die Erzeugung eines Rückwärtsskripts. Die Strukturprüfung verwendet explizite Grenzvergleiche, damit PostgreSQL sie beim Wiederaufbau aus dem Dump identisch darstellt.

## Integrationsgrenzen

Anwendung und [Migration](../../src/Modules/Projects/Infrastructure/Migrations/20261226121715_ProjectNumberSeries.cs) müssen koordiniert wechseln. Alte Schreiber setzen den erforderlichen Gesellschaftskontext für die Anlage noch nicht. Sie müssen vor der Migration gestoppt sein.

Die Entwurfsmigration behält ihre ID. Ist sie auf einer älteren Testdatenbank bereits als ausgeführt vermerkt, übernimmt der Migrator die Korrektur nicht automatisch. Dafür ist ein frischer isolierter Aufbau oder ein gesondert geprüfter Schemaabgleich erforderlich.

Das Rückspielen erfasst ausschließlich die zum Sicherungszeitpunkt vorhandenen Nummern. Vor erneuter Vergabe nach einer älteren Sicherung müssen später belegte Nummern und die zugehörige Historie gesondert nachgewiesen und abgeglichen werden. Der Nachweis für die gemeinsame Host-Migrationsliste, die zentrale Integration, den geschützten Export und die offizielle verschlüsselte Wiederherstellung einschließlich Format 2 steht aus. Die Überschneidungen mit [#463](https://github.com/rygos/CraftOS/issues/463) in `apps/web/src/OrderSettings.tsx` und `docs/user/PROJEKTE.md` sind separat abzustimmen. Die reguläre CI wurde für diesen Nachlauf nicht ausgeführt. Keine Produktivmigration oder Zusammenführung vor der regulären CI einschließlich [#420](https://github.com/rygos/CraftOS/issues/420).
