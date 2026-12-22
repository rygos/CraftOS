# P05-06 · Teilprüfung der Zeitintervalle

[Issue #167](https://github.com/rygos/CraftOS/issues/167) · [Backlog](../project/BACKLOG.md#p05-06) · [M12](../project/feature-backlog/M12.json) · [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/TimeTrackingTests.cs)

Die [Intervallprüfung](../../src/Modules/TimeTracking/Domain/ShiftIntervals.cs) erhält die Grenzen einer Schicht und die Abschnitte einer Person. Der Aufrufer muss die Daten bereits nach Gesellschaft, Person und Schicht getrennt haben.

- **REQ-M12-L668** · Arbeit, Fahrt und Pause teilen sich eine Zeitspur. Auftragszeiten laufen auf einer zweiten Spur und erhöhen die Arbeitszeit nicht. Im synthetischen Vierstundenbeispiel ergeben sich 195 Minuten Arbeit, 30 Minuten Fahrt und 15 Minuten Pause. Die 75 Minuten Auftragszeit stehen separat.
- **REQ-M12-L670** · Jeder Abschnitt muss vollständig in der Schicht liegen. Auch teilweise außerhalb liegende Pausen werden abgewiesen. Lücken zählen für keine Zeitart.
- **REQ-M12-L677** · Der Beginn gehört zum Intervall, das Ende ist ausgeschlossen. Innerhalb einer Spur sind angrenzende Abschnitte zulässig, Überlappungen und nicht positive Dauern ungültig. Maßgeblich sind die absoluten Zeitpunkte mit angegebenem UTC-Versatz, auch über Mitternacht und bei der Zeitumstellung.

**P05-06 bleibt offen.** Die Summen beschreiben erfasste Dauer. Zuordnung und Berechtigung für konkrete Aufträge, Arbeitszeitmodelle, Anrechnung, Überstunden, Regelwarnungen und weitere Erfassungswege bleiben außerhalb dieser Teilprüfung.

## Teilprüfung der Speicherung · [#169](https://github.com/rygos/CraftOS/issues/169)

Die [Modulmigration](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261221212611_InitialTimeTracking.cs) legt `timesheet` und `time_entry` im Schema `time_tracking` an. EF führt dort das Journal `__ef_migrations_history`. Mandant, Gesellschaft, Person und Aufzeichnungs-ID bilden den gemeinsamen Schlüssel. Die Position unterscheidet die Abschnitte einer Aufzeichnung. UTC-Ticks als `bigint` erhalten die 100-ns-Auflösung der Domäne. Der ursprüngliche Ortszeitversatz wird nicht gespeichert.

Die [Komponententests](../../tests/unit/CraftOS.Host.Tests/TimeTrackingPersistenceTests.cs) prüfen vollständige Schlüssel, eine unveränderliche Eingabekopie und die Intervallregeln. Mindestens ein Abschnitt aus Arbeit, Fahrt oder Pause ist erforderlich. Die Auftragszeit bleibt ausgeschlossen. Die Prüfung gilt innerhalb einer Aufzeichnung.

Der [PostgreSQL-Test](../../tests/integration/CraftOS.PostgreSql.Tests/TimeTrackingChecks.cs) läuft über den [isolierten Runner](../../tests/integration/CraftOS.PostgreSql.Tests/README.md). Er wendet die Migration vor und nach dem Schreiben synthetischer Daten an. Beim erneuten Lesen bleiben zehn Minuten Arbeit und ein Tick Fahrt über Mitternacht sowie eine Stunde von 02:30 +02:00 bis 02:30 +01:00 exakt erhalten. Gleiche IDs in verschiedenen Geltungsbereichen bleiben getrennt. Ein doppelter Schlüssel und der Abbruch einer Transaktion lassen die bereits bestätigten Daten unverändert.

Die erste Migration erzwingt RLS ohne Laufzeitfreigaben. Der damalige isolierte Test mit dem lokalen PostgreSQL-Administrator belegt keine Laufzeitrechte. Es gibt keine Rückmigration, die Aufzeichnungen löscht.

## Eigenerfassung im Web und über die API · [#217](https://github.com/rygos/CraftOS/issues/217)

Die [zweite Migration](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222100712_OwnTimesheets.cs) ergänzt Anfragekennungen und die begrenzten Richtlinien für die Laufzeit. Die [Prüfung der Eigenerfassung](P05-06-EIGENERFASSUNG.md) verbindet die Intervall- und Speicherebene mit der aktuellen aktiven Personalzuordnung. Sie umfasst die drei eigenen Zeitarten, gleichzeitige Wiederholungen und Überschneidungen zwischen Aufzeichnungen. Die Auftragszeit der zweiten Spur bleibt eine isolierte Domänenprüfung.
