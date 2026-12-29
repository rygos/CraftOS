# Vorschlag für vier Wochen SHK-Parallelbetrieb

**Planungsstand · nicht ausgeführt · keine Installations-, Daten- oder Betriebsfreigabe.**
Die Altsoftware bleibt für sämtliche Entscheidungen und Buchungen führend.
CraftOS läuft getrennt und persistent. Nur manuell vergleichen. Keine automatische
Übertragung zwischen Systemen, keine externen Nachrichten, echten Rechnungen
oder verbindlichen Angebote aus CraftOS. Keine Wirkung auf reale Bestände,
Buchhaltung, Lohn, Abrechnung oder Rechte betroffener Personen.
Für den exakten Vergleich können isolierte Schattenbuchungen oder Entwürfe
in der CraftOS-Testinstanz nötig sein. Sie erfordern eine spätere ausdrückliche
Freigabe für den jeweiligen Pilotumfang und dürfen das führende System nicht verändern.

## Startentscheidung nach P06

Am [Projektstand](../project/CURRENT-STATUS.md) `b481d34` sind 8 von 12
P05-Paketen technisch vollständig und 0 von 17 P06-Paketen formal abgenommen.
Der durchgängige Geräte- und Büroabgleich steht aus. Der Pilot bleibt gesperrt.

Für jede Voraussetzung hält die Pilotleitung Stand, Belegverweis, prüfende
Funktion und Entscheidung fest. Bei fehlendem Nachweis bleibt der Start gesperrt.

- Vollständige [P06-Abnahme](../project/P06-MEILENSTEIN.md) einschließlich
  physischer Geräte, Offline-Verlauf und Büroabgleich in der
  [Abnahmematrix](ACCEPTANCE-MATRIX.md) belegen. Das
  [Geräteprüfblatt](P06-17-GERAETEPRUEFUNG.md)
  beschreibt den Ablauf. Erst danach den konkreten Piloten festlegen und gesondert freigeben.
