# Bis zur vollständigen P06-Abnahme

Am 23.12.2026 um 01:23 Uhr MEZ wurde die Weiterarbeit bis zum Abschluss von P06 freigegeben
([#267](https://github.com/rygos/CraftOS/issues/267)). Das ersetzt die bisherige Pause vor P06.
[Gesamtauftrag](PROJECT-SCOPE.md), [Phasenabhängigkeiten](phase-dependencies.json) und
[Freigabekriterien einschließlich P19](RELEASE-CRITERIA.md) bleiben unverändert.
**#267 bleibt bis zur belegten P06-Abnahme offen.**

## Voraussetzung für P06

[P04 und P05](BACKLOG.md#p06) sind Vorgänger. P04 ist [technisch geprüft](../testing/P04-ACCEPTANCE.md).
Parallel zu den offenen [P05-Arbeiten](CURRENT-STATUS.md) lassen sich Testfälle, Schnittstellen und
Geräteverfügbarkeit vorbereiten. Die folgenden Nachweise bleiben für P05 erforderlich.

| Paket | Nächste nachprüfbare Arbeit |
| --- | --- |
| P05-06 | [Tagesauswertung und protokollierte Warnungsbearbeitung](../testing/P05-06-ACCEPTANCE.md) sind technisch belegt (L670/671, L677/678; [#245](https://github.com/rygos/CraftOS/issues/245)). Mit P06-03 den gemeinsamen Erfassungsvorgang in [#297](https://github.com/rygos/CraftOS/issues/297) umsetzen. Mobile Stempelung und stationäres Ende mit registrierter NFC-Karte müssen dieselbe Schicht ergeben. Sperre und Wiederholung testen. Standort standardmäßig aus, nur freigegebener Einzelnachweis, keine Erfassung bei Ablehnung oder im Leerlauf. |
| P05-09 | Nach [Korrektur](../testing/P05-09-ACCEPTANCE.md) und [Monatsfreigabe](../testing/P05-09-MONATSZEITEN.md) denselben unveränderlichen Stand für Lohn und Projekt getrennt und minimiert übergeben. Version, Rundungsgrenze, Summen, Korrektur und doppelte Zustellung mit beiden Empfängern prüfen. |
| P05-11 | [Manuelle Vorschau](../testing/P05-11-ROUTENVORSCHAU.md) um eine freigegebene reale Quelle ergänzen. Drei bekannte Einsätze prüfen. Bei nicht auflösbarer Adresse oder Ausfall weder verlässliche Fahrzeit noch Buchung ausgeben. |
| P05-12 | [Lokaler Test #264](https://github.com/rygos/CraftOS/issues/264) deckt nur synthetische Adapter ab. Richtung, Felder, Konflikte und Zugänge entscheiden. Outlook und Google getrennt gegen freigegebene Testkalender prüfen, einschließlich Widerruf, Wiederverbindung und sichtbarem Status. |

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

## Nachweise und Entscheidung danach

[Flutter 3.50.3 und Dart 3.14.3](../operations/LOCAL-MOBILE.md) liefern eine
[Grundausstattung](../../apps/mobile/README.md) mit Systemstatus und Zielprojekten für Linux, Android und iOS.
Der Flutter-CI-Job belegt keine Geräteabnahme. Nach [BL-003](BLOCKERS.md#bl-003--docker-optional-geräteabnahme-in-p06-17)
fehlen native Build- und Gerätenachweise mit Android-SDK und Android-Gerät sowie Mac, Xcode
und iOS-Gerät. Signierung, unterstützte Versionen, Tablet-Zugang und geeignete Messgeräte
vorab klären. Die Mitwirkung von P11-03, P14-04 und P17-06 ersetzt keinen getesteten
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
