# P06-03 · Einmalige Erstregistrierung im isolierten Labor (#359)

**Die App bietet weiterhin ausschließlich das persönliche Leseverzeichnis.**
Es gibt keine Schaltfläche zur Registrierung. Android und iOS unterstützen
die neue Operation nicht. Ohne positiven anonymen Protokolltest endet der
Ablauf vor Übergabe der Identität, Uhrabfrage, Reservierung, Schlüsselzugriff
und HTTP-Ausstellung. Die CLI verweigert ihn ebenfalls. Nur der synthetische
Testkanal führt die folgenden Schritte aus. Jeder Beleg bleibt gesperrt.

## Einstieg und Grenzen

[OwnDeviceEnrollmentIntent.confirmFirstRegistration](../../apps/mobile/lib/auth/personal_session.dart)
verbraucht den bewusst vorbereiteten Antrag einmal. Das Auswählen einer
Gerätezeile ruft weder Vorbereitung noch Bestätigung auf. Voraussetzung
ist die zuletzt gelesene **leere erste Seite ohne Folgecursor** derselben
persönlichen Anmeldung. Auch ein fehlgeschlagener neuer Abruf verdrängt
den alten Stand. Weder eine fehlende Verzeichnisantwort noch das Fehlen
einer Datei beweist lokal ein unbenutztes Profil.

[Der Ablauf](../../apps/mobile/lib/auth/first_registration.dart) bleibt an
HTTPS-Ursprung, persönliche Anmeldung, Auswahlgeneration und Abbruch des
ursprünglichen Antrags gebunden. Er verwendet nur den bestehenden Pfad
`POST /api/v1/tenants/{tenant}/identity/companies/{company}/offline-access/{device}/authorizations`.
Der Body enthält genau `requestId`, `revision: 0`, `publicKey` und `signature`.
[Der unveränderte Server](../../src/Modules/Identity/Infrastructure/OfflineAccess.cs)
prüft unter anderem Arbeitsplatz, frische persönliche Anmeldung,
Vorgänger, Anfrage und den typisierten P-256-Nachweis. Es gibt keine neue
Berechtigung und keine freie Signierfunktion.

## Transaktion

1. Die Vorbereitung erzeugt zwei unveränderliche UUIDv4 für Gerät und
   Anfrage. Die Bestätigung verlangt vor jeder möglichen Schlüsselwirkung
   eine positive lokale Unbenutztheitsprüfung und eine exklusive
   verschlüsselte Reservierung. Je Ursprung, Mandant, Gesellschaft,
   Benutzer und Mitgliedschaft existiert höchstens ein Platz im Testjournal.
   Die ursprüngliche Sitzungs-ID, Kandidat und Anfrage liegen im geschützten
   Datensatz. Eine neue Anmeldung erhält keinen zweiten Platz.
2. Erst danach folgen lokale Anwesenheit und der einmalige typisierte
   Nachweis. Der Testkanal prüft Vordergrund und Abbruch unmittelbar vor
   dem Effekt. Gleichzeitige Bindung einer Warteschlange desselben Bereichs
   und Erstantrag schließen sich in beiden Startreihenfolgen aus. Die
   Kandidaten-ID bleibt in dieser Anmeldung für normale Bindungen gesperrt.
3. Vor dem Versand steht die dauerhafte Phase `dispatched` mit Schlüssel-
   und Kontinuitätsdigest. Der Client prüft die ursprüngliche Auswahl
   nochmals nach dem Verbindungsaufbau und vor dem Schreiben. Keine
   Weiterleitung und kein erneuter Versand. Ein beobachtetes 401 betrifft
   die ursprünglich erfasste persönliche Sitzung.
4. Der Beleg muss Mandant, Gesellschaft, Benutzer, Mitgliedschaft, Sitzung,
   Gerät, Anfrage, Revision 1, `active` sowie den Ausstellungszeitpunkt,
   die Serverzeit und die exakt beobachtete Laufzeit bestätigen. Die
   Serverantwort enthält keinen Schlüsseldigest. Der lokale Beleg bleibt
   an die vor Versand fixierten Digests gebunden. Der PostgreSQL-Test
   überprüft die Verbindung mit dem gespeicherten Digest separat.
