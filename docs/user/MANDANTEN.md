# Mandanten verwalten

Die [lokale Web-App](../operations/LOCAL-WEB.md) erlaubt die Arbeit mit synthetischen Testkonten. Verwenden Sie keine echten Betriebs- oder Personendaten. Ein Mandant grenzt Daten voneinander ab. Er ist weder eine Gesellschaft noch ein Benutzerkonto.

Über „Mein Profil“ gelangen Sie zu den [persönlichen Einstellungen](BENUTZER.md). Verwenden Sie für die Aufnahme eines Mitglieds die ID eines aktiven Benutzerkontos.

Im ausgewählten Mandanten führt **Artikelstamm** zu [Artikeln, Varianten und Ersatzteilen](ARTIKEL.md).

## Ersten Betrieb einrichten

1. Auf der Statusseite „Zum Arbeitsbereich“ öffnen. „Bereit“ zeigt den technischen Zustand, keine Anmeldung.
2. Mit dem [eigenen Konto anmelden](ANMELDUNG.md) oder den von der lokalen Entwicklung bereitgestellten Testzugang in „Lokaler Zugang“ eingeben und „Verbinden“ wählen. „Meine Konto-ID“ ist die Kennung für Mitgliedschaften. Geben Sie nur die ID weiter, nie den Zugang selbst.
3. Unter „Neuer Mandant“ einen Anzeigenamen eingeben und „Mandant anlegen“ wählen. Die Ansicht zeigt die neue Mandanten-ID und Stand 1 an. Das anlegende Konto verwaltet den Mandanten. Unter „Anzeigename“ lässt sich der Name ändern. „Name speichern“ übernimmt die Änderung.
4. Wählen Sie unter „Meine Mandanten“ oder oben bei „Aktiver Mandant“ den Namen des Betriebs. Bei gleichen Namen steht zusätzlich das Ende der Kennung am Namen. „Weitere Mandanten“ lädt bei Bedarf die nächste Seite. Ein Wechsel öffnet die [Übersicht](DASHBOARD.md). „Mandanten“ in der Navigation führt zu Verwaltung und Mitgliedschaften. „Mandant wechseln“ hebt die Auswahl auf.

## Lesezugriff vergeben und zurücknehmen

### Noch kein Anmeldekonto?

Öffnen Sie in der Mandantenverwaltung den Bereich „Anmeldebenutzer anlegen“. Wenn Sie die gesonderte Plattformberechtigung besitzen, wählen Sie „Neues Anmeldekonto vorbereiten“ und folgen Sie der Anleitung [Plattformkonten verwalten](BENUTZER.md#plattformkonten-verwalten). Andernfalls bitten Sie die zuständige Plattformverwaltung um ein Konto und dessen Konto-ID. Das Anlegen eines Mandanten erteilt keine Plattformberechtigung.

Nur wer den Mandanten verwalten darf, nimmt ein Konto mit Status „Aktiv“ ausdrücklich als Mitglied auf, auch schon vor der Erstaktivierung. Die Plattformverwaltung stellt den einmaligen Aktivierungscode aus; die vorgesehene Person aktiviert ihr Konto selbst. Die Kontoaktivierung ermöglicht die Anmeldung, erteilt aber keine Mitgliedschaft. Mitgliedschaft, Rollen, Gesellschaftsfreigaben und die Verknüpfung mit einem Mitarbeiterdatensatz sind getrennte Schritte.

### Ein vorhandenes Anmeldekonto aufnehmen

In der lokalen Testumgebung das zweite Konto in einem getrennten Browserprofil verbinden. Dessen Konto-ID im ersten Profil unter „Konto-ID des neuen Mitglieds“ einsetzen und „Mitglied hinzufügen“ wählen. Im zweiten Profil „Aktualisieren“ wählen und den freigegebenen Betrieb öffnen. Ohne weitere Rechte darf dieses Konto den Namen lesen, aber weder Mitglieder einsehen noch Änderungen vornehmen.

Über [Rollen und Rechte](RECHTE.md) können Sie das Umbenennen des Mandanten und das Bearbeiten von Gruppen einzeln freigeben.

Um das Recht zurückzunehmen, im ersten Profil das betreffende Mitglied anhand der Konto-ID und, soweit angezeigt, des Anzeigenamens und Benutzernamens prüfen. Beim richtigen Mitglied „Entfernen“ wählen. Das eigene Verwaltungskonto kann nicht entfernt werden. Der Entzug gilt bei der nächsten Anfrage. Bereits angezeigte Inhalte verschwinden im anderen Profil nach „Aktualisieren“, nicht per Fernlöschung.

Über „Unternehmensstruktur“ können Sie [Gesellschaften und Niederlassungen verwalten](ORGANISATION.md). Das Aufnehmen eines Mitglieds schaltet keine Gesellschaft frei.

## Wenn etwas nicht klappt

- Kein Mandant in der Liste: Konto-ID und Zuordnung prüfen lassen oder selbst einen Mandanten anlegen.
- Änderungskonflikt: „Aktualisieren“, Stand prüfen und erst dann erneut bearbeiten. Nach einer unterbrochenen Anlage zuerst die Liste prüfen; nicht blind einen weiteren Betrieb anlegen.
- Zugang abgelaufen: lokale Testzugänge erneuern lassen und neu verbinden. Eine Erneuerung betrifft beide Konten, ihre IDs bleiben gleich.
- „Abmelden“ entfernt die aktuelle Ansicht und den Zugang aus dem Anwendungsspeicher dieses Tabs. Es widerruft nicht die Testdatei. Keine Passwörter im Browser speichern. Diese Testanmeldung ist nicht für den Produktivbetrieb vorgesehen.
