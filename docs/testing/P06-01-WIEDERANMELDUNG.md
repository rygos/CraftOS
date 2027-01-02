# P06-01 – Clientseitige Gerätefreigabe / Wiederanmeldung

[Issue #293](https://github.com/rygos/CraftOS/issues/293) · serverseitiger
Vertrag: [PR #319](https://github.com/rygos/CraftOS/pull/319).

Der zusätzliche Clientpfad nutzt Native KeyStore/Keychain, eine persönliche
HTTPS-Anmeldung und die signierte Anfrage zur Gerätefreigabe. Der private
SQLCipher-Bestand wird mit unveränderter Profilkennung, Mitgliedschaft,
Serverursprung und letzter Freigaberevision verbunden. Ein alter Beleg oder
ein online als aktiv beobachteter Stand kann eine lokal festgestellte Sperre
nicht aufheben. Eine neue Ausgabe darf die alte Warteschlange ausschließlich
mit demselben Geräteschlüssel zugänglich machen. Andere Server, fremde Profile,
abgelaufene oder unbekannte Freigaben sind nicht zulässig. Keine lokal
gespeicherten Passwörter, TOTP-Werte oder Sitzungstoken.

Die Frist endet exklusiv; Übertragungsdauer, Uhrenrücklauf, Bootwechsel und
Zeitablauf führen nicht zu einer längeren Freigabe. Auftragsentzug kann die
lokale Freigabe ausdrücklich sperren; er löscht oder quittiert keine
ungesendete Operation. Ein offener Eintrag ist keine erfolgreiche
Serversynchronisation. Noch keine produktive Auftragsmutation, keine
automatische Wiederaufnahme, keine produktive Medienfreigabe.

## Regression

```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/authorized_queue_test.dart
flutter --suppress-analytics test --no-pub
```

Der fokussierte Test erzeugt flüchtige Schlüssel und ein frisches
Loopback-TLS-Zertifikat per OpenSSL. Das native Plattforminterface und der
Serverantwortvertrag werden kontrolliert simuliert; SQLCipher und HTTPS
sind tatsächlich eingebunden. Keine privaten Produktionsdaten, keine
echte Geräte-/Hardwareabnahme, kein tatsächlich 72 Stunden dauernder
Test. Authentifizierung am realen Server und fachliche
Auftrags-/Synchronisationsintegration sind gesondert nachzuweisen.

## Rekonstruierter lokaler Nachweis

- Ausgangsstand: `9d9fc7c31d5e94d44ccdbb0de015daba03e8ad0c` einschließlich
  integriertem Medien-Spool (#314); dieser bleibt als separater Bestand
  unverändert. Der bisherige lokale Testpfad darf servergebundene
  Profile nicht öffnen. Der reine Dart-CLI-Worker erhält ausschließlich
  einen nicht verfügbaren Geräteadapter, niemals einen Ersatzschlüssel.
- Flutter 3.50.3 / Dart 3.14.3: gepinnter SDK-Download und Lockfile erfolgreich;
  Analyse ohne Befunde; vollständige Suite **72 bestanden**, ein
  optionaler realer API-Test ohne `CRAFTOS_LIVE_API` übersprungen.
  Darin sieben neue fokussierte Fälle und bestehende echte
  Prozessabsturz-/Parallelitätstests für Warteschlange und Medien-Spool.
- Projektbaseline und Git-Diff-Prüfung bestanden. Projekt-Unittest lokal
  tatsächlich ausgeführt: 137 Tests, 12 Fehlerprüfungen fehlgeschlagen und
  ein Laufzeitfehler wegen fehlendem Ruby/Psych im neu bereitgestellten
  Cloud-System. Linux-Release-Build lokal mangels Toolchain nicht
  ausgeführt; reguläre CI muss beides prüfen.
- Der Client ist ein technischer Teilschritt. #319 muss vor Integration
  erfolgreich geprüft und integriert werden; realer servergebundener
  Clientlauf, Produkt-UI, Medienfreigabe, Synchronisierung und
  native Gerätetests bleiben gesonderte Abnahmepunkte.

## Review-Nachtrag: Sperre und verlorener neuer Beleg

Die explizite Methode `DeviceQueue.renew` versiegelt vor dem Login den
bisherigen lokalen Stand. Sie erzeugt erst danach eine persönliche
Anmeldung und liest den aktuellen authentifizierten Geräte-Kopfstand,
auch nach verlorener Antwort oder abgelaufener Freigabe. Diese
Versionsinformation ist keine Freigabe. Ein widerrufenes Geräteprofil
bleibt unzulässig. Vor dem POST wird der neue Ausstellungsintent mit
Anfragekennung, Sitzungskennung (kein Zugangswert), erwarteter Revision
und lokaler Sperrgeneration verschlüsselt gespeichert. Nur ein späterer
Beleg für genau diesen unveränderten Intent darf den Bestand öffnen.
Ein alter, bereits ausgelieferter R+1-Beleg kann den versiegelten lokalen
R-Stand nicht öffnen; die neue persönliche Anmeldung kann nach dem
Abgleich den R+2-Stand beantragen. `authorize` bleibt ausschließlich
für Erstregistrierung und exakte Wiederholung eines bereits lokal
installierten aktiven Belegs zulässig. Keine automatische neue Anmeldung.

Bekannter Zugriffsverlust wird im App-Isolat auch während eines
laufenden HTTP-Aufrufs oder einer offenen Schreibtransaktion obligatorisch
gesperrt. Der vorhandene native Schlüssel/Transaktion übernimmt die
Sperre vor Rückgabe des laufenden Ergebnisses; ein ausstehender Schreibvorgang
wird bis zum Savepoint zurückgesetzt, bereits bestätigte lokale Einträge
bleiben bestehen. Falls der native Schlüssel nicht geöffnet werden kann,
bleibt die noch nicht bestätigte Sperre im App-Isolat ausstehend und der
Zugriff dort gesperrt; Erfolg wird erst nach verschlüsseltem Commit gemeldet.
Die externe Benachrichtigung anderer Prozesse oder eine erfolgreiche
Sperre ohne verfügbaren nativen Schlüssel ist damit nicht bewiesen.
Querprozesszugriff auf verwaltete Profile ist kein Produktpfad; die
SQLCipher-Sperrgeneration verhindert überholte Intent-Commits.
Die ältere, noch nicht integrierte Draft-Schemaform wird unter demselben
Schlüssel atomar um die Intent-Spalten ergänzt und neu versiegelt.

Nach diesem Review-Nachtrag: tatsächliche Analyse ohne Befunde,
**12 fokussierte Tests bestanden**, vollständige Flutter-Suite
**77 bestanden**, ein opt-in API-Test übersprungen. Zusätzliche tatsächliche
TLS-Überschneidungen: GET-Freigabeprüfung und POST-Neuausgabe während
bekannter Sperre; TLS-Antwortverlust nach serverseitiger R+1-Ausgabe,
alter Replay verweigert und neue ausdrückliche Anmeldung mit R+2;
SQLCipher-Draft-Migration sowie Sperre im Second-Clock-Fenster nach
Queue-INSERT vor Commit mit Erhalt des alten Eintrags. Verwendet wurden
flüchtige synthetische Identitäten, echte TLS-/SQLCipher-Verbindungen
und simuliertes Plattforminterface, kein produktiver Server und keine
physische Geräteabnahme.

## Review-Nachtrag: nativer dauerhafter Versiegelungszeuge

Der bekannte Verlust der Zugriffsberechtigung arbeitet **vor dem
Gerätecode-Dialog** über einen getrennten gerätegebundenen Zeugen.
Android verlangt gleichzeitig einen nicht exportierbaren HMAC-Zeugen
im Android-KeyStore ohne Benutzerauthentifizierung und einen zufälligen
Nonce im device-protected `noBackupFilesDir`; die Ableitung ist an den
vollständigen gehashten Profilumfang gebunden. Der Zeugen-Key ist weder
SQLCipher- noch Gerätesignaturschlüssel. Die Versiegelung versucht beide
unabhängigen Komponenten zu invalidieren; fehlt auch nur eine, kann
kein bisheriger Zeuge gelesen werden. Rotation invalidiert beide
Komponenten vor der Neuerzeugung. Teilweise Rotation, fehlender,
beschädigter oder fremder Zeuge kann keinen Zugriff gewähren. Die
Backup-/Transferregeln schließen auch device-protected Bereiche aus.
iOS verwendet stattdessen einen separaten nicht synchronisierbaren
`AfterFirstUnlockThisDeviceOnly`-Keychain-Wert ohne Gerätecodeabfrage;
der passcodegebundene Keychain-/Secure-Enclave-Datenschlüssel bleibt
unverändert. Die konservative iOS-Prozesszeitkontinuität bleibt bestehen.

Keine Zeugen-Neuerzeugung öffnet einen bisherigen Grant. Erst nach
nachweislich neuer expliziter Online-Anmeldung und überprüftem,
signiertem Ausstellungsbeleg wird die Zeugen-Ableitung zusammen mit der
neuen Grant-Revision in SQLCipher übernommen. Der vorhandene Wert wird
vor Datenzugriff und erneut vor Commit abgeglichen; fehlender Zugang
oder eine Abweichung versiegelt den verschlüsselten Bestand. Vorherige
Draft-Datenbanken ohne Zeugen-Spalten werden unter unverändertem
Datenschlüssel atomar ergänzt und neu versiegelt. Ein gleicher
Server-Kopfstand muss genau dieselben Ausgabe-/Ablaufzeiten aufweisen;
ein höherer Stand muss strikt später ausgegeben worden sein. Die neue
Ausgabe muss später als beide Vergleichsstände liegen. Ein
divergierender/wiederhergestellter Kopfstand bewirkt keinen POST.
Wenn die erste Antwort verlorengeht oder die Sperre vor erster lokaler
Einrichtung erfolgt, ist kein alter R1-Beleg nachträglich als
Erstregistrierung zulässig. Keine lokal ungesendeten Daten existieren
in diesem Fall; die native Identität muss regulär stillgelegt und
explizit als neue Identität eingerichtet werden.

## Geschützter Erstversuch (#267)

Lokaler Prüfkandidat mit zwei ausdrücklichen Bestätigungen.

1. Auf der aktuellen leeren ersten Seite startet die
   [Vorschau](P06-03-OWN-DEVICE-DIRECTORY.md) den Gerätecode-Dialog erst
   auf Wunsch. Gerät und Anfrage erhalten je eine frische zufällige UUID.
   Der Dialog speichert keinen Versandnachweis, erzeugt keinen
   Profilschlüssel und sendet keine Registrierung. Nur die flüchtige
   Zuordnung des einzelnen Dialogs zu diesem Versuch bleibt erhalten.
   Die alte Auswahl verfällt beim Verlassen des Vordergrunds wie bisher.
2. In derselben noch frischen persönlichen Sitzung Mandant und Gesellschaft
   erneut wählen und die Geräteprofile online laden. Die erste Seite muss
   weiterhin leer sein. Erst **Erstregistrierung bestätigen** veranlasst
   die erneute Serverprüfung und den einmaligen geschützten Zugriff.
   Eine andere Sitzung, Gesellschaft, Mitgliedschaft oder ein weiterer
   Vordergrundverlust verwirft die Vorbereitung. Ein Prozessneustart
   kann die Gerätecode-Bestätigung nicht wiederherstellen.

Android bindet das Ergebnis der System-Activity einmalig an die exakte
Anfrage. Die bestehende Keystore-Frist von 15 Sekunden wird nicht
verlängert. Die erneute Auswahl und die Online-Prüfungen müssen rechtzeitig
gelingen. iOS prüft den Gerätecode vor der ersten Keychain-Anlage und
verwendet denselben privaten Authentifizierungskontext nur für diesen
Versuch. Bei erneutem Dialogbedarf muss der Zugriff ohne Versand scheitern.

Der bestehende native Gerätezugriff reserviert einen Platz pro HTTPS-Ursprung,
Mandant, Gesellschaft, Konto und Mitgliedschaft. Er speichert diese Bindung
mit Geräte-, Anfrage- und Sitzungskennung sowie Revision 0, ohne Zugangsdaten.
Android reserviert exklusiv im privaten No-Backup-Bereich, verschlüsselt
mit dem vorhandenen Keystore-Verfahren und synchronisiert Datei und
Verzeichnisse. iOS fügt einen gerätecodegeschützten, nicht synchronisierbaren
ThisDeviceOnly-Eintrag in der Keychain hinzu. Erst der Vergleich des
zurückgelesenen Inhalts und seiner Prüfsumme mit dem aktuellen Versuch
erlaubt die Übergabe an den vorhandenen Ausstellungsweg.

- Abbruch in der Vorschau erzeugt keinen Versuch. Fehlt der Rücklesenachweis
  oder ist der Platz bereits belegt, erfolgt kein neuer POST. Auch eine
  unvollständige Reservierung kann dauerhaft sperren. Es gibt hier weder
  Löschung noch Ersetzung, Stilllegung oder automatische Fortsetzung.
- Nach Versand ohne sichere lokale Bestätigung bleibt der Ausgang offen.
  Nach Neustart bleibt die Liste ein Serverstand. Ein belegter Platz sperrt
  auch bei leerer Liste und neuer Sitzung. Er erteilt keine Freigabe.
  Vollständiger Verlust sämtlicher lokaler Spuren und zugleich fehlender
  Servereintrag sind von einer Erstinstallation lokal nicht unterscheidbar.
- Unmittelbar nach dem Commit müssen dieselbe noch aktuelle Auswahl und
  Sitzung, die bestehende SQLCipher-Quittung, Profil, Anfrage, R1, Zeitwerte,
  Sperrstand und Kontinuität übereinstimmen. Ein unklarer Boot oder eine
  verspätete Antwort liefert keinen Erfolg. Kein POST zum Rücklesen,
  keine nachträgliche Installation und kein Neustart der Frist.

Prüfplan mit synthetischem Loopback-Server und simuliertem Gerätekanal
unter `apps/mobile`. Jedes Prozesspaar teilt ein eigenes privates
Testverzeichnis und den lokalen Port. **prompt / return** prüft den
Neustart nach dem Gerätecode bei gleicher synthetischer Sitzungskennung
ohne Marker und ohne POST. **prepare / verify** simuliert eine Annahme
mit verlorener Antwort. Trotz Sitzungswechsel muss es bei einem POST
insgesamt und ohne lokale Datenbank bleiben.

```sh
flutter --suppress-analytics test --no-pub test/first_registration_test.dart
for pair in 'prompt return' 'prepare verify'; do
  CRAFTOS_FIRST_DIRECTORY="$(mktemp -d)" || exit 1
  export CRAFTOS_FIRST_DIRECTORY
  for phase in $pair; do
    CRAFTOS_FIRST_PHASE="$phase" flutter --suppress-analytics test --no-pub \
      test/first_registration_test.dart --plain-name 'first registration cold start' || exit 1
  done
done
unset CRAFTOS_FIRST_DIRECTORY
```

Offen bleibt die native Abnahme über `lib/main.dart` auf beiden Plattformen.
Den ersten Dialog abbrechen, separat erfolgreich abschließen, erneut
auswählen, vor dem Versand abbrechen und die App neu starten. Bis dahin
darf es weder Reservierung noch POST geben. Im Erfolgsfall muss genau
eine Annahme mit passendem lokalem Rücklesen gelingen. Android zusätzlich
mit Wartezeit über 15 Sekunden prüfen. Auf iOS den gerätecodegeschützten
Zugriff ohne zweiten Dialog und die Secure-Enclave-Signatur nachweisen.
Speicherfehler und Fokuswechsel vor und nach der zweiten Bestätigung
getrennt beobachten. Die synthetische Probe ersetzt diese Abnahme nicht.

## Bisherige Grenzen und frühere Prüfergebnisse

Erfolgreiche native Invalidation oder SQLCipher-Siegelung ist ein
dauerhafter Nachweis. Wenn **alle** unabhängigen nativen Speicher und
der Datenschlüssel eine Invalidation verweigern, meldet der Client
keinen Erfolg und blockiert im laufenden App-Isolat. Es gibt keinen
Software-Ersatz, keine Wiederherstellung aus Backup und keine
Berechtigung, eine fehlgeschlagene persistente Schreiboperation als
erfolgreich zu erklären. Vollständiger Neustart mit unsicherer
Zeitbasis erfordert weiterhin neue Online-Anmeldung. Kein Schutz
gegen ein kompromittiertes/rooted Betriebssystem oder vollständige
Wiederherstellung sämtlicher nativer und verschlüsselter Zustände
gegen deren Plattformschutz wird behauptet.

**Erneute Cloud-Rekonstruktion:** Der vorherige lokale Arbeitsstand
ging beim erneuten Verlust des Cloud-Speichers verloren. Dort wurden
17 fokussierte TLS-/SQLCipher-Fälle und 82 Tests in der gesamten
Flutter-Suite tatsächlich bestanden (2 opt-in übersprungen). Die
zusätzlichen drei wirklichen Flutter-Testprozesse bestanden separat:
erster verschlüsselter Eintrag; zweiter Prozess derselben
Boot-Zeitbasis liest ihn; danach verweigert das synthetische Native-
Interface den Datenschlüssel und invalidiert den persistenten Witness
ohne Key-Prompt (SQLCipher-Restfrist noch positiv); dritter Prozess hat
wieder Zugriff auf den synthetischen Datenschlüssel, aber kein Netzwerk
und keinen Witness, verweigert Zugriff und bewahrt den pending-Eintrag.
Nur flüchtige synthetische Key-/Witness-Fixtures. Das Plattforminterface
wurde simuliert, die Prozessgrenzen, TLS, SQLCipher und Datenbankzustände
tatsächlich ausgeführt. Diese historischen Ergebnisse sind kein
Nachweis für den erneut rekonstruierten Git-Tree. Reguläre CI und
erneuter Drei-Prozess-Test sowie Native-QA müssen diesen exakten
rekonstruierten Tree prüfen; keine Zusammenführung vorher.

Zusätzliche Native-QA-Phasen 9–12: tatsächliche Native-Witness-
Erzeugung und getrennte App-Prozesse auf Android KVM API34;
unveränderte Fremdprofil-Ableitung; Phase 11 reale abgebrochene
Gerätecode-Bestätigung, anschließend Witness-Invaliderung ohne
weitere Bestätigung; Phase 12 neue App-Prozessinstanz mit wieder
bestätigtem Datenschlüssel, alter Witness fehlt weiterhin und
synthetischer SQLCipher-Bestand ist erhalten. Diese Phasen verwenden
die bereits vorhandene synthetische Legacy-Queue; das verwaltete
Grant-Gate wurde separat im lokalen Drei-Prozess-Test geprüft.
iOS-Simulator-Test für getrennte Keychain-Witness-Scopes,
fehlenden Wert, Rotation, Invaliderung; keine positive physische
iOS-Geräteschlüsselabnahme.

## Tatsächlicher exakter QA-Lauf und Android-Kompilierkorrektur

Für den rekonstruierten Head `b751db836d776be5cd627831e11257c7581a513d`
bestand die reguläre Flutter-CI tatsächlich (82 Tests, 2 opt-in
übersprungen, Analyse, Linux-Release-Build und Scan erfolgreich).
[Native QA 51314658498](https://github.com/rygos/CraftOS/actions/runs/51314658498)
verifizierte exakt diesen Product-Commit/Tree und die drei unabhängigen
Flutter-Prozesse prepare/seal/verify erfolgreich. Anschließend scheiterte
der Android-Kotlin-Build nachweislich am nicht im öffentlichen SDK
verfügbaren `O_DIRECTORY`; keine native Witness-Phase dieses Jobs
wurde ausgeführt. Die gezielte Korrektur nutzt nur öffentliche
Android-APIs: kanonischer privater Pfad, `lstat` vor/nach
`open(O_RDONLY)`, `fstat`-Verzeichnistyp und identischer
Device-/Inode-Wert, `fsync` und sicheres Schließen des Deskriptors.
Keine Änderung an der Dart- oder iOS-Implementierung, kein Ersatzschlüssel.
Der neue Commit benötigt eigene reguläre CI und den Android-Rettest;
die früheren exakten Dart-/iOS-Dateien bleiben byteidentisch.
