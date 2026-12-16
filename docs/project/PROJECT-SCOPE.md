# Projektauftrag: CraftOS

Auftrag: P00-01 · Baseline: 2026-12-15 · Technische Redaktion: Lead Development

## Verbindliche Quelle und Geltung

Der [Master-Prompt des Auftraggebers](../requirements/MASTER-PROMPT.md) ist die unveränderte Anforderungsbaseline. Er enthält alle Fachanforderungen, Architekturvorgaben, Prüfkriterien und Geschäftsprozesse (§§ 1–19). Dieses Dokument erschließt den Auftrag; bei einer Abweichung gilt die Baseline. Der Auftraggeber hat am 15.12.2026 den Produktnamen CraftOS festgelegt; HandwerkERP bleibt als früherer Arbeitsname ausschließlich in der unveränderten Baseline und ihrer Historie erhalten. Der Produktumfang bleibt unverändert. Verpflichtungen werden nicht durch Planungsreihenfolge, Zusammenfassung oder Feature-Flags aus dem Produktumfang entfernt. Frühere Prioritäten regeln nur die Reihenfolge. Änderungen an Produktumfang, Abnahmekriterien oder Sicherheitsvorgaben werden mit Grund, Auswirkung, betroffenen Referenzen und erforderlicher Freigabe versioniert; die ursprüngliche Baseline bleibt erhalten.

### Nachtrag vom 16.12.2026 – verbindliche Anforderungsreferenzen

