# P06-17 · Isolierte Android-HTTPS-Kanalprobe (#338)

**Quellvorstufe, noch nicht ausgeführt oder mit dem Launcher verbunden.**
Diese getrennte QA-App ist kein produktiver CraftOS-Client und kein
Anmelde- oder Gerätefreigabenachweis. Der normale Android-/Flutter-Quellbaum
und die bestehenden persönlichen Sitzungstransporte bleiben unverändert.

## Exakter Prüfkanal

Der geprüfte private [TLS-Identitätsbaustein](../operations/MOBILE-LAB-TLS.md)
liefert für einen disponiblen Run den reservierten Host
`craftos-<32 Kleinbuchstaben-Hexzeichen>.test` und die öffentliche PEM-CA
mit **unabhängig** festgehaltenem SHA-256-Pin. Ihr entsprechender privater
Server-Schlüssel bleibt ausschließlich in der Serverumgebung. Die
QA-App erhält weder Server-/CA-Privatschlüssel noch Zugangsdaten.

In `tests/qa/mobile_lab_https/lib` liegt ein eigener, einmalig bedienbarer
QA-Einstieg. Er prüft die exakte Run-ID, den unabhängig vorgegebenen Pin,
kanonisches Base64, eine einzige begrenzte PEM-CA und verwendet nur eine
private `SecurityContext(withTrustedRoots: false)`. Kein globaler
Truststore, kein `HttpOverrides`, keine Zertifikatsausnahme, kein
HTTP-, Redirect- oder Proxy-Fallback. Der normale Dart-TLS-Handshake
prüft die Kette, Hostname und Gültigkeit für den exakten HTTPS-Ursprung.
Die `connectionFactory` akzeptiert ausschließlich die feste URL
`https://craftos-<run>.test:5443/api/v1/system/info`, keinerlei Query,
Fragment, andere Route oder Proxy; sie öffnet nur eine rohe TCP-Verbindung
an `InternetAddress.loopbackIPv4:5443` **im Android-Gast**.
Eine DNS-Abfrage ist dafür nicht nötig. SNI und HTTPS-Host bleiben der
ursprüngliche exakte .test-Name; dies muss die echte Geräteprüfung
nachweisen, nicht nur der Quellenstand.

Vor dem tatsächlichen Verbindungsversuch muss die getrennte Run-Steuerung
die einzige genehmigte, überprüfte ADB-Reverse-Zuordnung für
`tcp:localhost:5443` zum eigenen festen privaten Unix-Socket nachweisen
(kein Wildcard-Listener, keine Ersatzroute; tatsächlicher Gast-Listener
IPv4 127.0.0.1:5443 und Netzwerk-isolierter Gast). Die App spricht nur
diese lokale Brücke an. Sie öffnet beim Start keine Verbindung.
Erst der ausdrückliche Button **Einmal prüfen** darf genau einen
Statusabruf versuchen. Eine feste Frist, begrenzte Antwortgröße,
exakter Status 200, JSON-MIME und exakte bestehende öffentliche
[System-API-Antwort](../api/SYSTEM-V1.md) sind erforderlich.
Nur feste Ergebniskennungen werden gezeigt, nie Antworttexte, Fehler,
Zertifikate oder private Daten. Ausblenden/Schließen versiegelt den
Probezugriff und schließt die Verbindung; keine automatische Wiederholung.
Das ist keine serverseitige Sitzungsrevokation.

## Getrennte App-Bereitstellung

`tests/qa/mobile_lab_https/stage_app.py` ist ein reines stdlib-Stagingwerkzeug
im vorhandenen isolierten SDK-Container, kein Host-Prerequisite.
Der Aufrufer stellt einen neuen absoluten kanonischen privaten leeren
0700-Ordner, einen getrennten privaten CA-Ordner mit festem Run-Unterordner
und eigener regulärer 0600-`ca.pem` sowie den unabhängig erwarteten Pin
bereit. Der zuvor geprüfte vollständige TLS-Zertifikatsaufbau
bleibt Aufgabe von `tls_identity.verify_fixture` im Serverkontext;
das App-Staging liest ausschließlich die public CA-Datei, nicht die
anderen Fixture-Dateien. Die Quelle wird bytegenau über feste Git-Blob-Pins
geprüft, Symlinks und fremde/uneindeutige Layouts werden abgewiesen.
Die Stufe erstellt nur `app/` und `qa-defines.json` im eigenen privaten
Ordner. Keine Engine, SDK-Ausführung, ADB, Listener oder Netzwerkaktion.

