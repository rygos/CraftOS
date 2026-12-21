# Plantafel · HTTP-Vertrag v1

Die Plantafel verwendet die [Kalenderrouten](KALENDER-V1.md) unter `/api/v1/tenants/{tenantId}/scheduling/companies/{companyId}/appointments`. Der Einstieg in der Navigation erfordert `scheduling.dispatch.read`. `scheduling.dispatch.central` erweitert den erlaubten Standortbereich auf alle Niederlassungen der jeweiligen Gesellschaft. Ohne dieses Zusatzrecht gilt der Standort der aktiven, mit der Mitgliedschaft verbundenen Person. Nur freigegebene Personal- und Einsatzorte erscheinen in den Listen. Für eigene Termine gelten weiterhin der persönliche Kalender und die private Sicht. Übergreifende Betriebseinträge setzen das Betriebskalenderrecht voraus.

GET mit `from` und `days` liefert die jeweiligen Intervalle ab Berliner Mitternacht. Der Montag eröffnet die Woche. GET `/{id}` liest eine einzelne aktuelle Belegung. Ein privater Fremdeintrag ist über seinen Schlüssel nicht auflösbar.

POST `/{id}/move` nimmt `revision`, `day`, `at` sowie die Zielwerte `branchId` und `employeeId` entgegen. Zeitangaben sind ein ISO-Datum und eine Berliner Uhrzeit HH:mm. Eine leere Personalzuordnung bedeutet Betriebskalender und erfordert dessen Schreibrecht. Der Server erhält die Dauer und Ursprungszeitzone. Verdeckte Ausgangswerte und Kundendaten kommen aus der gespeicherten Fassung. Übermittelte Zusatzfelder werden abgewiesen.

Eine erfolgreiche Verschiebung liefert die neue Fassung. Der Client übernimmt keine unbestätigten Koordinaten. 400 sperrt unzulässige Zeit- und Zielwerte. 403 gilt bei fehlender Befugnis und 404 bei einer unsichtbaren Ausgangsbelegung. Bei 409 lädt die Oberfläche den gültigen Stand erneut. Gleichzeitige Eingaben besitzen nur einen zulässigen Nachfolger.

[Anleitung](../user/PLANTAFEL.md) · [Wiederherstellung](../operations/RECOVERY.md) · [Prüfprotokoll](../testing/P05-03-ACCEPTANCE.md)
