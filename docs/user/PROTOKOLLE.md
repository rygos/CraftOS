# Protokolle prüfen

Die Protokolle erscheinen nur mit der jeweiligen Verwaltungsberechtigung. Für einen Betrieb öffnen Sie **Mandanten**, für kontenübergreifende Ereignisse **Sicherheit**.

## Wer hat Rechte geändert?

1. Wählen Sie den Betrieb und öffnen Sie **Mandanten → Mandantenprotokoll**. Prüfen Sie die angezeigte Mandanten-ID.
2. Wählen Sie **Rollen und Rechte**. Der neueste Eintrag steht oben. Er enthält Uhrzeit in UTC, Stand, ausführendes Konto und Ziel.
3. Vergleichen Sie bei einer Zuweisung die Ziel-ID mit der Konto-ID des Mitglieds. Kontrollieren Sie die Mitgliedschaft, die Rollen und die direkt erlaubten oder ausgeschlossenen Aktionen. Eine neue Mitgliedschaft hat eine eigene ID.
4. Über **Änderungen** können Sie separat prüfen, wann ein Mitglied hinzugefügt wurde oder wer eine Gesellschaft geändert hat.

## Wurde ein Zugriff abgelehnt?

Die Plattformverwaltung öffnet **Sicherheit → Sicherheitsprotokoll** und wählt **Anmeldungen und Zugänge**. Der Eintrag nennt das Konto und unterscheidet fehlende Berechtigung, Netzsperre und eine überschrittene API-Freigabe. Unter **Benutzerkonten** finden Sie zum Beispiel Sperrungen. **Netzregeln** zeigt den Stand einer Regeländerung. Die Netzlisten selbst sehen Sie in der zuständigen Verwaltung.

Nutzen Sie **Ältere Einträge** und **Neuere Einträge** zum Blättern. **Neueste anzeigen** lädt den aktuellen Stand. Ist die Seite abgelaufen, öffnen Sie das Protokoll erneut. Behandeln Sie die IDs vertraulich.

[Aktionen, Aufbewahrung und Grenzen](../api/AUDIT-V1.md)
