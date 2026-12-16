# Referenzdaten und Lasttestprofile (P00-17)

[Auftrag §§ 10.1–10.2](../requirements/MASTER-PROMPT.md#L1666-L1691) und [§ 12.2](../requirements/MASTER-PROMPT.md#L2267-L2278) · [Prüfprotokoll](P00-17-ACCEPTANCE.md)

## Demo ohne Produktivzugriff

Im Repository-Root mit Python 3.10+ ohne Zusatzpakete:

```sh
python3 -B tests/performance/reference.py demo solo
python3 -B tests/performance/reference.py profile medium
python3 -B -m unittest discover -s tests/project -p test_reference_data.py
```

`demo` schreibt genau einen synthetischen Testmandanten als JSON auf stdout. Die Namen sind erfunden, die Adressen enden auf `.invalid`. Pro Profil gibt es einen eigenen UUIDv5-Namensraum, feste Datumswerte und stabile IDs. `synthetic: true` und `DEMO` kennzeichnen die Daten. Die Versionsnummer gilt für die Testdaten, nicht für Produkt-APIs. Für eine frische Ausgangslage den eigenen Testprozess beenden und denselben Export neu einlesen. Weder ein Datenbankziel noch beliebige Mandanten-IDs, echte Benutzerzugänge oder externe Versandwege sind konfigurierbar.

Die fünf Beispiele stehen für einen selbstständigen Heizungsbauer, einen kleinen SHK-Betrieb, einen Mittelständler mit Montageteams, ein Großunternehmen mit Gesellschaften und Niederlassungen und eine Unternehmensgruppe. Die Zahl der fiktiven Mitarbeiter entspricht jeweils der Benutzerzahl; das sind keine Anmeldekonten. Je Team gibt es vier Kunden und Angebote: offen, angenommen mit geplantem Auftrag, abgerechnet ohne Zahlung und vollständig bezahlt. Vier Musterartikel bilden den gemeinsamen Katalog des jeweiligen Mandanten. Angebot, Auftrag, Rechnung und Zahlung gehören zur selben Gesellschaft. Beträge sind ganzzahlige EUR-Cent; die Beispiele rechnen positive Positionen mit 19 % und kaufmännischer Rundung. Keine steuerliche Referenz oder geprüfte Buchungslogik.

Der Export ist ein Ausgangsbestand für Tests, kein produktiver Importer. Für `REQ-M35-L1368` bleiben Bereitstellung im ERP, gesperrte externe Aktionen, berechtigtes Zurücksetzen nur der Demo und der Negativtest gegen einen Produktivkontext in P01-01/P01-12 offen.

## Lastprofil v1

`profile` gibt die Sollparameter aus [reference.py](../../tests/performance/reference.py) als JSON aus. Die Größen sind reproduzierbare Planungsannahmen innerhalb der Benutzerbereiche aus § 10.1, keine Hardwareempfehlung. Je Referenzlauf eine isolierte Linux-x86-64-VM, lokales tmpfs für den PostgreSQL-Test, CPU und RAM laut Tabelle. Lastgenerator und Datenbank teilen diese Ressourcen. Hostmodell, Image, Laufzeitversionen und Abweichungen protokollieren; der Runner provisioniert keine Hardware.

| Profil | Benutzer | Gleichzeitig | Ziel-Tx/s gesamt | Artikel | Aufträge | vCPU / GiB RAM |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| solo | 1 | 1 | 1 | 5.000 | 500 | 2 / 4 |
| small | 12 | 4 | 2 | 50.000 | 5.000 | 4 / 8 |
| medium | 100 | 20 | 10 | 250.000 | 50.000 | 8 / 16 |
| large | 1.000 | 100 | 50 | 1.000.000 | 200.000 | 16 / 64 |
| group | 5.000 | 250 | 125 | 3.000.000 | 500.000 | 32 / 128 |

## PostgreSQL-Messung

Voraussetzungen: rootloses Podman, Bash, tar und das lokal vorhandene, unverändert gepinnte PostgreSQL-18.7-Image aus P00-06. Keine laufende Compose-Umgebung nötig. Nur bei fehlendem Image vorab `podman pull docker.io/library/postgres@sha256:64c8b0d31e4ab6ea665e8426ea406a94bf52de3c05b3a4a8bf713704eefa9328` ausführen.

```sh
bash tests/performance/run.sh solo smoke
bash tests/performance/run.sh medium reference
```

Der Runner startet eine neue Instanz ohne Netzwerk, Host-Mounts oder TCP-Port. Nur vier Testdateien werden übertragen. Der Prozess läuft als `postgres` mit privatem Unix-Socket, Peer-Authentifizierung und flüchtigem Datenverzeichnis (tmpfs bis 3 GiB). Das Ende des Containers entfernt den Testbestand. Für eine Serie Profile nacheinander starten. Fehler im Aufbau, bei der Messung oder beim Auswerten brechen den Lauf ab.

Die [SQL-Projektion](../../tests/performance/seed.sql) ist vom kleinen Demoexport getrennt: pro Lauf ein synthetischer Mandant, kompakte numerische Schlüssel, Artikel und Aufträge mit deterministischer Zuordnung der Gesellschaften. Keine Produktmigration. Primärschlüssel, SKU-Eindeutigkeit, Fremdschlüssel und Mengenprüfungen sichern die Basis. Nach `ANALYZE` zeigt `EXPLAIN (ANALYZE, BUFFERS)` je einen Beispielplan für Auftrag mit Artikel und eine geordnete SKU-Bereichssuche mit 20 Treffern. Keine Volltextsuche.

- `smoke`: volle Datenmenge, höchstens acht Clients, 30 Tx/s als Ziel, eine Sekunde Aufwärmen und drei Sekunden Messung. Nur Funktionskontrolle.
- `reference`: angegebene parallele Datenbankverbindungen und Sollrate, 60 Sekunden Aufwärmen, 300 Sekunden Messung. Für einen belastbaren Vergleich drei unabhängige Läufe je identischer Umgebung protokollieren, keine Werte aus verschiedenen Umgebungen mischen.
- pgbench: vorbereitete Abfragen, ein Treiberthread, fester Zufallsstart 16 für die Aufwärmphase und 17 für die Messung. 70 % Auftragsdetail, 30 % SKU-Bereichssuche als Gewichte. Die tatsächliche Rate und Mischung schwanken; ein Client entspricht hier einer DB-Verbindung, keinem nachgewiesenen ERP-Nutzer. Nur Messwerte nach der Aufwärmphase werden ausgewertet.
- stderr enthält Pläne, effektive Tx/s und Fehlerzahlen. stdout liefert Anzahl und p95 je Pfad in ms aus dem nicht aggregierten pgbench-Protokoll (Rang `ceil(0,95 × n)`, einschließlich Verzögerung gegenüber der geplanten Startzeit). Fehlende Pfade, fehlerhafte Transaktionen und unbekannte Skriptnummern sind keine gültigen Messungen.

## Grenzen und Folgeabnahme

Die vorläufigen Ziele aus § 10.2 gelten für interaktive **API**-Anfragen (p95 < 500 ms), übliche **Suche** (p95 < 1.000 ms) und **Seiten** (interaktiv innerhalb 2.000 ms). Der SQL-Lauf prüft keine dieser Ende-zu-Ende-Grenzen. P19-11 misst sie mit echten Fachabläufen, definiertem Browser und Netzwerk, gleicher Datenmenge und separat erfassten Fehlern. Für den Vergleich zusätzlich SQL-Aufrufe je Anfrage, Worker-Auslastung, Warteschlangen, Fortschritt großer Importe, asynchrone Berichte, inkrementelle Kennzahlen sowie Dokument- und Fotolasten beobachten. Einzel- und Mehrinstanzbetrieb vergleichen; weder Ausfallsicherheit noch Mandantenschutz aus den SQL-Zeiten ableiten.
