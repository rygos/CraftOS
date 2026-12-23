# Persönliche mobile Online-Sitzung und Auftragsauswahl

[Issue #335](https://github.com/rygos/CraftOS/issues/335) ·
[Anmeldevertrag](../api/ACCESS-V1.md) · [Mandantenauswahl](../api/DASHBOARD-V1.md) ·
[Auftragsvertrag](../api/MOBILE-AUFTRAEGE-V1.md)

Dieser technische Clientpfad verbindet Startbildschirm, persönliche
HTTPS-Anmeldung (Benutzername, Passwort, optional sechsstelliger
Authenticator-Code), die vom Server gelieferten Mandanten und
Gesellschaften und die vorhandene Online-Ansicht eigener Aufträge.
Keine automatische Mandanten-/Gesellschaftsauswahl, kein abgeleitetes
Niederlassungs- oder Rollenrecht, kein API-Zugang oder lokaler
Entwicklungszugang und keine Klartext-Anmeldung. Die öffentliche
Systemstatus-Verbindung darf im bestehenden Entwicklungsprofil weiterhin
HTTP verwenden; persönliche Anmeldung verlangt ausdrücklich eine
konfigurierte HTTPS-Serveradresse. Kein zusätzlicher Host-Bestandteil.

Die Sitzung existiert ausschließlich im Arbeitsspeicher. Höchstens
30 Minuten, begrenzt durch serverseitiges Ablaufdatum und monotone
lokale Zeit; keine automatische Rotation, kein langfristiger oder
persistierter Zugangswert, kein Passwort-/TOTP-Speicher. Verlassen der
Ansicht, ausdrückliche Abmeldung, 401 und Ablauf verwerfen die lokale
Sitzung und laufende Anfragen. Ein 401 betrifft die tatsächlich
erfasste persönliche Sitzung. Der lokale Logout ist auch bei
verlorener Verbindung sofort wirksam; der reguläre serverseitige
Widerruf wird versucht und bei nicht bestätigtem Ergebnis neutral
gemeldet. Kein stiller Retry. Ein Kontextwechsel entwertet die alte
Auftragsauswahl und unterbricht deren Request; das Backend prüft
weiterhin die aktuelle Gesellschaft, Person und Niederlassung.
Im Hintergrund werden Auswahl und Auftragssicht verworfen; bei
Rückkehr muss der bestehende kurze Zugang noch gültig sein.
Begrenzte HTTPS-Antworten, strikte JSON-Objektnamen, kanonische IDs,
keine Redirects. Der Client prüft den vom Standard-HTTPS-Stack
bereitgestellten Content-Type vor dem Lesen des Bodys, einschließlich
mehrfacher/mehrdeutiger Parameter und nicht-JSON-Typen. Die Dart-HTTP-
Headerimplementierung normalisiert mehrfach übertragene Content-Type-
Felder bereits beim Einlesen (letzter Wert); der Client kann diese
ursprünglichen Feldgrenzen daher nicht eigenständig nachweisen. Der
exakte TLS-Ursprung, die normale Zertifikatsprüfung und das strikte,
größenbegrenzte JSON-Schema bleiben verbindlich.

Die native Offlinefreigabe (#293/#325), Server-Synchronisierung,
Drei-Tage-Abnahme, Passkeys, externe Identitätsanbieter und reale
physische Geräte-/Produktabnahme sind **nicht** durch diese mobile
Online-Anmeldung erledigt.

## Regression
```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/personal_session_test.dart
flutter --suppress-analytics test --no-pub
```

Die Tests erzeugen eigene flüchtige TLS-Zertifikate und synthetische
Sitzungswerte und verbinden ausschließlich einen lokalen HTTPS-Testserver.
Keine realen Konten oder Betriebsdaten; kein positiver Nachweis gegen
Produktivserver, keine externe Identitätsanbieter-Abnahme. Die
Testantworten bilden den HTTP-Vertrag ab; die zusätzliche reale lokale
Integration steht im nächsten Abschnitt.

Lokale Entwicklungsprüfung (Flutter 3.50.3 / Dart 3.14.3): Analyzer
ohne Befund, zwölf gezielte Tests sowie der vollständige Flutter-
Testlauf mit 100 bestandenen Tests und einem nicht aktivierten
Live-Server-Test. Der TLS-Testserver hat tatsächliche doppelte
Content-Type-Parameter, einen doppelt übertragenen Header mit
abschließendem Nicht-JSON-Typ und Nicht-JSON-Auftragsantworten geprüft.
Ein nicht vertrauenswürdiges selbstsigniertes Zertifikat wurde vor
dem HTTP-Login abgewiesen. Der Widget-Test trennt eine ausstehende
Auftragsantwort beim Hintergrundwechsel, verwirft die Anzeige und
beobachtet eine erneute serverseitige Mandantenauswahl nach Rückkehr.

## Reale lokale HTTPS-Integration (Entwicklungs-QA)

Der optionale Integrationslauf `tests/integration/mobile_personal_https_smoke.py`
verwendet einen eigenen flüchtigen PostgreSQL-Cluster auf Loopback mit
Original-Rollen-Bootstrap und vollständiger Host-Migration. Zwei eigene
Auftragszuordnungen werden anhand der bestehenden öffentlichen APIs für
verschiedene synthetische Personen derselben Gesellschaft und Niederlassung
angelegt. Der ausschließlich für die Ersteinrichtung verwendete bestehende
Entwicklungszugang wird im anschließenden neu gestarteten Kestrel-Host im
Produktionsmodus ausdrücklich nicht konfiguriert; sein alter Wert erhält 401.
Der Flutter-Client nutzt nur das reguläre persönliche Login. Ein privat
und lokal erzeugtes Test-CA-Zertifikat wird vom **Test**, nicht vom Produkt,
explizit vertraut; die normale System-Zertifikatsprüfung verweigert diese
Test-CA ohne diese Test-Konfiguration. Keine Änderung des Host-Truststores,
keine echten Zugänge oder Daten, keine Zertifikatsprüfung im Produkt deaktiviert.

Der Lauf prüft tatsächliche HTTPS-Anfragen gegen Kestrel: falsches Passwort,
eigenen Auftragsindex sowie eigene Details, fremde tatsächliche Zuordnung 404,
serverseitige Rücknahme einer eigenen Zuordnung (danach leere Liste und 404),
sitzungsbezogene Abmeldung und deren Widerruf in PostgreSQL, sowie einen 401
nach **simulierter** serverseitiger Ablaufzeit genau einer flüchtigen Sitzung.
Eine zweite synthetische Person hat einen regulär am Server eingerichteten
TOTP-Faktor: Anmeldung ohne Code ist verweigert, ein frischer gültiger Code
ermöglicht die persönliche Auftragsansicht, wiederholte Verwendung wird
verweigert. Kein positiver Nachweis eines physischen Authenticator-Geräts,
einer echten halbstündigen Laufzeit, eines Passkeys, einer externen Anmeldung
oder einer nativen App-/Geräteabnahme. Bekannte temporäre Zugangswerte und
Server-/Flutter-Protokolle wurden auf deren Nichtveröffentlichung geprüft.

Ausführung in einer geeigneten Entwickler-/QA-Umgebung, **nicht** als
zusätzliche Anforderung an den Testlabor-Host (Docker oder Podman reichen dort):

```sh
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx --configuration Release --no-restore
(cd apps/mobile && flutter --suppress-analytics pub get --enforce-lockfile)
python3 -B tests/integration/mobile_personal_https_smoke.py \
  --pg-bin /path/to/postgresql/bin --pg-share /path/to/postgresql/share
```

Für ein separat bereitgestelltes PostgreSQL ist bei Bedarf `--pg-lib` optional.
Die Vorbedingungen sind .NET, Flutter, OpenSSL, Python und lokale PostgreSQL-
Werkzeuge für diese **Entwicklerprüfung**. Der Test läuft ausschließlich gegen
seinen eigenen temporären Cluster; `CRAFTOS_LIVE_MOBILE_FILE` wird nur vom
Testtreiber auf seine private synthetische Eingabedatei gesetzt. Das opt-in
Flutter-Testfile bleibt in der normalen Suite deaktiviert.

Konkreter lokaler Prüflauf: Release-Builds von Host und Migrator jeweils
ohne Warnungen und Fehler; PostgreSQL 18.7, tatsächlicher HTTPS-/TOTP-
Integrationslauf erfolgreich, einschließlich anschließendem explizitem
`pg_ctl stop`/Status „nicht laufend“. Der abschließende Flutter-Analyzer
war ohne Befund; die normale vollständige Flutter-Suite bestand mit
100 Tests, zwei Opt-in-Live-Tests nicht aktiviert (die neue reale
HTTPS-Prüfung wurde separat erfolgreich aktiviert).

Separater Start-/Cleanup-Regressionstest: `--cleanup-only` verwendet
allein PostgreSQL-Werkzeuge und prüft normale authentifizierte Bereitschaft
sowie eine erzwungene Startfrist von null Sekunden. Der Testtreiber besitzt
den Vordergrund-Postmaster bereits ab Prozessstart, beendet ausschließlich
diesen eigenen Prozess und bestätigt in beiden Fällen den nicht laufenden
Cluster. Diese eng begrenzte Prüfung war nach der Bereinigung erfolgreich;
die zuvor erfolgreich geprüfte HTTPS-/TOTP-Fachlogik blieb unverändert.
