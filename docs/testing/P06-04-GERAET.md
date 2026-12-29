# P06-04 · Geräteschlüssel und Zeitbasis

[Auftrag #293](https://github.com/rygos/CraftOS/issues/293) · [M13 L725](../project/feature-backlog/M13.json) · [Betrieb](../operations/LOCAL-MOBILE.md) · [Warteschlange](https://github.com/rygos/CraftOS/blob/7961d14d9ff071aa87fd0ed623bf9cf2d053fd79/docs/testing/P06-05-NATIVE.md)

## Geltung

Der [Flutter-Kanal](../../apps/mobile/lib/offline/device_access.dart) verbindet fünf getrennte Kennungen für Mandant, Gesellschaft, Konto, Mitgliedschaft und Geräteprofil. Die Gerätekennung ist eine anwendungseigene UUID. Die App liest keine Hardwarekennung. Zum Neuanlegen braucht sie eine ausdrückliche Anforderung mit Sitzung, Anfragekennung und Revision null. Das Öffnen eines bestehenden Profils legt bei einem Fehler keine neuen Schlüssel an.

Ein lokaler Systemdialog bestätigt den Gerätezugang. Für die Online-Anforderung bindet die Gerätesignatur außerdem die aktuelle Sitzung, die Anfrage und die erwartete Revision. Der private Signaturschlüssel verbleibt bei der Plattform. Nur die öffentliche Signaturprüfung gehört auf den Server. Der Datenbankschlüssel wird dem lokalen Callback kurz übergeben und sein Dart-Puffer anschließend geleert. Daraus folgt keine Garantie, dass alle Speicherkopien sofort gelöscht sind.

Diese Stufe verwendet den Kanal in einem [separaten Testziel](../../apps/mobile/tool/native_device_probe.dart). Die normale App stellt damit noch keine Offline-Berechtigung aus. Serverfreigabe, Fristführung über die Wiederanmeldung und Auftragsabgleich werden getrennt geprüft.

## Plattformregeln

- **Android** schützt das zufällige Datenbankgeheimnis mit einem [Keystore-Schlüssel](https://developer.android.com/privacy-and-security/keystore). Der [Tresor](../../apps/mobile/android/app/src/main/kotlin/de/craftos/craftos_mobile/OfflineVault.kt) verwendet AES-GCM mit Profilbindung und einen separaten P-256-Schlüssel. Jede Anfrage fordert eine Bestätigung an. Die anschließenden Schlüsseloperationen verwenden ein [15-Sekunden-Fenster](https://developer.android.com/reference/android/security/keystore/KeyGenParameterSpec.Builder). Dateien liegen im privaten Verzeichnis für vom Backup ausgeschlossene Daten. [Manifest](../../apps/mobile/android/app/src/main/AndroidManifest.xml) und [Extraktionsregeln](../../apps/mobile/android/app/src/main/res/xml/data_extraction_rules.xml) schließen Cloud-Sicherung und Gerätetransfer für die verwendeten Bereiche aus.
- **iOS** verlangt [einen gesetzten Gerätecode](https://developer.apple.com/documentation/security/ksecattraccessiblewhenpasscodesetthisdeviceonly) und eine nicht synchronisierbare, gerätegebundene Keychain-Ablage. Die [Implementierung](../../apps/mobile/ios/Runner/OfflineVault.swift) fordert für die Signatur die Secure Enclave. Sie verlangt vollständigen Dateischutz für das Profil unter Application Support und setzt die [Backup-Ausnahme](https://developer.apple.com/documentation/foundation/urlresourcevalues/isexcludedfrombackup) für das Verzeichnis und vorhandene Dateien.
- **Zeitmessung** nutzt auf Android [elapsedRealtimeNanos](https://developer.android.com/reference/android/os/SystemClock#elapsedRealtimeNanos()) einschließlich Schlaf und [BOOT_COUNT](https://developer.android.com/reference/android/provider/Settings.Global#BOOT_COUNT). Fehlt der Startnachweis, bleibt der Zugriff gesperrt. Auf iOS misst [mach_continuous_time](https://developer.apple.com/documentation/kernel/1646199-mach_continuous_time) auch Schlafphasen. Für einen neuen Prozess ist die Kontinuität des Gerätestarts hier nicht belegt. Eine neue Prozesskennung erzwingt deshalb die erneute Online-Autorisierung. Die lokale Wanduhr kann die Frist nicht verlängern. Der Server muss Beginn und Dauer bestimmen.

## Bisherige Prüfungen

Flutter 3.50.3 und Dart 3.14.3, gesperrte Paketauflösung. Die lokale Analyse, alle sechs [Kanaltests](../../apps/mobile/test/device_access_test.dart), die vollständige Flutter-Suite mit 54 bestandenen Tests und der Linux-Release-Build waren erfolgreich. Der optionale Test gegen den laufenden Host blieb lokal übersprungen. XML-, Plist- und Xcode-Verweise wurden geprüft.

**iOS** · [Produktstand a75dbc2c](https://github.com/rygos/CraftOS/commit/a75dbc2cc3b37ece7c057e762cb890b335f16b03) · [QA ec502331](https://github.com/rygos/CraftOS/commit/ec502331852c00b88eaaf9035b396757e5ee3dcc) · [erfolgreicher iOS-Job](https://github.com/rygos/CraftOS/actions/runs/51271502436/job/158377151917)

macOS 15.8.3 Intel, Xcode 16.4 (16F6), SDK 18.5. `flutter build ios --debug --no-codesign --no-pub` und `flutter build ios --simulator --debug --no-codesign --no-pub` bauten die Pakete mit den erwarteten SQLCipher-Bibliotheken und Lizenzhinweisen. `xcodebuild test` im iPhone-16-Pro-Simulator mit iOS 18.5 bestätigte fünf [native Tests](../../apps/mobile/ios/RunnerTests/RunnerTests.swift) zu Identität, kontinuierlicher Uhr, Profilbindung, Backup-Attribut und verweigerter ungeschützter Einrichtung. Der Android-Job desselben Laufs scheiterte vor dem Start der Probe an einem fehlenden Testimport.

**Android** · [Produktstand 5145b9cc](https://github.com/rygos/CraftOS/commit/5145b9ccdcb67b645b22382b0550bdec005926a1) · [QA a608b62a](https://github.com/rygos/CraftOS/commit/a608b62a40c18bfed7a2529b64003bd5814ac0b8) · [erfolgreicher Android-Job](https://github.com/rygos/CraftOS/actions/runs/51282054102/job/158411866057)

Ubuntu 24.04.5, Temurin 17, Android API 34 x86_64 in KVM. `flutter build apk --debug --no-pub --target=tool/native_device_probe.dart` baute das Testziel mit den erwarteten Bibliotheken und Lizenzhinweisen. Ohne Gerätesperre scheiterte die Einrichtung. Nach der Systembestätigung bestätigte die Probe die private Ablage außerhalb des Backups und die echte SQLCipher-Datenbank. Ein unabhängiges SQLite 3.45.1 erkannte keine lesbare Datenbank. Nach ausgeschaltetem Bildschirm, Wartezeit und echtem App-Prozessneustart blieben der ausstehende Bericht und die Schlüsselbindung erhalten. OpenSSL verifizierte die Signaturen zweier unterschiedlicher Anfragen. Eine fremde Mitgliedschaft, doppelte Einrichtung und ein abgebrochener Dialog ließen den verschlüsselten Bestand unverändert.

Das virtuelle Gerät wurde vollständig neu gestartet. Nach dem Wechsel des Startzählers verlangte die Probe die erneute Online-Freigabe. Nach Entfernen und erneuter Einrichtung der Gerätesperre auf dem Wegwerf-Emulator blieb der ursprüngliche Schlüssel unzugänglich. Die verschlüsselten Dateien blieben erhalten. Alle acht Phasen liefen durch. Abschließend wurde die Test-App deinstalliert.

**Fehlersuche und Regression**

Ein [vorheriger Lauf](https://github.com/rygos/CraftOS/actions/runs/51277769254) hatte nach der Systembestätigung bereits Signatur und Zeitprobe geliefert. Lokal ließ sich der Fehler mit dem echten SQLCipher-Speicher und einer schreibgeschützten [Flutter-Antwort](https://github.com/flutter/flutter/blob/493b58a7f990b9f69491a0116208c713946ece77/engine/src/flutter/lib/ui/window/platform_message_response_dart.cc#L93) nachstellen. Das Leeren des schreibgeschützten Puffers am Ende des Aufrufs schlug fehl. Der Kanal leert jetzt seinen eigenen Puffer. Der fokussierte Regressionstest schlug vor der Änderung fehl und bestand danach. Der Emulator zeigte keinen abweichenden Alias des privaten App-Verzeichnisses.

Der [erste Test des korrigierten Puffers](https://github.com/rygos/CraftOS/actions/runs/51279621607/job/158403815089) erreichte nach dem Android-Neustart das Zeitlimit der Teststeuerung. Die [isolierte Kaltstartprobe ohne App](https://github.com/rygos/CraftOS/actions/runs/51281508010/job/158410091205) bestätigte, dass der Benutzerstatus schon „gesperrt“ meldete, bevor die Systemoberfläche bereit war. Die Steuerung wartet jetzt auf die sichtbare Systemoberfläche, bevor sie wischt. Sie gibt den eigenen temporären Gerätecode nur im erkannten Systemdialog ein. Der erfolgreiche Gesamtlauf verwendete denselben Produktstand.

### Android-Sicherungs- und Transferregression (Quellprüfung)

Der interne [Projekt-Regressionstest](../../tests/project/test_android_backup_contract.py) prüft
den bestehenden Manifest-Vertrag (`allowBackup=false`, `fullBackupContent=false`,
`dataExtractionRules=@xml/data_extraction_rules`) sowie Cloud-Sicherung und
Gerätetransfer mit jeweils acht vollständigen Domänen-Ausschlüssen einschließlich
der gerätegeschützten Bereiche. Fehlende/abweichende Flags, teilweise Pfade,
Includes, doppelte/fremde Domänen, alternative Manifest-Quellsätze und
gleichnamige Ressourcen-Overrides führen zu einem Testfehler. Neue
Backup-Agenten oder Manifest-Merge-Ausnahmen sind gesondert zu prüfen.

`python3 -B -m unittest discover -s tests/project -p test_android_backup_contract.py`
lief am 24.12.2026 auf einer temporären Kopie der beiden exakten XML-Dateien
und der relevanten Quellverzeichnisstruktur von main `0cc7ce4a`:
13 Tests bestanden (einschließlich 58 negativer Varianten).
Keine Änderung der Plattformkonfiguration und keine zusätzliche Voraussetzung
für den Testlabor-Host. Die reguläre Projektprüfung in CI entdeckt den
Test über die vorhandene unittest-Suite; deren Ausführung am kombinierten
Stand ist noch offen.

Dieser Test sichert nur den eingecheckten Android-Quellvertrag ab. Er prüft
weder das zusammengeführte Manifest eines konkreten APK noch einen tatsächlichen
Sicherungs-, Wiederherstellungs- oder Gerätetransfervorgang, insbesondere
keinen Hersteller-spezifischen Transfer. Die physische Geräteprüfung und
die separate iOS-Abnahme bleiben erforderlich.

## Abnahmegrenzen

Für [P06-17](https://github.com/rygos/CraftOS/issues/267#issuecomment-7982048887) sind nach der [Startprobe](https://github.com/rygos/CraftOS/issues/267#issuecomment-7983688361) drei getrennte Szenarien mit einem synthetischen Heizungseinsatz im Keller erforderlich.

1. Drei Kalendertage ohne Netz bei unverändertem Gerätestart. Prozess am zweiten Tag beenden und neu starten. Vor 72 verstrichenen Stunden abschließen, exakt bei Ablauf sperren, nach erneuter Online-Anmeldung die unveränderten wartenden Einträge genau einmal abgleichen. Auf iOS steht der prozessübergreifende Startnachweis hierfür aus.
2. Gerät früh vollständig neu starten. Bei unklarer Kontinuität muss die Wiederanmeldung erzwungen werden. Wartende Arbeit bleibt verschlüsselt erhalten.
3. Zuweisung vor dem ersten Abgleich entziehen. Keine veraltete Schreibfreigabe, keine falsche Quittung, keine gelöschten Entwürfe. Den weiteren Konfliktweg ausdrücklich prüfen.

Reale Geräte, mehrtägiger Betrieb, tatsächlicher Cloud- und Geräteübertragungsversuch, physischer Tiefschlaf und die erfolgreiche Schlüsselverwendung mit geschützter Apple-Hardware bleiben offen. Für die Serveranbindung ist die Restlaufzeit bei einem offline verlorenen Gerät zu berücksichtigen. Mit endgültig verlorenem Schlüssel können ungesendete Daten unwiederbringlich sein.
