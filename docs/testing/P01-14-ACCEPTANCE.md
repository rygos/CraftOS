# P01-14 · Backup und Restore

17.12.2026 · [Issue #55](https://github.com/rygos/CraftOS/issues/55) · REQ-M33-L1304, REQ-M33-L1305, REQ-M33-L1306 · [Wiederanlaufhandbuch](../operations/RECOVERY.md)

| Prüfung | Lokaler Befund |
| --- | --- |
| Sicherung | Bestanden. Ein vorhandener Beleg erhielt eine binäre S3-Datei mit bekanntem SHA-256-Wert. Datenbank, Objekte, Schlüsselbund, Host- und Betreiberkonfiguration geschützt aufgenommen. Fehlendes Ziel, geänderter Umfang und fehlende Datei führten zu keiner positiven Meldung. Getrennter Schlüssel, paralleler Aufruf, Fälligkeit und Aufbewahrung geprüft. Nach drei bestätigten Generationen blieben die zwei jüngsten. |
| Wiederherstellung | Bestanden. Separates Podman-Projekt mit eigenen Ports und frischen Dienstzugängen. 37 Tabellen, 21 Mandanten und eine Datei verglichen. Leerer und gesetzter Kontext der Laufzeitrolle sowie Readiness und System-API geprüft. Die isolierte Mandantenkopie enthielt ausschließlich zugehörige Zeilen und Belege. Falscher Mandant und falscher Schlüssel wurden vor der Ausgabe abgelehnt. |
| Wiederanlauf | Bestanden. Simulierter Ausfall mit nicht verfügbarer Quelle. Alter 3,687 Sekunden, technische Dauer 14,598 Sekunden. Ziele des Übungsprofils 900 und 14.400 Sekunden. Separater Lauf mit zwei Mandanten und erhaltenem Wiederherstellungsziel in 15,754 Sekunden. Das gestoppte Projekt ließ sich erneut starten. Datenbankzeilen, Binärdatei, Betreiberkonfiguration und Live-Host stimmten weiterhin. |
| Sperrpfade | Bestanden. Beschädigtes Archiv, fehlender Dump, fremder Kontrollmandant, erneute Prüfung mit fehlendem Host, zu kleines Zeitbudget und unzulässiges Ziel blieben gesperrt. Ein vollständiger Satz mit inkompatibler Host-Grundversion lieferte HTTP 503 bei der Wiederanlaufprüfung und erhielt keinen Nachweis. |
| Zeitpunkt | Bestanden. PostgreSQL 18.7 in einem eigenen Container ohne Netz und ohne Datenmount. Physische Basis mit Manifest und archivierte WAL-Segmente. Der Stand vor der Zeitgrenze blieb erhalten, die nachfolgende Änderung fehlte. Ein erneuter Start der gestoppten Kopie bestätigte diesen Stand. Ein vorhandenes Ziel, fehlende WAL-Segmente, eine beschädigte Basis und ein falscher Kontrollmandant führten zu keiner Bestätigung. |

## Reproduktion

Nach den [Testvoraussetzungen](TEST-INFRASTRUCTURE.md) mit Release-Build und den Werkzeugen für die [Anbieterprüfungen](P01-09-ACCEPTANCE.md) ausführen.

```bash
python3 -B tests/integration/dev_compose_smoke.py
python3 -B tests/integration/host_smoke.py --browser --providers --recovery
bash tests/integration/pitr_smoke.sh
systemd-analyze --user verify infrastructure/backup/craftos-backup.service infrastructure/backup/craftos-backup.timer
```

Der erste Aufruf gegen den Vorgänger scheiterte am fehlenden Sicherungsmodul. Beim längeren manuellen Lauf belegten die SeaweedFS-Metadaten alle vier Volume-Plätze, sodass der erste Datei-Upload HTTP 500 ergab. Nach Erhöhung auf zwölf Plätze und einem Neustart ohne Löschen der Volumes bestand derselbe Test. Zusätzlich bestanden 32 .NET-Tests, 329 Hostprüfungen, ein Chromium-Fall vor und 15 nach der Migration, der separate Anbieterfall sowie sechs Designprüfungen. Keine Änderung der EF-Modelle.

[Ende-zu-Ende-Prüfung](../../tests/integration/recovery_smoke.py) · [Zeitgrenze und Fehlerpfade](../../tests/integration/pitr_smoke.sh)

## Grenzen

Die Messungen gelten für synthetische Daten auf diesem Entwicklungsrechner. Der Betreiberprozess hat Zugriff auf alle Mandanten. Der Zeitpunkttest gilt für die PostgreSQL-Kopie. Eine produktive Umschaltung mit passendem Objektspeicher, extern verwahrten Schlüsseln, Freigaben, Meldungen, Echtlast und zweitem Standort wurde nicht durchgeführt. Der Timer ist als Vorlage geprüft und auf dem Rechner nicht installiert. Die nächste standortübergreifende Übung und der vollständige Lastnachweis gehören zur Betriebsabnahme in P19.
