# P04-09 · Retouren

[Issue #135](https://github.com/rygos/CraftOS/issues/135) · [Anleitung für die Reklamation](../user/RETOUREN.md) · [API](../api/RETOUREN-V1.md)

## Ausgeführte Fachprüfungen

| Prüfung | Befund |
| --- | --- |
| Lieferantenreklamation und Teilretoure mit Herkunftsnachweis und getrennter Gutschriftfreigabe | Bestanden. REQ-M07-L530. Bei zwei Zugängen derselben Charge gingen mit der Rücksendung zwei von sechs Stück aus dem zweiten Zugang ab. Die Menge sank von zehn auf acht, der Wert von 62,00 auf 44,00 EUR. Gleichzeitige Wiederholung erzeugte eine Bewegung. Eine Übermenge von 6,000001 bei sechs gelieferten Stück und die eigene Freigabe wurden abgelehnt. Eine zweite Person konnte die korrigierte Gutschrift freigeben. |

Der [Hosttest](../../tests/integration/claim_smoke.py) verwendete zwei berechtigte Konten, eine Werkstatt und eine Baustelle. Bei identischer Charge blieben die vier älteren Stücke im Wert von je 2,00 EUR unberührt. Der Abgang von zwei Stück zu je 9,00 EUR in Buchung 3 verwies auf den zweiten Zugang. Weder ein neuer Zugang noch reservierte Mengen konnten einen Fehlbestand aus der ursprünglichen Lieferung ausgleichen. Ein Gerät wurde mit seiner Seriennummer und Charge zurückgebucht. Die Rückgabe einer abgewiesenen Zeile veränderte weder Lagerbestand noch Rückstand.

Zurückziehen und Rücksendung im selben Moment ergaben genau einen Erfolg und einen Konflikt. Eine Rücksendung mit geänderter Referenz oder eine direkte Umkehrung des Abgangs scheiterte. Ein erneuter Versuch mit derselben Referenz gab den vorhandenen Beleg zurück. Eine bereits freigegebene Gutschriftsnummer war für einen weiteren Vorgang desselben Lieferanten gesperrt.

## Speicherung und Wiederherstellung

Die Migration `20261218132033_SupplierReturns` ergänzt `purchasing.supplier_claim` und `purchasing.claim_step` mit Zeilenrichtlinien. Der allgemeine SQL-Zugriff auf Wareneingänge öffnete keine der beiden Tabellen. Bestandsabgänge sind über die interne Buchungskennung der Reklamation im Lager belegt. Der Wiederherstellungstest prüfte 161 Tabellen, 75 Mandanten und 32 Objekte mit anschließendem Hoststart.

## Bedienung im Browser

Der [Browserablauf](../../tests/e2e/goods.spec.ts) prüfte die Teilrücksendung, den Restbestand, die Vorlage der Gutschrift sowie Eingabe, Fehlerfokus und die Einstellung für reduzierte Bewegung bei 320 Pixel Breite. In einem getrennten Versuch buchte die erste Person zwei Stück aus. Die zweite lehnte 19,50 EUR ab und gab die korrigierten 18,50 EUR frei. Die erste Person konnte anschließend die Rücksendung einer abgewiesenen Zeile ohne Lagerabgang bestätigen.

Die erste Prüfung zeigte eine Bewegung beim Tastendruck trotz reduzierter Bewegung und eine fehlende Enter-Aktion am Ende der Erfassung. Beide wurden korrigiert. Der Gesamtlauf deckte außerdem einen zeitweilig per Tastatur unerreichbaren Scrollbereich im Rechnungseingang auf. Der [Regressionstest](../../tests/e2e/billing.spec.ts) verzögert die Antwort gezielt und prüft Fokus und Barrierefreiheit beim Laden und nach der Antwort.

Gestaltung und Bedienung bestanden die erneute unabhängige Prüfung anhand von 229 Zuständen, 283 Aufnahmen und 82 Vergleichspaaren. Beide Farbschemata, 320 bis 1920 Pixel Breite, 200 Prozent Browserzoom, Tastatur, Zeitüberschreitung und Unterbrechung waren vertreten. Kein horizontaler Seitenüberlauf und keine axe-Verstöße. Die Hinweise zur Kopfzeile betrafen die in der Kartenansicht optisch ausgeblendeten Spaltennamen. Mengenanzeigen sind größer als der Fließtext.

## Technische Prüfungen am 18.12.2026

- Release-Build, 457 .NET-Tests einschließlich der [Reklamationsregeln](../../tests/unit/CraftOS.Host.Tests/ClaimTests.cs), Modellabgleich aller 14 Datenbankkontexte und vier Prüfungen kompilierter Modulgrenzen.
- Web-Build, beide Typprüfungen, 75 Vitest-Fälle, acht Designprüfungen und Proxy. [Hostlauf](../../tests/integration/host_smoke.py) mit 54 Browserfällen nach Migration sowie Einzelprüfungen vor Migration und für Provider.
- Flutter-Analyse, Tests und Linux-Release-Build. Prüfungen der Abhängigkeiten, Entwicklungsimages, Datenbanken, Überwachung und der Wiederherstellung auf einen Zeitpunkt.

## Grenzen

Keine Übermittlung an Lieferanten, Ersatzbestellung, Zahlungs- oder Steuerbuchung. Physische Geräte und manuelle Screenreader-Prüfung stehen aus. Die lokalen Prüfungen belegen keinen erfolgreichen Lauf auf GitHub. Siehe [BL-005](../project/BLOCKERS.md).
