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
