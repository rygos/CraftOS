# P06-01 / P06-03 · Erste Gerätefreigabe bei Abbruch und Antwortverlust

**Entscheidungs- und Testgrundlage zu [#359](https://github.com/rygos/CraftOS/issues/359).**
Die [Geräteliste](P06-03-OWN-DEVICE-DIRECTORY.md) zeigt persönliche
Serverbeobachtungen. Die [Vorbereitung](P06-01-ENROLLMENT-INTENT.md) endet
bei einem flüchtigen Kandidaten. Die folgenden Schritte sind ein Vorschlag.
Das [Prüfmodell](../../apps/mobile/test/fixtures/first_use_trace.dart)
lebt ausschließlich unter `test` und verarbeitet symbolische Werte.
Es erzeugt weder Geräte noch Berechtigungen und wird von der App nicht geladen.

## Zwei getrennte Entscheidungen vor einer Ausführung

1. **Erstregistrierung eines neuen, nachweislich leeren Profils.** Darf
   die angemeldete Person mit einer eigenen Bestätigung und Systemabfrage
   die vorhandene lokale Tresor- und Kontinuitätsfunktion einmalig
   initialisieren, einen neuen nicht exportierbaren P-256-Geräteschlüssel
   für genau dieses Profil anlegen lassen und damit ausschließlich den
   fest typisierten `CraftOS offline v1`-Erstantrag signieren? Vorgesehen
   wäre nur der bestehende persönliche HTTPS-POST desselben Ursprungs auf
   `/api/v1/tenants/{tenantId}/identity/companies/{companyId}/offline-access/{deviceId}/authorizations`
   mit `requestId`, `revision = 0`, öffentlichem Schlüssel und Signatur.
   Der Antrag bindet genau Mandant, Gesellschaft, Konto, Mitgliedschaft,
   Gerät, ausstellende Sitzung, Anfrage und Ausgangsrevision. Keine freie
   Signiereingabe, Rotation, Ersetzung, Schlüsselausgabe an die Oberfläche
   oder Übertragung privater Schlüssel. Die Zustimmung zur Zustellung
   eigener Anwesenheit mit einem vorhandenen Schlüssel deckt diese neue
   Erstausstellung nicht ab.
2. **Geschützter Nachweis eines offenen Versuchs.** Darf auf diesem Gerät
   vor der ersten möglichen nativen Nebenwirkung ein verschlüsselter,
   gerätegebundener, von Sicherung und Synchronisation ausgeschlossener
   Eintrag für höchstens einen offenen Versuch je exaktem persönlichem
   Bereich geführt werden? Er wird erst nach aktueller Online-Prüfung des
   Ursprungs und derselben Identität gezielt gesucht. Kein globaler
   Klartextindex und keine automatische Offline-Entsperrung. Interne
   Mindestangaben sind die Bereichsbindung, ursprüngliche Sitzungs-ID
   ohne Sitzungstoken, Kandidat, Anfrage, Ausgangsrevision, Fortschritt,
   Abbruch-/Sperrstand und ab ihrer Verfügbarkeit die Bindungsbelege für
   den öffentlichen Schlüssel, die Kontinuität und den beobachteten Zeitraum.
   Keine Rohschlüssel, Passwörter, TOTP-Werte, Anmeldetoken, Signaturbytes,
   Geschäftsinhalte oder Protokollierung der Kennungen. Nur der geschützte
   Kern darf den Eintrag öffnen. Ein Schutz, der erst mit dem noch zu
   erzeugenden Profil verfügbar würde, reicht nicht. Die technische
   Absicherung vor dem ersten Schlüssel ist pro Plattform nachzuweisen.

Bis zu beiden Freigaben und einem positiven Sicherheitsnachweis bleibt die
Ansicht lesend. Als kleinster späterer Umfang genügt zuerst eine bewusste
Erstregistrierung mit gesperrtem, durch Support zu klärendem Fehlerzustand.
Ein aktiver Wiederholungsversuch nach unbekanntem Ausgang, erneute
Freigabe, Ersatz und ein Sperrknopf wären zusätzliche Funktionen.
Die nachfolgende Prüfung einer möglichen exakten Wiederholung erteilt
dafür keine Erlaubnis.

## Weshalb ein Aufruf um den bestehenden Kern nicht genügt

- [PersonalOnlineSession](../../apps/mobile/lib/auth/personal_session.dart)
  begrenzt `prepareOwnDeviceEnrollment` auf die eigene aktuelle erste Seite
  und genau einen Versuch je Anmeldung. `bindOfflineQueue` speichert
  dagegen die Queue nach dem Bereichsabgleich in `_offlineQueues`.
  `PersonalOfflineGrantAuthority.issue` verwendet einen eigenen neuen
  `OrderRequest`. Damit wird ein Abbruch der vorbereitenden Aktion nicht
  durch alle Folgeschritte getragen.
- [DeviceQueue.authorize](../../apps/mobile/lib/offline/authorized_queue.dart)
  setzt über `_bind` bereits `gate.onlineOwner` und ruft bei `create: true`
  vor der nativen Abfrage `_witness(rotate: true)` auf. Der Fehlerpfad
  kann den alten Besitzer im Gate wieder einsetzen. Damit sind der
  Map-Eintrag und mögliche native Änderungen nicht rückgängig gemacht.
  `create: false` benötigt für eine Wiederholung bereits eine passende,
  nutzbare lokale Bindung. Bei verlorener erster Quittung fehlt diese.
- [Android](../../apps/mobile/android/app/src/main/kotlin/de/craftos/craftos_mobile/OfflineVault.kt)
  legt Verzeichnis, Schlüssel und versiegeltes Material schrittweise an.
  Die bestehende Rotation verwirft zuerst die bisherigen Komponenten.
  [iOS](../../apps/mobile/ios/Runner/OfflineVault.swift) fügt den
  Keychain-Eintrag vor dem Secure-Enclave-Schlüssel hinzu. Ein Fehler
  oder ein abgebrochener Dialog kann daher Reste hinterlassen.
  Weder eine leere erste Serverseite noch eine fehlende Datenbankdatei
  beweist einen unbenutzten lokalen Profilplatz.

## Ablauf unter derselben persönlichen Auswahl

1. **Vorbereiten.** Eine ausdrückliche Erstbenutzungsaktion ist von der
   Zeilenauswahl getrennt. Erste aktuelle GET-Seite desselben persönlichen
   Besitzers prüfen, auch bei leerer Liste. Keine Fortsetzungsseite, keine
   veraltete Auswahl. Den einmaligen vorhandenen Entwurf mit zwei
   verschiedenen UUIDv4 für Gerät und Anfrage und Ausgangsrevision null
   festhalten. Erneutes Antippen startet keinen zweiten Versuch. Abbruch
   vor möglichen Effekten beendet den Versuch, ohne das Kontingent der
   Anmeldung zurückzusetzen. Die bestehende Sitzung bleibt nutzbar.
2. **Reservieren.** Bei ausdrücklicher Bestätigung erneut Identität und
   Bereich prüfen. Dieselbe Besitzerinstanz, Ursprung, Anmelde-ID, Mandant,
   Gesellschaft, Konto, Mitgliedschaft, Auswahlobjekt, Generation,
   Ausgangsseite, Abbruchsignal und Entwurf vor und nach jedem asynchronen
   Schritt prüfen. Auch eine Neuwahl derselben Gesellschaft zählt als Wechsel.
   Abbruch bei 401, Abmeldung oder abgelaufener Sitzung, keine Übernahme
   durch eine neue Anmeldung. Ein bloßer Seitenwechsel ist kein Widerruf.
   Bereits vorhandene Profile und offene Buchungen unverändert lassen.
3. **Vor jedem möglichen Effekt schützen.** Exklusiven Zugriff über die
   betroffenen lokalen Prozesse sicherstellen. `_ProfileGate` allein gilt
   nur im laufenden Isolat. Einen gesonderten vorläufigen Verlustschutz
   einrichten, der nur sperren kann. Keine Veröffentlichung im Queue-Verzeichnis
   und keine Benutzung durch andere Leser. Ohne Überschreiben prüfen, dass
   weder Datenbank, Verzeichnisreste, Schlüsselaliase, Kontinuität noch
   offener Versuch belegt oder unklar sind. Zuerst den geschützten Eintrag
   dauerhaft schreiben und zurücklesen. Schon ein unklarer Schreibabschluss
   führt in die Klärung. Bestehende Profile nie probeweise rotieren.
4. **Einmaliger nativer Vorgang.** Ausschließlich für den reservierten neuen
   Kandidaten die Kontinuität erstmals einrichten und prüfen. Systemabfrage,
   Anlage und fest gebundene Signatur müssen denselben geschützten Vorgang
   erkennen. Auch innerhalb eines kombinierten nativen Aufrufs vor jedem
   möglichen Effekt und nach der Benutzerantwort die Aktualität prüfen.
   Ist das nicht möglich, bleibt die Ausführung gesperrt. Der bisherige
   native Aufruf mit einem einzigen Rückruf beweist diese Zwischenprüfungen
   nicht. Keine Übergabe von privaten Schlüsseln an UI, Netzwerk oder Journal.
5. **Senden und belegen.** Nach aktueller Prüfung das mögliche Absenden
   vor dem ersten Netzwerkaufruf dauerhaft vermerken. Ausschließlich den
   bestätigten typisierten Antrag senden. Bei einer bestätigten Antwort
   strikt dieselbe Sitzung und alle Bereichsfelder, Anfrage, Gerät, Revision
   eins, aktiven Zustand und denselben lokal bewiesenen Schlüssel sowie
   Kontinuitätsnachweis prüfen. Die Antwort selbst enthält keinen Schlüssel.
   `recordedAt <= serverTime < expiresAt`, positiver Zeitraum bis 720 Stunden,
   kein Rücklauf zur maßgeblichen Serverbeobachtung. Wie
   [OnlineReceipt.issue](../../apps/mobile/lib/offline/online_receipt.dart)
   den höheren Verbrauch aus Wandzeit und monotoner Zeit konservativ
   abziehen. Ab dem ersten Senden darf keine Zwischenmessung zurücklaufen
   oder den Startbezug wechseln. Vor lokalem Abschluss und Freigabe erneut
   prüfen, dass Zeit übrig ist.
6. **Lokal abschließen.** Nur für den reservierten Kandidaten in einer
   exklusiven SQLCipher-Transaktion die vollständige Bindung mit
   `grant_session`, Bereich, Gerät, Revision, Anfrage, Zeitgrenzen,
   Kontinuität und reduziertem Budget vorbereiten. Unmittelbar vor
   `COMMIT` unter der Sperre Eigentümer, Generation, Abbruch, Verluststand,
   Uhr und Schlüsselbindung erneut prüfen. Bei eindeutig fehlgeschlagenem
   lokalem Abschluss nur diese Transaktion zurückrollen. Ein SQL-Rollback
   kann weder einen nativen Schlüssel noch eine Serverausstellung rückgängig
   machen. Ein unterbrochener Commit bleibt gesperrt.
7. **Erst nach Bestätigung bereitstellen.** Sämtliche Zugänge müssen bei
   unbestätigtem oder widersprüchlichem Zustand die Nutzung verweigern,
   selbst wenn bereits eine Datenbank existiert. Dauerhaft gespeicherte
   Bindung zurücklesen und vollständig vergleichen, Besitzer, Uhr, Sperre
   und Kontinuität erneut prüfen. Erst bei eindeutigem Abschluss den
   geschützten Versuch als abgeschlossen kennzeichnen. Bis dahin kein
   positiver Zugang aus dem gespeicherten Budget. Vor der gemeinsamen
   Veröffentlichung in `_offlineQueues` und `gate.onlineOwner` ohne weitere
   asynchrone Lücke nochmals den Besitzer und den Verluststand prüfen.
   Eine bekannte Sperre hat Vorrang. Bei spätem Verlust nur den noch exakt
   gebundenen Besitzer sperren. Keine bereits erneuerte fremde Bindung
   verändern. Ein Absturz zwischen dauerhaftem Abschluss und Übergabe
   startet beim nächsten Öffnen keine Sitzung und keine Queue.

## Antwortverlust, Wiedereinstieg und vorhandene Geräte

[Host](../../src/Host/Web/OfflineDirectory.cs) und
[Identity](../../src/Modules/Identity/Infrastructure/OfflineAccess.cs)
prüfen den persönlichen aktuellen Zugriff einschließlich der sechs
[Leserechte](../api/OFFLINE-ACCESS-V1.md), Gesellschaft, aktiver
Person und Niederlassung. Die Personalsperre geht der erneuten Prüfung
der aktuellen Sitzung voraus. Eine Neuausstellung erfordert eine
Anmeldung nach dem letzten Personalstand, ein Alter von mindestens null
und weniger als 30 Minuten sowie keinen früheren Eintrag derselben Sitzung
oder Eintrag seit dieser Anmeldung im Bereich. Eine Token-Erneuerung
ändert den ursprünglichen Anmeldezeitpunkt nicht. Schlüssel und Anfrage
müssen für einen Erstantrag in diesem Bereich unverbraucht sein.

Ein GET beweist weder den ursprünglichen Antrag noch den Schlüssel.
`scope.sessionId` im GET bezeichnet die abfragende Sitzung. Ein
`POST /{deviceId}/authorizations` kann auch erstmalig ausstellen und
darf daher nie als Suchabfrage dienen. Beim **bereits vorhandenen letzten
Antrag** überprüft der Server nach der [Signatur](../../src/Modules/Identity/Infrastructure/OfflineProof.cs)
die identische Anfrage, denselben Geräte- und Personalbereich, die
ursprüngliche noch gültige Sitzung, die erwartete Revision plus eins,
Schlüsselbindung und Arbeitsplatzstand. Er liefert den alten Zeitraum mit
aktueller Beobachtungszeit zurück. Die 30-Minuten-Regel für eine
Neuausstellung ist keine neue Zeitgutschrift beim Wiederholen.

Das Modell betrachtet als denkbare spätere Klärung nur einen gesondert
bestätigten Versuch bei unverändertem, weiterhin gültigem Besitzer und
ursprünglichem Vorgang. Zunächst den aktuellen persönlichen Gerätestand
mit exakt demselben Kandidaten, aktivem Stand eins und gültiger Zeit
beobachten. Nur mit demselben verbleibenden lokalen Schlüssel, Nachweis,
Anfrage und ursprünglicher Sitzung käme die genaue Wiederholung infrage.
Die Antwort muss zusätzlich Anfang und Ende der Beobachtung bestätigen.
Keine zweite automatische Wiederholung. Bei fehlendem Stand, unklarer
Historie etwa nach Wiederherstellung, Widerruf, geänderter Bindung oder
verlorener Sitzung bleibt die Klärung gesperrt. Die bestehende Schnittstelle
garantiert bei fehlender Historie keinen reinen Quittungsabruf. Für einen
solchen Abruf wäre eine eigene Serverentscheidung nötig.

| Ereignis | Sichere Reaktion |
| --- | --- |
| Aufruf der Liste, leere Seite, Antippen einer Zeile, Doppeltipp | Keine automatische Anlage. Die erste bewusste Vorbereitung verbraucht den einmaligen Entwurf dieser Anmeldung. |
| Abbruch vor dem ersten möglichen Effekt | Entwurf beenden, keine neue Anfrage erzeugen. Bestehende Anmeldung und fremde Profile unverändert lassen. |
| Abbruch bei Marker, Kontinuität, Systemdialog, Signatur oder nach möglichem Versand | „Einrichtung nicht bestätigt. Bitte klären.“ Bei Unsicherheit vorhandenes Material und ungesendete Daten geschützt behalten. Kein neuer Schlüssel, keine automatische Wiederholung, keine Löschung. |
| Zeitüberschreitung, ungültige Quittung, 400/403/404/409 oder widersprüchlicher Gerätestand | Keine Freigabe. Eine Ablehnung beseitigt keine lokalen Reste. Bei 401 oder Abmeldung zusätzlich die bestehende gebundene Verlustbehandlung beachten. |
| Abbruch im Commit, nach dem Commit oder beim Zurücklesen | Gesperrt lassen, nur unter exakter Bindung klären. Keine Verfügbarkeit aus einem Dateifund ableiten. |
| Erneute Navigation oder Prozessverlust | Alte Rückrufe verwerfen. Nach Prozessverlust ist die Besitzerinstanz weg. Keine Rekonstruktion einer Sitzung aus dem Eintrag, keine implizite Wiederholung. Nach regulärer Anmeldung nur bewusste Klärung oder zulässige Stilllegung über den bestehenden Prozess. Sonst Support. |
| Auswahl eines bestehenden Geräts | Ein [lokaler Abgleich](P06-03-LOCAL-DEVICE-INSPECTION.md) ist lesend. Die [gebundene Aktivierung](P06-03-BOUND-DEVICE-ACTIVATION.md) setzt bereits dieselbe gebundene Queue und Anmeldung voraus. Eine neue Anmeldung, fehlender Schlüssel oder eine fehlende Datenbank aktiviert oder ersetzt sie nicht. |
| Bewusste Wiederfreigabe | Separater Ablauf mit alter Bindung und frischer persönlicher Anmeldung. `renew` sperrt vor dem erneuten Login und dreht die Kontinuität. Nie als Ausweichpfad ausführen. Offene Einträge müssen erhalten bleiben. |

## Was die Tests belegen

Im Verzeichnis `apps/mobile` führt
`flutter test --no-pub test/first_use_trace_test.dart` das
[synthetische Protokoll](../../apps/mobile/test/first_use_trace_test.dart)
aus. Jede Grenze wird auf Unterbrechung, Abbruch, ausgelassene,
doppelte und ersetzte Beobachtungen geprüft. Eigene Fälle prüfen
Zeitverlust ab dem ersten Versand und während der gesamten Klärung,
ausgetauschte Schlüssel- und Kontinuitätsbelege, fehlende oder zu alte
Quittung, Ablauf, erhöhtes Restbudget, unbekannten Commit, neue Sitzung
und verspätete Rückrufe. `completeEvidence` besagt lediglich, dass die
synthetische Folge alle modellierten Bedingungen erfüllt.

Für die spätere Umsetzung bleiben echte konkurrierende Aufrufe,
Systemdialoge, Schlüsselreste, Verlustbehandlung während des Commits,
Datenbankfehler, HTTP-Antwortverlust und Abstürze an jeder Grenze anhand
der realen Einstiegspunkte zu prüfen. Bestehende ausstehende Daten müssen
bytegetreu erhalten bleiben. Eine frische Registrierung darf nie bereits
erfasste Daten als synchronisiert markieren. Der iOS-Zeitbeleg verwendet
einen Prozessmarker. Ein neuer Prozess kann damit keinen identischen
Systemstart belegen. Android, iOS, Offline-Kaltstart und der reale
72-Stunden-Abgleich bleiben separate Abnahmen. Siehe auch die
[Grenzen der lokalen Durchläufe](P06-03-LOKALE-PRUEFNACHWEISE.md).
