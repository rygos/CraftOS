# Konto aktivieren und Geräte verwalten

Diese Schritte gelten für die lokale Testumgebung und synthetische Daten. [Benutzerverwaltung](BENUTZER.md) · [API-Vertrag](../api/ACCESS-V1.md)

## Erstmalige Anmeldung

1. Die Plattformverwaltung legt über „Mandanten“ → „Neues Anmeldekonto vorbereiten“ oder „Mein Profil“ → „Benutzerverwaltung“ ein Konto an. Über „Aktivierungscode“ stellt sie einen Code für dieses Konto aus. Jeder neue Code ersetzt den vorherigen. Der Code ist 15 Minuten gültig.
2. Geben Sie ihn ausschließlich über einen vertraulichen Weg an die vorgesehene Person weiter und schließen Sie die Anzeige. Der Code kann nicht erneut angezeigt werden.
3. Die Person öffnet „Konto aktivieren“, trägt den Code ein, wählt ein eigenes Passwort mit 15 bis 256 Zeichen und nennt das Gerät beispielsweise „Bürorechner“. Dann „Aktivieren und anmelden“ wählen.
4. Zum erneuten Anmelden „Benutzername“, „Passwort“ und „Gerätename“ ausfüllen. Verwenden Sie für verschiedene Geräte unterschiedliche, leicht erkennbare Namen.

Die Anlage und Aktivierung eines Kontos vergibt keine [Mitgliedschaft](MANDANTEN.md). Eine bereits erfolgte Aktivierung kann mit der Funktion für den Erstzugang nicht überschrieben werden. Die beiden lokalen Entwicklungskonten verwenden weiter den gesonderten Testzugang.

## Firmenkonto

Wählen Sie „Firmenkonto verwenden“ und anschließend den von Ihrer Organisation genannten Anmeldedienst. Fehlt der Dienst in der Liste, wenden Sie sich an die zuständige Verwaltung.

- Bei einer Weiterleitung melden Sie sich auf der vertrauten Seite des Anbieters an. Nach der Rückkehr geben Sie unter „Anmeldung abschließen“ einen Gerätenamen und bei aktiver CraftOS-App einen frischen App-Code ein. Schließen Sie diesen Vorgang innerhalb von zwei Minuten ab.
- Für ein Verzeichnis geben Sie den vereinbarten Anmeldenamen und Ihr Verzeichnispasswort direkt in CraftOS ein. Wählen Sie auch hier einen Gerätenamen und ergänzen Sie gegebenenfalls den App-Code.
- Mit „Firmenkonto anmelden“ öffnen Sie Ihre vorhandenen Zugehörigkeiten. Bei einem abgebrochenen oder abgelaufenen Vorgang öffnen Sie die Anmeldung neu. Auf gemeinsam genutzten Geräten melden Sie sich auch beim externen Dienst ab. Eine CraftOS-Abmeldung beendet nur die eigene CraftOS-Sitzung.

[Hinweise für die Verwaltung](../operations/EXTERNAL-IDENTITY.md)

## Authenticator-App und Passkeys

Wählen Sie nach der persönlichen Anmeldung **Sicherheit → Anmeldeverfahren verwalten**. Die lokalen Testkonten mit direktem Zugang bieten diese Einstellung nicht an.

