# P06-05 / P06-06 · Verschlüsselte Warteschlange und Konfliktstände

[Issue #282](https://github.com/rygos/CraftOS/issues/282) · [M13 L712/716/718/719/727 und L721–724/729](../project/feature-backlog/M13.json) · [SQLCipher-Grundlage](P06-04-SQLCIPHER.md) · [Warteschlange](../../apps/mobile/lib/offline/offline_queue.dart)

**Teilnachweis unter Linux x64 mit synthetischen Daten.** Die App-Oberfläche bleibt unverändert. P06-05 und P06-06 bleiben offen.

## Speichern und wiederanlaufen

Die erste autorisierte Nutzung ergänzt die Tabelle in der vorhandenen verschlüsselten Profildatei. Mandant, Gesellschaft, Nutzer und Geräteprofil sind gemeinsam an diese Datei gebunden. Der Aufrufer vergibt je Profil eine stabile Operations-ID und behält sie auch bei unklarem Ausgang. Eine Wiederholung mit gleicher Version, Zeit-/Material-/Berichts-/Geldart und exakt gleichem Inhalt liefert den gespeicherten Stand. Abweichungen werden abgewiesen. Die Liste folgt der Reihenfolge der erfolgreichen Erstanlagen. Parallele Anlagen derselben ID erzeugen höchstens einen Eintrag.

Jeder Zugriff läuft über [ProfileStore](../../apps/mobile/lib/offline/profile_store.dart). Nach Erwerb der Schreibsperre und unmittelbar vor dem Commit prüft die Warteschlange mit der übergebenen vertrauenswürdigen Uhr erneut die Offline-Frist. Friststand und Datenänderung gehören zur selben Transaktion. Bei zwischenzeitlichem Ablauf wird die Änderung verworfen und die Sperre gespeichert. Fremde Profile erhalten auch mit passendem Schlüssel keinen Zugriff. Bei fehlgeschlagenem Zugriff gibt es nur einen neutralen Fehler. SQLite wartet bei belegter Datei bis zu fünf Sekunden. Nach einem Abbruch kann der Aufrufer bei weiterhin gültiger Freigabe mit derselben ID wiederholen. Die Warteschlange löscht keine Einträge.

| Zustand | Verhalten |
| --- | --- |
| `pending` | Die lokale Änderung bleibt offen, auch nach Antwortverlust. |
| `acknowledged` | Nur eine passende Antwort mit identischem Inhalt und mindestens derselben Version bestätigt den Eintrag. |
| `conflict` | Lokale und gemeldete Version samt Inhalt bleiben getrennt erhalten. Auch bei Material oder Geld erfolgt keine automatische Auflösung. |

Die erste passende Antwort auf einen offenen Eintrag wird gespeichert. Identische Wiederholungen sind zulässig. Spätere widersprüchliche Antworten können den Stand nicht ersetzen. Die Zuordnung prüft Profil, ID, Art, Version und lokalen Inhalt. Der ausschließlich im Test vorhandene synthetische Empfänger merkt sich die Anwendung pro Profil und ID für seine eigene Laufzeit.

## Nachvollziehen

Im [Flutter-Projekt](../../apps/mobile) unter Linux mit Flutter 3.50.3 und Dart 3.14.3 ausführen.

```sh
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/offline_queue_test.dart
flutter --suppress-analytics test --no-pub
```

Die [zwölf Tests](../../apps/mobile/test/offline_queue_test.dart) schließen und öffnen die Profildatei wiederholt. Drei Offline-Tage werden mit Uhrproben innerhalb einer vorgegebenen viertägigen Testfrist simuliert. Nach verloren gegangener Antwort bleibt die Operation offen. Bei erneutem Versand liefert der synthetische Empfänger den Beleg ohne doppelte Anwendung.

Vier Linux-Fälle starten separat kompilierte [Dart-Testprozesse](../../apps/mobile/test/fixtures/queue_worker.dart). Jeder erhält den flüchtigen Testschlüssel über eine anonyme Pipe. Ein Prozess beendet sich per SIGKILL nach dem Einfügen vor dem Commit, ein weiterer nach der bestätigten Speicherung. Beim ersten Wiederanlauf bleibt der ältere Bericht allein erhalten, beim zweiten zusätzlich genau eine Zeitbuchung, auch nach Wiederholung. Die Tests prüfen Datenbank und verbleibende Dateien auf Klartextmarker. Gleichzeitig freigegebene Prozesse konkurrieren um verschiedene und gleiche IDs sowie um Bestätigung und Konflikt derselben Operation.

## Offene Abnahme

Geräteuhr, Schutz gegen Rückspielen alter Dateien, Schlüssel- und Backup-Betrieb sowie erneute Online-Autorisierung bleiben wie in P06-04 zu klären. Ein produktiver Empfänger muss Antworten authentisieren, Zugriffsrechte prüfen und die Anwendung dauerhaft idempotent speichern. Automatische Nachlieferung, echte API, Konfliktansicht mit autorisierter manueller Entscheidung und drei reale Offline-Tage auf Android und iOS stehen aus.
