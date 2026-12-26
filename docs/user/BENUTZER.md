# Profil und Benutzerverwaltung

Diese Anleitung gilt für die lokale Testumgebung. Verwenden Sie nur erfundene Namen. [Lokalen Zugang einrichten](MANDANTEN.md).

## Eigenes Profil

Klicken Sie oben rechts auf Ihre Initialen, um „Mein Profil“ zu öffnen. Ändern Sie das Farbschema und die Abstände. Ihr Anzeigename ist hier nur lesbar; wenden Sie sich für eine Namensänderung an die Plattform-Benutzerverwaltung. „Profil speichern“ übernimmt Ihre Einstellungen für dieses Konto. „Kompakt“ verkleinert die Abstände zwischen Einträgen, lässt die Schaltflächen aber gut bedienbar. „Systemeinstellung“ folgt der Hell- oder Dunkelpräferenz des Geräts.

Zum Zurücksetzen wählen Sie „Systemeinstellung“ und „Standard“ und speichern erneut. „Aktualisieren“ lädt die gespeicherten Angaben. Nach dem Abmelden bleibt die Einstellung auf dem Server. Das nächste Konto erhält seine eigenen Werte. Persönliche Einstellungen ändern keine Rechte.

## Anmeldekonten mit persönlicher Bestätigung verwalten

Mit einer ausdrücklichen [Berechtigung zur Kontoverwaltung](../operations/KONTOVERWALTUNG.md) melden Sie sich mit Passwort und frischem Code aus Ihrer Authenticator-App an. Öffnen Sie über Ihre Initialen **Mein Profil** und wählen Sie **Benutzerverwaltung**. Die angezeigte Uhrzeit bezeichnet das Ende der kurzen Bestätigung. Danach schließen sich auch Liste und Codeanzeige. Für weitere Änderungen melden Sie sich erneut an.

Suchen Sie das Konto vor jeder Änderung. Über **Neuer Benutzer** vergeben Sie den dauerhaften Benutzernamen und den Anzeigenamen. **Bearbeiten** ändert Anzeigename und Sperrstatus. Mit **Aktivierungscode** erhalten Sie für ein noch nicht aktiviertes Konto einen vertraulich zu übergebenden Einmalcode. Die Person setzt ihr Passwort selbst. Eine neue Ausgabe ersetzt einen früheren ungenutzten Code. Die Kontoverwaltung erteilt keine Mitgliedschaften und bietet keine Vergabe weiterer Verwaltungsrechte.

## Plattformkonten in der lokalen Entwicklung verwalten

Im Bereich **Mandanten** erscheint bei gesonderter Plattformberechtigung **Neues Anmeldekonto vorbereiten** als direkter Einstieg. Alternativ öffnen Sie im Profil **Benutzerverwaltung**. In der lokalen Entwicklung erhält das neu ausgestellte Testkonto `a` diese Berechtigung. Das Testkonto `b` kann sein eigenes Profil bearbeiten. Auch wer einen Mandanten anlegt, erhält dadurch keine Plattformverwaltung.

Die Kontenliste zeigt Anzeigename, Benutzername, Status und Konto-ID. Bei wenig Platz stehen die Angaben untereinander. „Suchen“ filtert nach Name oder Benutzername. „Alle anzeigen“ entfernt die Einschränkung.

1. Wählen Sie „Neuer Benutzer“. Geben Sie einen dauerhaften Benutzernamen wie `montage.nord` und einen Anzeigenamen ein. Bei der Anlage entsteht eine Konto-ID.
2. Suchen Sie nach einem Teil des Namens oder Benutzernamens. „Alle anzeigen“ entfernt den Suchfilter. Bei langen Listen wechseln Sie über „Weiter“ und „Zurück“ die Seite.
3. Über „Bearbeiten“ ändern Sie den Anzeigenamen oder den Kontostatus. Plattformadministratoren ändern auch ihren eigenen Anzeigenamen ausschließlich hier; der eigene Kontostatus ist nicht änderbar. Eine Sperre gilt bei der nächsten Anfrage für alle Mandanten. Zum Reaktivieren setzen Sie den Status auf „Aktiv“. Vor der Reaktivierung bestehende Mitgliedschaften prüfen, da diese erhalten bleiben.
4. Ist der aktuelle Mandant ausgewählt und dürfen Sie ihn verwalten, wählen Sie in der Kontenliste **Als Mitglied aufnehmen**. Das ist bereits vor der Erstaktivierung möglich. Prüfen Sie zuvor den angezeigten Mandanten und Benutzer. Die Konto-ID bleibt für eine manuelle [Mitgliedschaft](MANDANTEN.md) verfügbar. Nach Unterbrechung suchen Sie das gespeicherte Konto erneut; nicht bestätigte Eingaben gehen verloren.
5. Stellen Sie erst dann über „Aktivierungscode“ den einmaligen Erstzugang aus, wenn Sie ihn vertraulich an die vorgesehene Person weitergeben können. Ein neuer Code ersetzt den vorherigen. Die Person aktiviert das Konto selbst. „Aktiv“ ist der Kontostatus, kein Nachweis der Erstaktivierung. Rollen, [Gesellschaften](ORGANISATION.md) und Mitarbeiterverknüpfungen benötigen separate Schritte.

Die Kontoanlage bereitet eine Identität vor. Erst ein Anmeldemittel ermöglicht den Zugang. Für ein neues Konto folgen Sie der Anleitung für [Aktivierung und Anmeldung](ANMELDUNG.md). Bei einem Konflikt laden Sie den aktuellen Stand neu, vergleichen die Werte und übernehmen die gewünschte Änderung erneut.