5. Der Testkanal versiegelt die minimalen Bindungs- und Zeitnachweise,
   schließt SQLCipher und öffnet die Datenbank erneut. Beim unabhängigen
   Rücklesen erhält er nur die Identität. Die erwarteten Werte bleiben
   beim Client. Das gespeicherte Restbudget bleibt **null**.

Die erste Zeitmessung liegt vor der Reservierung. Für jedes Intervall
zählt der größere Fortschritt von UTC und monotoner Uhr einschließlich
Schlafzeit. Rückläufe und Startwechsel sperren. Sowohl die verbleibende
persönliche Anmeldezeit als auch die beobachtete Richtlinie begrenzen
den Versuch. Nach dem Empfang gilt zusätzlich die vom Server tatsächlich
verbleibende Zeit. Auch nach Versiegelung und Rücklesen wird erneut
gemessen. Eine künftige Freigabe müsste die ursprüngliche Messkette bis
zur Veröffentlichung und bei jedem weiteren Zugriff fortführen.

| Ergebnis | Folge |
| --- | --- |
| `unavailable` | Vor möglichen Wirkungen abgelehnt. Der Versuch bleibt beendet. |
| `unresolved` | Ein früherer Versuch ist gesperrt oder eine Wirkung ist möglich. Keine automatische Wiederholung, Freigabe oder Löschung. |
| `verifiedButLocked` | Exakter Beleg verschlüsselt zurückgelesen. Keine nutzbare Warteschlange. |

Bei unklarem Reservierungsausgang setzt die Unterbrechung im Labor eine
Sperre mit derselben Identität, falls noch kein Eintrag existiert. Sie
überschreibt nie den Gewinner eines Rennens. Auch nach verlorener Antwort,
Timeout, Abbruch oder unklarem Commit gibt es kein automatisches Zurücksetzen.
Ein Verzeichnisabruf kann keine exakte Anfragen- und Schlüsselbindung beweisen.
Bei verlorener ursprünglicher Sitzung ist eine bewusste Klärung über
Support oder berechtigten Widerruf erforderlich. Das Protokoll aktiviert
keinen erneuten POST zum Abgleich, keine automatische Erneuerung, keine
Wiederherstellung eines Schlüssels und keine Ersetzung vorhandener Daten.

## Reproduzierbare synthetische Prüfung

Benötigt werden die im Repository festgelegten Versionen von .NET und
Flutter, die gesperrten Abhängigkeiten einschließlich SQLCipher, OpenSSL
und lokal entpacktes PostgreSQL 18. Für den einmaligen Testnachweis muss
Python 3 das Modul `cryptography` im isolierten Modus laden können. Im
privaten Labor wurden Flutter 3.50.3, Dart 3.14.3, .NET SDK 10.0.405,
PostgreSQL 18.7 und `cryptography` 50.0.0 verwendet. Die Host- und
Migratorprogramme müssen aus dem zu prüfenden Serverstand in Release
gebaut sein. `PG_ROOT` zeigt auf den privaten entpackten Paketbaum.

```bash
set -euo pipefail
umask 077
unset CRAFTOS_LIVE_MOBILE_FILE CRAFTOS_LIVE_FIRST_USE CRAFTOS_LIVE_VISITS
unset CRAFTOS_LIVE_ATTENDANCE_FILE CRAFTOS_LIVE_API CRAFTOS_LIVE_API_PORT
unset CRAFTOS_CONTINUITY_DIRECTORY CRAFTOS_CONTINUITY_PHASE
python3 -I -B -c 'import cryptography'
(
  cd apps/mobile
  flutter --suppress-analytics pub get --offline --enforce-lockfile
  flutter --suppress-analytics analyze --no-pub
  flutter --suppress-analytics test --no-pub --concurrency 1 \
    --reporter expanded test/first_registration_test.dart
)
python3 -B tests/integration/mobile_personal_https_smoke.py \
  --pg-bin "$PG_ROOT/usr/lib/postgresql/18/bin" \
  --pg-share "$PG_ROOT/usr/share/postgresql/18" \
  --pg-lib "$PG_ROOT/usr/lib/x86_64-linux-gnu" --first-use
```

