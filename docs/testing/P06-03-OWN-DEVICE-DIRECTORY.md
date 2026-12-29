# P06-03 · Eigene Geräteprofile im persönlichen Online-Bereich (#359)

Nach persönlicher Anmeldung, Mandanten- und Gesellschaftswahl öffnet
**Eigene Geräteprofile** eine leere Ansicht. Erst **Geräteprofile laden**
fragt den Server. Der Server liefert keine Gerätenamen und kennzeichnet
dieses Gerät nicht. Deshalb zeigt jede Zeile die vollständige Geräte-ID,
den beim Laden gemeldeten Status und gegebenenfalls den Ablauf in UTC.
**Serverstand (UTC)** datiert die Momentaufnahme. Eine Zeile auswählen
oder die Auswahl aufheben ändert nur die sichtbare Markierung.

## Lesegrenze

- Der bestehende persönliche HTTPS-GET liest ausschließlich
  `/api/v1/tenants/{tenantId}/identity/companies/{companyId}/offline-access`.
  Die erste Seite hat keine Query. **Weitere Geräteprofile** verwendet
  ausschließlich den bestätigten `after`-Cursor der angezeigten Seite.
  Höchstens 25 streng aufsteigende Geräte-IDs und 32 KiB je Antwort.
- Die bestehenden Serverprüfungen binden die Sitzung an die eigene aktive
  Mitgliedschaft und den Arbeitsplatz. Die Anmeldung selbst liefert keine
  Konto- oder Mitgliedschafts-ID. Die erste gültige Antwort bindet beide
  intern für diese Gesellschaftsauswahl. Auch beim Neuladen muss der
  vollständige Kontext übereinstimmen. Die IDs erscheinen nicht im Bild.
- Beim Neuladen verschwinden die vorherigen Zeilen und die Markierung.
  Abbruch, Wechsel, Hintergrund, Sitzungsverlust oder eine ungültige Antwort
  hinterlassen keine auswählbare alte Seite. Bei 401 greift die bestehende
  Sitzungssperre. **Eigene Aufträge** öffnet wieder die Liste. Der separate
  Detailabruf bleibt an die ausdrücklich ausgewählte Zuordnung gebunden.

## Prüfung und offene Grenzen

Die synthetischen Loopback-TLS-Tests in `personal_session_test.dart` und
`own_device_profiles_page_test.dart` prüfen unter anderem Antwortstruktur,
Cursor, veraltete Aktionen, gleichzeitige Anfragen, Loginwechsel, 401,
Hintergrund und den Wechsel von einem geöffneten Auftrag zur Geräteansicht.
Sie gehören zum regulären `flutter test --no-pub`. Der bisherige
[Auftrags-Walkthrough](P06-02-MOBILE-ANSICHT.md) bleibt unverändert.

Diese Beobachtung erlaubt keine lokale Nutzung. Sie prüft weder Schlüssel
noch Tresor oder Restlaufzeit. Es gibt hier keine Registrierung, Aktivierung,
Verlängerung, Signatur, Warteschlange oder Zeiterfassung. Lokale Prüfung,
Erstregistrierung, Offline-Betrieb und Feldtest bleiben separat offen.

## #359 · Dateivorbedingung nur in nativen Testzielen

[Android](../../apps/mobile/android/app/src/androidTest/kotlin/de/craftos/craftos_mobile/OfflineProfileFiles.kt)
und [iOS](../../apps/mobile/ios/RunnerTests/RunnerTests.swift) prüfen zweimal
das Layout zum aus fünf UUIDs abgeleiteten Namen. Nur ein Leseauftrag ohne
Challenge kommt infrage. Bei Fehlern, fremder UID, unerwarteten Einträgen
(auch WAL, SHM, Journal), Links unter der App-Wurzel oder fehlendem Schutz
ist das Ergebnis negativ. Nur die Fixture legt synthetische Dateien an.
Ein positives Ergebnis ist auch mit drei beliebigen Bytes möglich. Es belegt
weder eigene Profildaten noch Serverherkunft, Inhalt oder Nutzbarkeit.

