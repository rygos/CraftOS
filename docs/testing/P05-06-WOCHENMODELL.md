# P05-06 · Wochenmodell und Tagesauswertung

[Teil von #245](https://github.com/rygos/CraftOS/issues/245) · [M12, Zeilen 670–671 und 677–678](../project/feature-backlog/M12.json) · [Vorhandener Regelkern](P05-06-ZEITREGELN.md)

## Was der Kern prüft

Die [HR-Regeln](../../src/Modules/HumanResources/Infrastructure/WorkModelRules.cs) verlangen für Montag bis Sonntag je einen Sollwert in ganzen Minuten von 0 bis 1.440. Null ist ein ausdrückliches Soll. Für Arbeit, Fahrt und Pause ist jeweils eine Entscheidung zur Anrechnung erforderlich. Mindestens eine Zeitart muss zählen. Höchstzeit je Schicht und Mindestruhe werden in positiven ganzen Minuten angegeben. Es gibt keine voreingestellten Grenzwerte.

Eine Zuordnung gilt ab dem angegebenen Berliner Datum bis ausschließlich zum Enddatum. Ohne Enddatum bleibt sie offen. Eine zweite Zuordnung darf genau an der Grenze anschließen. Die [Auswahl](../../src/Modules/HumanResources/Infrastructure/WorkModelSelection.cs) ermittelt je Mandant, Gesellschaft, Person und Zuordnungs-ID zuerst die letzte Revision. Erst danach prüft sie Widerruf und Zeitraum. Die gespeicherte Profil-ID **und Revision** bestimmen die Regeln. Eine neue Profilrevision ändert bisherige Zuordnungen nicht. Das Beispiel wechselt am 11. Januar ausdrücklich von Revision 1 mit 110 Minuten Montagssoll zu Revision 2 mit 60 Minuten. Am 4. Januar bleiben es 110 Minuten.

Die [Tagesauswertung](../../src/Modules/TimeTracking/Domain/WorkingTimeDay.cs) erwartet alle den Berichtstag schneidenden wirksamen Schichten einer Person aus einer Gesellschaft. Beide Tagesgrenzen werden einzeln in Europe/Berlin bestimmt. Ist-Zeiten und Lücken innerhalb der Schichten werden an diesen Grenzen geteilt. Gemessen werden absolute Zeitspannen in 100-ns-Ticks ohne Rundung. Auftragszuordnungen erhöhen die Arbeitszeit nicht.

Das gewählte Soll gehört zum Wochentag des Berichts. Ohne eindeutiges Modell, bei einem am kurzen Zeitumstellungstag unerreichbaren Soll oder ohne Aktivität bleibt der Saldo offen. Eine tatsächlich erfasste, nicht angerechnete Pause ergibt dagegen ein belegtes Ist von null. Die Differenz ist anrechenbares Ist abzüglich Soll. Nur ihr positiver Anteil zählt als rechnerische Überstunden.

## Synthetische Prüffälle

Am 04.01.2027 enthält die Schicht 08:00–11:00 UTC 90 Minuten Arbeit, 30 Minuten Fahrt, 15 Minuten Pause und 45 Minuten Lücken. **Die Anrechnung bestimmt zugleich den Vergleich mit der Höchstzeit der ganzen Schicht.** Soll und Höchstzeit betragen jeweils 110 Minuten.

| Angerechnet | Ist | Differenz | Überstunden | Höchstzeitwarnung |
| --- | ---: | ---: | ---: | --- |
| Arbeit und Fahrt | 120 min | +10 min | 10 min | einmal |
| Arbeit und Pause | 105 min | −5 min | 0 min | keine |

- Eine Nachtschicht mit 110 Minuten vor und einem Tick nach Mitternacht liefert zwei Tagesanteile. Die Warnung bezieht sich in beiden Tagesansichten auf dieselbe ganze Schicht. Die Tagesgrenze erzeugt keine zweite Schicht und keine Ruhezeit.
- Unterschiedliche Regeln, eine Lücke oder eine mehrdeutige Zuordnung innerhalb der Schicht lassen die Schichtprüfung offen. Ein reiner Wechsel des Sollwerts beeinflusst die Warnungen nicht.
- Ruhe zählt zwischen tatsächlichem Ende und nächstem Beginn. Berühren sich zwei Schichten, ist die Ruhe null. Ohne bekanntes Vorgängerende ist die erste Ruhezeit ungeprüft.
- Der 05.01.2027 beginnt am 04.01. um 23:00 UTC. Vom Ende der früheren Schicht um 22:00 UTC bis 06:00 UTC sind es acht Stunden. Bei zehn geforderten Stunden entsteht genau eine Warnung. Um 08:00 UTC ist die Grenze erreicht. Ein um einen Tick später korrigiertes Vorgängerende unterschreitet sie wieder. Die frühere Arbeit fließt in keinen dieser Tageswerte ein.
- Am 28.03. und 31.10.2027 dauern die Berliner Tage 23 bzw. 25 Stunden. Die Stunde zwischen 00:30 und 01:30 UTC zählt an beiden Tagen genau 60 Minuten.

## Interne Versionsgrundlage einer Warnung

[Teilnachweis #289](https://github.com/rygos/CraftOS/issues/289) zu M12 L677–678. Die [Tagesauswertung](../../src/Modules/TimeTracking/Infrastructure/OwnWorkDay.cs) ermittelt die [Grundlage](../../src/Modules/TimeTracking/Infrastructure/WarningBasis.cs) zusammen mit der sichtbaren Warnung unter den gemeinsamen Personal- und Personensperren. Je tatsächlich ausgelöster Warnung werden intern folgende Werte verglichen.

- Mandant, Gesellschaft, Person, Schicht-ID, wirksame Version und gegebenenfalls die ID der genehmigten Korrektur.
- Warnart, UTC-Grenzen des geprüften Zeitraums, Ist- und Grenzwert in 100-ns-Ticks.
- Alle auf die **ganze Schicht** angewandten Zuordnungs- und Modell-IDs mit ihren festgelegten Revisionen in zeitlicher Reihenfolge. Maßgeblich sind der Berliner Starttag und der Tag des letzten enthaltenen Ticks. Eine Schicht bis genau Mitternacht enthält keinen Anteil des Folgetags.
- Nur bei Mindestruhe die unmittelbar vorherige Schicht mit ihrer wirksamen Version und gegebenenfalls Korrektur-ID. Deren Ende bestimmt den Ruhebeginn. Die Regeln stammen aus der aktuellen Schicht.

Die beiden Tagesansichten einer Nachtschicht ergeben dieselbe Grundlage. Die Abrufzeit, der Anzeigetext, das jeweilige Wochentagssoll und andere Warnungen gehen nicht in den Vergleich ein. Eine neue Modellrevision ohne geänderte Zuordnung bleibt wirkungslos. Sobald eine beteiligte Revision tatsächlich wechselt, ist die Grundlage neu, auch bei gleicher Dauer. Ohne Warnung entsteht kein Eintrag.

Die [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/WarningBasisTests.cs) decken unter anderem beide Berliner Zeitwechsel und eine Schicht bis einen Tick nach Mitternacht ab. Die [PostgreSQL-Prüfung](../../tests/integration/CraftOS.PostgreSql.Tests/WorkWarningChecks.cs) verwendet die echten HR- und Zeiterfassungsmigrationen sowie synthetische Mitgliedschaften und Organisationseinheiten. Die ältere Schicht endet mit einer Fahrt bis 13:00 UTC. Eine genehmigte Korrektur des Arbeitsendes von 12:30 auf 12:15 ändert nur die Grundlage der nachfolgenden Ruhezeitwarnung. Die acht Stunden Ruhe bis 21:00 UTC und die Höchstzeitwarnung der neuen Schicht bleiben gleich. Der [reguläre PostgreSQL-Lauf](../../tests/integration/CraftOS.PostgreSql.Tests/README.md) führt die Prüfung zusammen mit der Zeiterfassung aus.

Die Grundlage bleibt im Arbeitsspeicher. API, Anzeige und bestätigte Monatszeiten bleiben unverändert. Die Berechtigung zur Bearbeitung und deren Protokollierung sind noch zu entscheiden. [#245](https://github.com/rygos/CraftOS/issues/245) bleibt offen.

## Nachweis und Grenzen

[PR #259](https://github.com/rygos/CraftOS/pull/259) belegt den isolierten Kern in [CI 51182548781](https://github.com/rygos/CraftOS/actions/runs/51182548781) auf `9dec0a5f040391354b7f4d898d1b8698f5da3996`. Der folgende Laufzeittest gehört zur anschließenden Anbindung.

Nach dem Release-Build laufen [Profiltests](../../tests/unit/CraftOS.Host.Tests/WorkModelTests.cs), [Tagesfälle](../../tests/unit/CraftOS.Host.Tests/WorkingTimeDayTests.cs) und der [bisherige Regelkern](../../tests/unit/CraftOS.Host.Tests/WorkingTimeProjectionTests.cs) gemeinsam.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll \
  -class CraftOS.Host.Tests.WorkModelTests \
  -class CraftOS.Host.Tests.WorkingTimeDayTests \
  -class CraftOS.Host.Tests.WorkingTimeProjectionTests \
  -class CraftOS.Host.Tests.OwnWorkDayTests \
  -class CraftOS.Host.Tests.WarningBasisTests
```

Die [V1-Anbindung](../api/WOCHENMODELLE-V1.md) ergänzt [Projektionstests](../../tests/unit/CraftOS.Host.Tests/OwnWorkDayTests.cs), den [Hostfall](../../tests/integration/work_models_smoke.py) und den [Chromium-Fall](../../tests/e2e/work-models.spec.ts). Der reguläre [Hostlauf](../../tests/integration/host_smoke.py) führt die Fälle mit synthetischen Konten nach der Migration aus.

### Lokal geprüfte Anbindung

- PostgreSQL 18.7 mit dem echten Migrator und Host. Der Ausgangsstand [fb4bb1b1](https://github.com/rygos/CraftOS/commit/fb4bb1b185896993b8fb4b74a176269ce94664ab) enthielt eine gespeicherte Arbeitszeit von einem Tick. Nach [Upgrade](../operations/LOCAL-BACKEND.md#p05-06--wochenmodelle), zweitem Migratorlauf und erneutem Rollenbootstrap blieb die Aufzeichnung unverändert. Ohne ausdrückliche Zuordnung entstand kein Saldo.
- Der Host prüfte fehlende Einzelrechte, andere Mandanten und Gesellschaften, eine inaktive und eine fehlende eigene Verknüpfung. Von zwei konkurrierenden überlappenden Zuordnungen speicherte er genau eine. Die andere lieferte 409. Ein Widerruf ließ keine ältere Zuordnung wieder wirksam werden.
- Die Prüfung des Vorgängerendes reagierte erst nach genehmigter Zeitkorrektur auf den zusätzlichen Tick. Bei einem Wechsel der Anrechnungsregeln über Mitternacht blieb die Schichtprüfung offen. Beide Zeitumstellungen und ein positives Ist bei Soll null waren nachvollziehbar.
- Nach Freigabe der tatsächlichen Monatszeiten für Mai 2025 änderte eine ausdrückliche Zuordnungskorrektur das anrechenbare Ist am 5. Mai von 120 auf 105 Minuten. Der aktuelle Monatsbericht und die bestätigten Versionen blieben gleich.
- Der [Bedienweg](../user/WOCHENMODELLE.md) lief mit zwei getrennten Sitzungen und Chromium 156. Die persönliche Ansicht verwendete 390 Pixel Breite und eine abweichende Browserzeitzone. Der Test für den 18. Januar 2027 prüfte Tastaturbedienung, beide Anrechnungsvarianten, die Version vor und nach ausdrücklicher Korrektur und den offenen Saldo nach Widerruf.
- Ein vollständiger Datenbankabzug wurde mit `pg_restore` in einer getrennten leeren Datenbank mit den vorgesehenen Datenbankrechten wiederhergestellt. Im Testbestand blieben sieben Profil- und 16 Zuordnungsrevisionen erhalten. Nach erneutem Migratorlauf meldete der Host Bereitschaft. Die ursprüngliche Aufzeichnung, die feste Profilrevision und die Ruhezeitwarnung am 5. Januar waren erneut lesbar. Der [reguläre Wiederanlauftest](../../tests/integration/recovery_smoke.py) prüft beide Tabellen im Gesamtabzug.

Die Prüfwerte sind synthetisch und keine Empfehlung für betriebliche Grenzwerte. Es gibt keine fachliche oder rechtliche Freigabe, keine Zeitkontobuchung und keine Änderung bestätigter Monatswerte. Die Gesamtbewertung von P05-06 bleibt gesondert.