- Betrieb und Datenschutz prüfen die relevanten [P19-Kriterien](../project/RELEASE-CRITERIA.md)
  am vorgesehenen Stand. Mandanten- und Zugriffstrennung, gesperrte Außenwirkungen,
  Sicherheit, Kapazität, Überwachung, Installation, Upgrade und Rückkehr nach Fehler
  belegen. Vollständige [Wiederherstellung](../operations/RECOVERY.md) auf isoliertem
  Ziel mit passendem verifiziertem Release und gesichertem Datenstand nachweisen.
  [Vorprüfung](../operations/SELF-HOSTING-PREFLIGHT.md) und `test.sh` genügen nicht.
  [BL-004](../project/BLOCKERS.md) bleibt eine Sperre. Auch für den Installer
  und die Herkunft des [aufbewahrten Releases](../operations/SELF-HOSTING-PAIRING.md)
  stehen die Betriebsnachweise aus.
  Für [#420](https://github.com/rygos/CraftOS/issues/420) wurde der
  RapidJSON-Backport aus [#469](https://github.com/rygos/CraftOS/pull/469)
  in der regulären CI qualifiziert. Das ungepatchte Original bleibt gesperrt.
  [#470](https://github.com/rygos/CraftOS/issues/470) verfolgt die offizielle
  Ablösung. Ungeklärte neue Befunde sperren die Freigabe.
- Bis zur gesonderten Freigabe ausschließlich synthetische Daten. Vor jeder
  Verarbeitung echter Kunden- oder Personaldaten Zweck, Datenumfang, zulässige
  Zugriffe, Aufbewahrung und Löschung ausdrücklich freigeben lassen. Das veröffentlichte
  Blatt und alle Beispiele bleiben frei von Echtinhalten, Zuordnungsschlüsseln und Rohbelegen.
- Pilotleitung und Fachverantwortliche legen Zeitraum, Fallauswahl, tägliche
  Stichtage mit Zeitzone, Statuszuordnung, Einheiten, Berechnungsgrundlagen,
  Zuständigkeiten und Eskalationsweg vorab fest. Keine zusätzlichen Rechte.

## Tagesabgleich an jedem Pilottag

Das Büro legt vor Sichtung des Ergebnisses je Fall die erwarteten Prüfzeilen fest.
Am selben Stichtag vergleichen die zuständigen Stellen die jeweilige Fassung
der Altsoftware (Soll) mit CraftOS (Ist). Beim später gesondert freigegebenen
Echtvergleich die tatsächlichen Werte beider Systeme exakt vergleichen.
In der geschützten, zweckgebundenen Pilot-Nachweisablage dafür nur eine minimale
neutrale Fallreferenz und die ausdrücklich freigegebenen Vergleichswerte erfassen.
Keine Zuordnung veröffentlichen oder ungeschützt ablegen. Fehlen Freigabe oder
Schutz, ausschließlich synthetisch testen und den Echtvergleich mit Begründung
als **nicht prüfbar** ausweisen. Keine Ersatzwerte erfinden.

| Wer prüft was? | Jeweils getrennt vergleichen |
| --- | --- |
| Büro · Auftragsstatus | Statuspaar nach vereinbarter Zuordnung, fehlende oder doppelte Übergänge |
| Disposition · Einsatzplanung | Geplanter Beginn und Schluss, Teamzuordnung, Verschiebung oder Absage |
| Einsatzleitung · tatsächliche Zeiten | Erfasster Beginn, Schluss und Dauer je Zeitart, Arbeit, Fahrt und Pause getrennt vom Plan |
| Materialverantwortliche · Material | Je Position Menge und Einheit, Verbrauch und Rückgabe getrennt |
| Kalkulation · Entwürfe | Angebot und Rechnung je eigene Zeilen, gleiche Fassung, Währung und Rundungsbasis, Netto, Steuer und Brutto nur soweit vergleichbar |

**Eine Zeile je Merkmal** in der freigegebenen Nachweisablage führen.

| Tag / Stichtag | Fall / Fassungen | Merkmal / Einheit | Soll | Ist | Differenz oder Statuspaar | Ergebnis / Grund | Zuständig / Wiedervorlage / Beleg |
| --- | --- | --- | --- | --- | --- | --- | --- |
| … | … | … | … | … | … | … | … |

Numerisch gilt Ist minus Soll bei gleicher Bezugsgröße. Keine Verrechnung
zwischen Positionen, Zeitarten oder Entwürfen. Fehlend ist kein Nullwert.
Je Zeile genau ein Ergebnis vergeben. **Gleich** erfordert zwei vergleichbare
übereinstimmende Werte. **Abweichung** erfasst einen belegten Unterschied,
**Fehler** einen belegten Fehlablauf, **nicht prüfbar** eine fehlende Grundlage
oder Beobachtung. Keine stillen Toleranzen. Die Summe der vier Anzahlen muss
je Bereich den geplanten Prüfzeilen entsprechen. Tage ohne Fälle kenntlich machen.
Nachprüfungen mit Bezug auf die Erstzeile ergänzen, nie den Erstbefund ersetzen.

### Materialvergleich · synthetisches Beispiel, ungeprüft

Für den erfundenen Auftrag A-17 in beiden Systemen das gleiche Fitting in Stück
zum selben Stichtag vergleichen. Vorab abstimmen, welche Bewegungen jeweils
als Lagerausgabe und Rückgabe zählen. Eine Lagerausgabe allein belegt keinen
Verbrauch durch Einbau.

| Bewegung | Altsoftware (Soll) | CraftOS (Ist) | Ist − Soll | Erwartetes Ergebnis |
| --- | ---: | ---: | ---: | --- |
| Ausgabe | 3 | 2 | −1 | Abweichung |
| Rückgabe | 2 | 1 | −1 | Abweichung |

Netto bleibt in beiden Systemen ein Stück. Beide Abweichungen bleiben sichtbar.
Liegt nur der Saldo vor oder fehlt ein unabhängig vergleichbarer Rückgabebeleg,
ist jede unbelegte Bewegung **nicht prüfbar**. Keine Null einsetzen und keine
Buchung auslösen. Die Katalogabfrage aus [#423](https://github.com/rygos/CraftOS/issues/423)
liefert keinen Bewegungsbeleg.

### Material-Leseprobe · synthetisches Beispiel, noch nicht ausgeführt

Diese zusätzliche Probe erst für die spätere vollständig berechtigte
Bestandslesung nach [#423](https://github.com/rygos/CraftOS/issues/423) und
[Lesekomposition](https://github.com/rygos/CraftOS/blob/ae5337101b57d385137fafcbe176a46e9b8723a0/docs/architecture/P06-07-MATERIAL-READ-COMPOSITION.md#L88-L114) einplanen.
Dasselbe erfundene 15-mm-Fitting in Stück am gewählten freigegebenen Platz A
prüfen. Platz B enthält im Test fünf Stück; das dient nur der Negativprobe
und darf kein Ausweichvorschlag oder Ersatzbestand sein.

| Synthetische Prüfgrundlage | Erwarteter Befund für den gewählten Platz |
| --- | --- |
| Nur exakter aktiver Artikel-/Katalogtreffer | Artikel erkannt; kein Bestandsnachweis. |
| Vollständig nachgewiesene freie Menge am autorisierten Platz A ist null | 0 Stück an diesem Platz; keine Aussage über andere Plätze oder den Gesamtbestand. |
| Mengenbeleg fehlt, ist widersprüchlich oder die aktuelle Berechtigung am Platz A wurde entzogen | Bestand nicht prüfbar; keine Zahl, kein früherer Wert, kein alternativer Platz. |

Solange nur die Kataloggrundlage getestet wird, ausschließlich die erste Zeile
als entsprechende Teilbeobachtung erfassen. Die späteren Bestandsleseproben
bleiben offen; kein Nachweis eines aktiven Bildschirms oder produktiver
Zugriffsrechte. Auch eine nachgewiesene Null löst weder Fehlmengenmeldung,
Bestellung, Reservierung noch Verbrauch aus. Diese Leseprobe ist unabhängig
vom Bewegungsabgleich oben.

### Nachträgliche Arbeitszeit · synthetische Büroprobe, noch nicht ausgeführt

Für die spätere Büroprobe den bereits technisch geprüften Oktober-Fall aus
[PR #478](https://github.com/rygos/CraftOS/pull/478) wiederverwenden.
Die [PostgreSQL-Prüfung](https://github.com/rygos/CraftOS/blob/bd3290b5b68d0d67fee2512385e54802549850fe/tests/integration/CraftOS.PostgreSql.Tests/PeriodChecks.cs#L88-L203)
hat eine unveränderliche Monatsfreigabe von zehn Minuten und einen danach
eingehenden eigenen Arbeitszeitbeleg geprüft. Im synthetischen Beispiel
am 26.10.2025 liegt die Arbeit zwischen 02:30 Uhr MESZ (UTC+02:00) und
02:30 Uhr MEZ (UTC+01:00) plus 100 ns. Das sind exakt eine Stunde und
100 ns, nicht null Minuten. Die aktuelle Berechnung steigt auf 70 Minuten
und 100 ns; die alte Freigabe über zehn Minuten bleibt unverändert.

| Büro-Nachweis | Erwartung im späteren isolierten Bedienlauf |
| --- | --- |
| Erste Monatsfreigabe | Zehn Minuten; ursprüngliche Fassung und Entscheidung erhalten. |
| Eingang und Wiederholung desselben Belegs | Genau eine zusätzliche Arbeitszeit; identische Quittung bei Wiederholung. |
| Aktuelle Berechnung | 70 Minuten und 100 ns; keine automatische neue Freigabe. |
| Erneute Einreichung und Entscheidung | Verknüpfte Nachfolgerfassung, separate berechtigte Entscheidung; Original unverändert. |
| Getrennte interne Übergaben | Payroll und Projects jeweils separat nachweisen; Eingang oder Freigabe allein ist kein Übergabebeleg. |

Der vorhandene Datenbanktest verwendet eine inerte synthetische
Prüfberechtigung und belegt weder ein physisches Gerät noch die Büroansicht
oder die tatsächliche Weitergabe an Payroll/Projects. Im späteren Lauf die
Fassungen, die passenden Quittungen, die Zeitversätze und die sichtbaren
Status vergleichen; fehlt eine Beobachtung, diese ausdrücklich als
**nicht prüfbar** erfassen. Keine echte Lohnabrechnung oder bestätigte
Projekt-Istbuchung auslösen.

## Wochenentscheidungen und Stopp

Die Pilotleitung protokolliert wöchentlich je Bereich die vier Anzahlen,
offene Ursachen, Zuständigkeit, nächsten Prüftermin und Entscheidung.

| Woche | Schwerpunkt zusätzlich zum täglichen Gesamtvergleich |
| --- | --- |
| 1 | Vollständigkeit der Fallliste, Stichtage und vergleichbare Fassungen bestätigen. |
| 2 | Umplanung, Zeitkorrekturen und Materialrückgaben nachverfolgen. Fehlende Fälle ausweisen. |
| 3 | Offene Unterschiede anhand der Erstbelege nachprüfen, Entwurfsbeträge je Fassung abstimmen. |
| 4 | Gesamtabdeckung und Restfehler festhalten, Vergleich beenden und Datenverbleib nach Freigabe prüfen. |

**Aussetzen** bei unklarer Isolation, fehlender Betriebsfreigabe, unzuverlässigem
Datenstand oder unterbrochener Nachweisführung. CraftOS-Arbeit sofort anhalten.
Der Betrieb klärt die Ursache. Erst nach belegter Behebung, Nachprüfung und
erneuter Freigabe fortsetzen. Ausfalltage bleiben sichtbar.

**Abbrechen** bei unbefugtem Zugriff, Datenverlust, tatsächlicher Außenwirkung,
Eingriff in das führende System oder entzogener Freigabe. Nur in der Altsoftware
weiterarbeiten. Betrieb und zuständige Datenschutzstelle nach vereinbartem
Vorfallweg einbeziehen, minimale Belege geschützt erhalten. Keine Rückübertragung.

Befunde aus [P19-19](../project/BACKLOG.md#p19-19) für
[P19-20](../project/BACKLOG.md#p19-20) vorlegen. Über Nachprüfung und weiteres
Vorgehen gesondert entscheiden. Kein automatischer Start von P07 oder Folgephasen,
keine Produktivumschaltung.
