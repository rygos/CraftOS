# P06-01 · Eigener Offline-Zugang in API v1

[Auftrag #293](https://github.com/rygos/CraftOS/issues/293) · [Anmeldung](ACCESS-V1.md) · [Geräteverlust](../user/OFFLINE-ZUGANG.md) · [Prüfung](../testing/P06-01-OFFLINE-FREIGABE.md)

Die drei Operationen unter `/api/v1/tenants/{tenantId}/identity/companies/{companyId}/offline-access` gelten ausschließlich für eine persönliche Sitzung, über HTTPS oder im lokalen Development-Test. Sie liefern keine übertragbare Anmeldeberechtigung. Sie übertragen keine Aufträge. Eine Freigabe ersetzt weder den aktuellen [Auftragsabruf](MOBILE-AUFTRAEGE-V1.md) noch die fachliche Prüfung einer späteren Änderung.

## Aktuelle Berechtigung

Die Sitzung bestimmt Konto und Mitgliedschaft. Der Host verlangt den aktuellen Zugang zur Gesellschaft, eine eindeutige aktive Person mit gültiger Niederlassung und die sechs mobilen Leserechte `scheduling.personal.read`, `scheduling.mobile.read`, `crm.customers.read`, `crm.properties.read`, `projects.directory.read` und `projects.orders.read`. Auch ein Mandanteneigentümer braucht die eigene aktive Person. Ein serverinterner Prüfwert bindet jede Freigabe an die konkrete Person, Niederlassung und Personalrevision. Eine Änderung verlangt erneut eine persönliche Anmeldung nach der gespeicherten Personalrevision und den Gerätenachweis; ein Rückwechsel reaktiviert keinen alten Stand. Der öffentliche Nachweis und das Geräteprofil ändern sich nicht. Standardrollen bleiben unverändert. Entwicklungsidentitäten und lesende API-Zugänge können keine Geräte autorisieren.

`GET` liefert `scope` mit `tenantId`, `companyId`, `userId`, `membershipId` und `sessionId`, außerdem `hours`, `serverTime`, `devices` und `next`. Pro Seite kommen höchstens 25 eigene Profile, aufsteigend nach Geräte-UUID. Bei `next` die nächste Seite mit `?after={next}` abrufen. Jede Zeile hat `deviceId`, `revision`, `recordedAt`, `expiresAt` und `state`.

| Zustand | Bedeutung |
|---|---|
| `active` | Die serverseitige Frist läuft. Für einen lokalen Zugriff müssen auch Schlüssel, Zeitbasis und lokaler Freigabestand stimmen. |
| `expired` | Ab dem exakten Ablaufzeitpunkt ist eine neue Anmeldung nötig. |
| `reauthorization-required` | Die ursprüngliche Anmeldung wurde widerrufen, der aktuelle Personalbezug oder dessen Revision hat sich geändert oder die gemessene Serverzeit liegt vor der Ausgabe. |
| `revoked` | Dieses Geräteprofil ist stillgelegt. `expiresAt` ist leer. |

## Anmeldung und erneute Freigabe

1. Mit dem bestehenden Anmeldeverfahren eine frische Sitzung aufbauen, den aktuellen Kontext abrufen und das eigene Profil auswählen. Die erste Registrierung verwendet eine eigene zufällige Geräte-UUID und Revision 0. Beim Erneuern müssen Gerätekennung, Schlüssel und bisherige Revision übereinstimmen.
2. Eine neue Anfrage-UUID erzeugen und nach lokaler Bestätigung den folgenden UTF-8-Inhalt mit dem Geräteschlüssel signieren. Die drei Zeilen haben je ein LF als Trennzeichen, kein abschließendes LF. UUIDs sind kleingeschrieben mit Bindestrichen im D-Format. Die Revision ist eine nichtnegative Dezimalzahl ohne führende Nullen.

```text
CraftOS offline v1
{tenantId}/{companyId}/{userId}/{membershipId}/{deviceId}
{sessionId}/{requestId}/{revision}
```

3. `POST /{deviceId}/authorizations` erwartet genau `requestId`, `revision`, `publicKey` und `signature`. Der öffentliche NIST-P-256-Schlüssel im DER-Format SubjectPublicKeyInfo und die ECDSA-Signatur mit SHA-256 im DER-Format werden als Base64 übertragen. Es gibt keine Schlüsselübermittlung für SQLCipher und keinen Nachweis einer Geräteattestierung. Der Host verwendet die Signaturprüfung der .NET-Plattform und speichert nur den Prüfwert des öffentlichen Schlüssels.
4. Die Antwort enthält `scope`, `requestId`, die aktuelle UTC-Zeit `serverTime` und den neuen Stand `grant` im selben Format wie ein Gerät in der Liste. Vor jeder Übernahme alle Bindungen, Revision, aktive Gültigkeit und Zeitkontinuität prüfen. Das Ende gilt exklusiv. Der Client darf Übertragungszeit und Schlafphasen nicht als zusätzliche Nutzungszeit anrechnen.

Die Ausgabe verlangt eine noch gültige Sitzung in deren ersten 30 Minuten. Für den nächsten Stand muss die Anmeldung im betroffenen Kontext neuer sein als die bisherige Ausgabe oder Stilllegung. Die Rotation eines Sitzungsschlüssels ist keine neue Anmeldung. Ein reguläres Ende der kurzen Online-Sitzung verlängert und verkürzt die separat bestätigte Frist nicht.

## Verlust und Wiederholung

`POST /{deviceId}/revocations` erwartet `requestId` und `revision` der eigenen letzten Version. Ein aktuell berechtigter Personalbezug derselben Gesellschaft darf auch eine durch Personaländerung ungültige Freigabe stilllegen. Diese Aktion soll mit regulärer Anmeldung auf einem anderen Gerät möglich bleiben und benötigt daher keine Bestätigung durch das verlorene Gerät. Sie fügt einen abschließenden Stand hinzu. Das ursprüngliche Profil wird weder überschrieben noch unter derselben Kennung neu aktiviert. Für Ersatz sind eine neue Anmeldung, eine andere Geräte-UUID und ein anderer Schlüssel erforderlich.

Bei Antwortverlust dieselbe Anfrage mit derselben Sitzung, Gerätekennung, Ausgangsrevision und demselben Schlüssel wiederholen. Solange sie der letzte Stand ist, der aktuelle Zugriff dies zulässt und der Personalbezug einer Freigabe unverändert ist, wird der ursprüngliche Beleg mit aktueller Serverzeit zurückgegeben. Start, Ende und Revision ändern sich dadurch nicht. Ein alter Beleg darf nach Stilllegung, zwischenzeitlicher Änderung oder lokal festgestellter Sperre kein Profil öffnen.

- `400` bei ungültigem Format, unzulässigen Feldern oder fehlender Revision.
- `401` bei fehlender oder ungültiger Sitzung.
- `403` oder `404` bei fehlendem Zugriff, unpassendem Nachweis oder nicht sichtbarem Kontext.
- `409` bei veraltetem Stand, widersprüchlicher Wiederholung oder erneuter Verwendung einer stillgelegten Identität.

Im Fehlerfall den lokalen Bestand verschlüsselt erhalten. Zugangsentzug und fachliche Konflikte ergeben keine erfolgreiche Synchronisationsquittung.

Die [mobile Anwesenheitszustellung](MOBILE-ATTENDANCE-V1.md) nutzt diese serverseitige Gerätehistorie zusätzlich zu den aktuellen eigenen Zeitrechten. Ein getrennt domänengebundener Zustellnachweis ist erforderlich; die Freigabequittung selbst ist keine übertragbare Schreibberechtigung.
