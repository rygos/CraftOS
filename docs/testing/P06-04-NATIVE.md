# P06-04 / P06-17 · SQLCipher in den nativen Debug-Builds

[Issue #284](https://github.com/rygos/CraftOS/issues/284) · [ADR-0002](../adr/0002-stabile-technologiebasis.md) · [Profil und Frist](P06-04-SQLCIPHER.md) · [Geräteabnahme](../project/P06-MEILENSTEIN.md)

Die geprüften Debug-Pakete der Standard-App enthalten die Bibliothek. Ein separates [Testziel](../../apps/mobile/tool/native_sqlcipher_probe.dart) prüft den tatsächlich geladenen Codec über den unveränderten [ProfileStore](../../apps/mobile/lib/offline/profile_store.dart). Es ersetzt keine Anmeldung. Die normale Oberfläche ruft das Testziel nicht auf.

## Wiederholen

Nur auf frischen Wegwerf-Emulatoren und -Simulatoren ohne vorhandene CraftOS-Daten testen. Das Testziel hinterlegt eine synthetische verschlüsselte Datei und einen neutralen Prüfstatus im temporären App-Verzeichnis. Der zufällige Schlüssel bleibt im Prozess. Nach der Prüfung die Testumgebung verwerfen. Keine Logs oder App-Container weitergeben.

Voraussetzungen sind [Flutter 3.50.3, Dart 3.14.3, Android- bzw. Apple-SDK](../operations/LOCAL-MOBILE.md) und Python ab 3.11 mit Standard-SQLite. Im Verzeichnis `apps/mobile` mit `flutter pub get --enforce-lockfile` beginnen. Zuerst das jeweilige Standardziel bauen und direkt prüfen. Der Build der Probe ersetzt die Testausgabe im selben Verzeichnis.

### Android

Den frischen x86_64-Emulator mit KVM auf Port 5554 starten. Für die Installation genügt der vom SDK automatisch erzeugte Debug-Schlüssel.

```bash
flutter build apk --debug --no-pub
python3 -B ../../tests/integration/mobile_sqlcipher_bundle.py android
flutter build apk --debug --no-pub --target=tool/native_sqlcipher_probe.dart
adb -s emulator-5554 install -t build/app/outputs/flutter-apk/app-debug.apk
python3 -B ../../tests/integration/mobile_sqlcipher_runtime.py android
```

### iOS

Auf einem Intel-Mac einen frischen iPhone-Simulator starten und seine lokale Kennung in `SIM` setzen. Der erste Build adressiert ARM64, der Simulator-Nachweis x86_64. Ein signiertes Gerätepaket wird nicht erstellt.

```bash
flutter precache --ios
flutter build ios --debug --no-codesign --no-pub
python3 -B ../../tests/integration/mobile_sqlcipher_bundle.py iphoneos
flutter build ios --simulator --debug --no-codesign --no-pub
python3 -B ../../tests/integration/mobile_sqlcipher_bundle.py iphonesimulator
flutter build ios --simulator --debug --no-codesign --no-pub --target=tool/native_sqlcipher_probe.dart
xcrun simctl install "$SIM" build/ios/iphonesimulator/Runner.app
python3 -B ../../tests/integration/mobile_sqlcipher_runtime.py ios "$SIM"
```

## Was als Erfolg zählt

- Die [Paketprüfung](../../tests/integration/mobile_sqlcipher_bundle.py) vergleicht die im Hook-Cache abgelegten Originalbibliotheken mit den Prüfsummen aus `sqlite3` 3.9.3. Bei Android prüft sie die ABI-Verzeichnisse und die ELF-Kennung, bei iOS die Architekturen per `lipo`. In beiden Fällen kontrolliert sie den Bibliotheksinhalt und die Lizenztexte von SQLCipher, OpenSSL und sqlite3 in `NOTICES.Z`. Hashes vor und nach der Paketierung können sich unterscheiden.
- Die [Laufzeitprüfung](../../tests/integration/mobile_sqlcipher_runtime.py) verlangt `cipher_version = 4.21.0 community` und `cipher_status = 1` an der geöffneten Datei. Der Zugriff scheitert bei falschem Schlüssel und bei jeder einzelnen Abweichung von Mandant, Gesellschaft, Nutzer oder Geräteprofil. Eine neue Verbindung liest den ursprünglichen Wert nach simulierten 29 Minuten. Nach 30 Minuten bleibt der Zugriff auch bei Rückstellung gesperrt.
- Die Datei enthält weder den Klartext-Header von SQLite noch den synthetischen Prüfinhalt. Die erfasste App-Ausgabe wird auf Testinhalte, Schlüsselanweisung und 64-stellige Hexfolgen geprüft. Der Prüfhelfer gibt nur den Teststatus und Versionsangaben aus. Ein unabhängiger Python-Prozess auf dem Runner prüft die geschlossene Datei mit schreibgeschütztem Standard-SQLite. Nur `SQLITE_NOTADB` beim Lesen des Schemas gilt als Erfolg. Die Aussage gilt nur für die erfasste Ausgabe und die geprüfte Datei.

## Nachweis des integrierten Stands

[Produkt f3f3cdc9](https://github.com/rygos/CraftOS/commit/f3f3cdc952ecc788fc53bed696c406993c234f28) enthält #278 und #281. Die QA hat zuerst die normalen Debug-Ziele gebaut und geprüft. Erst danach kam die bytegleiche Dart-Probe als separates Ziel `tool/qa284.dart` in die kurzlebige Kopie. Der Android-Lauf prüft beide privaten Flutter-Cacheverzeichnisse und verlangt genau einen neuen Treffer. Der hier enthaltene iOS-Prüfhelfer verlangt zusätzlich einen absoluten Simulatorpfad. Diese Vorprüfung wurde lokal getestet. Die Dart-Probe und der Paketprüfer sind auf beiden Plattformen identisch.

- [iOS-Job](https://github.com/rygos/CraftOS/actions/runs/51246269295/job/158294487949) auf [QA c731afd8](https://github.com/rygos/CraftOS/commit/c731afd88503bab73c57baca10b516280b534c53). macOS 15.8.3 Intel, Xcode 16.4, SDK 18.5. Beide unsignierten Builds bestanden. Das Paket für Geräte enthält ARM64, das Simulatorpaket x86_64 und ARM64. Auf dem iPhone-16-Pro-Simulator lief die Probe unter iOS 18.5 mit x86_64. SQLite 3.53.4 bestätigte `SQLITE_NOTADB`.
- [Android-Job](https://github.com/rygos/CraftOS/actions/runs/51250431462/job/158308225711) auf [QA d06333e4](https://github.com/rygos/CraftOS/commit/d06333e462ad98e457d55c1db1a217c2027facf7). Ubuntu 24.04.5, OpenJDK 17.0.21.1, SDK-Plattform 36, Emulator 37.3.10 mit KVM 12. Die APK enthält armeabi-v7a, arm64-v8a und x86_64. Die Probe lief unter Android API 34 mit x86_64. SQLite 3.45.1 bestätigte `SQLITE_NOTADB`.
- Der erste [Android-Job](https://github.com/rygos/CraftOS/actions/runs/51246269295/job/158294488279) scheiterte vor dem Emulatorstart an der fehlenden Bibliothek `libpulse.so.0`. Deshalb blieb der Gesamtlauf trotz bestandenem iOS-Job rot. Im [zweiten Android-Job](https://github.com/rygos/CraftOS/actions/runs/51247394269/job/158298219885) war KVM verfügbar, die Gerätekonfiguration wurde beim Start nicht gefunden. Mit einem expliziten AVD-Verzeichnis gelangen im [dritten Job](https://github.com/rygos/CraftOS/actions/runs/51248515460/job/158301875844) auch der Start und die Installation. Dort scheiterte der Prüfhelfer noch an der nicht eindeutig zuordenbaren Ergebnisdatei. Der [vierte Lauf](https://github.com/rygos/CraftOS/actions/runs/51249876460/job/158306377783) stoppte beim Laden der Kotlin-Pakete mit HTTP 429 von Maven Central, noch vor der Probe.

Geprüft ist das Wiederöffnen über eine neue Verbindung in derselben App-Ausführung. Der Produktstand liegt vor #283. Die native Warteschlange, Prozess- und Geräteneustart, Schlüsselverwaltung, vertrauenswürdige Uhr sowie Backup- und Übertragungsausschluss brauchen eigene Nachweise. Es gab keine Prüfung auf physischen Geräten oder mit echten Daten, keine Store-Signierung und keine produktive Freigabe. P06-01, P06-04, P06-17 und #267 bleiben offen.
