# P03-06 · Auftragsnummern und wiederholte Projektanlage

Diese Prüfung gilt für die [Auftragsvergabe](../api/ORDERS-V1.md) sowie die [manuelle Projektanlage](../api/PROJECTS-V1.md). Die gemeinsame Migration `20261226023707_CompanyNumbering` ändert ausschließlich das Schema von Projects. Für den anschließenden [Projektnummernkreis](P03-06-PROJECT-SERIES.md) gibt es einen eigenen Prüfbericht.

## Voraussetzungen

Verwenden Sie ausschließlich wegwerfbare lokale Entwicklungsinstanzen mit synthetischen Konten und Testbelegen. Die Prüfungen schreiben Daten, halten kurz Sperren und ändern in zurückgerollten Transaktionen Datenbankregeln. Starten Sie den regulären Development-Host und den Migrator wie beim [lokalen Backend](../operations/LOCAL-BACKEND.md). Für die Testfälle müssen die regulären Dokumentenprüfungen, die Testidentitäten und die synthetische Bonitätsauskunft verfügbar sein. Benötigt werden auch der PostgreSQL-Client, qpdf und pdftotext.

- Der PostgreSQL-Container hat einen eigenen Namen mit dem Präfix `craftos-p03-` und bindet ausschließlich an `127.0.0.1`. Verwenden Sie den festgelegten PostgreSQL-Stand. Der lokale Testadministrator führt Bestandsabfragen und Negativproben aus. Die Fachvorgänge verwenden den laufenden Host, die Berechtigungsproben die reguläre Laufzeitrolle.
- `TEST_STATE` ist das private Testverzeichnis mit `host-runtime.conn` und `accounts/`. `TEST_CHECKPOINT` ist ein davon getrenntes privates Verzeichnis für Vergleichsdaten. Beide Verzeichnisse gehören dem ausführenden Konto und haben Modus 0700. Halten Sie Vergleichsdaten, Dumps und Schlüssel außerhalb des Repositorys.
- Setzen Sie `TEST_CONTAINER`, `TEST_HTTP_PORT` und `TEST_PHASE` je Durchlauf. Der Prüfaufruf nutzt standardmäßig den lokalen Podman. Für einen lokalen Docker-Dienst ergänzen Sie `--engine docker`.

```sh
python3 -B tests/integration/order_number_smoke.py "$TEST_PHASE" \
  --disposable-synthetic-only --container "$TEST_CONTAINER" \
  --http-port "$TEST_HTTP_PORT" --state "$TEST_STATE" --checkpoint "$TEST_CHECKPOINT"
```

## Ablauf

1. Mit `fresh` führen Sie die Prüfungen auf einer neu migrierten Instanz aus. Für das getrennte Upgrade-Szenario beginnen Sie mit einer weiteren leeren Testumgebung und einem eigenen leeren Vergleichsverzeichnis.
2. Führen Sie `before` mit dem unveränderten Altstand `0cc7ce4a46b26e8aee937101504e9422c8cbd5dd` als Host und Datenbank aus. Der Test legt unter anderem eine Projektakte, angenommene Angebote, einen Vertrag und ausgestellte Bestätigungen an. Stoppen Sie den alten Host und führen Sie den neuen Migrator aus.
3. Starten Sie den neuen Host und rufen Sie `upgrade` mit demselben Vergleichsverzeichnis auf. Die Prüfung vergleicht die vorhandenen IDs und Belege, wechselt den Vergabemodus und setzt die Vergabe mit einem bewusst gewählten höheren Zähler fort. Prüfen Sie zusätzlich in einer separaten Kopie des Altstands, dass eine abweichende Zugriffsregel bei Aufträgen oder Projekten die gesamte Migration abbricht. Es dürfen weder neue Spalten noch ein Eintrag in der Migrationshistorie verbleiben.
4. Erstellen Sie nach `upgrade` einen isolierten PostgreSQL-Testdump mit `pg_dump -Fc`. Stellen Sie ihn mit `pg_restore --exit-on-error --single-transaction` in einer leeren Datenbank auf einem separat initialisierten Cluster mit den regulär vorbereiteten Rollen wieder her. Verwenden Sie die ursprünglichen synthetischen Identitäten und die zugehörigen Testschlüssel für die versiegelten Nachweise. Verwenden Sie die Verbindungsdateien der Zielinstanz.
5. Führen Sie dort `restore` mit dem Vergleichsverzeichnis aus Schritt 3 aus. Der Prüfer lehnt die ursprüngliche Clusterkennung ab. Das erste neue Schreiben muss bei 326 fortsetzen. Prüfen Sie die beiden PDFs mit qpdf und vergleichen Sie den extrahierten Text. Die PostgreSQL-Probe deckt kein verschlüsseltes Produktbackup ab.

## Erwartete Ergebnisse

| Fall | Nachweis |
| --- | --- |
| Einmalige Vergabe | Durchmischte direkte und angebotsgebundene Aufträge verwenden je Gesellschaft denselben Zähler. Bei derselben manuellen Nummer gewinnt genau ein Vorgang. |
| Fortsetzung | Bei einer belegten Folge mit 2.000 Nummern überspringt die Standardvergabe nur tatsächlich belegte Werte. Das bewusste Umschalten berücksichtigt den höchsten passenden alten und neuen Wert. Für Aufträge gibt es keinen Dateiimport. Die Übernahme nutzt reguläre manuelle Eingaben. |
| Grenzen | Monat und Jahr folgen UTC. Der Zähler läuft weiter. Nach 999999999999 bleibt die Übernahme nach explizitem Wechsel auf manuell möglich. |
| Schutz | Rollen, Gesellschaft, aktiver M36-Status, konkurrierende Deaktivierung, ungültige Bestätigung, Sperrzeitüberschreitung und unveränderte Altbelege sind geprüft. |
| Projekt | Zwei Gesellschaften dürfen dieselbe Projektnummer vergeben. Wiederholungen derselben Anfrage liefern bei identischer Mitgliedschaft und unveränderten Angaben genau eine Projekt-ID. |
| Browser | [Nummernkreis](../../tests/e2e/order-number-modes.spec.ts), [Projektakte, Dokumentablage und Angebotsübernahme](../../tests/e2e/activities.spec.ts) sowie [Gesellschaftseinstellungen](../../tests/e2e/settings.spec.ts) laufen mit Chromium gegen den migrierten Host. Bei der Projektanlage unterbricht der Test erst die Antwort nach erfolgreichem Speichern. |

Der isolierte Aufruf ergänzt die reguläre Integrationsprüfung. Er ersetzt weder die gemeinsame Prüfung der vollständigen Migrationsliste noch die Freigabe der Sicherungs- und Wiederherstellungswege.
