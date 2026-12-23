# P06-03 / P06-05 — typisierte eigene mobile Anwesenheitszustellung

[Issue #359](https://github.com/rygos/CraftOS/issues/359) ·
[Serververtrag #328](../api/MOBILE-ATTENDANCE-V1.md) ·
[Gerätefreigabe #293](../user/OFFLINE-ZUGANG.md) · [Persönliche Online-Sitzung](P06-01-MOBILE-ONLINE-SITZUNG.md)

Technischer Client-Teilnachweis: unveränderlicher typisierter Vorgang,
kanonische Zustelldomäne, persönlich authentifizierter HTTPS-Transport und
exakte terminale Quittungsprüfung. **Keine produktive native
Zustellung, kein fertiger verschlüsselter Capture-/Quittungsadapter,
kein Pflichtabschluss und keine Geräte-/72-Stunden-Abnahme.**
Keine neue Server-API, Rolle, Migration oder Änderungen an bestehenden
Auftrags-, Material-, Korrektur- und Geldpfaden.

## Unveränderlicher Ursprung

`OwnAttendanceOperation` enthält genau einen neuen abgeschlossenen
persönlichen Vorgang (UUID, erwartete Version 0) mit Work/Travel/Break,
höchstens 128 bereits angeordneten, nicht überlappenden halboffenen
Teilintervallen und erlaubten Lücken. Exakter Mandant, Gesellschaft,
Person, Mitgliedschaft, Geräte-ID und ursprüngliche Grant-Revision sind
Teil des SHA-256-Digests gemäß dem Serververtrag. Die Zustellung ändert
weder ursprüngliche UUID noch Zeiten, Grant-Revision oder Digest, auch
nicht bei einer neuen Sitzung. Keine Auftragszeiten oder Umdeutung
vorhandener generischer Zeit-Queue-Einträge.

UTC ist ausdrücklich vorgegeben, keine lokale DST-/Wandzeitinterpretation.
Dart besitzt Mikrosekundenpräzision: Die exakten darstellbaren Werte werden
als BigInt-UTC-Ticks (100 ns, zehn Ticks je Mikrosekunde) kanonisiert.
Eine ausdrücklich siebte Null oder fehlende nachlaufende Nullen werden
verlustfrei normalisiert; eine nichtdarstellbare siebte Dezimalziffer,
ungültige/überlaufende Kalenderdaten oder sonstige nichtkanonische Eingabe
werden abgewiesen, nie stillschweigend gerundet. Keine Behauptung, dass das
native Gerät 100-ns-Erfassungsauflösung besitzt. Ein kanonischer Testvektor
wird mit dem unveränderten Server-Digestvertrag verglichen.

`AttendanceCaptureBinding` beschreibt den exakten ursprünglichen
HTTPS-Ursprung, die tatsächliche damalige Grant-/Request-/Sessionbindung
und den darin liegenden Vorgang. Es ist **typisierte interne Evidenz,
kein tatsächlicher Persistenznachweis oder Berechtigungsobjekt**. Die
zukünftige Captureschicht muss im vorhandenen geschützten ProfileStore-
Gate die aktuelle tatsächliche Freigabe und sichere Gerätezeit erfassen,
Zeitfenster/Boot-/Witness-Kontinuität sicherstellen, die ursprüngliche
Capture-ID und typisierte unveränderliche Bindung **atomar** neben genau
dem passenden verschlüsselten Zeit-Queue-Eintrag festschreiben und alte
beliebige Zeitpayloads ohne diesen separaten Commit-Marker nicht lesen.
Nichtdarstellbare Grant-Zeitwerte dürfen nicht als erfundene Tickwerte
zu einem gültigen Capture werden. Die neue Klasse implementiert weder
Schreiben noch Lesen eines solchen dauerhaften Markers.

## Persönlicher HTTPS-Transport und Quittung

`PersonalOnlineSession.deliverOwnAttendance` verwendet nur den vorhandenen
kurzlebigen, im Speicher gehaltenen persönlichen Zugang und genau den
fixen eigenen Anwesenheits-Endpunkt im ausdrücklich ausgewählten Mandanten
und in der Gesellschaft. Kein generischer POST, keine Bearer-Ausgabe,
kein Redirect oder Entwicklungszugang. Vor dem Signieren, nach dem
Signieren, nach dem HTTP-Abruf und vor Rückgabe der geprüften Quittung
muss die aktuell gelesene sichere Grant-Bindung zur selben Session,
Revision, exakten Capture-Scope und Ablaufzeit passen, ohne Kontextwechsel
oder Cancellation. Die zukünftige Bindung muss vom aktuellen nativen
DeviceQueue-Gate stammen; der lokale Vergleich mit Wandzeit hier
ersetzt keine sichere Uhr-, Offline- oder Boot-Entscheidung.

Nur 200/201 mit exaktem Schema, allen Profil- und Vorgangskennungen,
ursprünglicher Capture-Revision und richtigem großgeschriebenen
SHA-256-Digest ist eine Quittung. `applied` verlangt Version 1 und
Timesheet-ID, `conflict` Version 0 und NULL-ID. Keine generische 409-,
401-/403-/404-, Netzfehler-, ungültige oder verspätete Antwort wird als
terminaler Beleg akzeptiert. 401 entwertet die tatsächliche persönliche
Sitzung und ihre Anfragen; der spätere DeviceQueue-Adapter muss zusätzlich
bekannte Autoritätsverluste über die bestehende sichere Sperre behandeln,
ohne ungesendete Daten zu löschen. Expliziter erneuter Versuch verwendet
unverändert die ursprüngliche Operation; kein stiller Retry.

`AttendanceTerminalPlan` liefert lediglich die geprüfte Quittung und den
exakt passenden ausstehenden ursprünglichen Queue-Eintrag als
**Plan**, kein `recordResponse` und keine Datenbankänderung. Der spätere
Adapter benötigt die echte dauerhaft typisierte Capture-Bindung, erneute
aktuelle Autorisierung und die atomare unveränderliche Speicherung der
exakten Quittungsdaten (auch Timesheet-ID bei Erfolg), zusammen mit
passender Queue-Zustandsänderung. Die alte generische Antwortsemantik
bleibt unverändert. Terminaler Konflikt bleibt zur ausdrücklichen
Bearbeitung erhalten, keine Überschreibung oder Löschung.

## Native Anschlussentscheidung (offen)

Der vorhandene native `OfflineDevice.withKey(challenge)`-Nachweis signiert
**nur** `CraftOS offline v1` für eine Gerätefreigabe mit Session, Request
und erwarteter Revision. Die getrennte Domain der neuen Operation
`CraftOS mobile own-attendance delivery v1` signiert hingegen die aktuelle
Session, aktuelle Revision und den unveränderten Operation-SHA-256.
Der erste Nachweis darf niemals wiederverwendet oder als zweiter
interpretiert werden. Der Kern besitzt keinen produktiven Standard- oder
Ersatzsigner.

Vorgeschlagener eng begrenzter Folgeadapter: eine explizit typisierte
native Methode `signAttendanceDelivery(profile,session,currentRevision,operationDigest)`
mit kanonischer UUID-/Revisions-/Digestvalidierung, fester obiger Domain
(nativ rekonstruieren, keine frei übermittelten zu signierenden Bytes),
vorhandenem profilgebundenem nicht exportierbarem P-256-Key und derselben
legitimen System-Gerätebestätigung/Witness-/Boot-/Zeitgrenze. Kein
Key-Export, keine Neuanlage oder Ersatzsignatur im Fehlerfall. Dieselbe
aktuelle in-memory persönliche #345-Sitzung muss genau die #325-/Server-
Gerätefreigabe besitzen; die bisherigen separaten OfflineLogin- und
PersonalOnlineSession-Pfade dürfen nicht durch Kopieren eines Bearers oder
zweite ungebundene Anmeldung gleichgesetzt werden. Der sichere Adapter
hält aktuelle Scope/Grant-/Capture-/Epoch-Bindung über die tatsächliche
signierte Zustellung und die abschließende persistente Antwortprüfung.
Diese Integration einschließlich nativer Testgeräte und sicherer
Wiederanläufe ist **noch nicht implementiert**.

## Tatsächlich ausgeführte Prüfungen

Lokaler Ausgangspunkt `fe1f6c282c66917001e0f432d91198cee4122879`:
Flutter 3.50.3 / Dart 3.14.3 Analyzer ohne Befund, vier fokussierte
Tests einschließlich tatsächlicher synthetischer Loopback-TLS-Verbindung
mit dem neuen `PersonalOnlineSession`-Pfad, temporärem synthetischen
P-256-Testsigner, exakter 200/201-Quittung, 409-Abweisung, falschem Digest,
verändertem Grant vor Signatur, tatsächlicher 401-Entwertung und
abgebrochener ausstehender Antwort. Die gesamte normale Flutter-Suite
bestand mit 149 Tests, vier Opt-in-Tests nicht aktiviert.

Zusätzlicher **tatsächlicher** Entwickler-QA-Lauf:

```sh
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx --configuration Release --no-restore
(cd apps/mobile && flutter --suppress-analytics pub get --enforce-lockfile)
python3 -B tests/integration/mobile_own_attendance_https_smoke.py \\
  --pg-bin /path/to/postgresql/bin --pg-share /path/to/postgresql/share
```

Optional `--pg-lib` für separat bereitgestellte PostgreSQL-Bibliotheken.
Diese zusätzlichen Werkzeuge betreffen nur diese Entwicklerprüfung, nicht
Marcels Docker-/Podman-Testlabor. Host und Migrator Release wurden lokal
mit gesperrtem Paketstand tatsächlich gebaut (0 Warnungen/0 Fehler).
Frisches isoliertes PostgreSQL 18.7, tatsächlicher vollständiger Bootstrap
und Host-Migrator, Production-mode Kestrel HTTPS ohne Entwicklungszugang
(alter synthetischer Entwicklungswert 401), eigene kurzlebige Test-CA
explizit nur im Test vertraut. Kein System-Truststore oder Produkt-
Zertifikats-Bypass. Nur synthetische persönlich aktivierte Identität.

Der **Test** besitzt für die reale Serverprüfung eine temporär erzeugte
synthetische P-256-Datei und hält seine identische echte persönliche
Sitzung ausschließlich im Speicher. Er gibt mit dem normalen
Grant-Endpunkt die gültige Gerätefreigabe aus und nutzt danach die
**tatsächliche Flutter-Kanonisierung, getrennte Zustellbytes und enge
Quittungsprüfung** gegen den echten Server. Der Test-HTTP-Adapter, nicht
`PersonalOnlineSession`, führt in diesem realen Lauf die Grant- und
Zustellaufrufe aus: die produktive gemeinsame #325/#345-Session- und
native Schlüsselanbindung ist ausdrücklich noch offen. Der tatsächliche
`PersonalOnlineSession`-Sendepfad wurde getrennt durch den oben genannten
lokalen TLS-Fixture geprüft. Keine Testdateischlüssel oder Bearer im
Produkt, keine gespeicherten echten Zugangswerte.

Beobachtet: erste eigene abgeschlossene Aufzeichnung HTTP201, identischer
Retry HTTP200 mit derselben positiven Quittung; gültig neu signierter,
aber geänderter ursprünglicher Vorgang HTTP409 ohne akzeptierten Beleg;
autorisierter tatsächlicher Überlappungskonflikt HTTP201 mit terminaler
Version 0 und erneuter identischer HTTP200-Quittung; fremde Grant-Domain-
Signatur HTTP403; tatsächlicher Gerätewiderruf HTTP403, anschließende
persönliche Abmeldung und HTTP401. Im realen Datenbankstand genau zwei
ursprüngliche Quittungen (eine angewandt, eine terminale Konfliktreservierung)
und genau ein Claim, keine doppelte oder abgelehnte Buchung. Geprüfte
Protokolle ohne bekannte synthetische Passwörter oder Sitzungs-/Erstzugangswerte.
Eigener PostgreSQL-Cluster explizit gestoppt. Keine echte Geräte-/Offline-
Uhrbehauptung, keine produktive SQLCipher-Quittung oder 72h-/Kaltstartabnahme.

Projektbaseline und 168 vollständige Projektprüfungen (Ruby/Psych) lokal
bestanden. Reguläre exakte vier CI-Jobs und unabhängige Integration-Prüfung
bleiben für diesen Teilstand erforderlich.

Ergänzende tatsächliche TLS-Regressionen: Während der getrennte synthetische
P-256-Signer bewusst blockiert ist, werden entweder die reale Ablaufzeit
des unverändert gewählten Grants erreicht oder dessen Revision auf eine
sonst weiterhin gültige neue Revision geändert. Beide Zustellungen werden
vor dem HTTP-POST mit `forbidden` abgewiesen. In zwei weiteren Fällen hat
der echte lokale TLS-Server die POST-Anfrage bereits erhalten, hält die
Antwort aber zurück; tatsächlicher Zeitablauf bzw. neue Grant-Revision vor
der Antwort verhindern die Rückgabe einer Quittung. Die ursprüngliche
Operation und der ausstehende Plan bleiben unverändert, ein ausdrücklich
neuer zulässiger Versuch verwendet dieselbe Originaloperation. Der
synthetische Antwortserver liefert dabei eine Replay-Quittung; die echte
Server-Deduplizierung wurde separat im oben beschriebenen Lauf geprüft.
Alle sechs fokussierten Tests bestanden tatsächlich. Kein Geräte-/native
Signer, keine SQLCipher-Quittung und keine vollständige Offline-Zustellung
werden damit behauptet.

Beim Zusammenführen mit `158ae3a5` scheiterte der erste vollständige
Flutter-Lauf (150 bestanden, vier optionale Tests übersprungen) an der
bereits bestehenden persönlichen Login-Widgetprüfung: nach erneutem
Gesellschaftswechsel fehlte die erwartete leere Auftragsliste nach einer
festen 150-ms-Wartezeit. Die Prüfung wartet jetzt auf den tatsächlich
abgeschlossenen TLS-Response und das unverändert erwartete sichtbare
Ergebnis innerhalb der bereits im Fixture verwendeten Fünf-Sekunden-Grenze;
ein ausdrücklich zurückgehaltener Response darf die leere Ansicht zuvor
nicht anzeigen. Der gezielte Test und anschließend die vollständige Suite
mit 151 bestandenen und vier optional übersprungenen Tests liefen tatsächlich
grün, der Analyzer meldete keine Probleme. Alle 183 Projektprüfungen liefen
im kombinierten Stand erfolgreich. Keine Änderung der Produkt-Loginseite
oder des bestehenden Auftragsabrufs für diese Testkorrektur.
