# P04-06 · Reservierungen

[Issue #129](https://github.com/rygos/CraftOS/issues/129) · [Anleitung und Mengenbeispiel](../user/RESERVIERUNGEN.md) · [API](../api/RESERVIERUNGEN-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Reservieren und freigeben | Bestanden. REQ-M09-L575. 12 von 24 m einer Charge waren gebunden. Beim zweiten Lager und ohne Reservierungsrechte erschienen weder Auftrag noch Verlauf. Zwei Seiten bildeten 26 Bindungen vollständig ab. Freigabe über die unkommissionierte Restmenge scheiterte. Nach der Schlussfreigabe blieben 5 m ausgegeben und 7 m freigegeben. |
| Kommissionieren und ausgeben | Bestanden. REQ-M09-L576. Von 12 m wurden 7 bereitgestellt und 2 zurückgelegt. Eigenbestand und freie Menge blieben bis zur Ausgabe bei 24 und 12 m. 4 m Ausgabe ergaben 20 m Eigenbestand und 8 m Restbindung, davon 1 m bereit. Zwei parallele Ausgaben dieses letzten Meters führten genau zu einem weiteren Abgang. Unpassender Platz, Auftrag, Stand und geteilte Seriennummer wurden abgewiesen. |

Der [Hosttest](../../tests/integration/picking_smoke.py) verwendete getrennte Benutzer, Lager, Plätze und Aufträge. Eine Wiederholung der Ausgabe mit gleicher Kennung lieferte dasselbe Ergebnis. Die Rücknahme von 2 m zur Ausgabe erhöhte die freie Menge von 19 auf 21 m, ohne die geschlossene Reservierung zu verändern. Die Seriennummer blieb bei der Ausgabe erhalten. Die zwei Seiten der Historie lieferten alle 27 Schritte. Die Sequenz des physischen Bestands blieb dort bei 1.

## Bestand und Rechte

Die Migration `20261218111418_ReservationPicking` ergänzt die Bewegungen der Reservierung um die bereitgestellte Menge. Ein vor der Migration angelegter Bestand mit Reservierungen war danach für die Kommissionierung nutzbar. Änderungen an einer bestehenden Bindung bleiben als neue Schritte nachvollziehbar. Die Ausgabe schreibt den Abgang und die Änderung der Reservierung innerhalb derselben Datenbanktransaktion. Die Gegenprobe ohne Reservierungsrecht scheiterte auch mit der Laufzeitrolle direkt an der Zeilenrichtlinie. Die Wiederherstellungsprobe prüfte 155 Tabellen, 69 Mandanten und 32 Objekte.

## Bedienung im Browser

Der [Browserablauf](../../tests/e2e/reservations.spec.ts) verwendete 20 Stück Eigenbestand und einen Kundenauftrag. Nach 12 reservierten, 7 bereitgestellten und 2 zurückgelegten Stück ließen sich 5 ausgeben. Die restlichen 7 wurden freigegeben. Ergebnis waren 15 Stück frei und genau eine Ausgabe im Bewegungsjournal. Bei der abgewiesenen Übermenge blieb die Begründung erhalten.

In der ersten Prüfung ging der noch nicht abgeschickte Suchtext beim Aktualisieren verloren. Auf schmalen Bildschirmen konkurrierten zwei Hauptaktionen. Beides wurde korrigiert. Der zusätzliche Browsertest scheiterte auf dem alten Stand und bestand nach der Korrektur. Mit 26 Reservierungen blieb der Entwurf „AU-207“ sowohl beim Aktualisieren als auch beim Laden der zweiten Seite bestehen. Die Taste behielt den Fokus, die Liste ihre Scrollposition von 45 Pixeln. Die abgefragte Liste änderte sich erst beim Absenden der Suche.

Die Messung der inaktiven Tasten zeigte zu schwache Ränder. Der gemeinsame Tastenstil verwendet jetzt die Rahmenfarbe der Eingabefelder. Im hellen und dunklen Modus erreichten die inaktiven Ränder gegen ihre Füllung 3,34 und 3,78, die Beschriftung 5,36 und 6,74. Die [Palettenprüfung](../../tests/project/test_design_tokens.py) deckt beide Kombinationen ab.

Nach den Änderungen bestanden beide unabhängigen Prüfungen zu Gestaltung und Bedienung. 20 Ansichten in zwei Farbschemata bei 390, 1440 und 1920 Pixeln und 24 weitere Zustände einschließlich 320 Pixeln ergaben 184 Aufnahmen. Dazu kamen 20 Bilder bei echtem Browserzoom von 200 Prozent, sechs weitere Bilder zur Seitennavigation sowie 202 Vergleichspaare. Kein horizontaler Überlauf, keine zu kleinen Ziele und keine automatischen axe-Befunde. Die 59 Überlappungshinweise betrafen die optisch ausgeblendete Kopfzeile. Fünf Hinweise zur Schriftgröße betrafen hervorgehobene Mengen. Die Sichtprüfung bestätigte die Lesereihenfolge.

Während des Ladens waren Kontextwechsel gesperrt. Abbruch vor dem Buchen änderte keine Menge. Nach der Zeitüberschreitung nach rund 12,4 Sekunden gelang der erneute Aufruf. Ein Neuladen verlangte eine Anmeldung. Nach der Anmeldung standen die fünf vorbereiteten Stück unverändert bereit. Private Detailauswahlen blieben aus der Adresse heraus.

## Technische Prüfungen am 18.12.2026

- Release-Build, 426 .NET-Tests ohne Fehler oder Auslassung einschließlich der [Reservierungsregeln](../../tests/unit/CraftOS.Host.Tests/ReservationTests.cs), Modellabgleich aller 14 Datenbankkontexte und vier Prüfungen kompilierter Modulgrenzen.
- Web-Build, beide Typprüfungen, 68 Vitest-Fälle, acht Designprüfungen und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 52 Browserprüfungen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Flutter-Analyse, Tests und Linux-Release-Build. Prüfungen der Abhängigkeiten, Entwicklungsimages, Datenbanken, Überwachung und der Wiederherstellung auf einen Zeitpunkt.

## Grenzen

Die Bereitstellung im Lager wird durch die eingetragene Menge dokumentiert. Die physische Entnahme, echte Scanner, reale Mobilgeräte und eine manuelle Screenreader-Prüfung sind nicht nachgewiesen. Wareneingang und Qualitätsprüfung folgen in [P04-07](../project/BACKLOG.md#p04-07). Lokale Prüfungen belegen keinen erfolgreichen Lauf auf GitHub. Siehe [BL-005](../project/BLOCKERS.md).
