# Profil und Benutzerverwaltung

Diese Anleitung gilt für die lokale Testumgebung. Verwenden Sie nur erfundene Namen. [Lokalen Zugang einrichten](MANDANTEN.md).

## Eigenes Profil

Klicken Sie oben rechts auf Ihre Initialen, um „Mein Profil“ zu öffnen. Ändern Sie das Farbschema und die Abstände. Ihr Anzeigename ist hier nur lesbar; wenden Sie sich für eine Namensänderung an die Plattform-Benutzerverwaltung. „Profil speichern“ übernimmt Ihre Einstellungen für dieses Konto. „Kompakt“ verkleinert die Abstände zwischen Einträgen, lässt die Schaltflächen aber gut bedienbar. „Systemeinstellung“ folgt der Hell- oder Dunkelpräferenz des Geräts.

Zum Zurücksetzen wählen Sie „Systemeinstellung“ und „Standard“ und speichern erneut. „Aktualisieren“ lädt die gespeicherten Angaben. Nach dem Abmelden bleibt die Einstellung auf dem Server. Das nächste Konto erhält seine eigenen Werte. Persönliche Einstellungen ändern keine Rechte.

## Plattformkonten verwalten

Die Schaltfläche „Benutzerverwaltung“ im Profil erscheint bei gesonderter Plattformberechtigung. In der lokalen Entwicklung erhält das neu ausgestellte Testkonto `a` diese Berechtigung. Das Testkonto `b` kann sein eigenes Profil bearbeiten. Auch wer einen Mandanten anlegt, erhält dadurch keine Plattformverwaltung.

Die Kontenliste zeigt Anzeigename, Benutzername, Status und Konto-ID. Bei wenig Platz stehen die Angaben untereinander. „Suchen“ filtert nach Name oder Benutzername. „Alle anzeigen“ entfernt die Einschränkung.

1. Wählen Sie „Neuer Benutzer“. Geben Sie einen dauerhaften Benutzernamen wie `montage.nord` und einen Anzeigenamen ein. Bei der Anlage entsteht eine Konto-ID.
2. Suchen Sie nach einem Teil des Namens oder Benutzernamens. „Alle anzeigen“ entfernt den Suchfilter. Bei langen Listen wechseln Sie über „Weiter“ und „Zurück“ die Seite.
3. Über „Bearbeiten“ ändern Sie den Anzeigenamen oder den Kontostatus. Plattformadministratoren ändern auch ihren eigenen Anzeigenamen ausschließlich hier; der eigene Kontostatus ist nicht änderbar. Eine Sperre gilt bei der nächsten Anfrage für alle Mandanten. Zum Reaktivieren setzen Sie den Status auf „Aktiv“. Vor der Reaktivierung bestehende Mitgliedschaften prüfen, da diese erhalten bleiben.
4. Über „Mandanten“ in der Navigation wechseln Sie zurück. Verwenden Sie die Konto-ID bei Bedarf für eine [Mitgliedschaft](MANDANTEN.md). [Gesellschaften](ORGANISATION.md) benötigen eigene Freigaben.

Die Kontoanlage bereitet eine Identität vor. Erst ein Anmeldemittel ermöglicht den Zugang. Für ein neues Konto folgen Sie der Anleitung für [Aktivierung und Anmeldung](ANMELDUNG.md). Bei einem Konflikt laden Sie den aktuellen Stand neu, vergleichen die Werte und übernehmen die gewünschte Änderung erneut.
