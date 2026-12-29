# #359 · Inerte native QA

Nur für eine separat geprüfte, erstmalige Branchanlage im öffentlichen
rygos/CraftOS auf Standardrunnern. Kein Workflow auf diesem Stand.
[Profile und Grenzen](../../docs/testing/P06-03-OWN-DEVICE-DIRECTORY.md).
Die historischen [Android](https://github.com/rygos/CraftOS/actions/runs/51250431462/job/158308225711)-
und [iOS](https://github.com/rygos/CraftOS/actions/runs/51246269295/job/158294487949)-Jobs
belegen ausschließlich die damalige Umgebung.

Vor einer gesonderten Freigabe den unveränderten Commit und Tree prüfen.
Nur in der Kopie von `once.yml.in` die beiden Platzhalter `@INERT@` und
`@TREE@` durch deren volle Git-IDs ersetzen. Alle Dateipins bleiben fest.
Einziger zulässiger Folgediff wäre `.github/workflows/native-profile-359-f236d80.yml`.
Vorher Branch, Workflowname und frühere Läufe auf Nichtvorhandensein prüfen.
Den Aktivierungscommit separat prüfen. Kein weiterer Versuch oder Ersatzrunner.

- Einrichtung erfordert Python ab 3.11, vorab lizenzierte Android-Komponenten,
  freien lokalen ADB und vorhandenen KVM-Zugriff bzw. Xcode 16.4 mit iOS 18.5.
  SDK-Archive gemäß Projekt-Lock und Ubuntu-Bibliotheken nur im eigenen
  temporären Verzeichnis. Keine ACL- oder Lizenzänderung. Fehlende Voraussetzungen
  sind ein Abbruch vor der jeweiligen Produktprüfung.
- Android vergleicht die echten Debug-APK-Manifeste mit dem Elternstand
  3bd0c81, prüft die Testklassen und verlangt die exakte Instrumentation.
  Nur ein eigener frisch gestarteter KVM-Prozess mit passender AVD und
  serieller Kennung kommt infrage. Die Bereinigung beendet eigene Kindprozesse.
- iOS verlangt genau eine bestandene Testmethode im Ergebnis des neu erzeugten
  Simulators. Ein Skip, fehlende Schutzattribute oder ein unklarer Ergebnisbaum
  reichen nicht aus. Nur die eigene UUID wird heruntergefahren und gelöscht.
- Nur zwei erfolgreiche Jobs mit abschließender Bereinigungsmeldung zählen.
  Keine Geräteevidenz, keine App-Anbindung oder Aussage zur Profilnutzbarkeit.
  Harter Runner-Abbruch oder unklarer Besitz liefert keinen Nachweis.

Lokal ausschließlich `python3 -B qa/native-359/test_evidence.py` für synthetische
Parserfälle und simulierte Prozessbereinigung. Keine nativen Programme dafür.
