# P06-03/05 – dauerhaft gebundene neue Eigenerfassung

[Issue #359](https://github.com/rygos/CraftOS/issues/359) ·
[Grant-Sitzung](P06-01-GRANT-SESSION.md)

Dieser begrenzte mobile Teil lässt ausschließlich neue abgeschlossene
eigene Anwesenheitsvorgänge (Work, Travel, Break) als erkennbare,
unveränderliche typisierte Erfassung in die vorhandene sichere lokale
Queue ein. **Noch keine native Zustellsignatur, Netzübertragung,
Quittierung oder App-UI-Anbindung.** Keine neue Server-API, Rechte,
Schlüssel, GPS-, Stempel-, Auftrags-, Material- oder Geldbuchung.

## Geschützte Erfassung

`DeviceQueue.captureOwnAttendance` akzeptiert ausschließlich eine
kanonische Vorgangs-UUID, Beginn, Ende und die vorhandenen typisierten
Intervalle; die Liste wird vor einem asynchronen Zugriff kopiert.
Mandant, Gesellschaft, User, Mitgliedschaft, Geräte-ID, Origin, genaue
ursprüngliche Grant-Session, Request, Revision, Ausgabe- und Ablaufzeit
stammen aus der bereits nachgewiesenen verschlüsselten Bindung, nicht
aus einer Navigation/UI oder einem neu erfundenen Login. Die
Erfassungszeit wird aus dem bestehenden aktuellen nativen UTC-Sample
unter dem geschützten Writer-Gate übernommen. Kein Schätzen einer
Server-Zeitabweichung; nicht exakt darstellbare 100-ns-Werte werden
weiterhin verweigert, keine zusätzliche Präzision erfunden.

Nur bei gültigem Boot, unabhängigem Continuity-Witness, verbleibendem
Grant-Zeitbudget und unveränderter Bindung dürfen die neue Erfassung
sowie die ursprünglichen Zeitintervalle gespeichert werden. Beginn liegt
nicht vor Grant-Ausgabe, Ende nicht nach Erfassungszeit, diese liegt
streng vor Grant-Ablauf; Zeitlücken bleiben Lücken. Eine gewöhnlich
abgelaufene persönliche Online-Sitzung ist keine automatische
Offline-Revokation. Ein fehlender oder unbekannter ursprünglicher
Session-Wert im historischen Schema bleibt weiterhin gesperrt.

## Atomare Evidenz und exakter Retry

Die eigene STRICT-Tabelle `attendance_capture` bindet eine unveränderliche
Capture-Evidenz an genau eine `offline_queue.operation_id`; Fremdschlüssel
werden auf der tatsächlich geöffneten SQLCipher-Datei geprüft. Der Marker
enthält den kanonischen Digest und die genaue ursprüngliche
Session/Request/Revision/Zeitbindung sowie Boot, Uptime, Lock-Epoch und
einen SHA-256-Hash der kanonischen Hexdarstellung des damaligen opaken
Witness (kein Rohschlüssel).
Marker und exakter ursprünglicher Queue-Eintrag werden gemeinsam in
derselben geschützten Transaktion unter einem Savepoint erstellt.
Die zweite native Zeit-/Witness-/Sperrprüfung erfolgt vor Commit.
Bei Verlust/Ablauf währenddessen werden beide zurückgerollt und die
bestehende Grant-Sperre bleibt wirksam.

Ein Retry derselben UUID prüft den separaten Marker, die streng
rekonstruierte ursprüngliche JSON-/Digest-Bindung und die identischen
Beginn-/End-/Intervallwerte. Bei passendem Retry bleibt die ursprüngliche
Erfassungszeit unverändert, auch nach einer ausdrücklich frischen
persönlichen Grant-Erneuerung. Die alte Erfassung ist dadurch nicht
nachträglich autorisiert; später prüft der zuständige Server die
ursprüngliche Ausgabe, Erfassungsgrenze und mögliche Revokation.
Fremde/abweichende Originale werden verweigert. Eine generische,
gegebenenfalls identisch aussehende Alt-JSON-Zeile ohne getrennten
Marker wird niemals in den neuen Typ übernommen. Der generische
Einfügepfad darf einen bereits belegten typisierten Vorgang nicht
ersetzen oder als generischen Retry zurückgeben. Unbekannte bzw.
teilweise vorhandene Marker-Schemata und inkonsistente Originale
werden nicht automatisch repariert. Keine bestehenden Zeilen werden
gelöscht, umgedeutet oder quittiert. Alle neu zugelassenen typisierten
Einträge sind `pending`; eine spätere Quittierung erfordert den
gesonderten atomaren Empfangs-/Zustellvertrag von #359.

## Nachweisstand

Die neu ergänzten synthetischen HTTPS-/SQLCipher-Tests in
`authorized_queue_test.dart` prüfen:
- genaue native Erfassungszeit, Work/Travel/Break plus echte Lücke,
  exakte Marker-/Queue-Digest-Bindung, keine Klartextwerte in der Datei,
  unveränderliche Marker einschließlich realer Fremdschlüssel-Sperre gegen
  das Löschen des zugehörigen Queue-Originals, exakter Retry und ursprüngliche Grant-Session
  nach Erneuerung;
- generische identische Alt-Zeitzeile ohne Marker, konservativ
  gesperrtes Session-loses Legacy-Schema und frische neue Erfassung
  nach belegter Erneuerung ohne Umdeutung des Altbestands;
- genaue 72h-Grenze (eine Mikrosekunde davor vs. exakt Ablauf),
  fremdes Mitglied/Origin, ungültige Zeiteingaben, defensive
  Intervallliste während gehaltener nativer Zeitabfrage, Boot- und
  Witness-Verlust;
- gemeinsame Rücknahme von Marker und Queue-Zeile bei während der
  zweiten nativen Zeitabfrage gehaltenem Grant-Verlust bzw. Ablauf,
  unveränderte vorherige Einträge, konkurrierende lokale Vorgänge mit
  genau einem Original, abweichendes Original und beschädigtes bzw.
  unvollständiges Marker-Schema ohne automatische Reparatur.

Diese Tests sind am neuen Quellstand tatsächlich in der regulären
CI auszuführen; vor dem Lauf wird keine erfolgreiche Ausführung
behauptet. Die bestehenden separaten Prozess-/SQLCipher-Prüfungen
bleiben relevant. Echte Prozessabbruch-/Wiederaufnahme der neuen
typisierten Erfassung, native P-256-Zustellsignatur, geschützter
Live-HTTPS-Vorgang und atomare Quittierung sind davon getrennt
nachzuweisen. Keine reale 72h- oder physische Geräteabnahme aus
synthetischen Clock-/Witness-Ergebnissen ableiten.
