# P06-03 · Isolierter QA-Kandidat für #359

**Gesperrt bis zur unabhängigen Prüfung und ausdrücklichen Freigabe.**
`hosted.yml.disabled` ist eine Vorlage außerhalb von `.github/workflows`.
Dieser Stand ändert weder die reguläre CI noch eine App-Datei. Kein
Deployment, keine automatische Veröffentlichung, kein Gerätezugang.

## Getrennte Eingaben

Die Geschwister gehen jeweils direkt über ihre in `verify.py` festgelegte
lineare Folge auf `d35fe074f5cc8155f47e74a9ee367d39a596c825` zurück.
Die Eingaben bleiben in zwei getrennten Checkouts. Die Prüfung vergleicht
jeden vollständigen Commit und Baum, die jeweils einzige Elternkante bis
zur Basis sowie den sauberen Zustand vor und nach dem Lauf.

| Quelle | Festes Testziel unter `apps/mobile/test` | Fälle |
| --- | --- | ---: |
| `ac79da1bd27f95cb6985127f1c902bc71c03362d` | `own_device_observation_time_test.dart` | 3 |
| `77133908a7bd324a22d37557ae2dbdc3362d034c` | `first_use_trace_test.dart` | 10 |

Die Verzeichnisfälle prüfen Serverzeit, Rücksprung, exakte Ablaufgrenze,
gemischte Seiten und das Entfernen einer widersprüchlichen Auswahl im Widget.
Die bestehende Testfixture nutzt einen privaten HTTPS-Loopback mit flüchtigem
OpenSSL-Testzertifikat. Kein Systemvertrauen wird verändert. Die zehn
Modellfälle verwenden nur synthetische Werte. Sie aktivieren weder
Registrierung, Replay und Signieren noch eine neue Route oder Speicherung.
Die beiden separaten Aktivierungsfälle in `attendance_delivery_attempt_test.dart`
gehören zum früheren lokalen Nachweis und werden hier nicht ausgeführt.

## Grenzen der Ausführung

Die QA-Vorlage sieht nach gesonderter Entscheidung genau einen
Ubuntu-24.04-Job mit `contents: read` vor. Alle drei Checkouts verwenden
GitHubs per Commit fixierte Checkout-Action ohne gespeicherte Anmeldedaten. Die
Aktivierung wäre ein einzelner Folgecommit des geprüften QA-Pakets, der
nur eine bytegleiche Kopie der Vorlage als `.github/workflows/qa-p06-359.yml`
hinzufügt. Die Basis des QA-Pakets muss der oben genannte gemeinsame Stand
sein. Die Vorlage akzeptiert nur die erste Erstellung des isolierten Zweigs
`test/p06-359-qa-<vollständige SHA des geprüften QA-Pakets>` im Originalrepo.
Der Abgleich mit der tatsächlich freigegebenen SHA bleibt Aufgabe der
unabhängigen Freigabe. Der Zweigname allein belegt keine Zustimmung.
Keine Wiederholung, kein PR- oder manueller Trigger und keine Artefaktuploads.

Die Eingaben für Pub sind auf beiden Ständen bytegleich. Die Vorlage prüft
das gemeinsame Paar aus `pubspec.yaml` und `pubspec.lock` einmal mit gepinntem
Trivy und dem unveränderten `tools/ci_scan_gate.py`. Fehlender Paketkatalog,
fehlgeschlagener Datenabruf oder HIGH/CRITICAL stoppen den Lauf. Dieser
gezielte Scan ersetzt weder die regulären Jobs noch deren zusätzliche
Sicherheitsprüfungen. #420 bleibt eine harte Integrationssperre. Die
frühere #425-Überlagerung enthielt ein NuGet-Audit für ihre Host-Builds.
Hier werden keine .NET-Projekte gebaut und keine Host-Prüfungen beansprucht.

Je Stand prüft Flutter 3.50.3 mit Dart 3.14.3 die Abhängigkeiten mit
`pub get --enforce-lockfile`. Nach dem Abgleich der 43 gehosteten und
vier SDK-Pakete plus Anwendung laufen Analyzer und genau eine Testdatei. Der vorhandene SQLite-Build-Hook kann im frischen
Runner die von sqlite3 3.9.3 festgelegte SQLCipher-Bibliothek beziehen.
Ein erfolgreicher Prozess allein genügt nicht. Die Auswertung prüft
Testdatei, Namen und Deklarationszeilen einschließlich Widget-Ursprung,
vollständige erfolgreiche Abschlüsse und das Fehlen übersprungener Fälle.
Private Protokolle liegen im temporären Verzeichnis. Es gibt keinen Upload.

## Lokale Gegenprüfung ohne gehostete Ausführung

Mit dem vorhandenen isolierten Flutter-Lab und vorbefülltem privatem
Pub-Cache den geprüften SQLCipher-Hook wie in
`docs/testing/P06-03-LOKALE-PRUEFNACHWEISE.md` des Modellstands vorbereiten.
Die beiden sauberen Arbeitskopien heißen `source-time` und `source-model`.
Die Vorlage enthält die genauen Auswahlschritte. Lokal benötigt `pub get`
zusätzlich `--offline`. Die folgenden reinen Leseprüfungen
verwenden vorhandene Protokolle in `logs` neben den beiden Arbeitskopien.
`CHECK` bezeichnet den absoluten Pfad zu dieser Version von `verify.py`.

```bash
set -euo pipefail
python3 -I -B "$CHECK" sources
python3 -I -B "$CHECK" sdk logs
python3 -I -B "$CHECK" inventory logs
python3 -I -B "$CHECK" tests logs
```

Lokal wurden beide Lockfiles, Paketbestände und Analyzer geprüft. Die
beiden gezielten Flutter-Aufrufe bestanden mit 3 und 10 Fällen ohne Skip.
Der lokale Nachweis umfasst keinen aktuellen externen Schwachstellenscan.
Eine Geräte-, Prozessneustart- oder 72-Stunden-Abnahme steht separat aus.
Der HTTPS-Testkanal #338 und seine SDK-Sperre bleiben unverändert.
