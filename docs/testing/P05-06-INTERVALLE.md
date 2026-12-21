# P05-06 · Teilprüfung der Zeitintervalle

[Issue #167](https://github.com/rygos/CraftOS/issues/167) · [Backlog](../project/BACKLOG.md#p05-06) · [M12](../project/feature-backlog/M12.json) · [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/TimeTrackingTests.cs)

Die [Intervallprüfung](../../src/Modules/TimeTracking/Domain/ShiftIntervals.cs) erhält die Grenzen einer Schicht und die Abschnitte einer Person. Der Aufrufer muss die Daten bereits nach Gesellschaft, Person und Schicht getrennt haben.

- **REQ-M12-L668** · Arbeit, Fahrt und Pause teilen sich eine Zeitspur. Auftragszeiten laufen auf einer zweiten Spur und erhöhen die Arbeitszeit nicht. Im synthetischen Vierstundenbeispiel ergeben sich 195 Minuten Arbeit, 30 Minuten Fahrt und 15 Minuten Pause. Die 75 Minuten Auftragszeit stehen separat.
- **REQ-M12-L670** · Jeder Abschnitt muss vollständig in der Schicht liegen. Auch teilweise außerhalb liegende Pausen werden abgewiesen. Lücken zählen für keine Zeitart.
- **REQ-M12-L677** · Der Beginn gehört zum Intervall, das Ende ist ausgeschlossen. Innerhalb einer Spur sind angrenzende Abschnitte zulässig, Überlappungen und nicht positive Dauern ungültig. Maßgeblich sind die absoluten Zeitpunkte mit angegebenem UTC-Versatz, auch über Mitternacht und bei der Zeitumstellung.

**P05-06 bleibt offen.** Die Summen beschreiben erfasste Dauer. Zuordnung und Berechtigung für konkrete Aufträge, Arbeitszeitmodelle, Anrechnung, Überstunden, Regelwarnungen, Erfassungswege und Speicherung bleiben außerhalb dieser Teilprüfung.
