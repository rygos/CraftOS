# P05-11 · Entwurf einer additiven regionalen Routing-Schnittstelle

[Issue #320](https://github.com/rygos/CraftOS/issues/320) · [privater Aktivierungsbaustein](../testing/P05-11-REGION-AKTIVIERUNG.md) · [Bremen-Referenzprobe](../testing/P05-11-BREMEN-PUBLIC.md)

**Entwurf, nicht implementiert, kein neuer öffentlicher Endpunkt oder neue
Berechtigung.** Der vorhandene kleine Monaco-V1-Vertrag `LocalAddress`
(PLZ, Straße, Hausnummer) und `RouteProfile` (kleine Auswahlliste) bleiben
unverändert. Größere Regionen dürfen nicht durch heimliche Änderung dieser
Verträge, ungebundene freie URLs oder Auflisten des regionalen Indexes
verfügbar gemacht werden.

## Vorgeschlagene additive V1-Unterressource

Innerhalb des bestehenden Mandant-/Gesellschaft-/Scheduling-Routing-Pfades:

- `GET .../routes/region`: ausschließlich aktuelles aktives Profil,
  vollständiger Manifest-Digest, opaker flüchtiger Instanzbezug und
  Attribution. Keine Adresse, Liste, Koordinate oder Dateipfade. Ausfall
  bzw. deaktivierte Region liefert neutral `unavailable`, kein Monaco-Fallback.
- `POST .../routes/region/lookup`: exakt ein ausdrücklich gewählter
  `generation`-Bezug und ein exakter `address`-Schlüssel. Antwort nur
  `complete`, `missing`, `ambiguous`, `invalid`, `unavailable` bzw. ein
  explizit als veraltet klassifizierter Bezug. Keine Koordinaten, Trefferliste,
  ähnliche Adressen, generische Suche oder Übertragung an einen Provider.
- `POST .../routes/region/preview`: ausschließlich derselbe aktuelle
  `generation`-Bezug, ein lokaler Kalendertag und 2–6 Stopps mit den bereits
  bestehenden strikten Zeitfenstern und je einem vollständigen Adressschlüssel.
  Ergebnis ist eine nicht buchende gerichtete Fahrzeit-/Wartezeitvorschau
  analog zum vorhandenen Monaco-Pfad, mit dem exakten Generationbezug und
  Attribution. Fehlende/mehrdeutige/nicht erreichbare Stops ergeben keine
  scheinbar vollständige Route. Keine automatischen Ersatzkoordinaten.

Beispiel mit **synthetischen** Daten, nicht als echter Zugriffsnachweis:

```json
{
  "generation": {
    "profile": "region-test",
    "manifestSha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    "instance": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
  },
  "address": {
    "postcode": "00000",
    "city": "Testort",
    "street": "Testweg",
    "houseNumber": "1"
  }
}
```

Der Generationsbezug ist ein **Versionsvergleich, kein Berechtigungsnachweis**.
Profilkennung und Digest entsprechen dem bestehenden Regionspaketvertrag;
`instance` ist der flüchtige opake Bezug der tatsächlichen privaten
Aktivierung, nicht durch Benutzer auswählbar oder aus einer Route ableitbar.
Bei Deaktivierung, Wechsel oder Neustart sind alte Bezüge ungültig, auch
nach Wechsel zurück auf denselben Manifest-Digest. Der aktuelle Wert darf
nur nach erfolgreicher Autorisierung ausgeliefert werden. Der Server
akzeptiert ausschließlich den gerade aktiven exakt gleichen Bezug; kein
vom Anfragenden gewähltes Paket oder Dateisystem-/Graph-/URL-Pfad.
Alle vier Adressfelder sind erforderlich und unverändert exakt (Unicode NFC,
kein Rand-Leerraum/Steuerzeichen, dieselben Feldgrenzen wie der
[Regionsvalidator](../testing/P05-11-REGION-PAKET.md)).

## Rechte und Integrationsgrenzen

1. Vor dem Lesen von Profil, Adressindex oder Routerstatus dieselbe bestehende
   Mandanten-/Gesellschaftsautorisierung wie bei der öffentlichen
   `RoutePreview` mit `scheduling.dispatch.read` durchführen. Kein neuer
   Standardrollenzugriff, kein anonymer, kein Geräte- oder API-Token-Bypass.
   Welche vorhandenen zulässigen Actor-Arten exakt genutzt werden, muss die
   Implementierung gegen den bestehenden Endpunkt abgleichen; keine
   stillschweigende Erweiterung.
2. Für einen späteren tatsächlich zugewiesenen Termin/Auftrag nicht aus
   Titel, Kundennamen oder Termintext ableiten, sondern die bestehenden
   konkreten autorisierten Referenzen, Gesellschaft **und** Niederlassung,
   Zuordnungs-/Ressourcenrevision und aktuellen Projekt-/Adressbezug erneut
   unter den zuständigen Sperren prüfen. Dieser Entwurf nimmt noch keine
   neuen Auftrags-IDs oder personenbezogenen Standortdaten an.
3. Verbindliche lokale Betreiberkonfiguration, unabhängig gepinnter
   Manifest-/Graphstand, unveränderliches read-only Abbild und derselbe
   tatsächliche Prozess für Index und Matrix. Eine neue Produktintegration
   darf keinen unverbundenen gehosteten Index mit einem anderen OSRM-Graph
   am lokalen Port koppeln. Kein externes Netz, keine Logs roher Adressen.
4. Berechtigung und relevanter Actor-/Scope-/Generationsstand vor der
   Rückgabe erneut prüfen. Kein langes Netzwerk-I/O unter einer
   Mandantentransaktion; bei Wechsel/Entzug laufende Ergebnisse verwerfen.
5. Vor Produktaktivierung: konkrete HTTP-/UI-Integrationsprüfung mit
   absichtlich fremden Mandant-/Gesellschaft-/Auftragsbezügen, gleicher
   PLZ/Straße/Hausnummer aber anderem Ort, ungültigen/mehrdeutigen Adressen,
   altem Manifest-/Instanzbezug, deaktiviertem Router, gerichteten
   Erreichbarkeitswerten und tatsächlicher Docker-/Podman-Bereinigung.

Noch ausdrücklich zu entscheiden/implementieren ist die private technische
Kopplung von Betreiberprozess und bestehendem .NET-Host ohne neue
unvertrauenswürdige Netzschnittstelle, ein versionierter DTO-/Parser-/Fehler-
Vertrag, sichere Konfigurations-/Reload-Lebensdauer, gezielte Berechtigungs-
Prüfung und das passende UI. Keine produktive Betriebsfreigabe, bevor dieser
Entwurf und die tatsächliche Weiterentwicklung unabhängig geprüft wurden.
