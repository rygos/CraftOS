# Eigene Zeiten erfassen

Öffnen Sie im richtigen Betrieb **Personal & Planung → Eigene Zeiten**. Bei mehreren Gesellschaften wählen Sie die passende Gesellschaft. CraftOS verwendet Ihre aktive Verknüpfung im [Personalverzeichnis](MITARBEITENDE.md). Sie wählen keine Person aus.

Erfassen Sie die tatsächlichen Zeiten. Für jeden Abschnitt geben Sie Beginn und Ende an. Die Dauer ergibt sich aus der verstrichenen Zeit. Erst mit **Zeit speichern** legen Sie Ihre eigene Aufzeichnung an. Damit ist noch keine Arbeit einem Projekt zugeordnet oder freigegeben.

## Im Testlabor ausprobieren

Melden Sie sich mit dem [lokalen Testzugang](../operations/TESTLABOR.md) an. Wählen Sie **Nordhafen · Einsatzplanung → Personal & Planung → Eigene Zeiten**. Ihr Testkonto ist bereits mit **Alex Beispiel (NH-217)** verknüpft.

1. Öffnen Sie die Aufzeichnung vom **15.01.2026, 07:30 bis 12:00 Uhr**. Die vier Abschnitte stehen in der Tabelle unten.
2. Wählen Sie **Zur Übersicht → Zeit erfassen** und als Zeitart **Arbeit**. Stellen Sie für Beginn und Ende den **15.01.2026** ein. Tragen Sie **12:00** bis **12:30** in Berliner Ortszeit ein.
3. Wählen Sie **Zeit speichern**. Die Bestätigung zeigt 30 Min. Arbeit. Unter **Zur Übersicht** sehen Sie die zusätzliche Aufzeichnung vom **15.01.2026, 12:00 bis 12:30 Uhr**. Beim nächsten Laborstart sehen Sie wieder nur die ursprünglichen Beispieldaten.

