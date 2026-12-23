# P06-03/05 – konkreter geschützter Zustellversuch und lokaler Terminalbeleg

[Issue #359](https://github.com/rygos/CraftOS/issues/359) ·
[Gebundene Capture-Evidenz](P06-03-TYPISIERTE-ERFASSUNG.md) ·
[Grant-Sitzung](P06-01-GRANT-SESSION.md)

Dieser **gestaffelte Quellstand** ersetzt den bisherigen nur synthetisch
mit Callback-Signer nutzbaren persönlichen Anwesenheits-Sender durch
einen konkreten, ausschließlich privat in DeviceQueue erzeugten
Zustellversuch. Der eng typisierte Dart-Einstieg benötigt nur die UUID
einer tatsächlich vorhandenen geschützten Erfassung, den wirklich
aktuellen persönlichen Session-Eigentümer und eine Abbruchanforderung.
Keine frei aufrufbare Authority-Konstruktion, kein generischer POST,
kein vom Aufrufer gelieferter Capture-/Grant-/Signer-Callback oder
Bearer. **Die native Methode ist ausschließlich für den festen typisierten
Zustelldomain gepaart** ([native Grenzen](P06-03-NATIVER-ZUSTELLDOMAIN.md));
fehlender Schlüssel oder Dialogabbruch verweigern. Kein App-UI-Einstieg,
keine native Geräteabnahme, keine neue Server-API/Rechte. Erst tatsächliche
gepaarte native und geschützte QA qualifiziert diesen Stand zur Integration.

## Kurze Transaktionen und aktuelle Autorität

Der vorhandene native Schlüssel wird ausschließlich innerhalb seines
geschützten Key-Memory-Callbacks gehalten. Jeder Lese-/Status-/Beleg-
Schritt nutzt eine kurze SQLCipher-Schreibtransaktion mit der bestehenden
zweiten nativen Clock-/Witness-Prüfung; **keine offene DB-Transaktion
über Gerätesignatur, Benutzerbestätigung oder HTTPS**. Außerhalb der
kurzen Transaktion bleibt der äußere Sperrpfad des aktiven Profil-Gates
verfügbar. Bei Abbruch der Session-Navigation oder tatsächlichem
Online-Ablauf wird ein verspäteter Signatur-/HTTP-Erfolg verworfen,
ohne allein deshalb den belegten Offline-Grant zu widerrufen.

Der konkrete Versuch liest Marker und unverändertes Queue-Original
mit exakter ursprünglicher Session/Request/Revision/Zeit/Digest-Bindung.
Der aktuelle installierte Grant muss exakt zum aktuellen alleinigen
PersonalOnlineSession-Eigentümer, Origin, Profil, Mitgliedschaft,
Revision/Request/Ausgabe/Ablauf, Lock-Epoch, Boot und Witness passen.
Die tatsächliche persönliche HTTPS-Geräteübersicht bestätigt die
aktuelle Revision und Zeitgrenzen; die beobachtete Restdauer darf den
lokalen Grant ausschließlich verkürzen. Bei einer tatsächlich
autoritativen negativen **aktuellen** Gerätebeobachtung wird die genaue
noch installierte Identität unter dem Writer-Lock erneut geprüft,
bevor der bestehende Sperrpfad angestoßen wird. Ein inzwischen
ersetzter lokaler Grant darf nicht allein aufgrund der alten
Beobachtung umgeschrieben werden. Der Server bleibt maßgeblich und
prüft beim eigentlichen POST den ursprünglichen Capture-Grant und
die aktuelle Session/Revision separat.

Vor und nach der typisierten nativen Signatur, vor POST sowie nach
HTTP-Antwort und unmittelbar vor Beleg-Commit werden ursprünglicher
Marker/Queue-Original und aktuelle lokale Authority erneut tatsächlich
geprüft. Der native Aufruf bekommt ausschließlich fest typisierte
IDs/Revision/Digest und das echte aktuelle native Sample/Witness/
Restbudget (vier numerische Felder je exakt ein Int64List-Wert); kein
Schlüssel, Rohtext oder frei wählbare Domain.
Aktueller nativer Signaturverlust oder abgebrochener Dialog ist kein
Erfolg. Der bestehende reale 401-/Logout-Pfad sperrt den aktuellen
Eigentümer; ein spezifisches 403/404 für eine historische Erfassung
ist allein kein Beweis eines aktuellen Geräte-Grant-Widerrufs. Bei
weiterhin exakt aktuellem Eigentümer erfolgt genau eine frische
authentifizierte Directory-Beobachtung desselben Geräts. Nur ein
autoritativ festgestellter aktueller Verlust sperrt die noch exakt
installierte Bindung; unbestimmter Transportfehler oder bestätigter
aktueller Grant belassen die Operation pending. Kein Zustell-Retry.
409, unpassende Quittung, Antwortverlust, Abbruch, abgelaufene oder
ersetzte Authority behalten die unveränderte Operation pending.
Kein automatischer manueller Konfliktentscheid.

## Atomarer lokaler Terminalbeleg

Nur der tatsächliche feste 200/201-Beleg der konkreten persönlichen
HTTPS-Verbindung darf über den privaten Versuch den exakt noch
ausstehenden lokalen Vorgang schließen. Der bestehende generische
`recordResponse` ist kein typisierter ACK-Pfad. Marker und Original
bleiben unverändert; `status`, `server_version` und der exakte
kanonische `server_payload` werden gemeinsam in derselben kurzen
SQLCipher-Transaktion gesetzt. Die zweite aktuelle native
Clock-/Witness-/Sperrprüfung und eine abschließende synchrone
Abbruch-/Eigentümerprüfung liegen vor dem Commit. Die konkrete
ursprüngliche Auswahlgeneration ist durchgängig festgehalten und ihr
Abbruch bleibt im persönlichen Eigentümer bis zum Ende des lokalen
Commit registriert; auch Rückkehr zur selben Gesellschaft ersetzt
diesen Versuch nicht. Ein Verlust rollt Status und Beleg zusammen zurück. Tatsächlicher Remote-Commit vor
Antwortverlust kann so lokal pending bleiben; nach legitimer
erneuter Autorisierung wird dieselbe ursprüngliche UUID/Digest unter
der aktuellen Session exakt wiederholt. Ein bereits lokal erhaltener
Terminalbeleg wird unter dem geschützten aktuellen Profil strikt aus
dem unveränderten Marker und seiner kanonischen Quittung rekonstruiert,
ohne neuen POST oder Signatur. Generische/legacy Lookalike-Zeilen
werden nicht befördert. Beschädigter Beleg ist kein angezeigter Erfolg.

## Synthetische Prüfungen am konkreten Pfad (noch nicht ausgeführt)

Die bisherigen vier tatsächlichen TLS-Tests mit injiziertem
Signer-/Grant-Callback werden **nicht gestrichen**, sondern durch
den stärkeren konkreten Pfad in `attendance_delivery_attempt_test.dart`
ersetzt; die vorhandenen kanonischen Golden-/UTC-/Receipt-Tests bleiben
unverändert. Zuordnung:

- Früher: erfolgreicher 201/200-Replay, terminaler Konflikt, falscher
  Digest, 409 → jetzt realer TLS-POST mit unabhängig geprüftem
  ephemerem P-256-Testproof und echter SQLCipher-Datei, tatsächlicher
  Remote-Commit vor verlorenem Reply, exakter 200-Replay und lokaler
  idempotenter Terminal-Read ohne Doppel-POST, eigener 201-Applied,
  eigener 201-Terminalkonflikt, 409/falscher Digest unverändert
  pending, beschädigte gespeicherte Quittung nicht angezeigt/replayed.
- Früher: falsche aktuelle Session/Revision/Boot/active vor Signatur,
  tatsächlicher 401, gehaltene abgebrochene HTTPS-Antwort → jetzt
  konkreter falscher Eigentümer, echte aktuelle Directory-Revision/
  Revokation, nativer Boot-Verlust, generisches Lookalike und
  fehlender/malformed/zusätzlicher Signatur-Reply ohne POST; realer
  historischer 403 bei weiterhin belegtem aktuellen Grant separat
  von aktueller Directory-/401-Sperre; gehaltene tatsächliche HTTP403
  mit währenddessen widerrufenem aktuellem Gerät oder verlorenem
  Directory-Reply (je genau ein neuer Directory-Read, kein POST-Retry);
  gehaltene tatsächliche HTTPS-
  Antwort bei Abbruch mit exaktem späteren Retry.
- Früher: gehaltener Signer mit gültig anderem oder abgelaufenem
  aktuellem Grant, kein POST, spätere gültige Wiederholung → jetzt
  gehaltenes synthetisches natives Signaturergebnis bei tatsächlich
  anderer SQLCipher-Grant-Bindung (simulierter separater Prozess-
  Commit über eigene DB-Verbindung), nativer exakter Ablauf,
  gewöhnlicher tatsächlicher persönlicher Wall-/Stopwatch-Ablauf,
  Navigation/Abbruch; kein POST, ursprüngliche Operation/Marker
  bleiben exakt, ausdrücklich frische gültige Erneuerung und
  derselbe Vorgang können danach legitim zugestellt werden.
- Früher: gehaltene echte HTTP-Antwort bei Grant-Wechsel/Expiry,
  keine falsche Quittung, exakter spätere Replay → jetzt tatsächlich
  auf dem Server-Fake empfangener/verarbeiteter POST, ersetzte echte
  lokale Bindung oder nativer Ablauf, zusätzlicher tatsächlicher
  persönlicher Online-Ablauf; Original ganz unverändert pending,
  legitime frische Erneuerung/reale erneute TLS-Zustellung mit
  exaktem 200-Beleg. Zusätzlich gehaltene zweite native Probe des
  **finalen lokalen ACK**: bewusster Logout, reine Cancellation bzw. Kontextwechsel mit erneuter
  Auswahl derselben Gesellschaft rollen Status und Beleg gemeinsam zurück, Sperre nur bei
  tatsächlichem Logout; späterer legitimer Retry bleibt möglich.

Test-Mock ausschließlich über den vorgesehenen nativen MethodChannel,
kein produktiver injizierbarer Signaturweg. Der Test besitzt frischen
flüchtigen P-256-Dateischlüssel und synthetischen nativen Clock/Witness,
prüft tatsächliche DER-Signatur unabhängig mit OpenSSL und verwendet
wirklich verschlüsselte SQLCipher-Datei und echtes lokales HTTPS.
Keine Produktionsdaten, kein tatsächlicher SecureEnclave-/AndroidKeyStore-
Schlüssel, kein physischer 72h-/Process-Reboot-Nachweis. Die bisherigen
optionalen tatsächlichen Kestrel/PostgreSQL-Tests bleiben erhalten.
Diese neuen Tests und die reguläre CI sind nach unabhängiger,
gepaarter nativer Source-Prüfung tatsächlich auszuführen; vor diesem
Lauf wird keine erfolgreiche Ausführung behauptet.
