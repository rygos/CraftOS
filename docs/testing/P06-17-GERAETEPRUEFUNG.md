# P06-17 · Prüfblatt für den Heizungseinsatz ohne Netz

**Geplanter Lauf · nicht ausgeführt.** Pro freigegebener Konfiguration ein
Blatt für Android-Telefon, Android-Tablet, iPhone und iPad anlegen.
[Meilenstein](../project/P06-MEILENSTEIN.md) · [M13 L685](../project/feature-backlog/M13.json)
· [M35 L1349](../project/feature-backlog/M35.json) · [Fälle A–C](https://github.com/rygos/CraftOS/issues/267#issuecomment-7982048887)

## Vor dem Start

1. Nur auf bereits freigegebenen physischen Prüfgeräten und einem isolierten,
   persistenten HTTPS-Prüfserver arbeiten. Identische Datenbank, Konto,
   Mitgliedschaft, Gerät und Auftrags-ID bis zum Büroabgleich erhalten.
   Kein Labor-Reset oder Ein-Stunden-Zugang. [#338](https://github.com/rygos/CraftOS/issues/338)
   bleibt ein getrennter Laborpfad. Für [#420](https://github.com/rygos/CraftOS/issues/420)
   gilt die [Qualifikation des RapidJSON-Backports](P19-19-PARALLELBETRIEB.md#startentscheidung-nach-p06).
   Das ungepatchte Original bleibt gesperrt. Dieses Blatt erteilt keine Freigabe.
2. Das Büro disponiert eine synthetische Keller-Heizungsstörung für das
   Monteurprofil. Zweites Profil ohne Zugriff vorsehen. Je Fall getrennte
   Testvorgänge mit vorab festgelegten Sollzeiten, Mengen und Einheiten,
   Pflichtliste, Dokumentversion, Medien und erwartetem Büroabschluss verwenden.
   In App und Büro dieselbe Auftrags-ID und denselben Lauf vergleichen.
3. Laufkennung, exakte App- und Server-Commit-SHAs, App-ID, Version,
   Buildnummer, Paketprüfsumme, SDK, Modell, OS-Version samt Build und
   Zeitzone erfassen. Signiertes Release oder ausdrücklich markiertes Profile,
   Signaturstatus, Entitlements und Profilgültigkeit bis nach Rückkehr prüfen.
   [Emulator und Simulator](P06-05-NATIVE.md) separat ausweisen.
4. Für die [Startprobe](../operations/LOCAL-MOBILE.md#gerätesperre-und-startprobe)
   die App online installieren, persönlich anmelden, Kabel und Debugger trennen,
   sämtliche Netze aus, Prozess beenden, vom Home-Bildschirm öffnen.
   Nur bei nachweislich neuem Prozess und gleichem Gerätestart ohne erneute
   Online-Pflicht fortfahren. Der [iOS-Nachweis](P06-04-GERAET.md) ist offen.
   Fehlen geschützte Zeitbelege, reguläre Bedienwege oder die Startprobe,
   betroffene Fälle als blockiert erfassen. Keine Ersatztests anrechnen.

## Ablauf über die reguläre App und die Büroansicht

Bei jeder Zeile UTC, monotone Zeit seit Gerätestart samt Einheit und Quelle,
Gerätestart- und Prozesswechsel, Netzstatus und Ist-Ergebnis erfassen.
Android verwendet `elapsedRealtimeNanos` und `BOOT_COUNT`, iOS
`mach_continuous_time` mit gesondertem Kontinuitätsnachweis. Über einen
OS-Neustart keine Zählerdifferenz bilden. Keine Uhrverstellung. Die Frist
läuft ab Serverausgabe, Übertragungszeit und Schlaf zählen mit. Die tatsächliche
Netztrennung N nach dem Download und die Netzrückkehr R jeweils in UTC und
monoton protokollieren. Die Dauer ohne Netz am selben Gerätestart monoton
von N bis R messen. Fehlt der zugelassene Zugriff auf die Belege oder lassen
sich Serverausgabe T und N nicht sicher unterscheiden, bleibt der jeweilige
Nachweis offen.

| Schritt und Eingabe | Erwartete Beobachtung |
| --- | --- |
| Vorprobe · [Pflichtdownload](https://github.com/rygos/CraftOS/issues/267#issuecomment-7994163965) vor dauerhafter Speicherung der letzten Unterlage unterbrechen | Kein neuer Offline-Status, Pflichtabschluss und Unterschrift gesperrt. Fehlende Unterlage erkennbar. Ein zulässiger Altstand bleibt eindeutig versioniert. |
| A1 · Frisch persönlich online autorisieren. Ausgabe T und exklusives Ende E aus der [Freigabe](../api/OFFLINE-ACCESS-V1.md) samt Revision erfassen. Paket laden, vor erstem Detailaufruf alle Netze trennen (N), App kalt öffnen | E = T + 72 Stunden. Erst vollständiges verschlüsseltes Paket ist „Offline verfügbar“. Vom Startbildschirm exakt den Auftrag mit Listen- und Unterlagenrevision öffnen. |
| A2 · Tag 1 Zeiten und Material erfassen. Tag 2 App-Prozess wirklich beenden und über das App-Symbol neu öffnen | „Auf diesem Gerät gespeichert“. Neue Prozessinstanz, unveränderter Gerätestart, dieselben Vorgänge, Mengen und Versionen. Keine Verlängerung, auch nach Schlafphasen. |
| A3 · Tag 3 vor E Checkliste und synthetische Fotos abschließen. Sofern im Testprofil verfügbar, den Bericht in der App mit rein synthetischer Kundenunterschrift bis zur Abnahme führen | Drei dokumentierte Kalendertage. „Übertragung/Prüfung ausstehend“, kein Büroerfolg. Ohne echte Berichts-, Signatur- und Abnahmekette bleiben P06-10/11 und der durchgängige Büroablauf offen. Vorschau oder simulierte Quittung genügen nicht. Verschlüsselten Bestand und offene Vorgangskennungen vor Sperre zählen. |
| A4 · Bis unmittelbar vor E regulär arbeiten, ab E Zugriff prüfen. Bis mindestens N + 72 Stunden ohne Netz bleiben und die Sperre erneut prüfen | Ab E bleiben Lesen und Schreiben gesperrt. Der Download verlängert die Freigabe nicht. Kein Verlust der verschlüsselten Warteschlange. Messzeitpunkte und Auflösung festhalten. Ohne exakt belegte Grenzentscheidung bleibt diese offen. Ein späterer Versuch belegt keine sekundengenaue Sperre. |
| A5 · Frühestens bei N + 72 Stunden Netz wiederherstellen (R), persönlich neu anmelden und autorisieren. Abgleich bei Medienübertragung unterbrechen. Separat eine nach Serverannahme ausgebliebene Antwort im zugelassenen Prüfaufbau wiederholen | R − N ≥ 72 Stunden ohne Netz. Gleiche Vorgangskennungen, Medien vollständig und prüfsummengleich. Bis zur passenden Quittung kein Erfolg. Nach Wiederholung genau eine fachliche Wirkung je Vorgang und ein zugeordneter Büroabschluss. Zeiten, Mengen, Medien und Bericht gegen Soll prüfen. |
| B · Eigener Lauf mit wartendem Eintrag. Früh offline das Betriebssystem vollständig neu starten | Bei gewechselter oder unklarer Startkontinuität gesperrt. Keine Fristverlängerung. Nach persönlicher Online-Autorisierung derselbe Eintrag erhalten und einmal wirksam. |
| C · Eigener Lauf. Nach lokaler Erfassung vor dem ersten Abgleich im Büro die Zuordnung entziehen. Wieder verbinden und regulär anmelden | Keine veraltete Buchung oder Erfolgsquittung. „Klärung nötig“. Offene Arbeit bleibt geschützt. Den vorgesehenen Konfliktweg bis zur nachvollziehbaren Entscheidung prüfen, fehlenden Weg offenlassen. |
| D · Nach gesichertem Abgleich Profil wechseln. Auftrag über Startseite, Zurück und erneutes Öffnen prüfen. Touch und Ausrichtung einschließlich Tablet testen | Zweites Profil sieht weder Auftrag noch Vorschau, Medien oder vorherige Eingaben. Bedienziele erreichbar. Screenreader-Ergebnis gesondert festhalten. |

## Android-Backup und OEM-Transfer · synthetischer Kontrollfall, ungeprüft

Erst nach gesonderter ausdrücklicher Freigabe auf physischen Prüfgeräten
durchführen, getrennt vom 72-Stunden-Lauf A. Für jeden geprüften Übertragungsweg
anhand eines harmlosen synthetischen Kontrollinhalts außerhalb von CraftOS
unabhängig belegen, dass dieser vom Quellgerät auf dem Ziel angekommen ist.
Getrennt prüfen, dass das geschützte CraftOS-Profil und lokale Daten weder
exportiert noch wiederhergestellt wurden. Ein leeres Ziel oder ein unlesbarer
Transfer belegt keinen Ausschluss. Ohne positiven Kontrollnachweis bleibt der
Schutzfall **ungeprüft**. Original und ungesendete Arbeit erhalten. Nichts
löschen oder neu installieren.

## Belege und Abbruch

Pro Schritt eine Zeile mit Lauf, Fall, Zeitbelegen, synthetischer Auftrags-
und Vorgangsreferenz, Soll, Ist, [Status](https://github.com/rygos/CraftOS/issues/267#issuecomment-8042402619),
lokaler Anzahl offen, Büroanzahl vor/nach Wiederholung, Quittungsreferenz
und Ergebnis (bestanden, fehlgeschlagen, blockiert, ungeprüft).
„Im Büro angekommen“ erfordert die passende Serverquittung. Den gesperrten
Bestand erst nach zulässiger Wiederanmeldung inhaltlich vergleichen.

Bei unerwartetem Netz oder Neustart in A, Profilablauf, unklarer Zeitbasis,
Datenverlust, Fremdsicht oder Doppelbuchung anhalten. Zeitpunkt und letzten
belegten Stand sichern. Keine Neuinstallation, Löschung oder nachträgliche
Zeitkorrektur. Wiederholung als neuen Lauf kennzeichnen.

Blatt und minimierte App-/Büro-Vergleiche im freigegebenen Nachweisort
unveränderlich ablegen, mit Dateiprüfsummen referenzieren und Korrekturen
getrennt ergänzen. Keine Personendaten, Geräte-Seriennummern, echten
Unterschriften, Zugangswerte, Schlüssel oder Rohlogs. Erst nach Prüfung
in der [Abnahmematrix](ACCEPTANCE-MATRIX.md) verweisen. Kein automatischer
P06-Abschluss oder Feldtest.