1. Wählen Sie „App einrichten“, bestätigen Sie Ihr Passwort und öffnen Sie „Schlüssel anzeigen“. Übertragen Sie den Schlüssel vertraulich in Ihre Authenticator-App. Wählen Sie TOTP, sechs Ziffern, 30 Sekunden und SHA-1.
2. Geben Sie innerhalb von fünf Minuten den angezeigten App-Code ein. Erst mit „App bestätigen“ wird der zweite Faktor aktiv. Verwahren Sie den einmalig angezeigten Wiederherstellungscode getrennt vom Gerät und schließen Sie die Anzeige.
3. Verwenden Sie für jede weitere Anmeldung einen frischen App-Code. Ist ein Code bereits benutzt, warten Sie auf den nächsten. Prüfen Sie bei Problemen die automatische Uhrzeit auf dem Gerät.
4. Über „Passkey hinzufügen“ können Sie auf einer [freigeschalteten Adresse](../operations/LOCAL-BACKEND.md#anmeldesicherheit) bis zu zehn Passkeys je Konto einrichten. Wählen Sie einen erkennbaren Namen, bestätigen Sie Passwort und gegebenenfalls App-Code und folgen Sie der Geräteabfrage. Zur Anmeldung wählen Sie „Passkey verwenden“ und geben dem Gerät einen Namen. Bei aktiver App bleibt der App-Code auch hier erforderlich.

Vor dem Entfernen eines Passkeys dessen Bezeichnung prüfen. „App abschalten“ und das Entfernen eines Passkeys verlangen jeweils das Passwort und bei aktiver App einen neuen Code. Beim Ein- oder Abschalten der App und beim Entfernen eines Passkeys enden alle anderen Sitzungen und alle API-Zugänge. Löschen Sie entfernte Passkeys bei Bedarf auch aus Ihrem Passwortmanager.

Wenn die App verloren geht, wählen Sie „Zugang wiederherstellen“. Mit Benutzername, Passwort und Wiederherstellungscode können Sie alle Anmeldefaktoren zurücksetzen. Dabei werden auch alle Passkeys, Sitzungen und API-Zugänge ungültig. Melden Sie sich mit dem Passwort neu an und richten Sie die App wieder ein. Ohne Wiederherstellungscode gibt es hier keine Selbstbedienung. Lassen Sie das Konto im Zweifel sperren.

## Sitzungen und Geräteverlust

Unter **Sicherheit → Geräte und Sitzungen** zeigt „Sitzungen anzeigen“ die aktiven Zugänge des eigenen Kontos. Die aktuelle Sitzung trägt den Hinweis „Dieses Gerät“. Der Gerätename ist die bei der Anmeldung festgelegte Beschreibung.

- Eine Sitzung gilt 30 Minuten. Über „Sitzung verlängern“ erneuern Sie sie vor Ablauf um bis zu 30 Minuten ab jetzt. Spätestens zwölf Stunden nach der Anmeldung ist ein neuer Login nötig.
- „Abmelden“ auf einem anderen Gerät beendet nur dessen Sitzung. „Abmelden“ beim eigenen Zugang beendet die aktuelle Sitzung. Schließen des Tabs allein entfernt lediglich den lokalen Zugriff. Bei fehlender Bestätigung prüfen Sie die Liste von einem anderen Gerät.
- Bei Geräteverlust melden Sie sich auf einem anderen Gerät an, widerrufen alle betroffenen Sitzungen und prüfen auch die API-Zugänge. Bereits gelesene Daten verschwinden nicht aus fremden Kopien. Falls das Passwort offengelegt wurde, lassen Sie das Konto durch die Plattformverwaltung sperren. Die Sperre beendet alle Sitzungen und API-Zugänge. Diese bleiben auch nach einer erneuten Freigabe widerrufen.

## Lesezugang für eine Schnittstelle

Wählen Sie den Betrieb und öffnen Sie **Mandanten → API-Zugänge**. Geben Sie eine Bezeichnung und eine Gültigkeit von 1 bis 720 Stunden an. „Token ausstellen“ zeigt das Geheimnis genau einmal. Speichern Sie es ausschließlich im vorgesehenen geschützten Speicher der angebundenen Anwendung. Schließen Sie die Anzeige anschließend.

Der Zugang darf den Namen, die Kennung und den Stand dieses Mandanten lesen. Er darf weder Mitglieder noch Gesellschaften auflisten und keine Änderungen durchführen. Er ist unabhängig von der Sitzung, in der er erstellt wurde.

„Rotieren“ ersetzt den Wert sofort bei unverändertem Ablauf. Hinterlegen Sie den neuen Wert direkt bei der vorgesehenen Schnittstelle. „Widerrufen“ beendet den Zugang. Wird die zugehörige Mitgliedschaft beendet, kann der Zugang auch bei einem späteren Wiedereintritt keine Daten mehr abrufen.
