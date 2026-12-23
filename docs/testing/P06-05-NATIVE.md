# P06-05 und P06-17 · Lokale Warteschlange nach einem App-Stopp

[Issue #292](https://github.com/rygos/CraftOS/issues/292) · [M13](../project/feature-backlog/M13.json) · [Profilprüfung](P06-04-NATIVE.md) · [Warteschlange](P06-05-OFFLINE-QUEUE.md)

Das [separate Testziel](../../apps/mobile/tool/native_queue_probe.dart) verwendet den vorhandenen [Profilkern](../../apps/mobile/lib/offline/profile_store.dart) und die [Warteschlange](../../apps/mobile/lib/offline/offline_queue.dart). Die reguläre App ruft es nicht auf. Die Probe arbeitet nur mit synthetischen Werten. Drei Prozesse nutzen denselben temporären App-Bereich. Die Uhrproben sind simuliert.

## Drei Starts und zwei Unterbrechungen

1. Der erste Prozess legt vier Vorgänge in einer verschlüsselten Datei ab. Ein separater synthetischer Empfänger speichert den Zeitvorgang, seine Antwort erreicht die lokale Liste absichtlich nicht. Alle vier Vorgänge sind beim Stopp noch offen.
2. Nach 24 simulierten Stunden vergleicht ein neuer Prozess die ursprünglichen IDs, Versionen, Arten, Inhalte und Zustände vor jeder Wiederholung. Der erneute Zeitversand lässt genau einen Eintrag beim Empfänger. Lokal werden passende Bestätigungen und zwei Konfliktstände wiederholt eingespielt.
3. Nach 48 simulierten Stunden vergleicht der dritte Prozess die unten aufgeführten Stände vor und nach dem Wiederholen. Eine Mikrosekunde vor Ablauf sind alle vier Vorgänge lesbar. Exakt nach 72 Stunden scheitern eine neue Erfassung und das Lesen. Eine ältere Uhrprobe öffnet den Zugang danach nicht wieder.

| ID | Lokaler Stand | Synthetische Antwort | Ergebnis |
|---|---|---|---|
| `t` | 120 Minuten, Version 3 | 120 Minuten, Version 4 | bestätigt, keine zweite Erfassung beim Empfänger |
| `m` | 3 Stück, Version 7 | 2 Stück, Version 8 | Konflikt, beide Stände erhalten |
| `r` | Bericht, Version 4 | gleicher Bericht, Version 5 | bestätigt |
| `p` | 4500 Cent, Version 2 | 4100 Cent, Version 3 | Konflikt, beide Stände erhalten |

Jeder Prozess prüft auch die Ablehnung eines anderen Geräteprofils beim Lesen und Einfügen. Der Testempfänger speichert den Zeitbeleg in einer zweiten, verschlüsselten Testdatei mit derselben lokalen Warteschlangenlogik. Er belegt ausschließlich den synthetischen Wiederholungsfall. Es gibt keine Serververbindung und keine Bestands- oder Geldbuchung.

## Wiederholung auf einem frischen Testgerät

Nur auf einem leeren Wegwerf-Emulator oder Simulator mit isoliertem Testbereich ausführen. Die App startet mit einem neuen zufälligen Datenbankschlüssel. Dessen einzige Ablage zwischen den Starts liegt in der zweiten SQLCipher-Datei. Der [Treiber](../../tests/integration/mobile_queue_runtime.py) hält den dafür erzeugten Testschlüssel zwischen den Starts ausschließlich im Arbeitsspeicher. Zur Übergabe benutzt er eine private benannte Pipe. Keine Schlüssel in Befehlszeilen, Umgebungsvariablen, Projektdateien oder Artefakten. Nach dem Test die Test-App deinstallieren und die Umgebung verwerfen.

Mit der [festgelegten Toolchain](../operations/LOCAL-MOBILE.md), Python ab 3.11 und Standard-SQLite in `apps/mobile` zunächst `flutter pub get --enforce-lockfile` ausführen. Im Android-Beispiel läuft ein frischer x86_64-Emulator mit KVM auf Port 5554. Für iOS bezeichnet `SIM` die lokale Kennung des gestarteten iPhone-Simulators auf dem Intel-Mac.

```bash
flutter build apk --debug --no-pub --target=tool/native_queue_probe.dart
python3 -B ../../tests/integration/mobile_sqlcipher_bundle.py android
adb -s emulator-5554 install -t build/app/outputs/flutter-apk/app-debug.apk
python3 -B ../../tests/integration/mobile_queue_runtime.py android
```

```bash
flutter precache --ios
flutter build ios --simulator --debug --no-codesign --no-pub --target=tool/native_queue_probe.dart
python3 -B ../../tests/integration/mobile_sqlcipher_bundle.py iphonesimulator
xcrun simctl install "$SIM" build/ios/iphonesimulator/Runner.app
python3 -B ../../tests/integration/mobile_queue_runtime.py ios "$SIM"
```

Unter Linux lässt sich das gleiche Testziel in drei nacheinander gestarteten, eigenständig endenden Prozessen prüfen.

```bash
out=$(mktemp -d)
dart build cli --target=tool/native_queue_probe.dart --output="$out" --verbosity=error
python3 -B ../../tests/integration/mobile_queue_runtime.py linux "$out/bundle/bin/native_queue_probe"
```

## Nachweise und Grenzen

Auf dem [Produktstand 785e6f7e](https://github.com/rygos/CraftOS/commit/785e6f7e128480330b5f9b39f14a0f4e25a6b074) mit #283 und #287 liefen Flutter 3.50.3 und Dart 3.14.3. In beide Testkopien kam ausschließlich das separate Dart-Ziel. Der Paketprüfer kontrollierte die eingebundene SQLCipher-Bibliothek und Lizenztexte. Nach dem Test wurde die jeweilige App deinstalliert.

- [Android](https://github.com/rygos/CraftOS/actions/runs/51265026619/job/158355963392) auf [QA 4d6c21e8](https://github.com/rygos/CraftOS/commit/4d6c21e86cf31f59982bcfa5538261f00a5e2bb5) mit Ubuntu 24.04.5, OpenJDK 17.0.21.1, SDK 36 und Emulator 37.3.10.0. Ausführung auf Android API 34, x86_64 mit KVM 12. SQLite 3.45.1 wies die verschlüsselte Datei dreimal zurück.
- [iOS](https://github.com/rygos/CraftOS/actions/runs/51268227259/job/158366457966) auf [QA 7794762b](https://github.com/rygos/CraftOS/commit/7794762b9606afac25174ceed1d4fff864a9b605) mit macOS 15.8.3 Intel, Xcode 16.4 und SDK 18.5. Der iPhone-16-Pro-Simulator mit iOS 18.5 benötigte 2 Minuten 49 Sekunden bis zur Bereitschaft. Die separate Prüfung mit Installation, drei App-Prozessen und Deinstallation bestand in 4 Minuten 29 Sekunden. SQLite 3.53.4 wies die verschlüsselte Datei dreimal zurück.
- Der erste [Android-Job](https://github.com/rygos/CraftOS/actions/runs/51264845719/job/158355353281) stoppte vor dem Build an einem falschen Pfad zum Startskript. Nach der Pfadkorrektur lief der Android-Job separat. Im [ersten iOS-Job](https://github.com/rygos/CraftOS/actions/runs/51264845719/job/158355353596) dauerte es vom Beginn des Simulatorschritts bis zum ersten App-Start 7 Minuten 24 Sekunden. Das gemeinsame Neun-Minuten-Limit stoppte den dritten Start nach zwei geprüften Prozessen. Der Folgelauf trennte die Simulatorbereitschaft vom unveränderten Neun-Minuten-Limit der App-Probe. Beide Prüfprogramme und der wiederverwendete SQLite-Test sind bytegleich.
- Der Linux-CLI-Test mit drei eigenständig endenden Prozessen und SQLite 3.55.0 bestand ebenfalls.

Die drei Prozesskennungen müssen verschieden sein. Unter Android erzwingt der Treiber `am force-stop` und wartet auf das Prozessende. Unter iOS beendet er die App über `simctl terminate` und wartet auf den Konsolenprozess. Er prüft die erfasste App-Ausgabe auf unerwartete Inhalte. Nach jeder Phase muss unabhängiges Standard-SQLite beim Lesen des Schemas `SQLITE_NOTADB` melden. Die App kontrolliert beide geschlossenen Dateien auf Klartextkennungen und die beiden Schlüsselwerte. Die Aussagen gelten für die geprüften Dateien und erfassten Ausgaben.

[Geräteschlüssel, Uhr, Backupausschluss und erneute Autorisierung](https://github.com/rygos/CraftOS/issues/293) folgen separat. Der [Meilenstein #267](https://github.com/rygos/CraftOS/issues/267) verlangt auf echten Geräten drei Tage, einen App-Neustart am zweiten Tag, die gesperrte Warteschlange bei Ablauf und einen einmaligen Abgleich nach erneuter Autorisierung. Ein früher Betriebssystem-Neustart und eine vor dem ersten Abgleich entzogene Auftragszuweisung sind getrennte Fälle. Diese Nachweise und der Abgleich mit einem echten Server bleiben offen.
