# P05-09 · Zwei lokale Testempfänger für denselben Monatsstand

[Issue #272](https://github.com/rygos/CraftOS/issues/272) belegt einen Teil von
[REQ-M12-L679](../project/feature-backlog/M12.json#L74).
**L679 und P05-09 bleiben offen.** Die [Monatsfreigabe](P05-09-MONATSZEITEN.md) bleibt unverändert.
Die Prüfung läuft mit synthetischen Daten im Speicher, ohne Datenbank, Anmeldung oder Netz.

## Ausführen

Nach dem [Release-Build](../operations/LOCAL-BACKEND.md) im Repository-Stamm ausführen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.PeriodHandoffTests
```

Die [Tests](../../tests/unit/CraftOS.Host.Tests/PeriodHandoffTests.cs) bilden mit
[Clip und Snapshot](../../src/Modules/TimeTracking/Infrastructure/PeriodRules.cs) die
tatsächlichen Quell- und Berichtsformate eines geschlossenen Berliner Monats.
Sie stellen Einreichung und Entscheidung aus synthetischen Datensätzen zusammen.
Der [interne Abgleich](../../src/Modules/TimeTracking/Infrastructure/PeriodHandoff.cs)
prüft Empfänger, Mandant, Gesellschaft, Person, Monat, ID, Version, Vorgänger und Quellschlüssel.
Er vergleicht die im Monatsstand enthaltenen Abschnitte erneut mit dem Bericht.
Offene, abgelehnte, zurückgenommene, überholte oder widersprüchliche Einreichungen
liefern keine Projektion. Die Tests geben den zulässigen Bereich getrennt vor.
Eine echte Berechtigungsprüfung am Host ist damit noch offen.

## Daten und Ergebnisse

Beide Empfänger erhalten dieselbe Referenz aus Einreichungs-ID, Monat, Version und
vorheriger genehmigter ID. Die Testempfänger arbeiten je Person getrennt.
Personenkennungen, Korrekturgründe und Entscheidungsdaten verlassen die lokale Prüfung nicht.

| Empfänger | Zusätzliche Felder | Januar 2027 |
| --- | --- | --- |
| Lohnbasis | Ticks je Zeitart und Lücken | 120 Minuten Arbeit, 15 Minuten Fahrt, 15 Minuten Pause und 5 Minuten Lücken. Keine Festlegung, welche Anteile vergütet werden. |
| Projektbasis | Zuordnungs-ID, Projekt-ID und -revision, Aufgaben-ID, Abrechenbarkeit und Ticks | 75 Minuten innerhalb der Arbeit, davon 45 abrechenbar und 30 nicht abrechenbar. Die Arbeit bleibt bei 120 Minuten. |

Die [Monatsquelle](../../src/Modules/TimeTracking/Infrastructure/PeriodState.cs) enthält
nur die Zuordnungs-ID und die auf den Monat begrenzten Zeitpunkte je Aufzeichnung.
Die Tests stellen die zugehörigen [unveränderlichen Zuordnungen](../../src/Modules/TimeTracking/Infrastructure/AllocationModel.cs)
separat bereit. Eine fehlende Zuordnung, ein nicht freigegebenes Projekt oder ein
abweichendes Zeitfenster verhindert die gesamte Projektantwort. Aktuelle Projektpläne
und später erfasste Zeiten ergänzen keinen früheren Monatsstand.

- **Präzision.** Ein über die Monatsgrenze reichender Abschnitt mit einem Tick auf jeder
  Seite trägt genau einen Tick zum Januar bei. Drei Sekunden ergeben 30.000.000 Ticks.
  Nur die Vergleichsrechnung im Test rundet Dezimalstunden auf sechs Stellen zur geraden
  Endziffer bei Gleichstand. Einmal nach Addition ergibt sich 0,000833 h, einzeln gerundet
  und dann addiert 0,000834 h. Die Übergabedaten selbst bleiben ungerundet.
- **Wiederholung.** Die Einreichungs-ID ist je isoliertem Empfänger der Schlüssel.
  Identische Wiederholung erzeugt keinen zweiten Beleg. Geänderter Inhalt mit derselben
  ID führt zum Konflikt. Bei Ausfall des Projektempfängers bleibt dessen Eingang leer,
  während die Lohnbasis erneut bestätigt werden kann.
- **Folgestand.** Version 3 mit Verweis auf Version 1 darf nach einer zwischenzeitlich
  abgelehnten oder zurückgenommenen Einreichung auch leer sein. Die alte Referenz bleibt lesbar. Ein erneuter Empfang der
  alten Version addiert keine Zeiten. Ohne passenden Vorgänger lehnt der Testempfänger ab.

## Vor einer tatsächlichen Übergabe

Der Host darf [Monatsquellen schreiben, aber nicht auslesen](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222190159_MonthlyPeriods.cs#L165).
Es gibt keinen neuen Zugriff, Host-Endpunkt, externen Aufruf oder produktiven Zustellauftrag.
Für [P12-10](../project/BACKLOG.md#p12-10) und [P15-04](../project/BACKLOG.md#p15-04)
sind die Empfänger, getrennte Zugriffswege, Personenbezug, Stichtag, Korrekturen,
Vergütungs- und Rundungsregeln sowie der Abgleich mit bereits bestätigten
[Projektwerten](../../src/Modules/Projects/Contracts/ProjectWork.cs) fachlich zu klären.
Die zulässige Projektion aus der geschützten Quelle bedarf einer eigenen Freigabe.
Für die spätere [Outbox](../adr/0004-transaktionale-outbox.md) bleiben atomare
Zustellaufträge je Empfänger, dauerhaft wiederholsichere Verarbeitung, Wiederherstellung
und echte Gegenproben beider Systeme offen. Keine Lohn-, Projekt-Ist- oder Rechnungsbuchung.

Der [Persistenztest mit getrennten Gegenstellen](P05-09-MONATSUEBERGABE.md) ergänzt diesen früheren Referenzstand.