Für den **16.01.2026** sind bereits zwei [Auftragszeiten im Testlabor](../operations/TESTLABOR.md#nordhafen--auftragszeiten) gespeichert. Die Laboranleitung zeigt, wie Sie eine weitere Viertelstunde zuordnen.

## Arbeit, Fahrt und Pause

1. Wählen Sie **Zeit erfassen** und die **Zeitart**. Tragen Sie Beginn und Ende in Berliner Ortszeit ein. Das Datum am Ende darf ein anderer Tag sein.
2. Mit **Abschnitt hinzufügen** übernehmen Sie das letzte Ende als neuen Beginn. Wählen Sie die passende Zeitart für den neuen Abschnitt.
3. Prüfen Sie die Angaben vor **Zeit speichern**. Die Bestätigung zeigt die einzelnen Abschnitte und je eine Summe für Arbeit, Fahrt und Pause. Das Original bleibt erhalten. Bei einem falschen letzten Arbeitsende können Sie mit dem passenden Recht eine [Zeitkorrektur beantragen](ZEITKORREKTUREN.md).
4. **Zur Übersicht** zeigt die neuesten Aufzeichnungen zuerst. Öffnen Sie einen Eintrag, um die Details auch nach einer neuen Anmeldung wiederzusehen. Mit **Ältere Aufzeichnungen** blättern Sie weiter, mit **Neueste laden** kehren Sie zur ersten Seite zurück.

Die Fragezeichen im Formular erklären die Berliner Ortszeit, die Wahl des UTC-Versatzes und die Behandlung von Lücken. Sie können die Hinweise anklicken, antippen oder mit der Tastatur öffnen. Mit **Escape** schließen Sie den Hinweis und kehren zum Fragezeichen zurück. Ihre Eingaben bleiben erhalten.

Beispiel für einen Arbeitstag

| Zeitart | Beginn | Ende | Dauer |
| --- | --- | --- | --- |
| Fahrt | 07:30 | 08:00 | 30 Min. |
| Arbeit | 08:00 | 10:00 | 2 Std. |
| Pause | 10:00 | 10:15 | 15 Min. |
| Arbeit | 10:30 | 12:00 | 1 Std. 30 Min. |

Die Summe für Arbeit beträgt 3 Std. 30 Min. Die Lücke von 10:15 bis 10:30 zählt zu keiner Zeitart. Die Aufzeichnung belegt den gesamten Zeitraum von 07:30 bis 12:00. Eine weitere Aufzeichnung kann um 12:00 beginnen. Bei einer Überschneidung bleibt der gespeicherte Stand erhalten.

## Über Mitternacht und bei der Zeitumstellung

- Bei 23:30 bis 00:30 setzen Sie das Enddatum auf den Folgetag. Die Uhrzeit kann auch Sekunden und bis zu sieben Nachkommastellen enthalten.
- Am 31.10.2027 kommt 02:30 in Berlin zweimal vor. Wählen Sie bei **Beginn** das erste Vorkommen mit UTC+02:00 und bei **Ende** das zweite mit UTC+01:00, um genau eine Stunde zu erfassen.
- Am 28.03.2027 gibt es 02:30 in Berlin nicht. Prüfen Sie die richtige Uhrzeit. Von 01:30 bis 03:30 vergeht an diesem Tag eine Stunde. Die Zeitzone des Geräts ändert diese Angaben nicht.

## Arbeit einer Tätigkeit zuordnen

Für diesen Ablauf müssen Ihre eigene Zeitaufzeichnung und das Projekt im selben Betrieb und in derselben Gesellschaft liegen. Verwenden Sie eine offene Aufgabe mit Teilauftrag und sichtbarer Baustelle. Die Schritte beziehen sich auf das [gemeinsame synthetische Projektbeispiel](../testing/P05-07-AUFTRAGSZEITEN.md). Die getrennten Beispielmandanten im Labor bleiben getrennt.

1. Öffnen Sie eine gespeicherte Aufzeichnung mit zwei Stunden **Arbeit** von 08:00 bis 10:00. Bei genau einem passenden Zeitvorschlag wählen Sie **Arbeit direkt zuordnen**. Prüfen Sie dabei Beginn und Ende. Über **Auftragszeiten → Arbeit zuordnen** erreichen Sie wie bisher die Auswahl auch bei mehreren Vorschlägen.
2. Suchen Sie nach Projektnummer oder Name. Wählen Sie das Projekt und unter **Tätigkeit** die Montage. Prüfen Sie Teilauftrag, Paket und Baustelle. Erledigte Aufgaben, Checklisten und Meilensteine stehen hier nicht zur Wahl.
3. Wählen Sie **Abrechenbar**. Übernehmen Sie den Beginn 08:00 und setzen Sie das Ende auf 08:45. Prüfen Sie die Angaben vor **Zuordnung speichern**. Nachträgliche Änderungen sind hier nicht möglich.
4. Wählen Sie erneut **Arbeit zuordnen**. Wählen Sie die Prüfung des zweiten Teilauftrags und **Nicht abrechenbar**. Speichern Sie 08:45 bis 09:15.
5. Öffnen Sie dieselbe Aufzeichnung erneut. Die Arbeit bleibt bei **2 Std.** Davon sind **1 Std. 15 Min.** zugeordnet, **45 Min.** abrechenbar und **30 Min.** nicht abrechenbar. Darunter sehen Sie die Einträge und die Summen je Projekt, Teilauftrag und Tätigkeit.

Direkt nach **Zeit speichern** sehen Sie die gespeicherte Aufzeichnung. Mit dem passenden Recht können Sie über **Auftragszeiten** sofort weiterarbeiten. Erst beim erneuten Öffnen der Aufzeichnung prüft CraftOS, ob es einen eindeutigen Vorschlag für **Arbeit direkt zuordnen** gibt. Das Fragezeichen daneben erklärt den Unterschied zwischen Ihrer erfassten Zeit und der Zuordnung. Der Vorschlag übernimmt nur den Zeitraum. Projekt, Tätigkeit und Abrechenbarkeit wählen Sie selbst.

Bei **Arbeit direkt zuordnen** prüft CraftOS die Aufzeichnung und den Vorschlag erneut. Hat sich der Zeitraum geändert, öffnen Sie die Aufzeichnung neu. **Abbrechen** führt von diesem Direkteinstieg zurück zur Aufzeichnung. Erst **Zuordnung speichern** legt eine Auftragszeit an.

Die Vorschläge berücksichtigen sichtbare Zuordnungen. Bei mehreren Zeiträumen können Sie einen anderen Vorschlag übernehmen. Fahrt, Pause und Lücken sind ausgeschlossen. Zwei Zuordnungen dürfen direkt aneinander anschließen. Überlappungen lehnt CraftOS auch dann ab, wenn die frühere Zuordnung nach einer Rechteänderung ausgeblendet ist. In diesem Fall enthalten die angezeigten Summen nur den weiterhin sichtbaren Teil.

Alle Zuordnungen sind **ungeprüft**. Die Auswahl der Abrechenbarkeit löst weder eine Rechnung noch eine Freigabe für Projekt-Ist oder Lohn aus.

## Tagesauswertung

Mit dem passenden [Recht](RECHTE.md#wochenmodelle) können Sie die Zeiten für einen Berliner Kalendertag mit dem [Wochenmodell](WOCHENMODELLE.md#den-eigenen-tag-auswerten) vergleichen und die Hinweise zu ganzen Schichten und Ruhezeiten nachlesen.

## Monatszeiten

Unter [Eigene Monatszeiten und Monatszeiten prüfen](MONATSZEITEN.md) finden Sie den Weg von der Monatsübersicht bis zur Entscheidung einer anderen Person. Eine genehmigte Korrektur allein gibt keinen Monat frei.

## Wenn etwas fehlt

Fehlt der Menüpunkt oder **Zeit erfassen**, lassen Sie die [Rechte](RECHTE.md#eigene-zeiten) prüfen. Auch der Eigentümer benötigt Gesellschaftszugriff und genau eine aktive Verknüpfung zwischen Mitgliedschaft und Person in dieser Gesellschaft.

Fehlt nach dem Speichern die Antwort, senden Sie die Angaben im selben Formular unverändert erneut. Nach einem Seitenwechsel prüfen Sie zuerst die Übersicht. Bei einer Zuordnung öffnen Sie zusätzlich **Auftragszeiten**, bevor Sie die Angaben erneut erfassen.

Fehlt **Auftragszeiten**, prüfen Sie die [zusätzlichen Rechte](RECHTE.md#eigene-zeiten). Für **Arbeit zuordnen** müssen auch Arbeitszeit übrig und die Schreibrechte vorhanden sein. Bei geändertem Projektstand wählen Sie das Projekt erneut und prüfen die Aufgabe. Bei einem Zeitkonflikt vergleichen Sie den Zeitraum mit der Aufzeichnung und den bisherigen Zuordnungen.