Die neue Android-Application-ID (auch Namespace) ist
`de.craftos.mobile_lab_https.r<run>`, sichtbar **CraftOS HTTPS-Testkanal (QA)**.
Ein eigener minimaler MainActivity-/Manifest-/Ressourcensatz mit
`INTERNET` und deaktivierten Backups/Klartext; keine ursprünglichen
produktiven Dart-/Kotlin-Dateien, kein Zugriff auf deren Profile oder
Geräteschlüssel. Die vorhandenen unveränderten gesperrten Projekt- und
SDK-/Gradle-Abhängigkeiten werden wiederverwendet; kein neues SDK auf dem
Host. Die QA-CA-Definitionsdatei enthält allein Run-ID, Base64-Public-CA
und den unabhängig erwarteten Digest. Sie wird nicht in den normalen
Build übernommen und muss mit der QA-App entfernt werden.

Nach unabhängiger Freigabe und erst im eigenen disposiblen SDK-Container,
mit bereits verifizierter gepinnter Flutter-/Android-Toolchain und
passender UID, ist folgende Reihenfolge vorgesehen (Variablen sind die
vom Run-Integrator validierten privaten Werte):

```sh
python3 -B tests/qa/mobile_lab_https/stage_app.py \
  --private-parent "$qa_parent" --ca-parent "$public_ca_parent" \
  --run "$run_id" --expected-ca-pin "$expected_ca_pin"
cd "$qa_parent/app"
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/lab_channel_test.dart
flutter --suppress-analytics build apk --debug --no-pub \
  --dart-define-from-file="$qa_parent/qa-defines.json"
```

Der Integrator muss den gepinnten Gradle-Wrapper wie im regulären
SDK-Bundle prüfen, den tatsächlich gebauten Package-ID/Label-Nachweis
vor Installation durchführen und den normalen Debug-Build getrennt auf
Abwesenheit der QA-Konfiguration bzw. des QA-Einstiegs prüfen.
Die Zertifikate sind kurzlebig; SDK-/Toolchain-Bereitstellung sollte vor
Erzeugung einer frischen Run-TLS-Identität erfolgen. Keine Zeitänderung
oder Gültigkeitsverlängerung zur Erreichung eines positiven Befunds.
Das APK und seine Definitionen bleiben private disponiblen Run-Dateien;
kein Release-/Build-Artefakt-Upload, keine Wiederverwendung oder
persistenter Produktschlüsselzugriff.

## Prüfplan, keine bisherigen Erfolgsaussagen

- `python3 -B tests/qa/mobile_lab_https/test_stage_app.py` auf dem vollständigen
  exakten QA-Quellstand als Nicht-root: exakter Staging-Dateisatz und
  QA-Package-ID, public CA/Pin, keine produktiven Quellmodule, keine globale
  Trust-Änderung, abgewiesene falsche Pins, Links/Dateirechte, Teil-/fremde
  Zustände und Quellabweichungen. Test-PEM in diesen reinen Fixtures ist
  absichtlich keine gültige TLS-Identität.
- Die gezielten Dart-Unit-Tests prüfen ausschließlich Konfiguration und
  URL-/Proxy-Policy (kein anderer Host/Run/Port/Route, kein HTTP/Query/
  Fragment) und Einmaligkeit/Versiegelung auf einem Nicht-Android-Runner.
  Sie öffnen **keinen** Socket. Beide Gruppen wurden für diesen
  Quellstand noch nicht ausgeführt.
- Spätere echte Android/KVM-Tests ausschließlich im freigegebenen
  isolierten Kanal (je Engine und frischem Run): aktuelle synthetische
  .test-CA/SAN/Port erfolgreich; getrennte reale falsche CA, falsches
  SAN bei passender Test-CA und abgelaufenes Leaf bei gültiger Test-CA
  abgewiesen. Negative Zertifikatsvarianten erfordern exakt isolierte
  Test-Serveridentitäten, keine Änderung der Systemuhr oder Truststores.
  Richtiger HTTP-Pfad erst nach erfolgreicher TLS-Verifikation. Keine
  versteckte Fallback-Verbindung.
- Abbruch/Hintergrund, entfernte Reverse-Zuordnung, fremde Run-Zuordnung
  und Testressourcen-Cleanup separat tatsächlich prüfen. Die bestehende
  Host-/Guest-/Viewer-Isolation bleibt verpflichtend; keine Internet-/LAN-
  Verbindungsversuche außerhalb reservierter synthetischer Sinks.
- Die tatsächliche persönliche HTTPS-Anmeldung, aktuelle Auftragsautorität,
  serverseitiger Sitzungsablauf/Widerruf, Cross-Scope-Zugriffsversuche,
  Produkttransport und Wiederanmeldung benötigen spätere genau
  abgegrenzte synthetische End-to-End-Szenarien. Der hier feste Statusabruf
  enthält **keine** Benutzersitzung und keine solche Abnahme. Keine
  echte Geräte-/iOS-/72-Stunden-/Kunden- oder P06-Pilotfreigabe.
