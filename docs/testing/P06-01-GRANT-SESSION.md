# P06-01 / P06-03 – dauerhaft gebundene Grant-Sitzung

[Issue #387](https://github.com/rygos/CraftOS/issues/387) ·
[Gerätefreigabe](P06-01-OFFLINE-FREIGABE.md) ·
[Wiederanmeldung](P06-01-WIEDERANMELDUNG.md) ·
[Persönliche Online-Sitzung](P06-01-MOBILE-ONLINE-SITZUNG.md) ·
[Anwesenheitszustellclient #359](https://github.com/rygos/CraftOS/issues/359)

Begrenzte Vorbereitung für die spätere typisierte mobile Zustellung:
Die tatsächlich ausstellende persönliche Session wird im vorhandenen
verschlüsselten Geräteprofil dauerhaft gebunden. Die Gerätefreigabe
und die bisherigen Online-Ansichten verwenden jetzt denselben
`PersonalOnlineSession`-Eigentümer. Der getrennte generische
`OfflineLogin`-Transport ist entfernt. **Keine produktive UI-Anbindung
des Gerätemenüs, kein nativer Anwesenheitssigner, keine neue Queue-/
Quittungssemantik, keine Geräte- oder 72-Stunden-Abnahme.** Es wird
kein Bearer exportiert, gespeichert oder aus einer anderen Anmeldung
übernommen.

## Eine persönliche Autorität

Die Gerätefreigabe bindet nur die tatsächlich ausgewählte Gesellschaft
und den mandantenbezogenen Directory-Scope der laufenden persönlichen
HTTPS-Sitzung: Mandant, Gesellschaft, User, Mitgliedschaft, Session
und Geräte-ID. Der enge, nur durch diese Session erstellbare Adapter
kennt ausschließlich die paginierte Geräteübersicht (GET) und die
eigene Gerätefreigabe (POST mit der bisherigen festen P-256-Domäne).
Keine generische URL, kein generischer POST und kein Token-Export.
Strikte MIME-/JSON-Dekodierung, exakte Feldmengen, UUID, 25er-Grenze,
Cursor, Status und Zeitwerte; fremde oder nichtkanonische Antworten
sind keine Autorisierung.

Eine neue Gerätefreigabe bindet die echte Serveridentität vor der
nativen Schlüssel-/Witness-/Signaturanforderung. Ein Replay prüft zuerst
den bereits gespeicherten Session-/Request-/Revisionsbezug unter dem
vorhandenen Schlüssel, ohne neuen Proof, und bindet anschließend den
Server-Scope vor dem eigentlichen Signieren; dadurch kann bei Replay
ein zusätzlicher lokaler Bestätigungsvorgang erforderlich sein. Keine
fremde Anmeldung wird als Beweis der gespeicherten Session verwendet.
Die explizite Erneuerung sperrt zunächst die alte lokale Freigabe und
meldet sich dann genau einmal mit der normalen persönlichen Session an.
Sie wählt nur den vorhandenen Mandanten und die vorhandene Gesellschaft,
prüft den aktuellen Serverstand und gibt denselben neuen Session-Eigentümer
nach der belegten lokalen Installation zurück. Ein vorheriger Login wird
lokal stillgelegt, nicht allein wegen Erneuerung serverseitig widerrufen.
Historische Captures oder alte Queue-Einträge werden nicht umgedeutet.

Die Online-Sitzung verwirft nach normalem Ablauf (maximal 30 Minuten)
ihren Bearer; ein Kontextwechsel beendet nur die laufenden Online-Aufrufe.
Beides ist kein bestätigter Geräte-/Sessionwiderruf und verkürzt nicht
die bereits belegte, boot- und zeitgebundene Offline-Freigabe. Ein tatsächlich
beobachtetes HTTP 401 oder bewusstes Abmelden sperrt dagegen die exakt
noch an diesen Eigentümer gebundene Freigabe, entwertet den unabhängigen
Continuity-Witness und/oder persistiert die bestehende Datenbank-Sperre.
Das Gerät bleibt bei unbestätigter Sperre verweigert; ein späterer
Autoritätsverlust des alten Eigentümers sperrt nicht den neuen Grant.
Der aktive Vorgang gibt seine Sperre frei, bevor er auf den Abschluss
der dauerhaften Verlustbehandlung wartet; kein Selbst-Warten und
kein zurückgegebenes erfolgreiches Ergebnis nach erkanntem Verlust.

## Bindung und Schemaübergang

`OnlineReceipt.issue` überprüft Mandant, Gesellschaft, User, Mitgliedschaft,
Session, Geräte-ID, Request und erwartete nächste Revision gegen seinen
tatsächlichen persönlich authentifizierten HTTPS-Beleg. Die Session des
verifizierten Belegs wird gemeinsam mit Revision, Request, Ausgabe- und
Ablaufzeit sowie Continuity-Witness in `offline_binding.grant_session`
installiert. Neuinstallationen haben eine verpflichtende Session; ein
exakter Replay verlangt dieselbe zuvor installierte Session. Auch die
explizite Erneuerung prüft die alte Revision, Session, Lock-Epoch,
Witness und gespeicherte Absicht vor und nach der Ausstellung; nur der
vollständig passende neue Beleg ersetzt die bisherige Session. Ein
unterbrochener, fremder oder verspäteter Beleg kann nicht freischalten.

Die geschützte Schema-Transition ergänzt die bisher fehlende Spalte
unter demselben SQLCipher-Schlüssel in einer Transaktion und setzt die
bestehende Sperre (Restdauer 0, neue Lock-Epoch, gelöschte offene Absicht).
Der Wert bleibt NULL, weil die ursprüngliche ausstellende Session
unbekannt ist. Auch ein vorhandener, nichtkanonischer Sessionwert mit
positiver Restdauer wird gesperrt. Kein Backfill aus aktuellem Login,
Directory-Scope oder Request; keine neue Datei oder Schlüsselanlage zum
Umgehen der Sperre. Queue-Einträge bleiben unverändert, auch generische
historische Zeitvorgänge. Eine ausdrücklich neue Autorisierung nach
frischer persönlicher Anmeldung kann wieder eine nachgewiesene
Session installieren. Eine alte, fehlende Session wird nicht erfunden.

Ein Verzeichnisabruf unter einem anderen persönlichen Login beweist
nicht die ursprüngliche Grant-Sitzung. Der Client verweigert die
Verlaufsprüfung für diesen falschen Login vor dem Netzwerkaufruf. Das
allein ist kein bestätigter Gerätewiderruf und verändert einen noch
gültigen lokalen Grant nicht. Ein bereits bekannter Autoritätsverlust
unterliegt weiterhin der beschriebenen dauerhaften Sperre und
Continuity-Witness-Entwertung. Normale Online-Sitzungsablaufzeit
beendet nicht automatisch den 72-Stunden-Offline-Grant; die bestehende
Boot-/Zeitgrenze bleibt unverändert.

Der Server speichert die Grant-Zeitwerte absichtlich in
Mikrosekundenpräzision. Der Client prüft UTC-Kalenderwerte jetzt exakt:
eine ausdrücklich siebte Null kann verlustfrei normalisiert werden,
eine nichtdarstellbare siebte Dezimalziffer, Überlauf oder nicht-UTC
wird verworfen. Keine erfundenen 100-ns-Werte.

## Testanforderungen und Nachweisstand

Die lokalen neuen Testfälle in `authorized_queue_test.dart` verwenden
die vorhandene synthetische TLS-Ausstellung und echtes SQLCipher mit
isolierter Datei. Sie prüfen insbesondere:

- neue Session gemeinsam mit dem Grant, exakter Replay, getrennte
  persönliche Anmeldung ohne GET-/POST-Nebenwirkung, Session nicht im
  unverschlüsselten Dateibyteinhalt;
- echter Legacy-Schemaübergang mit vorhandener Continuity-Bindung,
  NULL-Session, Restdauer 0, erhöhte Lock-Epoch, unverändertem Request,
  Revision und ursprünglicher Queue; frische Autorisierung installiert
  erst den neuen Wert. Eine nicht unterstützte teilweise vorhandene
  Schemaform wird nicht automatisch repariert; Transaktion bleibt ohne
  Änderung und Queue bleibt gesperrt erhalten;
- falsche Session im tatsächlichen ersten TLS-Beleg verhindert eine DB;
  falsche Session oder Antwortverlust bei Erneuerung behält alte
  Revision/Session gesperrt, spätere gültige Erneuerung erhält Queue;
- bekannte Sperre während neuer Ausstellung und verspäteter Beleg
  bleiben wirkungslos; UTC-Präzision, bestehende exakte 72h-Grenze und
  alte Schema-Versionen werden weiter geprüft.

Die vorhandene reale Server-Integrationsprüfung
`tests/integration/offline_access_smoke.py` vergleicht zusätzlich die
exakte ausgestellte Session und den Request bei einer Wiederholung,
unterscheidet den Scope einer frischen Anmeldung vom vorherigen
Grant und prüft die Session-/Request-Bindung des neuen Belegs. Sie
verwendet unveränderte reale Serververträge und keine neuen Rechte,
Endpunkte oder Migrationen auf dem Server.

Für die gemeinsame Session-Autorität ergänzen die synthetischen
TLS-/SQLCipher-Tests die echte Scope-Bindung vor nativen Aufrufen,
25+1 Paging und falschen Cursor, fremde/zusätzliche Scope-Felder,
einen tatsächlich ablaufenden persönlichen Login ohne Offline-Widerruf,
einen während GET beobachteten HTTP 401, Kontextwechsel während GET
ohne Widerruf, erfolgreiches explizites Abmelden und den Schutz der
erneuerten Freigabe vor verspätetem Verlust des alten Eigentümers.
Der vorhandene Drei-Prozess-Witness-Test bleibt auf der neuen
tatsächlichen Session-Autorität. Die optionale reale Kestrel-TLS-
Integration in `own_attendance_live_test.dart` prüft die feste
typisierte Gerätefreigabe, exakten Replay, neue persönliche Session,
unveränderte Pending-Queue und tatsächlichen serverseitigen Widerruf
einer aktiven Sitzung per separater synthetischer Teststeuerung.
Der Test verwendet einen flüchtigen P-256-Testschlüssel; keine
physische/nativ-hardwaregeschützte Geräteabnahme.

Die neuen Testfälle müssen in der regulären exakten CI (Flutter und
Backend/Host-Integration) und die optionale reale Kestrel-Integration
in einer geeigneten autorisierten Testumgebung tatsächlich laufen.
Für diesen neuen Arbeitsstand wird keine Ausführung als bestanden
behauptet. Keine physischen Geräte oder produktiven Zugangsdaten verwendet.
