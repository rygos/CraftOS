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
Produktivserver, keine externe Identitätsanbieter- oder echte
Authenticator-Abnahme. Die Testantworten bilden den HTTP-Vertrag ab.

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