- Android übernimmt [minSdk](../../apps/mobile/android/app/build.gradle.kts)
  aus [Flutter 3.50.3](https://github.com/flutter/flutter/blob/3.50.3/packages/flutter_tools/gradle/src/main/kotlin/FlutterExtension.kt)
  (API 24). Nur regulärer App-Kontext unter dem internen Benutzerpfad,
  einschließlich der beiden üblichen Aliase für Benutzer 0 mit gleicher
  Dateiidentität. Device-Protected Storage und andere Layouts bleiben gesperrt.
  Unter dem vorhandenen `no_backup` verlangt die Probe konservativ 0700
  und 0600 für Profilordner und Dateien. Bei App-Wurzel und `no_backup`
  genügen für die Modusprüfung eigene UID und kein Schreibrecht für andere
  (Bit 0002 aus). Kein erzeugender Verzeichnisgetter.
- iOS prüft ab der App-Wurzel eigene UID und ebenfalls nur das Fehlen von
  Bit 0002, keine feste 0700/0600-Grenze. Beide Plattformen setzen die
  OS-Sandbox voraus. Auf iOS müssen zusätzlich Profilordner und
  Datei vollständigen Dateischutz und Backup-Ausschluss melden.
  Vor jeder Abfrage wird der URL-Ressourcencache verworfen. Ein Simulator
  ohne nachweisbare Attribute kann den positiven Fall nicht bestätigen.

### Wiederholung mit synthetischen Daten

Nur in leeren, exklusiven Wegwerfumgebungen ohne weitere Schreiber.
Beide Tests beobachten den Ausgangszustand vor der ersten Anlage und
prüfen auch einen Profilordner-Symlink. Das Aufräumen prüft die Identität
von Einträgen und Vorfahren und entfernt nur eigene Einträge, Verzeichnisse
nur leer. Bestehende Wurzeln bleiben erhalten. Bei Kollision, unklarer
Identität oder Aufräumfehler gilt der Lauf als fehlgeschlagen. Keine
Nachbereinigung unbekannter Einträge. Eine gleichzeitige Ersetzung zwischen
Prüfung und Operation ist durch Pfadprüfungen nicht auszuschließen.

Mit [festgelegter Toolchain](../operations/LOCAL-MOBILE.md)
ab `apps/mobile` nach `flutter pub get --enforce-lockfile`. Die bisherigen
[Datenbank-](P06-04-NATIVE.md) und [Queue-Proben](P06-05-NATIVE.md) starten
Dart-Ziele. Hier läuft ein eigener [Instrumentation-Test](../../apps/mobile/android/app/src/androidTest/kotlin/de/craftos/craftos_mobile/ProfileFiles359.kt)
im Debug-Emulator. [Gradle](../../apps/mobile/android/app/build.gradle.kts)
setzt den Runner für das generierte Test-APK.

```sh
flutter build apk --debug --no-pub
(cd android && ./gradlew :app:assembleDebugAndroidTest)
apkanalyzer manifest print build/app/outputs/flutter-apk/app-debug.apk
apkanalyzer manifest print build/app/outputs/apk/androidTest/debug/app-debug-androidTest.apk
```

Vor der Installation beide zusammengeführten Manifeste der tatsächlichen
APKs prüfen. App-Paket `de.craftos.craftos_mobile` ohne Instrumentation.
Testpaket `de.craftos.craftos_mobile.test` mit genau einer Instrumentation
`de.craftos.craftos_mobile.ProfileFiles359` für genau dieses App-Paket.
Bei Abweichung oder fehlender Prüfung abbrechen.

```sh
adb -s emulator-5554 install -t build/app/outputs/flutter-apk/app-debug.apk
adb -s emulator-5554 install -t build/app/outputs/apk/androidTest/debug/app-debug-androidTest.apk
adb -s emulator-5554 shell am instrument -w -e disposable 359 de.craftos.craftos_mobile.test/de.craftos.craftos_mobile.ProfileFiles359
```

Nur `profile359=PASS` zusammen mit `INSTRUMENTATION_CODE: -1` zählt.
Für iOS die Kennung eines leeren Simulators namens `CraftOS-359-Disposable`
in `SIM` setzen. Bei fehlendem oder anderem Simulatornamen überspringt
Swift Testing die Probe. Das zählt nicht als Nachweis.

```sh
flutter build ios --simulator --debug --no-codesign --no-pub
xcodebuild test -workspace ios/Runner.xcworkspace -scheme Runner \
  -destination "platform=iOS Simulator,id=$SIM" -parallel-testing-enabled NO -only-testing:RunnerTests/ProfileFiles359
```

Der Fall `noCreationOrRepair` muss tatsächlich laufen und bestehen.
Beide nativen Nachweise stehen aus. Keine Geräteabnahme.

### Getrennte spätere Regressionen

Die OS-App-Wurzel wird vorausgesetzt. Wiederholtes Prüfen von Pfad, UID,
Dateiidentität und Modus schließt einen zwischenzeitlichen Austausch von
Vorfahren oder Dateien nicht aus. Vor jeder späteren Anbindung müssen
Tests die Bindung an denselben geöffneten Deskriptor und persönlichen
Scope auch bei Austausch, Sitzungswechsel und Abbruch belegen. Zusätzlich
erforderlich sind erfolgreiches vorhandenes Open, Witness-Lesen, Rotation
und Signieren, Fehler ohne Anlage oder Reparatur bei fehlenden Beständen,
unveränderte Sperre bei 401 und bekannter verlorener Sitzung sowie getrennte
Prüfung des schreibenden Rotationspfads. Kein Aufruf dieser Wege hier.
