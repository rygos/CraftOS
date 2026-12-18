# P04-07 · Wareneingang

[Issue #130](https://github.com/rygos/CraftOS/issues/130) · [Anleitung mit Teillieferung](../user/WARENEINGANG.md) · [API](../api/WARENEINGANG-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Liefertermine und überfällige Positionen | Bestanden. REQ-M07-L527. Von zwei überfälligen Positionen blieb nach der Terminänderung nur die Baustelle überfällig. Der ursprüngliche Bedarf blieb beim Lager sichtbar. 26 Positionen mit teils gleichen Terminen erschienen auf zwei Seiten jeweils einmal. |
| Wareneingang und Qualitätskontrolle | Bestanden. REQ-M07-L528. Eine ungeprüfte und danach gesperrte Lieferung erhöhte weder den verfügbaren noch den geplanten Bestand. Die Freigabe zählte 3 Stück wieder zum Zugang. Nach der Buchung ergaben 3 verfügbare und 5 ausstehende Stück denselben Planbestand von 8. |
| Teillieferungen und Rückstände | Bestanden. REQ-M07-L529. Die parallele Wiederholung einer Teillieferung hinterlegte nur einen Beleg über 5 von 12 Stück. Von zwei konkurrierenden Schlusslieferungen gelang nur eine. Die Position war vollständig und weiter prüfbar. Die Abweisung der letzten 7 Stück eröffnete genau diesen Rückstand erneut. |
| Direktlieferungen an die Baustelle | Bestanden. REQ-M07-L535. Für PR-52 ließ sich allein der berechtigte Platz im passenden Baustellenlager ansteuern. Ein Konto ohne Lagerzugang sah weder Lieferschein noch Platz. Die wiederholte Übernahme der Charge K-540 ergab genau einen Zugang mit der Sequenz 1. |

Der [Hosttest](../../tests/integration/goods_smoke.py) verwendete zwei Konten mit unterschiedlichen Rechten, einen Lieferanten und mehrere Lager. Der Zugriff auf eine fremde Gesellschaft scheiterte. Vor Versand, mit abweichender Belegwiederholung, bei Überlieferung und nach einer endgültigen Entscheidung scheiterten unzulässige Änderungen. Für die Baustelle blieben die Rollen für Eingang, Prüfung und Bestandsbuchung getrennt. Die Übergabe mit geänderter Charge und die direkte Gegenbuchung dieses Zugangs waren gesperrt.

## Speicherung und Wiederholung

Die Migration `20261218115228_GoodsReceipts` ergänzt Lieferzusagen, Wareneingänge und Prüfentscheidungen mit Zeilenrichtlinien sowie das aus dem bestehenden Bedarf abgeleitete Lieferdatum. Eine Wiederherstellungsprobe prüfte 158 Tabellen, 71 Mandanten und 32 Objekte. Auch bei vorhandenen Bestellungen und Reservierungen ließ sich das Schema aktualisieren.

Beleg und Prüfung bleiben im Einkauf. Die Bestandsübernahme hat eine eigene Transaktion im Lager. Die interne Kennung des Eingangs bleibt bei einem erneuten Versuch gleich. Der [Lagerzugang](../../src/Modules/Inventory/Infrastructure/InboundStock.cs) prüft dabei Menge, Kennzeichen, Platz und Zugriff. Die Bedarfsermittlung verwendet dieselbe Buchungskennung zur Abgrenzung des erwarteten Zugangs.

## Bedienung im Browser

Der [Browserablauf](../../tests/e2e/goods.spec.ts) prüfte die Teilmenge in einer versandten Bestellung bis zum Zugang im Ziellager. Ergänzende Prüfungen erfassten den Baustellenfall, die Abweisung, einen vollständigen Eingang sowie Leserechte ohne Baustellenzugriff. Die Liste einer Sammelbestellung mit wiederholtem Artikel hatte zunächst nur zwei unterscheidbare Schaltflächennamen für 26 Positionen. Mit der Nummer der Bestellposition waren nach dem Nachladen alle 26 eindeutig.

In der schmalen Ansicht überdeckte anfangs eine Fehlermeldung die Aktionen. Nach der ersten Korrektur verschob die Rückmeldung noch die Schaltfläche. Die abschließende Prüfung bei 390 Pixeln bestätigte Tastaturfokus, vertikale Tastenposition bei 631,25 Pixeln und unveränderte Scrollposition von 300 Pixeln beim gescheiterten Speichern. Der Fehler blieb sichtbar, die Eingaben erhalten. Nach rund 12,4 Sekunden Zeitüberschreitung gelang ein erneuter Aufruf. Ein Neuladen erforderte eine Anmeldung. Die erneute Anmeldung zeigte wieder den gespeicherten Stand.

Die Taste für eine endgültige Abweisung ist ausdrücklich mit „Lieferung abweisen“ beschriftet. Der Textkontrast betrug 6,86 im hellen und 8,28 im dunklen Modus. Die unabhängigen Nachprüfungen für Gestaltung und Bedienung bestanden nach den Korrekturen. Sie umfassten 21 Ansichten pro Farbschema und Breite bei 390, 1440 und 1920 Pixeln, 26 weitere Zustände einschließlich 320 Pixeln, acht Zustände bei 200 Prozent Browserzoom und zusätzliche Prüfungen zu Abweisung und Seitennavigation. Insgesamt 233 Aufnahmen und 74 Vergleichspaare, darunter unveränderte Kontrollansichten. Kein horizontaler Seitenüberlauf, keine automatischen axe-Befunde. Neun Überlappungshinweise betrafen die optisch ausgeblendete Kopfzeile der mobilen Tabelle.

## Technische Prüfungen am 18.12.2026

- Release-Build, 436 .NET-Tests ohne Fehler oder Auslassung einschließlich der [Wareneingangsregeln](../../tests/unit/CraftOS.Host.Tests/GoodsTests.cs), Modellabgleich aller 14 Datenbankkontexte und vier Prüfungen kompilierter Modulgrenzen.
- Web-Build, beide Typprüfungen, 70 Vitest-Fälle, acht Designprüfungen und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 53 Browserprüfungen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Flutter-Analyse, Tests und Linux-Release-Build. Prüfungen der Abhängigkeiten, Entwicklungsimages, Datenbanken, Überwachung und der Wiederherstellung auf einen Zeitpunkt.

## Grenzen

Erfasst wird eine menschliche Qualitätsentscheidung für eine ganze Lieferscheinzeile. Das belegt keine tatsächliche Warenbeschaffenheit, Baustellenanlieferung oder Rechnungsprüfung. Der Versand bleibt im lokalen Testpostfach. Echte Mobilgeräte und eine manuelle Screenreader-Prüfung stehen aus. Lokale Prüfungen belegen keinen erfolgreichen Lauf auf GitHub. Siehe [BL-005](../project/BLOCKERS.md).
