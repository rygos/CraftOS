# Bis zur vollständigen P06-Abnahme

Am 23.12.2026 um 01:23 Uhr MEZ wurde die Weiterarbeit bis zum Abschluss von P06 freigegeben
([#267](https://github.com/rygos/CraftOS/issues/267)). Das ersetzt die bisherige Pause vor P06.
[Gesamtauftrag](PROJECT-SCOPE.md), [Phasenabhängigkeiten](phase-dependencies.json) und
[Freigabekriterien einschließlich P19](RELEASE-CRITERIA.md) bleiben unverändert.
**#267 bleibt bis zur belegten P06-Abnahme offen.**

## Voraussetzung für P06

[P04 und P05](BACKLOG.md#p06) sind Vorgänger. P04 ist [technisch geprüft](../testing/P04-ACCEPTANCE.md).
Parallel zu den offenen [P05-Arbeiten](CURRENT-STATUS.md) lassen sich Testfälle, Schnittstellen und
Geräteverfügbarkeit vorbereiten. P05: 8/12 Pakete technisch vollständig laut bestehender Matrix (nicht fachlich oder produktseitig abgenommen). Die folgenden Nachweise bleiben für P05 erforderlich.

| Paket | Nächste nachprüfbare Arbeit |
| --- | --- |
| P05-06 | [Tagesauswertung und protokollierte Warnungsbearbeitung](../testing/P05-06-ACCEPTANCE.md) sind technisch belegt (L670/671, L677/678; [#245](https://github.com/rygos/CraftOS/issues/245)). Ein [interner Online-Stempelplan #402](https://github.com/rygos/CraftOS/pull/402) ist geprüft, aber nicht registriert. Mit P06-03 den gemeinsamen Erfassungsvorgang in [#297](https://github.com/rygos/CraftOS/issues/297) umsetzen. Mobile Stempelung und stationäres Ende mit registrierter NFC-Karte müssen dieselbe Schicht ergeben. Sperre und Wiederholung testen. Standort standardmäßig aus, nur freigegebener Einzelnachweis, keine Erfassung bei Ablehnung oder im Leerlauf. |
| P05-09 | [Korrektur](../testing/P05-09-ACCEPTANCE.md), [Monatsfreigabe](../testing/P05-09-MONATSZEITEN.md) und [getrennte dauerhafte interne Monatsübergabe](../testing/P05-09-MONATSUEBERGABE.md) (L679) sind Teilnachweise, einschließlich Version, Rundungsgrenze, Nachfolger, idempotenter Belege und Wiederherstellung. Unveränderliche Zuständigkeitsmetadaten [#382](https://github.com/rygos/CraftOS/pull/382) und eine reine Neustartentscheidung [#383](https://github.com/rygos/CraftOS/pull/383) sind geprüft. [#348](https://github.com/rygos/CraftOS/issues/348) bleibt für operative beidseitige Zuständigkeitsübernahme und Nachweisabgleich offen. Keine Lohnabrechnung oder bestätigte Projekt-Istbuchung; reale Folgemodulintegration und fachliche Abnahme prüfen. |
| P05-11 | [Manuelle Vorschau](../testing/P05-11-ROUTENVORSCHAU.md), Monaco-Probe und [Bremer Referenzmatrix in beiden Container-Engines](../testing/P05-11-BREMEN-PUBLIC.md) sind Teilnachweise. Privater Status/Lookup [#391](https://github.com/rygos/CraftOS/pull/391) und begrenztes Wire-V1 [#403](https://github.com/rygos/CraftOS/pull/403) sind geprüft. Die autorisierte Host-Anbindung und Betriebsabnahme bleiben offen: drei bekannte Einsätze prüfen, bei nicht auflösbarer Adresse oder Ausfall weder verlässliche Fahrzeit noch Buchung ausgeben. |
| P05-12 | [Testkalender #296](../testing/P05-12-KALENDERABGLEICH.md) mit expliziter Einzelfreigabe, Status und Konfliktprüfung sind gegen getrennte synthetische TLS-Anbieter geprüft ([#315](https://github.com/rygos/CraftOS/pull/315)). Outlook und Google getrennt gegen später freigegebene tatsächliche Testkonten prüfen, einschließlich Widerruf, Wiederverbindung und Wiederanlauf. |

Maßgeblich bleiben [M10](feature-backlog/M10.json) und [M12](feature-backlog/M12.json). Mitwirkung
späterer Pakete wie P06-03, P12-10 und P15-04 ist keine erledigte Integration. Gemeinsame
Schnittstellen und Testdaten zuerst vereinbaren. Fehlende Gegenstellen bei der Abnahme ausweisen.
Geräte, Zugriffe, externe Dienste und Datenverarbeitung vor Nutzung gesondert klären.

## Arbeitsfolge für die mobile Monteur-App

Der [Backlog](BACKLOG.md#p06) enthält 17 Pakete. Für die Prüfung gelten alle positiven und
negativen Fälle, Zugriffsgrenzen und Dokumentationspflichten der 53 federführenden
Anforderungszeilen in [M13](feature-backlog/M13.json), [M14](feature-backlog/M14.json),
[M28 L1139](feature-backlog/M28.json) und [M35 L1349](feature-backlog/M35.json).
P06-04 und P06-10 wirken unter anderem an P06-05 bzw. P06-11 mit und benötigen eigene Nachweise.
Die Tabelle schlägt eine Reihenfolge vor. Sie ändert keine Paketzuordnung.

| Reihenfolge und Parallelität | Paket und überprüfbares Ergebnis |
| --- | --- |
| Früh vorbereiten, durchgehend prüfen | **P06-17** Android- und iOS-Ziele bauen und auf Geräten prüfen. Je freigegebener Smartphone- und Tablet-Konfiguration Installation, Anmeldung, Neustart, Touchbedienung und Profilwechsel ohne Zugriff auf vorherige Aufträge prüfen. |
| Grundlage gemeinsam entwickeln | **P06-04 und P06-01** Lokale SQLite-Datenbank mit SQLCipher, Isolation und Wiederanlauf prüfen. Offline-Zugriff innerhalb der konfigurierten Frist, nach Ablauf erneute Anmeldung und Online-Autorisierung. |
| Danach selektiver Erstabgleich | **P06-02** Zwei zugewiesene Aufträge mit Kunde, Objekt, Navigation und freigegebener Historie öffnen. Fremde Aufträge nicht herunterladen. Schnittstellen zu P05-11 und P11-03 prüfen. |
| Vor weiteren Schreibwegen | **P06-05 und P06-06** Verschlüsselte lokale Warteschlange nach Abbruch und Neustart fortsetzen. Lokalen und Serverstand vergleichen. Konflikte bei Beständen oder Geld manuell entscheiden und erneuten Abgleich ohne Doppelbuchung belegen. |
| Parallel ab gesichertem Abgleich | **P06-03** Start, Pause und Ende gegen Tätigkeitszeit prüfen, Doppelstart ablehnen. **P06-12** Montage-, Prüf- und Wartungslisten mit gültigen Unterlagen öffnen, bei fehlenden Pflichtangaben Abschluss sperren. |
| Parallel, zuerst Erfassung | **P06-08 → P06-07** Kamera, Video, mehrseitigen Scan, Vorher-Nachher-Fotos und getrennte Markierungen prüfen. Transfers fortsetzen und Prüfsummen abgleichen. Barcode und QR für Verbrauch und Fehlmenge nutzen, unbekannte Nummer nicht abbuchen. |
| Parallel, Bericht vor Bestätigung | **P06-09 → P06-10 → P06-11** Sprachnotiz und geprüftes Transkript, Nachricht mit Antwort am richtigen Auftrag, Bericht, Kundenunterschrift und Abnahme mit Vorbehalt, Nachtrag und Mängeln. Nach Änderung erneut bestätigen. Nachprüfung und vollständige Abschlussmappe samt Revisionsbezügen prüfen. Keine externe Transkription ohne Freigabe. |
| Mit Medien und Projektbezug | **P06-13** Tagesberichte und Behinderungen mit Ursache, Zeitraum und Folgen, Räume, Bauteile und verdeckte Leitungen wiederfinden. Planrevisionen und Originaldateien byteweise vergleichen. |
| Parallel zum Bericht | **P06-14 → P06-15** Grundriss kalibrieren, Skizze von 4 × 3 m bei 2,5 m Höhe auf 12 m² und 30 m³ prüfen. IFC/BIM-Schema und Maßstab sichern. Freigegebene Positionen einmal in Angebots- und Rechnungsentwürfe übernehmen. Bluetooth-Laser und LiDAR/AR mit Quelle und Einheit prüfen. Bei Abbruch oder fehlender Freigabe nur manuelle Eingabe. |
| Mit Beleg- und Zahlungsabgleich | **P06-16** Vor-Ort-Rechnung und genau eine Testzahlung mit Beleg abstimmen. Abbruch bleibt unbezahlt. |
| Abschließend auf realen Geräten | **P06-17** Vollständigen Auftrag auf Android und iOS drei Tage offline bearbeiten, zwischendurch neu starten, Zeiten, Material, Medien und Bericht abgleichen. Übertragung unterbrechen und wiederholen. Vorher und nachher IDs, Mengen, Zeiten, Prüfsummen, Konflikte und Belege auf Verlust und Dubletten prüfen. |

## Integrierte Teilnachweise (keine Paketabnahme)

Alle 17 P06-Pakete bleiben formal offen. Die folgenden integrierten Teilnachweise sind keine vollständige Offline-, Geräte-, fachliche oder Betriebsabnahme. Die verlinkten CI-Läufe beziehen sich auf die jeweils geprüften PR-Heads; der [integrierte Kontrollstand `816cfd18`](https://github.com/rygos/CraftOS/actions/runs/51436876295) bestand alle vier Jobs in Versuch 2 nach Abbruch des ersten Flutter-Installationsschritts. Das ersetzt keine gezielte End-to-End-Abnahme.

- **P06-01/03/04:** Die [ausstellende Grant-Sitzung](../testing/P06-01-GRANT-SESSION.md) wird exakt gespeichert ([#389](https://github.com/rygos/CraftOS/pull/389), [CI](https://github.com/rygos/CraftOS/actions/runs/51382742753)). [#394](https://github.com/rygos/CraftOS/pull/394) ([CI](https://github.com/rygos/CraftOS/actions/runs/51400790029)) bindet die Gerätefreigabe an denselben persönlichen HTTPS-Sitzungseigentümer, einschließlich tatsächlichem serverseitigem 401 und expliziter Abmeldung; der [separate TLS-/Kestrel-/PostgreSQL-Test](https://github.com/rygos/CraftOS/actions/runs/51402463180/job/158825113570) verwendet synthetische P-256-Nachweise, keine nativen Geräteschlüssel. Die [typisierte neue Eigenerfassung](../testing/P06-03-TYPISIERTE-ERFASSUNG.md) aus [#400](https://github.com/rygos/CraftOS/pull/400) ([CI](https://github.com/rygos/CraftOS/actions/runs/51416805682)) hält eigene Arbeit/Fahrt/Pause als unveränderlichen Capture-Marker und wartendes Original atomar in SQLCipher; 172 Flutter-Tests bestanden, fünf Opt-in-Prüfungen übersprungen. Appweiter Sitzungseigentümer für normale Navigation, neue typisierte Prozesswiederaufnahme, native Signatur, Netzwerkzustellung, atomare Quittierung und UI-Anbindung bleiben offen.
- **P06-02/12:** Der [interne exakte Auftragskontext](../testing/P06-02-EXAKTER-AUFTRAGSKONTEXT.md) aus [#390](https://github.com/rygos/CraftOS/pull/390) ([CI](https://github.com/rygos/CraftOS/actions/runs/51391939464)) bindet die aktuelle belegte Zuordnung. [#401](https://github.com/rygos/CraftOS/pull/401) ([CI](https://github.com/rygos/CraftOS/actions/runs/51420484942)) ergänzt die reine [Offline-Manifest-Komposition](../testing/P06-02-OFFLINE-DOWNLOAD.md) mit exakt vollständiger Pflichtunterlagenmenge, konkreter Version, SHA-256 und gemeinsamer .NET-/Dart-Prüfevidenz. Kein neuer Dokumentzugriff oder Grant, kein registrierter Publikations-/Downloadadapter und keine dauerhafte verschlüsselte Paketspeicherung.
- **P06-04/05/17:** [Native SQLCipher-Prüfungen](../testing/P06-04-NATIVE.md) liefen auf [Android-KVM/API 34 x86_64](https://github.com/rygos/CraftOS/actions/runs/51250431462/job/158308225711) und [iOS mit unsigniertem ARM64-Build und iPhone-Simulator](https://github.com/rygos/CraftOS/actions/runs/51246269295/job/158294487949). Die frühere [Drei-Prozess-Warteschlangenprobe](../testing/P06-05-NATIVE.md) bestand auf [Android](https://github.com/rygos/CraftOS/actions/runs/51265026619/job/158355963392) und [iOS-Simulator](https://github.com/rygos/CraftOS/actions/runs/51268227259/job/158366457966); sie nutzte simulierte Uhrproben und einen synthetischen Empfänger. [#388](https://github.com/rygos/CraftOS/pull/388) ([CI](https://github.com/rygos/CraftOS/actions/runs/51381825217)) belegt zusätzlich einen begrenzten typisierten Client und exakte Quittungsprüfung. Keine tatsächliche vollständige Drei-Tage-Geräte-/Server-Synchronisation, kein vorzeitiger Betriebssystemneustart-Fall und kein vollständiger Abgleich nach Zuordnungsentzug. Der [prozessübergreifende iOS-Startnachweis mit geschützter Geräteautorität](../testing/P06-04-GERAET.md) bleibt gesondert offen.
- **Weitere isolierte Nachweise:** [Material-Fachkern](../testing/P06-07-MATERIALSCAN.md), [Medientransfer](../testing/P06-08-MEDIENTRANSFER.md), [Berichtsvorschau](../testing/P06-09-MOBILE-REPORT-PREVIEW.md), [synthetische Unterschrifts-Erfassung](../testing/P06-10-SYNTHETIC-SIGNATURE-PREVIEW.md), [Checklisten-Vorschau](../testing/P06-12-MOBILE-CHECKLIST-PREVIEW.md) und [manuelles Aufmaß](../testing/P06-14-AUFMASS.md) beschreiben jeweils ihre eigenen Prüfgrenzen. Daraus folgen kein produktiver Scan, keine Lager-/Einkaufsbuchung, keine echte Kundenunterschrift, keine vollständige Abschlussmappe und kein kalibrierter Grundriss-/IFC-/Messgerätenachweis.

## Nachweise und Entscheidung danach

[Flutter 3.50.3 und Dart 3.14.3](../operations/LOCAL-MOBILE.md) liefern eine
[Grundausstattung](../../apps/mobile/README.md) mit Systemstatus und Zielprojekten für Linux, Android und iOS.
Der Flutter-CI-Job belegt keine Geräteabnahme. Nach [BL-003](BLOCKERS.md#bl-003--docker-optional-geräteabnahme-in-p06-17)
sind die genannten nativen Debug-/Emulator-/Simulatorteilnachweise vorhanden, aber die
signierte physische Android-/iOS-Gerätematrix fehlt. Signierung, unterstützte Versionen,
Tablet-Zugang und geeignete Messgeräte vorab klären. Der vollständige synthetische
Heizungskundendienstfall vom disponierten Auftrag bis zum eindeutigen Büro-Beleg muss auf
echten Geräten nachgewiesen werden: drei tatsächlich verstrichene Tage offline, App-Prozess
am zweiten Tag bei unverändertem Gerätestart neu starten, genau am Ablauf sperren und nach
Online-Autorisierung verlust- und doppelfrei abgleichen; separater vollständiger
Betriebssystemneustart mit unklarer Kontinuität sowie entzogene Zuordnung vor dem ersten
Abgleich. Screenreader und tatsächliche Touch-/Gerätebedienung bleiben separat. Die Mitwirkung von P11-03, P14-04 und P17-06 ersetzt keinen getesteten
Datenaustausch. Emulatoren reichen für P06-17 nicht aus.

Je Paket den geprüften Commit, Geräte und Systemversionen, Ergebnisse, Grenzen und offenen
Entscheidungen in der [Abnahmematrix](../testing/ACCEPTANCE-MATRIX.md) und je Anforderung
im [Fortschritt](feature-progress.json) belegen. Kleine PRs mit unabhängigem Review und vier
grünen Jobs am jeweiligen Head. Vor Phasenabschluss die vollständige Kette erneut prüfen.

Bis dahin synthetische Daten verwenden. **Nach P06 erneut entscheiden**, ob ein abgegrenzter
Paralleltest oder P07 beginnt. Für einen dauerhaften Testserver mit Kundendaten sind gesonderte
Datenfreigabe, Isolation, Betriebs-, Sicherheits-, Datenschutz-, Wiederherstellungs- und Geräteprüfungen
erforderlich. Die Altsoftware bleibt führend. Keine automatische externe Übermittlung,
produktive Buchhaltung, Lohnabrechnung oder technische Fachfreigabe.

### Synthetische Beispiele für den Büroabgleich

Im [Vorschlag für vier Wochen Parallelbetrieb](https://github.com/rygos/CraftOS/blob/f8be2955b2cf14b124b8e0bec6d7b62edbe43a92/docs/testing/P19-19-PARALLELBETRIEB.md)
bleibt die führende Altsoftware bewusst getrennt. Die Beispiele erteilen keine Freigabe für
Kundeninstallation, Geräte, Feldtest oder Produktivbetrieb.

- **Zeiten.** Zuerst vorhandene UTC-Zeitpunkte oder Zeitangaben mit Versatz nutzen.
  [Berlin am 31.10.2027](../testing/P05-06-EIGENERFASSUNG.md) von 02:30 UTC+02:00 bis
  02:30 UTC+01:00 ergibt 60 Minuten. Steht nur zweimal „02:30“ da, sind Beginn und Ende
  jeweils **nicht prüfbar**. Eine beidseits separat belegte Dauer derselben Zeitart bleibt
  vergleichbar. Ohne eigenen Beleg ist auch die Dauer **nicht prüfbar**. Nichts raten oder doppelt abtippen.
- **Angebot.** Im [Browserfall „Bad West“](../../tests/e2e/quote-invoice-real.spec.ts) öffnet
  nach Auswahl des angenommenen Angebots bei vorhandener Berechtigung ein Klick auf
  **Rechnung vorbereiten** den Entwurf ohne erneute Eingabe von Kundendaten, Positionen oder Mengen.
  Zwei weitere Klicks folgen nach der Prüfung von Vertragsstand, Empfänger und Beträgen.
  Erst die Prüfung bestätigen, dann **Entwurf speichern**. Keine Latenzmessung oder Rechnungsausstellung.
- **Gerätewechsel oder Reset.** Vorher jeden offenen [Vorgang](../testing/P06-05-OFFLINE-QUEUE.md)
  mit dem passenden Büro-Beleg abgleichen (Profil, Vorgangs-ID, Art, Version und Inhalt).
  Bleibt etwas offen, das betroffene Gerät sicher aufbewahren, weder zurücksetzen
  noch neu zuordnen. Bei [Verlust](../user/OFFLINE-ZUGANG.md) sofort den Betrieb über den vereinbarten
  Vorfallweg informieren und Anmeldung und Geräteprofil getrennt widerrufen. Keine Rückgabe abwarten.
- **Künftige autorisierte [Wiederherstellungsprobe](../operations/RECOVERY.md#offline-geräte).**
  Die Sicherung enthält im Beispiel eine alte [Paketfreigabe](../testing/P06-02-OFFLINE-DOWNLOAD.md),
  die erst danach widerrufen wurde. Historische Paketbytes und heutige Berechtigung getrennt prüfen.
  Ist der aktuelle Widerrufsstand unklar oder noch nicht abgeglichen, bleibt das Ziel isoliert.
  Kein neuer Paketdownload, keine Verlängerung. Ausstehende verschlüsselte Arbeit erhalten.
  Die Entscheidung zur operativen Paketfreigabe steht aus.