Der Auftraggeber hat zu [BL-001](BLOCKERS.md) Variante B gewählt. Für die Funktionszuordnung gilt § 6 des unveränderten Master-Prompts mit den bestehenden IDs `REQ-Mnn-L<Zeile>` aus der [Feature-Matrix](FEATURE-MATRIX.md). Diese IDs verbinden die Anforderungen mit Arbeitspaketen, Implementierungen und Abnahmen. Ein separater Katalog ist dafür nicht erforderlich. Die IDs sind keine rekonstruierten historischen Nummern. Falls später ein freigegebener Katalog übernommen wird, bleiben seine Original-IDs gemäß [§ 14.3](../requirements/MASTER-PROMPT.md#L2415) als zusätzliche Referenzen erhalten.

## Ziel und Grenzen

CraftOS ist ein kommerziell betreibbares, deutschsprachiges ERP für Handwerksbetriebe in Deutschland: vom Einzelbetrieb bis zur Unternehmensgruppe mit mehreren Gesellschaften und Tausenden Anwendern. Das Produkt startet mit Heizung, Wärmepumpen, Sanitär, Bad, Wartung und Kundendienst. Weitere Gewerke werden über Module, Datenmodelle, Formulare, Vorlagen und Workflows unterstützt. Self-Hosting ohne Kubernetes oder externe Cloud und zentraler SaaS-Betrieb sind gleichwertige Bereitstellungsoptionen. Android und iOS erhalten eigene Apps mit offline nutzbaren Außendienstprozessen. Alle 37 Fachmodule sind für die Abnahme von Version 1.0 im Umfang; eine Entwicklungsrunde oder ein Pilot ersetzt diese Abnahme nicht. Quelle: §§ 2, 3, 6, 11/P19.

Nicht vorab festgelegt sind Verkaufspreise, kostenpflichtige Provider oder Vorabfreigaben für regulierte Funktionen. Produktive Integrationen setzen dokumentierte Nutzungsrechte, Testbedingungen und erforderliche Freigaben voraus; Testadapter sind ausdrücklich keine Produktivnachweise. Planungswerte, technische Berechnungen und Förderabschätzungen ersetzen keine fachliche Freigabe oder amtliche Förderzusage.

## Prüfleitlinien aus dem Auftrag

| Bereich | Ergebnis, das später nachzuweisen ist | Quelle |
| --- | --- | --- |
| Organisation | Mandant, Gesellschaft und Niederlassung unterscheiden; getrennte Bücher, Nummernkreise und Unternehmensdaten | §§ 5, 6/M32, 9.2 |
| Sicherheit | Rechte serverseitig durchsetzen, einschließlich Datensatz/Feld; mindestens zwei getrennte Mandanten im Negativtest über API und relevante Infrastrukturpfade | §§ 6/M33, 9, 12 |
| Facharchitektur | Modularer Monolith, explizite Verträge, transaktionale Outbox, idempotente Hintergrundprozesse; der kleine Betrieb bleibt ohne Cluster betreibbar | § 4 |
| Datenintegrität | UUIDs und Geschäftsnummern trennen; Geld mit Decimal und fachlichen Rundungsregeln; UTC plus lokaler Geschäftskontext; Belege und endgültige Buchungen nicht stillschweigend ändern | §§ 5.3, 6/M04–M05 |
| Außendienst | Mehrtägige Offline-Nutzung mit verschlüsselter SQLite-Datenbank, idempotenter Synchronisation, wiederaufnehmbaren Übertragungen und manueller Auflösung kritischer Konflikte | §§ 6/M13–M14, 11/P06 |
| Technische Planung | Heizlast, Wärmepumpe, Förderung und Badplanung anhand zulässiger Quellen und Referenzfälle; 2D/3D verwenden ein gemeinsames Datenmodell | §§ 6/M15–M18, 11/P08–P10 |
| Bedienung | Rollenabhängiger Einstieg, barrierearme, tastaturbedienbare Oberfläche; WCAG 2.2 AA als prüfbares Ziel | § 7 |
| Verfügbarkeit | Referenzlast reproduzierbar prüfen; Backup durch Restore belegen, nicht nur durch erzeugte Dateien | §§ 10, 12 |
| Produktgrenzen | ERP ohne aktivierte KI nutzbar; Lizenzprüfung getrennt von Fachrechten; bei Vertragsende kontrollierter Datenexport ohne Datenverlust | §§ 6/M30, 6/M37 |

## Verbindliche End-to-End-Abnahmen

| Prozess | Abnahmebeispiel (kein bereits durchgeführter Test) | Quelle |
| --- | --- | --- |
| Standardauftrag | Angenommene Angebotsrevision bleibt Auftragsgrundlage; Abnahme, Rechnung, Zahlung, Buchung und Nachkalkulation sind lückenlos verknüpft | § 8.1 |
| Wärmepumpe | Bestandsaufnahme führt über versionierte technische Planung und Förderprüfung zu Angebot, Montage, Inbetriebnahme und Wartung | § 8.2 |
| Badsanierung | Aufmaß, synchronisierte 2D-/3D-Planung, Freigabe, Kalkulation, gewerkeübergreifende Umsetzung und Badmappe sind nachvollziehbar | § 8.3 |
| Kundendienst | Störung und Monteureinsatz bleiben mit betroffener Anlage, Material, Prüfung, unterschriebenem Bericht und Abrechnung verbunden | § 8.4 |
| Eingangsrechnung | Bestellung und Wareneingang werden abgeglichen; Abweichung vor Buchung und Zahlung geklärt; Zahlung wird dem Kontoauszug zugeordnet | § 8.5 |
| Lohnabrechnung | Freigegebene Zeiten und Abwesenheiten führen reproduzierbar zu Abrechnung, Meldungen, Zahlungen und Finanzbuchhaltung; ungültige Statusübergänge werden abgewiesen | § 8.6 |

Verbindliche Zustandsautomaten sind für Angebote, Aufträge, Bestellungen, Rechnungen, Buchungsperioden, Wartungsaufträge und Lohnabrechnungen zu spezifizieren und serverseitig zu testen (§ 8).

## Zuständigkeiten und Freigabegrenzen

- Lead Development verantwortet technische Entscheidungen, Umsetzung, Risiken und Nachweise. Produktänderungen, Kosten, Verträge, rechtliche Unklarheiten, sicherheitskritische Produktivänderungen und irreversible Schritte gehen an den Auftraggeber (§§ 1, 16).
- Fachprüfer, regulatorische Stellen und externe Prüfer werden nach Arbeitspaket benannt; ohne Nachweis keine Freigabe für Finanzen, Lohn, sicherheitsrelevante Fachplanung oder andere prüfpflichtige Funktionen. Implementierungsstand und Freigabestatus getrennt berichten (§§ 6, 9.4, 11/P19, 13).
- Entwicklungs- und Testumgebungen verwenden synthetische oder ausdrücklich freigegebene Daten. Keine Zugangsdaten oder produktiven Kundendaten in Repository, Testartefakten oder Logs (§§ 12.2, 14.1, 16).

Planung: [Masterplan](MASTER-PLAN.md) · [Backlog](BACKLOG.md) · [Feature-Matrix](FEATURE-MATRIX.md) · [Blocker](BLOCKERS.md) · [Status](CURRENT-STATUS.md)
