# P06-02 · Persönliche Online-Auftragsliste und Detail

[Issue #294](https://github.com/rygos/CraftOS/issues/294) ·
[Server-PR #311](https://github.com/rygos/CraftOS/pull/311) ·
[Online-Bezeichnungen #425](https://github.com/rygos/CraftOS/issues/425)

Der Einstieg führt in der App über „Persönlich anmelden“, Mandant und
Gesellschaft zu „Meine Aufträge“. Der integrierte Auftragsindex aus #311
bleibt die Grundlage. Der gesonderte Quellstand für #425 ergänzt die Anzeige
von Kunde, Baustelle und dem geplanten Beginn im geöffneten Detail.
P06-02 und die Geräteabnahme bleiben offen.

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
  Besetzungsrevision, Aufgaben-, Paket-, Auftrags- und Baustellen-ID. Die
  Ansicht zeigt die Auftragsnummer und die drei Stände sowie mit #425 die
  beiden Bezeichnungen und den geplanten Beginn in Berliner Zeit.
  Anschriften, weitere Termindaten, Kontakte, Verlauf und Navigation
  bleiben außerhalb der Abfrage.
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

Die Komponententests prüfen mit einem synthetischen Transport die genaue
URI-/DTO-Auswertung, Seitengröße, Cursor, mehrere Zuordnungen, Fehler,
Sitzungswechsel, Abbruch, verspätete Antworten, Zeitüberschreitung und
Bedienung bei schmaler Anzeige mit größerer Schrift. Der gesonderte
Entwicklertest unten ergänzt echte persönliche HTTPS-Anmeldungen.

## Kandidat #425 – Geöffneter Besuch der gewählten Zuordnung

Die ausdrückliche Detailauswahl sendet genau einen
HTTPS-GET unter `/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/mobile-orders/{assignmentId}/labels-v2`.
Die bestehende Liste, der bisherige Detailvertrag und `labels-v1` bleiben
für bisherige Aufrufer erhalten. Die Ansicht zeigt wie bisher Auftragsnummer,
Zuordnungs-, Projekt- und Besetzungsstand, die autorisierten Anzeigenamen
von Kunde und Baustelle sowie den geplanten Beginn. Keine Adresse,
Kontaktdaten, neue Kennung oder Historie. Kein Abruf pro Listenzeile,
kein Ersatz durch Rohkennungen oder Ausweichabruf auf einen alten Endpunkt.

Der strikt gebundene Antwortvertrag enthält genau `schemaVersion=2`,
`visitStart`, `projectRevision`, die bisherigen acht Zuordnungsfelder und je
`customer`/`site` mit `name` und positiver `revision`. Zuordnungs-ID,
-Revision und Auftragsnummer müssen zur ausdrücklich ausgewählten Listenzeile
passen. Beide Namen sind nicht leer oder ausschließlich Unicode-Whitespace,
höchstens 160 UTF-16-Code-Einheiten lang, besitzen gültige Surrogatpaare und
enthalten keine C0/C1-Steuerzeichen. Der validierte Wert wird nicht gekürzt,
getrimmt oder umgeschrieben. Zusätzliche/fehlende/doppelte Schlüssel,
ungültige Fassungen, fremde Zuordnung und ungültige Zeichen sperren die
gesamte Detailanzeige. Die bestehende persönliche HTTPS-Sitzung erlaubt nur
den exakten neuen Pfad für die aktuell ausgewählte Gesellschaft/Zuordnungs-ID
ohne Query. Bestehende Listen- und Detailpfade bleiben unverändert.

Der [Serververtrag](../api/MOBILE-AUFTRAEGE-V1.md) bindet den geplanten
Beginn an die aktuell freigegebene Besetzungsrevision. Im Detail steht
beispielsweise „Geplanter Besuch · 03.02.2031 um 08:00 Uhr (Berlin, UTC+01:00)“.
Die App bewahrt Datum, Uhrzeit und Versatz, unabhängig von der Gerätezone.
Sie prüft die genaue Schreibweise, das echte Kalenderdatum, die Minuten
und den Versatz am UTC-Zeitpunkt. Für die zulässigen Jahre 2000 bis 2199
gilt als zusätzliche Plausibilitätsgrenze die heutige Berliner
Sommerzeitregel vom letzten Sonntag im März um 01:00 UTC bis zum letzten
Sonntag im Oktober um 01:00 UTC. Die serverseitige Zonenauflösung bleibt
maßgebend. Bei abweichenden künftigen Regeln bleibt die Anzeige gesperrt,
bis die Prüfung aktualisiert ist. Die wiederholte Stunde im Herbst lässt
sich anhand des jeweiligen Versatzes unterscheiden.

Die Angaben sind ausdrücklich der Online-Stand **beim Laden**, keine
behauptete spätere Aktualität, kein Offline- oder Schreibrecht. Ein Rückweg
zur Liste auch während eines wartenden Detailabrufs verwirft den Abruf und
lädt die Liste auf ausdrückliche Bedienung neu. Wechsel, Hintergrund,
Abmeldung und der beobachtete 401 sperren die bisherige Ansicht; späte
Antworten dürfen dieselbe oder eine andere Sitzung nicht neu befüllen.
Es gibt keinen dauerhaften Speicher oder Cache für Namen oder Zeit.

## Zwei Folgebesuche im selben Auftrag

„Zeile“ ist die momentane Position auf der angezeigten Seite. Der Index
sortiert nach der Zuordnungs-ID. Er liefert keine Besuchszeit. Bei mehreren
gleichen Auftragsnummern auf dieser Seite weist die Liste darauf hin.
Ein weiterer Besuch kann auch erst auf einer Folgeseite stehen. Nur ein
ausdrückliches Öffnen lädt beide Bezeichnungen und den geplanten Beginn.
Es gibt keinen Vorabruf und keinen Vergleichsspeicher. Frühere Schaltflächen
verlieren beim Neuladen und beim Sitzungswechsel ihre Wirkung.

**Grenze der Auswahl.** Sind auch die Startzeiten identisch oder ist der
Termin unklar, hilft die Disposition bei der Auswahl. Jedes Detail enthält
diesen Hinweis. Die App trifft keine automatische Entscheidung und führt
keine Buchung aus. Die reguläre Disposition verhindert Doppelbelegungen.
Der defensive Fall völlig identischer Angaben wird im Widget-Test mit
synthetischen Antworten geprüft.

## Reproduzierbarer Durchlauf über die App

Voraussetzungen sind der Release-Build von Host und Migrator, die gepinnte
Flutter-Umgebung mit installiertem Lockfile, OpenSSL, die Python-Testpakete
und PostgreSQL 18.7 für einen privaten, lokalen Cluster. Als unprivilegierter
Benutzer im Repository-Root ausführen. Die Pfade bezeichnen die lokale
Testinstallation.

```sh
python3 -B tests/integration/mobile_personal_https_smoke.py \
  --pg-bin /usr/lib/postgresql/18/bin --pg-share /usr/share/postgresql/18 \
  --walkthrough
```

Ohne `--walkthrough` prüft der Test zusätzlich zu den bisherigen
Verträgen die persönliche V2-Antwort, fremde und entzogene Zuordnungen
sowie den zweiten persönlichen Bereich. Der [frühere gehostete Lauf auf
139f00bf8](https://github.com/rygos/CraftOS/actions/runs/51703540938)
belegt nur den damaligen V1-Stand.

Mit dem Schalter verschiebt die Testdisposition zunächst einen eigenen
Termin von 12:00 auf 13:00 Uhr. Die alte Freigabe und die Verknüpfung
mit veralteter Besetzungsrevision scheitern. Erst die neue Zuordnung
zeigt 13:00 Uhr, nach Stornierung bleibt sie gesperrt. Jeder Entzug eines
der sechs Leserechte, Query, Request-Body und abweichende Pfadformen
sperren den Abruf. Die flüchtige Testumgebung erzeugt anschließend zwei
unabhängige Buchungen zur selben Aufgabe mit gleicher Zuweisungsrevision.

Der Widget-Test startet `MainApp` bei 390 logischen Pixeln mit lokalem Kestrel
im Produktionsmodus und synthetischen Konten. Er öffnet beide Zeilen in
umgekehrter Reihenfolge. Bei gleichen Bezeichnungen müssen Anzeige und
Vorlesetext für die jeweilige Zeile genau 08:00 bzw. 10:00 Uhr Berliner
Zeit mit dem passenden Versatz nennen. Die Testdisposition entzieht genau einen Besuch. Nur der Test kennt dessen
Zeile aus dem Vergleich der beiden synthetischen Antworten. Ein Antippen
dieser noch sichtbaren Zeile liefert weder Bezeichnungen noch Beginn.
Nach dem Neuladen ist nur der Besuch um 08:00 Uhr abrufbar. Die Sitzung
wird serverseitig beendet. Der lokale V2-Durchlauf mit `--walkthrough`
liefert 34 Prüfmeldungen, einschließlich zweitem Faktor, simuliertem
Sitzungsablauf, Kontrolle auf Zugangsdaten in Logs und Bereinigung.
Mit dem [Geräteverzeichnis aus #359](P06-03-OWN-DEVICE-DIRECTORY.md)
kommt ein lesender Schritt hinzu. Die nun 35 Prüfmeldungen gehören zu
zwei Flutter-Testfällen.

Die tatsächlichen UUID-Pfade, Tastaturbedienung, Semantik und
zurückgehaltenen alten Schaltflächen prüft die isolierte Widget-Suite.
Der Durchlauf verwendet ausschließlich die private TLS-Testumgebung.
Er erteilt weder ein Offline-Recht noch eine Freigabe für den Kanal #338.
Für die Integration gelten unabhängige Reviews und die vier regulären
CI-Prüfungen einschließlich der Sperre #420. Eine reale Geräteprüfung und
der Nachweis über 72 Stunden stehen aus.
