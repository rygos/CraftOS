# Vorschlag für vier Wochen SHK-Parallelbetrieb

**Planungsstand · nicht ausgeführt · keine Installations-, Daten- oder Betriebsfreigabe.**
Die Altsoftware bleibt für sämtliche Entscheidungen und Buchungen führend.
CraftOS läuft getrennt und persistent. Nur manuell vergleichen. Keine automatische
Übertragung zwischen Systemen, keine externen Nachrichten, echten Rechnungen,
verbindlichen Angebote, Lager-, Lohn- oder abrechnungswirksamen Buchungen in CraftOS.

## Startentscheidung nach P06

Für jede Voraussetzung hält die Pilotleitung Stand, Belegverweis, prüfende
Funktion und Entscheidung fest. Bei fehlendem Nachweis bleibt der Start gesperrt.

- Vollständige [P06-Abnahme](../project/P06-MEILENSTEIN.md) einschließlich
  physischer Geräte, Offline-Verlauf und Büroabgleich in der
  [Abnahmematrix](ACCEPTANCE-MATRIX.md) belegen. Das
  [Geräteprüfblatt](https://github.com/rygos/CraftOS/blob/d1a03e07c8855e0ac7547dd07b6b6c65015500d8/docs/testing/P06-17-GERAETEPRUEFUNG.md)
  beschreibt den Ablauf. Erst danach den konkreten Piloten festlegen und gesondert freigeben.
- Betrieb und Datenschutz prüfen die relevanten [P19-Kriterien](../project/RELEASE-CRITERIA.md)
  am vorgesehenen Stand. Mandanten- und Zugriffstrennung, gesperrte Außenwirkungen,
  Sicherheit, Kapazität, Überwachung, Installation, Upgrade und Rückkehr nach Fehler
  belegen. Vollständige [Wiederherstellung](../operations/RECOVERY.md) auf isoliertem
  Ziel mit passendem verifiziertem Release und gesichertem Datenstand nachweisen.
  [Vorprüfung](../operations/SELF-HOSTING-PREFLIGHT.md) und `test.sh` genügen nicht.
  [BL-004](../project/BLOCKERS.md) und [#420](https://github.com/rygos/CraftOS/issues/420)
  bleiben Sperren.
- Bis zur gesonderten Freigabe ausschließlich synthetische Daten. Vor jeder
  Verarbeitung echter Kunden- oder Personaldaten Zweck, Datenumfang, zulässige
  Zugriffe, Aufbewahrung und Löschung ausdrücklich freigeben lassen. Dieses
  Vergleichsblatt bleibt frei von Echtinhalten, Zuordnungsschlüsseln und Rohbelegen.
- Pilotleitung und Fachverantwortliche legen Zeitraum, Fallauswahl, tägliche
  Stichtage mit Zeitzone, Statuszuordnung, Einheiten, Berechnungsgrundlagen,
  Zuständigkeiten und Eskalationsweg vorab fest. Keine zusätzlichen Rechte.

## Tagesabgleich an jedem Pilottag

Das Büro legt vor Sichtung des Ergebnisses je Fall die erwarteten Prüfzeilen fest.
Am selben Stichtag vergleichen die zuständigen Stellen die jeweilige Fassung
der Altsoftware (Soll) mit CraftOS (Ist). Nur neutrale synthetische Fall- und
Belegreferenzen verwenden. Werte nur in freigegebener synthetischer Form eintragen.
Fehlt eine vergleichbare Grundlage, den Grund festhalten.

| Wer prüft was? | Jeweils getrennt vergleichen |
| --- | --- |
| Büro · Auftragsstatus | Statuspaar nach vereinbarter Zuordnung, fehlende oder doppelte Übergänge |
| Disposition · Einsatzplanung | Geplanter Beginn und Schluss, Zuordnung zum synthetischen Team, Verschiebung oder Absage |
| Einsatzleitung · tatsächliche Zeiten | Erfasster Beginn, Schluss und Dauer je Zeitart, Arbeit, Fahrt und Pause getrennt vom Plan |
| Materialverantwortliche · Material | Je synthetischer Position Menge und Einheit, Verbrauch und Rückgabe getrennt |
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
