# P05-09 · Interne Monatsübergabe

[Issue #299](https://github.com/rygos/CraftOS/issues/299) · [REQ-M12-L679](../project/feature-backlog/M12.json#L74) · [Vertrag](../api/MONATSUEBERGABE-V1.md) · [Bedienung](../user/MONATSUEBERGABE.md)

Die [In-Memory-Prüfung](P05-09-TESTEMPFAENGER.md) bleibt als Referenz für
Felder und Rechengenauigkeit erhalten. Für die Persistenz verwenden die
folgenden Prüfungen getrennte PostgreSQL-Schemas und echte Empfangsbelege.
[REQ-M12-L679](P05-09-ACCEPTANCE.md) ist für die getrennten internen
Empfängerstände technisch nachgewiesen. P05-09, P12-10 und P15-04 bleiben fachlich offen. Es gibt keine automatische
Entgeltberechnung, Zahlung, Rechnung oder Bestätigung von Projekt-Istwerten.

## Reproduzieren

Nach [Release-Build und lokaler Einrichtung](../operations/LOCAL-BACKEND.md)
im Repository-Stamm mit ausschließlich synthetischen Konten ausführen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll
bash tests/integration/CraftOS.PostgreSql.Tests/run-podman.sh
python3 tests/integration/host_smoke.py --browser --providers --recovery
```

| Prüfung | Erwartete Beobachtung |
| --- | --- |
| [Versiegelung](../../tests/unit/CraftOS.Host.Tests/ProjectionSealingTests.cs) | Eine andere Schlüsselreihenfolge in JSON bleibt gültig. Änderung von Inhalt, Version, Ziel, Umfang oder Prüfsumme sperrt die Weitergabe. |
| [Empfänger](../../tests/unit/CraftOS.Host.Tests/PeriodRecipientTests.cs) | Genaue Feldlisten, keine Fremddaten, ungültige Zuordnungen und doppelte Positionen abweisen. Drei Sekunden ergeben 30.000.000 Ticks. Nur der Vergleich in Dezimalstunden rundet einmal auf sechs Stellen zur geraden Endziffer und ergibt 0,000833 statt der Summe 0,000834 aus einzeln gerundeten Werten. |
| [Upgrade und Zustellung](../../tests/integration/CraftOS.PostgreSql.Tests/PeriodDeliveryChecks.cs) | Ein beschädigter Altstand rollt die gesamte Aufbereitung zurück. Ein Ausfall beim zweiten Auftrag verhindert die Entscheidung. Fällt die Antwort nach dem Empfang aus, zeigt eine neue Zustellung nach Ablauf des Versuchs wieder denselben Beleg. Eine beschädigte Prüfsumme isoliert genau den betroffenen Auftrag. Die andere Gegenstelle bleibt nutzbar. |
| [Empfang](../../tests/integration/CraftOS.PostgreSql.Tests/PeriodReceiverChecks.cs) | Acht parallele Sitzungen je Ziel ergeben je einen Beleg. Ein fehlender Vorgänger, geänderte Nutzdaten, fremder Umfang und ein gesperrter Einsatzort verhindern die Übernahme. Ein leerer Nachfolger ersetzt den aktiven Stand. Eine Wiederholung des alten Stands reaktiviert ihn nicht. |
| [Echter Host](../../tests/integration/period_handoffs_smoke.py) | Bei 120 Minuten Arbeit stehen 75 Minuten für zwei Projekte verschiedener Kunden und davon 45 abrechenbare Minuten in der Prüfbasis. Ein einzelner gesperrter Einsatzort sperrt die gesamte Projektübergabe. Ein späterer Fahrt-Tick ändert keine Zuordnung. Beide Belege sind unabhängig. Rechteentzug, konkurrierender Niederlassungswechsel und geänderte Einsatzortsicht gelten auch vor einer Wiederholung. Eine Kontosperre während der Wartezeit auf die Empfangsserie darf die Prüfung und das Speichern des Belegs nicht trennen. |
| [Browser](../../tests/e2e/period-handoffs.spec.ts) | Ein Konto ohne Zugriff auf eigene Zeiten übernimmt beide Ziele getrennt. Eine auf zwei Zeilen gekürzte erste Testseite erzwingt echte Folgeabrufe. Neuladen behält deren Cursor. Tastatur, 390 Pixel Breite, Berliner Uhrzeit und Barrierefreiheit prüfen. |
| [Wiederherstellung](../../tests/integration/recovery_smoke.py) | Vollständigen Stand mit Projektionen, Aufträgen, Versuchen, Quittungen und beiden Empfangsschemas vergleichen. Personenbezogene Zeiten und Empfangsbelege bleiben aus der Einzelmandanten-Bereitstellung ausgeschlossen. |
| [Prozessabbruch und erneute Zustellung](../../tests/integration/period_recovery_smoke.py) | In einer separaten Kopie wird der Host nach beiden Eingängen und direkt vor den beiden Quittungen gestoppt. `pg_dump` und `pg_restore` übertragen die unbestätigten Versuche in eine zweite Testdatenbank. Nach persönlicher Anmeldung müssen vier bisherige Belege identisch bleiben. Eine neue Zustellung nach Fristablauf bestätigt beide ursprünglichen Belege und zählt eine Stunde einmal. |

Mit einer zusätzlich aktivierten synthetischen persönlichen Sitzung werden
Anmeldungswechsel während echter Datenbanksperren geprüft. Der während
der Sperrwartezeit entwertete Anmeldekontext darf keinen sichtbaren Abschluss
melden. Die Konten bleiben aktiv. Die letzte Sitzungsprüfung ist der
Autorisierungszeitpunkt, keine über den unabhängigen Commit gehaltene
Sitzungssperre (vgl. [Vertrag](../api/MONATSUEBERGABE-V1.md#berechtigung-und-umfang)).
Eine frische Sitzung kann denselben Auftrag nach Ablauf einer
Versuchsfrist wieder übernehmen. Empfangsposition, Beleg und Quittung
werden dabei jeweils nur einmal gespeichert.

## Stichtag und Betrieb

Maßgeblich ist der abgeschlossene Monat in der Zeitzone Europe/Berlin.
Sommerzeitgrenzen und 100-ns-Ticks bleiben erhalten. Bei einem über Mitternacht
reichenden Abschnitt mit einem Tick vor und einem Tick nach der Grenze gehört
jeweils ein Tick zum betreffenden Monat.

Beim [Upgrade](../../src/Modules/TimeTracking/Infrastructure/PeriodProjectionUpgrade.cs)
nimmt nur der Migrator als Schemaeigentümer zulässige ältere Quellen einzeln
in Bearbeitung. Er prüft die gespeicherten Abschnitte, Zuordnungen, Berichte,
Quellschlüssel und Vorgänger. Er bereitet offene, weiterhin entscheidbare
Stände vor und legt Aufträge nur für die bereits bestätigten Stände an.
Die zeitweiligen Richtlinien entstehen und verschwinden in derselben
Transaktion. Ein Fehler erhält die Markierung der ausstehenden Übernahme und
sperrt die Bereitschaft. Nach Prüfung des Altstands den Migrator erneut ausführen.
Die Laufzeitrolle erhält keine Quellleserechte.

Nach einer Wiederherstellung sind die Rechteprüfungen, die Bereitschaft und die
Belege beider Empfänger zu prüfen. Bei einem Empfänger-Commit ohne Rückmeldung
erneut dieselbe Nachricht zustellen. Es dürfen weder neue Werte noch ein zweiter
Beleg für dieselbe Freigabe entstehen. Ein fehlender Vorgänger oder eine
geänderte Zuständigkeit erfordert eine berechtigte fachliche Klärung.
Die Regel der beidseitigen Freigabe innerhalb derselben Gesellschaft ist
in [#348](https://github.com/rygos/CraftOS/issues/348) freigegeben;
Umsetzung und Abnahme bleiben offen.

Auf der zweiten wiederhergestellten Datenbank prüft der
[Wechselversuch](../../tests/integration/period_recovery_smoke.py) zwei
bestätigte Fassungen. Lohn hat die erste erhalten, Projekt noch nicht. Nach
dem Wechsel beider Personen bleibt die alte Freigabe über beide Eingänge
unsichtbar. Lohn kann die zweite Version genau einmal übernehmen. Projekt
erhält `409` und keinen Beleg. Der [Wiederanlauf](../operations/RECOVERY.md#ausstehender-vorgänger-nach-einem-niederlassungswechsel)
bleibt dort bis zur berechtigten fachlichen Klärung offen.

## Gleichzeitiger Abruf von mobilem Auftrag und Projektübergabe

Eine mobile Auftragsabfrage hält die gemeinsame Plansperre, bevor sie die
Personalsperre benötigt. Die Projektübergabe prüft die Person zuerst. Wenn
ein Personalwechsel und eine Planänderung auf beide exklusiven Sperren
warten, können sich die beiden Leser über getrennte Verbindungen blockieren.

1. Dieselbe Person und denselben Plan für beide Abfragen verwenden.
   Den mobilen Abruf nach dem Lesen des Plans vor der Personalprüfung
   anhalten. Die Projektliste bis zur Personalsperre laufen lassen.
2. Je einen exklusiven Schreiber für Plan und Personal einreihen. Beide
   schreiben hier keine Daten und beenden ihre Transaktion nach Sperrerhalt.
   Die zwei Leser fortsetzen und die vier Wartebeziehungen in PostgreSQL prüfen.
3. Die Projektübergabe gibt bei `55P03` ihre Sperren frei und prüft erneut.
   Beide Abrufe müssen im beschriebenen Versuch erfolgreich sein.
   Ein anschließender Abruf darf keine neuen Versuche oder Belege erzeugen.

Die automatischen PostgreSQL-Prüfungen halten die Plansperre über das
lokale Zeitlimit hinaus. Sie prüfen außerdem einen Abbruch innerhalb der
zweiten Sichtprüfung einer Liste. Bereits ermittelte Zeilen und die
Berechtigungen dieses Durchlaufs dürfen nicht weiterverwendet werden.
