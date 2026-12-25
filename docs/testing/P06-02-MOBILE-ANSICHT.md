# P06-02 · Isolierte mobile Auftragsliste und Detail

[Issue #294](https://github.com/rygos/CraftOS/issues/294) ·
[Server-PR #311](https://github.com/rygos/CraftOS/pull/311) ·
P06-02 (noch offen)

**Abhängiger Stand, keine Freigabe.** Die Flutter-Komponente
`AssignedOrdersPage` ist unabhängig von der Startseite. Sie richtet sich nach dem
veröffentlichten HTTP-Vertrag des Server-PR #311, Stand
`a78bd9131df9ab1fefb16814b5084ca85c3a794a`. Vor Integration in die
Anwendung müssen der Serververtrag erfolgreich integriert und der tatsächliche
persönliche Sitzungstransport angebunden und getestet sein.

## Verhalten

- Nur aktuelle persönliche Online-Sitzung, gewählte Gesellschaft und Mandant.
  Auf der ersten Seite werden höchstens 25 zugewiesene Einträge mit
  Zuordnungs-ID, Zuordnungsrevision und Auftragsnummer verarbeitet. Mit dem
  vom Server gelieferten Cursor wird die nächste Seite **neu** geladen.
  UUIDs sind kanonische Kleinbuchstaben-Hexwerte; die Folge muss streng
  aufsteigend sein, auch gegenüber dem vorhergehenden Cursor. Gleiche
  Auftragsnummern mit verschiedenen Zuordnungen bleiben getrennt.
  Auftragsnummern entsprechen exakt dem ASCII-Vertrag von Projects.
- Das Detail verwendet ausschließlich die ID aus der geladenen Liste. Es
  akzeptiert die Antwort nur, wenn ID, Revision und Auftragsnummer mit der
  ausgewählten Zeile übereinstimmen. Das DTO enthält Projekt- und
  Besetzungsrevision, Aufgaben-, Paket-, Auftrags- und Baustellen-ID; die
  Ansicht zeigt die Auftragsnummer und die drei Stände. Es werden weder
  Anschriften noch Termin-/Kundendaten, Verlauf oder Navigation angefragt.
- Leere Liste, ungültige Sitzung (401), kein Zugriff (403), unbekannte oder
  entzogene Zuordnung beziehungsweise Cursor (404), ungültige Antwort und
  Transportfehler sind getrennte, neutrale Zustände. Fehlerantwortkörper werden
  nicht dargestellt oder protokolliert. Eine 401-Antwort macht die
  Sitzungsinstanz unwiderruflich ungültig und signalisiert dies dem
  Anmeldeeigentümer; weder Retry, Wiederaufnahme noch erneutes Einhängen
  derselben Instanz lösen weitere Anfragen aus. Die 401-Zuordnung bleibt
  an die konkrete, beim Abruf erfasste Sitzung gebunden, auch wenn der
  HTTP-Aufruf erst nach Abbruch, Hintergrundwechsel oder Frist antwortet.
  Sie sperrt niemals eine andere, neu bereitgestellte Sitzungsinstanz.
  Externer Sitzungsentzug wird unmittelbar an die aktive Ansicht signalisiert,
  löscht angezeigte Listen/Details und bricht aktuelle Abrufe ab. Erst eine
  neue echte persönliche Anmeldung erlaubt eine neue Instanz. Bei den übrigen
  Fehlerzuständen startet eine erneute Abfrage die Liste ab Seite eins.
  Zurück zur Liste bedeutet ebenfalls einen neuen Abruf.
- Jeder neue Abruf verwirft den zuvor dargestellten Inhalt. Beim Hintergrund-
  oder Sitzungswechsel, bei Abmeldung oder Entfernen der Ansicht werden
  laufende Anfragen abgebrochen, der temporäre Inhalt verworfen und verspätete
  Antworten auch dann ignoriert, wenn ein Transport den Abbruch nicht beachtet.
  Beim Wiederaufnehmen wird neu geladen, sofern eine persönliche Sitzung
  weiterhin vom umgebenden Programm bereitgestellt wird.
- Kein Schreibvorgang, keine neue Berechtigung und keine offline gespeicherte
  Auftragsauswahl. Der Server bleibt bei jedem Abruf maßgebend. Dieses Modul
  erteilt keine Schreib- oder Offline-Freigabe.

## Integration und Vertrauensgrenze

Das umgebende Programm injiziert eine `AssignedOrderSession` aus seinem
aktuellen persönlichen Authentifizierungszustand. Beim Wechsel von Konto,
Mitgliedschaft, Niederlassung, Gesellschaft, Mandant oder Transport muss die
Session-Instanz ersetzt werden, bei Abmeldung auf `null` gesetzt. Zum
sofortigen Entzug kann der Anmeldeeigentümer die vorhandene Instanz
dauerhaft invalidieren; die Ansicht beobachtet diese Instanz nur während
ihrer eigenen Nutzungsdauer und beendet die Beobachtung beim Wechsel oder
Entfernen. Der Transport
darf nicht stillschweigend zwischen Konten wechseln. Er ist verantwortlich für
die sichere Übertragung der persönlichen Sitzung an den vertrauenswürdigen
konfigurierten Server, nur relative feste Pfade, keine Weiterleitungen, kein
Caching, keine Tokenprotokolle, maximale Antwortgröße 64 KiB vor dem Einlesen
und Abbruch des tatsächlichen HTTP-Vorgangs bei Signal. Die Ansicht schützt
zusätzlich die Ergebnisfreigabe gegen verspätete Antworten und setzt eine
15-Sekunden-Frist. Der größen- und tiefenbegrenzte strukturelle JSON-Leser
verwirft doppelte Eigenschaftsnamen auch bei unterschiedlichen Escapeformen;
MIME akzeptiert JSON mit optionalem UTF-8-Parameter. Die exakten DTO-Felder
werden anschließend geprüft. Die Authentifizierungs-/Gerätefreigabe #293 wird nicht
durch dieses Modul implementiert oder ersetzt.

Die Anwendung muss die Ansicht beim Verlassen ihres autorisierten Geltungsbereichs
entfernen oder über einen neuen/nicht vorhandenen Sitzungsstand informieren.
Android/iOS-App-Umschalterbilder und Geräte-/Sitzungsverwaltung sind getrennte
Betriebsprüfungen. Kein Zugriff auf produktive Konten oder Daten.

## Prüfungen

In der vorhandenen Flutter-Entwicklungs-/CI-Umgebung:

```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub
```

Die neuen Tests verwenden einen injizierten synthetischen Transport, keine
simulierte echte Anmeldung. Sie prüfen die genaue URI-/DTO-Auswertung,
Seitengröße, Cursor, mehrere Zuordnungen, Fehlersituationen, Sitzung/Abbruch
einschließlich absichtlich verspäteter Antworten, Zeitüberschreitung und
Bedienung bei schmaler Anzeige mit größerer Schrift. Keine echte Server-,
physische Geräte- oder vollständige Produktabnahme; diese bleibt nach
Integration von #311 und der persönlichen Authentifizierung erforderlich.

## Kandidat #425 – Online-Bezeichnungen der gewählten Zuordnung

Diese additive **noch nicht integrierte und noch nicht ausgeführte**
Clientstufe verwendet für die ausdrückliche Detailauswahl genau einen neuen
GET unter `/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/mobile-orders/{assignmentId}/labels-v1`.
Die bestehende Liste und der separate unveränderte Detailvertrag v1 bleiben
für bisherige Aufrufer erhalten. Die Ansicht zeigt wie bisher Auftragsnummer,
Zuordnungs-, Projekt- und Besetzungsstand; zusätzlich ausschließlich die
autorisierten Anzeigenamen von Kunde und Baustelle. Keine Adresse,
Kontaktdaten, neue Kennung oder Historie. Kein Abruf pro Listenzeile,
kein Ersatz durch Rohkennungen oder Ausweichabruf auf einen alten Endpunkt.

Der strikt gebundene Antwortvertrag enthält genau `schemaVersion=1`,
`projectRevision`, die bisherigen acht Zuordnungsfelder und je
`customer`/`site` mit `name` und positiver `revision`. Zuordnungs-ID,
-Revision und Auftragsnummer müssen zur ausdrücklich ausgewählten Listenzeile
passen. Beide Namen sind nicht leer oder ausschließlich Unicode-Whitespace,
höchstens 160 UTF-16-Code-Einheiten lang, besitzen gültige Surrogatpaare und
enthalten keine C0/C1-Steuerzeichen. Der validierte Wert wird nicht gekürzt,
getrimmt oder umgeschrieben. Zusätzliche/fehlende/doppelte Schlüssel,
ungültige Fassungen, fremde Zuordnung und ungültige Zeichen sperren die
gesamte Detailanzeige. Die bestehende persönliche HTTPS-Sitzung erlaubt nur
den exakten neuen Pfad für die aktuell ausgewählte Gesellschaft/Zuordnungs-ID
ohne Query; bestehende Listen-/Detailpfade bleiben unverändert.

Die Angaben sind ausdrücklich der Online-Stand **beim Laden**, keine
behauptete spätere Aktualität, kein Offline- oder Schreibrecht. Ein Rückweg
zur Liste auch während eines wartenden Detailabrufs verwirft den Abruf und
lädt die Liste auf ausdrückliche Bedienung neu. Wechsel, Hintergrund,
Abmeldung und der beobachtete 401 sperren die bisherige Ansicht; späte
Antworten dürfen dieselbe oder eine andere Sitzung nicht neu befüllen.
Es gibt keinen dauerhaften Speicher oder Cache für diese Namen.

Neue Quelltests ergänzen die tatsächliche HTTPS-Testfixture für den exakt
beschränkten Pfad und seine Negativfälle, strikte Antwort-/Unicode-Prüfung
sowie die Widget-Fälle für wartende Detailantwort, Rücknavigation,
Kontextwechsel, Hintergrund, Logout und 401; auch lange Namen bei 390
logischen Pixeln und 150 Prozent Schriftgröße sind vorgesehen. Die Tests
wurden für diesen Kandidaten noch nicht ausgeführt. Eine tatsächliche
Server-/Client-Integration setzt den getrennt geprüften autorisierten
Serververtrag, unabhängige Reviews und erfolgreiche reguläre CI voraus.
Keine Geräte-, P06-02- oder Offline-Gesamtabnahme.
