# P06-03/05 – fester nativer Zustelldomainvertrag (Parser)

[Issue #359](https://github.com/rygos/CraftOS/issues/359) ·
[Gebundene Erfassung](https://github.com/rygos/CraftOS/pull/400)

Dieser gepaarte Quellschritt verbindet den streng typisierten nativen
Parser mit dem privat erzeugten, SQLCipher-geschützten Dart-Zustellversuch
([Vertrag](P06-03-GESCHUETZTE-ZUSTELLUNG.md)). Nur der vorhandene
nicht exportierbare P-256-Gerätesignaturschlüssel darf für den festen
Domaintext verwendet werden. Kein neuer Schlüssel, keine Änderung der
bisherigen Gerätefreigabe, keine freie Nachricht/Signatur, kein AES-Unwrap
im Signaturpfad, kein UI-Einstieg. Eingabeprüfung allein ist kein Nachweis
eines aktiven Server-Grants. Der Server bleibt maßgeblich; die geschützte
Dart-Schicht prüft den realen aktuellen Grant und den exakten Capture-Marker.

## Vertrag

Die rein interne Eingabe akzeptiert exakt:

- `profile`: fünf kanonische, kleine, nichtleere UUIDs in der bisherigen
  Reihenfolge Mandant/Gesellschaft/User/Mitgliedschaft/Gerät; dies ist
  später der unveränderte Schlüsselprofil-Kontext.
- `session`: kanonische UUID der aktuellen tatsächlich belegten
  ausstellenden persönlichen Session. `revision`: positive exakt
  darstellbare ganze Revision (1 bis 2^53−1).
  Die vier numerischen Felder werden ausschließlich als jeweilige
  `Int64List` mit genau einem Wert übertragen; Android erwartet `LongArray`,
  iOS den exakt gleichen Flutter-Int64-Datentyp. Damit sind insbesondere
  Swift/NSNumber-Typkoaleszenz, Bool, Float, andere Arrays und Skalare
  ausgeschlossen. Der native Codec verwendet Host-Endian (auf demselben
  Gerät), Swift kopiert die acht Bytes in einen ausgerichteten Int64.
- `digest`: genau 64 große ASCII-Hexzeichen des kanonischen
  typisierten Anwesenheitsvorgangs, dessen Digest der Server selbst
  aus den Vorgangsdaten einschließlich Profil berechnet.
- `witness`: exakt 32 Bytes (defensiv gehalten). `boot`: bestehender
  nativer Marker (`android/<positive Boot-Count>` beziehungsweise
  `ios/<kanonische Prozess-UUID>`).
- `observedUtc`, `observedUptime`, `remaining`: ganze native Mikrosekunden
  aus dem späteren tatsächlich geschützten DeviceQueue-Sample,
  nichtnegative Zeitwerte und positives Restbudget bis höchstens 720h.

Kein frei gewählter Domainname, Nachricht, Bytefolge, Key-Alias,
Enrollment-Challenge oder Bearer. Android und iOS rekonstruieren
selbst exakt die ASCII-Bytes (keine abschließende neue Zeile):

```text
CraftOS mobile own-attendance delivery v1
<aktuelle Session>/<aktuelle Revision>
<GROSSER SHA-256-DIGEST>
```

Die Profil-UUIDs werden bewusst nicht ein zweites Mal in diesen
Domain-Text aufgenommen; der eigentliche kanonische Vorgangs-Digest
enthält den Scope. Der Signierzugriff muss das genaue vorhandene
P-256-Schlüsselprofil verwenden und der Server prüft beide Bindungen.
Keine neue allgemeine Signierfunktion freischalten.

Die separate reine Prüffunktion erhält die **wirklich neu**
aus `OfflineDevice.sample()` gewonnenen Uhrwerte: Boot muss unverändert
sein, beide Uhren dürfen nicht zurücklaufen und das größere elapsed
Delta muss streng kleiner als das Restbudget sein. Genau am Ablauf
wird verweigert; kein Überlauf, keine Ableitung einer künstlichen
Server-Zeit und keine Verlängerung durch eine langsamere Uhr. Der
opake Witness wird in voller fester Länge ohne inhaltsabhängigen
vorzeitigen Abbruch verglichen. Diese Guard-Funktion wird
vor und nach Gerätecode-Bestätigung und Signatur sowie im geschützten
Dart-Gate vor POST und beim lokalen ACK angewandt werden. Die
historische Capture-Autorität bleibt getrennt und der Server prüft
aktuelle Session, aktuelle Revision und den ursprünglichen Capture-Grant.

## Gekoppelter nativer Laufzeitpfad

Android nutzt denselben vorhandenen Gerätecode-Dialog und exklusiven
Pending/Busy-Slot wie der Offline-Profilzugriff. Vor dem Dialog wird der
aktuelle Witness auf dem vorhandenen Profil gelesen und das native
Zeitbudget geprüft; nach erfolgreichem Dialog erneut, dann ausschließlich
der bereits existierende AndroidKeyStore-Alias `.proof` genutzt. Ein
fehlender Schlüssel oder Dialogabbruch lässt sich nicht durch
Provisionierung umgehen. Nach der P-256-Signatur wird erneut Witness und
Clock gelesen; abschließend muss das Gerät weiterhin verfügbar sein und
die native Zeit gültig. Der SQLCipher-Schlüssel wird in diesem Slot nicht
abgerufen.

iOS normalisiert die tatsächlich dekodierten StandardMessageCodec-Typen;
die vorhandene SecureEnclave-Keychain-Referenz und frische
passcode-gebundene LAContext werden für die Signatur benutzt. Der separate
Kontinuitäts-Queue-Lock wird nur kurz zum Witness-Lesen gehalten, nicht
während des Schlüssel-Prompts. Vor und nach Signatur erfolgen Witness-
und Clock-Guard, abschließend erneuter nativer Clock-Guard und verfügbare
geschützte Daten. Keine Abfrage des GenericPassword-Datenschlüssels in
diesem Signaturpfad. Beide Plattformen liefern ausschließlich die DER-
Pubkey-/Signatur-Paarung. Die anschließende geschützte Dart-Prüfung
vor tatsächlichem POST verwirft auch nach der nativen Rückgabe einen
zwischenzeitlichen Widerruf, Ablauf oder abgelösten Eigentümer. Native
Clock/Witness sind keine separate Server-Grant-Prüfung; der native
MethodChannel ist eine interne App-Grenze, keine Berechtigung für
unvertrauenswürdigen App-Code.

## Prüfplan und Grenzen

Android: isolierter rein nativer Kotlin-JVM-Probe unter
`android/app/src/test/kotlin/de/craftos/craftos_mobile/OfflineAttendanceRequestProbe.kt`
mit Hauptfunktion, zusammen mit `OfflineAttendanceRequest.kt` in
einer geeigneten gepinnten Entwickler-QA-Toolchain kompilieren und
ausführen (keine zusätzliche Anforderung an den Nutzer-Host oder
`test.sh`). Keine neue Gradle-Abhängigkeit.
iOS: gezielte Swift-Testing-Fälle im vorhandenen RunnerTests-Ziel.
Beide prüfen Domain-Bytes, fehlende/zusätzliche Schlüssel, nichtkanonische
IDs/Digest, Integer-/Boolean-/Float-/Überlaufgrenzen, defensive Kopie,
falschen Witness, fremden Boot, Rücklauf und exakte Ablaufgrenze
(einschließlich des schneller laufenden Clocks). Die reine iOS-Parser-Eingabe
erwartet native `Data`-Bytes sowie genau normalisierte vorzeichenbehaftete
Swift-Integer (Int32/Int64/Int), keine direkten NSNumber-Werte oder
permissiven numerischen Casts. Der Flutter-Bridge-Adapter prüft
vor der Normalisierung den tatsächlichen Codec-Integer-/Byte-Datentyp
einschließlich Bool-/Float-/Skalar-Ausschluss. Ein zusätzlicher RunnerTest
prüft den tatsächlichen StandardMessageCodec-Roundtrip einschließlich
Float/Bool/Skalar/Int32List/Float64List-Ablehnung, falsche Längen und
fehlendes Profil ohne Provisionierung. Zusätzlich prüft der separate
`OfflineAttendanceCodecProbe.kt` den echten gepinnten Flutter-Android-
StandardMessageCodec-Roundtrip mit denselben negativen Drahttypen;
der reine JVM-Probe bleibt unabhängig vom Flutter-SDK.

**Quellstand, noch nicht ausgeführt.** Keine erfolgreiche Kotlin-/Swift-
Ausführung, tatsächliche Android-KeyStore-/iOS-SecureEnclave-Signatur oder
Gerätebestätigung behauptet. Echte P-256-Signatur mit demselben bestehenden
öffentlichen Schlüssel wie die Grant-Ausstellung, gehaltene/abgebrochene
Gerätecode-Bestätigung und Entzug des Witness, wiederholte Zustellung und
atomare Quittierung sind eigenständige spätere Prüfungen. Android-KVM/
iOS-Simulator sind keine physische Geräteabnahme; iOS muss ohne verfügbaren
SecureEnclave-Schlüssel verweigern, nie auf einen Software-Key ausweichen.
Die bestehende iOS-Prozessmarkierung bleibt unverändert und erzwingt
bei unbewiesener Continuity einer neuen Prozessinstanz weiterhin
ausdrücklich frische Online-Autorisierung.
