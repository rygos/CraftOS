# P06-04 · Verschlüsseltes Offline-Profil unter Flutter

[Issue #280](https://github.com/rygos/CraftOS/issues/280) · [ADR-0002](../adr/0002-stabile-technologiebasis.md) · [M13 L725](../project/feature-backlog/M13.json) · [Prüfkern](../../apps/mobile/lib/offline/profile_store.dart) · [Flutter-Tests](../../apps/mobile/test/profile_store_test.dart)

**Teilnachweis unter Linux x64.** P06-01, P06-04 und P06-17 bleiben offen. Die App startet weiterhin ihre bisherige Systemansicht. Der Speicher ist kein Anmeldeweg. Er enthält ausschließlich einen synthetischen Beispielwert und den zugehörigen Friststand. Es gibt keine Synchronisation, Schlüsselablage oder produktiven Daten.

## Ausführen

Im [Flutter-Projekt](../../apps/mobile) mit Flutter 3.50.3 und Dart 3.14.3 ausführen. Beim ersten Build lädt der Hook das zur Zielarchitektur gehörende, prüfsummengebundene Paket. Die unabhängige Linux-Gegenprobe nutzt Python ab 3.11 mit dem normalen SQLite-Modul. Sie läuft auch im vorhandenen Flutter-Job.

```sh
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/profile_store_test.dart
flutter --suppress-analytics test --no-pub
```

Die 14 Speicherfälle prüfen eine echte Datei im jeweiligen privaten Testverzeichnis. Jeder Versuch schließt seine Verbindung. Ein neuer Dart-Isolate öffnet dieselbe Datei wieder. Eine separate SQLite-Verbindung über Python bestätigt zunächst das Fehlen von SQLCipher und erwartet beim Lesen des Schemas ausdrücklich `SQLITE_NOTADB`.

- Linux x64 meldete `PRAGMA cipher_version` = `4.21.0 community` und SQLite `3.54.1`. Die geladene Datei `libsqlcipher.so` hatte SHA-256 `6389fa5b97a158de4186c7cafeee12b256436e929f0a933e74bd6db9c100cc0c`.
- Vor der Anlage prüft der Speicher die Engine im Arbeitsspeicher. Jede Dateiverbindung prüft sie erneut, setzt einen übergebenen 32-Byte-Schlüssel im [SQLCipher-Rohschlüsselformat](https://www.zetetic.net/sqlcipher/sqlcipher-api/), liest das Schema und verlangt aktiven `cipher_status`. Ein fehlender oder falscher Schlüssel, eine Klartextdatei oder ein anderes Profil liefern keinen Wert. Eine bestehende Datei wird nicht neu angelegt.
- Nur der vertrauenswürdige Aufrufer wählt ein eigenes privates Verzeichnis je Profil. Der Dateiname ist fest. Mandant, Gesellschaft, Nutzer und Geräteprofil dienen ausschließlich als gebundene Werte. Die vier Felder müssen im selben verschlüsselten Datensatz übereinstimmen, auch wenn der Schlüssel passt.
- Temporäre SQLite-Tabellen liegen im Speicher. Der Test prüft das Rückrolljournal während einer Änderung und den Dateibestand nach dem Schließen. Im Journal und in der Datenbank fehlt der Klartextmarker. Nach dem Schließen blieb nur die verschlüsselte Datei. Keine Backup-Kopie wird erzeugt. Das belegt keine systemweite Backup-Sperre.
- Der Speicher gibt ausschließlich einen neutralen Fehler zurück. Die Fehlversuche erzeugten native Diagnosemeldungen ohne Testwert oder Schlüssel. Keine SQL-Traces einschalten. Schlüssel und SQL-Anweisung können als temporäre Dart-Objekte im Arbeitsspeicher bestehen. Ein Nachweis sicherer Speicherlöschung liegt nicht vor.

## Offline-Frist

Der Test gibt einen vertrauenswürdigen Startzeitpunkt, eine positive Dauer und eine je Gerätestart stabile Kennung mit fortlaufender Zeit seit Systemstart vor. Diese Zeit muss auch Schlafphasen und App-Neustarts abdecken. Die Frist hat keinen Standardwert. Vor jeder Datenrückgabe zieht der Speicher die größere verstrichene Dauer aus UTC und fortlaufender Uhr ab und bestätigt den neuen Stand in derselben Transaktion. Zurücksetzen einer Uhr, fehlender Zeitbezug, Wechsel der Startkennung oder Erreichen der Frist sperrt das Profil dauerhaft für diese Freigabe. Ein Prozess-Timer allein ist ungeeignet.

Zwei zusätzliche lokale Gegenproben liefen isoliert außerhalb der regulären Suite.

1. Vier getrennte Dart-Prozesse verwendeten dieselbe Testdatei und einen nur über eine anonyme Pipe übergebenen flüchtigen Testschlüssel. Bei 30 Minuten Frist gelang das Öffnen nach 29 Minuten. Bei 30 Minuten wurde es abgewiesen. Ein weiterer Start mit dem früheren Zeitstand einer Minute blieb gesperrt. Die Prüfung der Prozessausgaben fand weder Schlüssel noch Testwert.
2. In einer separaten Testkopie lieferte der Standard-Hook `source: sqlite3` normales SQLite. Die Anlage scheiterte vor dem Erstellen der Datei. Die eigentliche App verwendet ausschließlich `source: sqlcipher`.

## Version und Lizenz

Das [Dart-Paket sqlite3 3.9.3](https://pub.dev/packages/sqlite3/versions/3.9.3) ist in [pubspec.yaml](../../apps/mobile/pubspec.yaml) und [Lockdatei](../../apps/mobile/pubspec.lock) festgelegt. [Changelog](https://github.com/simolus3/sqlite3.dart/blob/sqlite3-3.9.3/sqlite3/CHANGELOG.md), [Build-Hook](https://github.com/simolus3/sqlite3.dart/blob/sqlite3-3.9.3/sqlite3/doc/hook.md) und [Prüfsummen](https://github.com/simolus3/sqlite3.dart/blob/sqlite3-3.9.3/sqlite3/lib/src/hook/asset_hashes.dart) dokumentieren SQLCipher Community 4.21.0 für Linux, Android und iOS einschließlich Simulator. Das Paket warnt vor möglichem Rückfall auf System-SQLite. Die Prüfung der geladenen Engine bleibt deshalb auch bei festem Pin erforderlich.

Der Wrapper steht unter MIT. [SQLCipher Community](https://github.com/sqlcipher/sqlcipher/blob/v4.21.0/LICENSE.md) verlangt die Weitergabe der Lizenzhinweise. Laut Hook verwenden Linux und Android zusätzlich OpenSSL. [OpenSSL 4.1.1](https://github.com/openssl/openssl/blob/openssl-4.1.1/LICENSE.txt) steht unter Apache-2.0. Die [Hinweise](../../apps/mobile/NOTICES) und die MIT-Lizenz wurden im erzeugten Flutter-Asset-Bundle geprüft. Die [Lizenzprüfung](../compliance/THIRD-PARTY-LICENSES.md) für jede tatsächlich ausgelieferte Zielarchitektur bleibt erforderlich.

## Vor einer produktiven Freigabe

- **Schlüssel und Dateien.** Empfohlen ist ein eigener zufälliger Schlüssel je Profil im Schutz von Android Keystore bzw. iOS Keychain mit Gerätebindung. Alternativ kann nach jedem Gerätestart eine Online-Freigabe verpflichtend sein. Entsperrung, Rotation, Entzug, Verlust und Behandlung noch nicht synchronisierter Änderungen vor einem Löschen festlegen. Keine automatische Neuerstellung nach Lesefehlern.
- **Zeit und Autorisierung.** Der Server muss die aktuelle Freigabe und deren Dauer festlegen. Vertrauenswürdige Zeitquelle, Schutz gegen Rückspielen alter Dateien, erneute Anmeldung und Widerruf bei Wiederverbindung sind zu entscheiden. Ohne verlässliche Startkennung und fortlaufende Uhr ist vor dem nächsten Zugriff eine Online-Autorisierung erforderlich. Die Tests verwenden vorgegebene Uhrproben.
- **Gerätebetrieb.** [Android-Backup und Gerätetransfer](https://developer.android.com/identity/data/autobackup) sowie [iOS-Backup-Ausschluss](https://developer.apple.com/documentation/foundation/urlresourcevalues/isexcludedfrombackup) für Datenbank und Nebenfiles umsetzen und auf Geräten prüfen. Echte Release-Artefakte je Architektur, Bibliotheksidentität, Logs, Absturz, Gerätesperre, Profilwechsel und Entzug separat abnehmen. Die verschlüsselte Warteschlange, drei Offline-Tage und der konfliktfreie Wiederanlauf folgen in P06-05/06.