- Die [gezielten Tests](../../apps/mobile/test/first_registration_test.dart)
  prüfen unter anderem fehlenden Gerätekanal, widersprüchliche Belege,
  Auswahlwechsel, konkurrierende Anmeldungen, Abbruch vor und nach
  Wirkungen, verbrauchte Zeit, echten HTTPS-Timeout und verlorene Antwort.
  Bei einer vorab vorhandenen oder während der Reservierung auftauchenden
  SQLCipher-Datei müssen Dateiinhalt und offener Zeitbucheintrag erhalten
  bleiben. Die normale Fixture simuliert Signatur- und Schlüsselform.
- `--first-use` nutzt einen frischen Loopback-Cluster mit echten Migrationen.
  Nach der getrennten synthetischen Einrichtung prüft ein Kestrel-Host im
  Produktionsmodus den [einmaligen Testnachweis](../../apps/mobile/test/fixtures/first_use_proof.py).
  Ein eigener Python-Prozess signiert nur die feste Domäne der persönlichen
  Revision 0 mit einem flüchtigen P-256-Softwareschlüssel. Über die Antwort-Pipe kommen nur öffentlicher
  Schlüssel und Nachweis zurück. Es gibt keine Datei
  mit dem privaten Signaturschlüssel. Die Test-CA gilt nur für diesen Lauf.
- Der Test zählt genau einen passenden `openUrl`-Aufruf im echten Flutter-
  Transport. Separat vergleicht er Sitzung, Gerät, Anfrage, Schlüsseldigest
  und Zeitgrenzen mit genau einer PostgreSQL-Revision 1. Nach dem Logout
  müssen die Anmeldung beendet und die Tabellen für Anwesenheitsbelege und
  Konfliktansprüche leer sein. Eine einzelne Datenbankzeile allein könnte
  einen identischen Wiederholungsaufruf nicht ausschließen.
- `--walkthrough` ist ein separater Durchlauf über `MainApp` bei 390 Pixeln.
  Er belegt, dass die sichtbare Geräteauswahl weiterhin ausschließlich das
  Verzeichnis liest. Der Erstregistrierungstest beginnt an der expliziten
  Session-Methode. Die beiden Modi lassen sich nicht kombinieren.

## Noch ausstehende Gerätenachweise

Das [Testjournal](../../apps/mobile/test/fixtures/first_registration_lab.dart)
nutzt echtes SQLCipher und ein unabhängiges, ausschließlich im Testprozess
gehaltenes Geheimnis. Es speichert keine Anmeldedaten, privaten Schlüssel,
Signaturen oder Klartextliste. Wiederöffnen erfolgt im selben Prozess.
Vordergrund, Herkunft, Anwesenheit, Kontinuität und Gerätezeit sind simuliert.

Vor Aktivierung müssen beide Plattformen den Schutz der Reservierung
**vor** dem ersten Profileffekt mit einem bereits unabhängigen Geräteanker
belegen. Dazu gehören sicherer Ausschluss von Backup und Synchronisierung,
ein nicht exportierbarer P-256-Schlüssel, atomare Exklusivität auch bei
Prozessabbruch, Unterbrechung vor nativen Effekten und eine weiter gesperrte
Wiederaufnahme bei unbekanntem Ausgang. Ein erst anzulegender Profilschlüssel
kann die vorangehende Reservierung nicht schützen. Der bestehende
`authorize(create: true)`-Weg veröffentlicht zu früh und wird hier nicht
aufgerufen. Echte Geräte, vollständiger Prozessneustart, 72-Stunden-Lauf,
Synchronisierung, das SDK-Gate #338 und die Integrationssperre #420 bleiben
offen.
