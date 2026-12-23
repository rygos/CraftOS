# Eigene mobile Anwesenheitszeit · API v1

[Auftrag #328](https://github.com/rygos/CraftOS/issues/328) · [Gerätefreigabe](OFFLINE-ACCESS-V1.md) · [Technische Prüfung und kanonische Bytes](../testing/P06-05-MOBILE-ABGLEICH-KERN.md)

Dieser eng begrenzte Serverpfad empfängt eine **neue abgeschlossene eigene Anwesenheitsaufzeichnung** mit Arbeit, Fahrt und Pause. Er ist keine allgemeine Offline-Befehls-API und nimmt keine Auftragszuordnung, Zeitkorrektur, Projekt-Ist-Werte, Lohnabrechnung, Material- oder Geldbuchung an. Native Queue-Zustellung, Bedienoberfläche und reale Geräteabnahme bleiben eigene P06-Arbeiten.

## Berechtigung und unveränderlicher Erfassungsursprung

`POST /api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}/me/mobile-attendance`

- Persönliche aktuelle Anmeldung; produktiv HTTPS. Kein API-Token und kein lokaler Entwicklungszugang.
- Bestehende Geräte-/Auftragsleserechte für die Offline-Freigabe **und** `timetracking.self.read` sowie `timetracking.self.write`. Keine neue Rolle und kein allgemeiner Schreibzugriff.
- Eindeutig aktuelle aktive eigene Person, Mitgliedschaft, Gesellschaft und gültige Niederlassung müssen mit dem gespeicherten Gerätegrant übereinstimmen. Personen-/Niederlassungsrevisionen entziehen dem früheren Bezug auch nach Rückwechsel die Gültigkeit.
- `captureRevision` bezeichnet die ursprüngliche Gerätefreigabe beim Erfassen. Die behauptete Schicht und Erfassungszeit liegen darin vollständig; Erfassung vor exklusivem Ablauf und vor einer früheren Folgerevision. Eine Signatur beweist keine tatsächliche Arbeitsleistung oder physische Erfassungszeit.
- `currentRevision` ist der aktuellste aktive Stand desselben Geräts und Schlüssels, gebunden an die aktuelle Sitzung. Nach gewöhnlichem Ablauf der früheren Sitzung kann ein neu autorisierter gleicher Schlüssel einen weiterhin zulässigen ursprünglichen Vorgang zustellen. Ein ausdrücklicher Widerruf der ursprünglichen Erfassungssitzung, verlorener Schlüssel oder Geräte-/Personalentzug darf nicht über eine neue Freigabe umgangen werden; verschlüsselte ungesendete Daten bleiben zur Klärung geschützt.

## Anfrage und Nachweis

Genau ein `Content-Type: application/json` (optional genau ein `charset=UTF-8`, auch in Anführungszeichen), keine `+json`-Aliase, weiteren oder doppelten Parameter oder mehrdeutigen Headerwerte. Maximal 65536 Bytes, höchstens 128 Teilintervalle. Alle Felder sind erforderlich. Unbekannte oder doppelte JSON-Felder, abweichende Groß-/Kleinschreibung von Feldnamen, uneindeutige Zahlen/Zeitdarstellungen und andere Aktionsarten werden abgelehnt. Exakte Zeiten immer mit Offset oder `Z`, höchstens sieben Nachkommastellen; der Server normalisiert auf UTC-Ticks. IDs sind UUIDs. Erlaubte `kind`: `Work`, `Travel`, `Break`. Die Liste muss bereits kanonisch zeitlich geordnet und überschneidungsfrei sein.

```json
{
  "userId": "00000000-0000-0000-0000-000000000101",
  "membershipId": "00000000-0000-0000-0000-000000000102",
  "deviceId": "00000000-0000-0000-0000-000000000103",
  "captureRevision": 1,
  "currentRevision": 2,
  "expectedVersion": 0,
  "capturedAt": "2026-12-01T10:51:00Z",
  "time": {
    "requestId": "00000000-0000-0000-0000-000000000104",
    "start": "2026-12-01T10:00:00Z",
    "end": "2026-12-01T10:50:00Z",
    "intervals": [
      {"kind": "Work", "start": "2026-12-01T10:00:00Z", "end": "2026-12-01T10:45:00Z"},
      {"kind": "Break", "start": "2026-12-01T10:45:00Z", "end": "2026-12-01T10:50:00Z"}
    ]
  },
  "publicKey": "<base64 des kanonischen 91-Byte-DER-P256-SPKI>",
  "signature": "<base64 der ECDSA-SHA256-DER-Signatur>"
}
```

Beispiel-UUIDs und Platzhalter sind keine verwendbaren Freigaben. Der Signaturinhalt ist von der Geräteautorisierung getrennt. Der [Kanonisierungsvertrag](../testing/P06-05-MOBILE-ABGLEICH-KERN.md#kanonische-operation-und-zustellnachweis) bindet ursprünglichen Vorgang, Profil, Erfassungsrevision und die exakten Zeiten an einen stabilen SHA-256-Digest. Der aktuelle Online-Zustellnachweis signiert zusätzlich aktuelle Sitzungs-ID und aktuelle Geräterevision. Der Server vergleicht den Geräteschlüssel ausschließlich gegen sein eigenes gesperrtes Journal. Es gibt keinen übertragbaren Offline-Bearer oder eine automatische Reaktivierung.

## Quittung und Konflikte

Erster terminaler Beleg: HTTP `201`; identischer Wiederholungsversuch bei weiterhin gültiger Autorisierung: HTTP `200` mit derselben Quittung. Beide enthalten `tenantId`, `companyId`, `userId`, `membershipId`, `deviceId`, `operationId`, `captureRevision`, `digest` (großgeschriebener SHA-256-Hexwert), `state`, `version`, `timesheetId`.

| Status des Belegs | Version | `timesheetId` | Wirkung |
| --- | --- | --- | --- |
| `applied` | 1 | Ursprüngliche UUID | Genau eine neue Zeitaufzeichnung mit derselben Vorgangs-ID. |
| `conflict` | 0 | `null` | Autorisierter fachlicher Überlappungskonflikt; keine Zeitbuchung. Die Vorgangs-ID bleibt terminal reserviert. |

Die Quittung ist unveränderlich und bestätigt ausschließlich den Originalvorgang, nicht spätere genehmigte Zeitkorrekturen. Ein terminales X kann nach Beseitigung der Kollision weder per Web noch mobil in eine neue Buchung umgewandelt werden. Ein ausdrücklich neuer Vorgang Y ist möglich. Der bisherige Webpfad darf einen identischen eigenen bereits positiv angewandten Beleg weiterhin bestätigen, aber zeigt keine Gerätequittung und bucht nichts doppelt.

`400` ungültiger Inhalt, `401` keine gültige Sitzung, `403` fehlende aktuelle Rechte/Geräte-/Personenbindung, `404` nicht zugänglicher Scope, `409` abweichende oder bereits anderweitig belegte Vorgangs-ID ohne mobile Quittung, `413` Körper zu groß, `415` ungeeigneter Medientyp. Solche Ablehnungen sind **kein** Zustellbeleg. Keine Klassifizierung als synchronisiert, keine Löschung oder automatische Umdeutung des lokalen Originals. Der Client muss die Quittung gegen sein unveränderliches Profil, ID, Digest und Version prüfen und den terminalen Konflikt zur manuellen Bearbeitung erhalten. Bei Antwortverlust erst identischen Vorgang mit aktuellem gültigem Nachweis wiederholen; bei späterem Entzug bleibt ein früher serverseitig angewandter Beleg erhalten, darf aber nicht unzulässig offengelegt werden.
