# Master-Entwicklungsplan

Baseline: 2026-12-15 · Auftrag P00-01 · Produktziel: Version 1.0

Für Umfang, Reihenfolge und Abnahme gilt der [unveränderte Auftrag](../requirements/MASTER-PROMPT.md), besonders § 11. Die [Feature-Matrix](FEATURE-MATRIX.md) erschließt alle 37 Module. Der [Backlog](BACKLOG.md) enthält sämtliche vorgegebenen Arbeitspakete und übernimmt die Phasenabnahmen wörtlich. Dokumentierte Abhängigkeiten sind technische Planung, keine Änderung des Auftrags. Vor der jeweiligen Umsetzung werden modulübergreifende Verträge und konkrete Vorgänger auf Paketebene geklärt; Arbeiten mit gemeinsamem Meilenstein müssen nicht seriell abgearbeitet werden, sobald ihre tatsächlichen Voraussetzungen erfüllt sind.

## Lieferetappen

| Phasen | Ergebnis | Nachweis vor Übergang |
| --- | --- | --- |
| P00 | Bau- und Betriebsgrundlage des modularen Monolithen | Reproduzierbarer Start, automatisierte PostgreSQL-Migrationen, Backend/Web/Mobile-Builds, GitHub Actions, vollständige Zuordnung, ADRs und keine fest eingebauten Zugangsdaten |
| P01–P02 | Mandantengrenzen und zentrale Stammdaten | Zwei unabhängig betreibbare Testmandanten; unberechtigte Zugriffe abgewiesen; Stammdaten und Dokumente wiederverwendbar |
| P03–P06 | Kaufmännische Auftragskette, Material, Disposition und mobile Ausführung | Angebote und Korrekturen nachvollziehbar; Materialbewegungen konsistent; Außendienst offline mit verlustfreier späterer Synchronisation |
| P07–P12 | Finanzbuchhaltung, technische Fachplanung, Anlagen und Lohn | Nachvollziehbare Referenzfälle, reale zulässige Daten wo verlangt, fachliche Prüfungen und regulatorische Nachweise vor Produktivfreigabe |
| P13–P18 | Betriebsmittel, Zusammenarbeit, Controlling, Anpassbarkeit, KI und Vermarktung | Rollen- und Mandantenprüfungen, reproduzierbare Kennzahlen, kontrollierte Erweiterungen und KI-Freigaben, Lizenz- und Exportprozesse |
| P19 | Übergreifende Abnahme und Version 1.0 | Alle 37 Module, sechs End-to-End-Prozesse, externe Prüfungen, Backup-Restore, Last, Upgrade, mobile Freigaben, Pilot und Produktivfreigabe |

## Pfad durch P00

- P00-01 sichert das Original, dokumentiert Ziel, Scope, Governance, Quelle und Nachweisregeln; erfasst fehlende Vorlagen ohne erfundene IDs. Voraussetzung für P00-02.
- P00-02 legt die Monorepo-Struktur und Git-Konventionen an. Remote, Repository-Eigentümer und Sichtbarkeit sind getrennt von der lokalen Initialisierung zu klären. Der lokale Commit ersetzt keine GitHub-Abnahme.
- P00-03 prüft zulässige stabile Versionen, Support, Lizenz, kommerzielle Nutzung und Sicherheitsstatus anhand offizieller Quellen. Erst dann Versionen und Bezugsquellen festlegen.
- P00-04/P00-05 legen Modulgrenzen, versionierte Ereignisse, Outbox, Tenancy, Datenverantwortung und Datenbankkonventionen als ADRs fest. Grundlage für den Start der Runtime ohne vorschnelle fachliche Implementierung.
- P00-06 bis P00-11 liefern reproduzierbare Entwicklungsumgebung, startbare Anwendungen, CI und Testinfrastruktur. CI- und Geräte-Nachweise sind nicht durch einen lokalen Toolfund ersetzt.
- P00-12 bis P00-17 liefern Designsystem, Observability, Bedrohungsmodell, Compliance-Register, detaillierten Feature-Backlog und Referenz-/Lastprofil. Sicherheitsregeln gelten bereits beim Aufbau; das spätere formale Bedrohungsmodell ist keine Freigabe zur Vorab-Exposition eines Entwicklungsdienstes.
- P00-18: Die [Architekturabnahme](../testing/P00-18-ACCEPTANCE.md) belegt die Kriterien aus § 11 für `4abb335`. Die [Abnahmematrix](../testing/ACCEPTANCE-MATRIX.md) verknüpft die Einzelprüfungen. P01 beginnt mit der Mandantenverwaltung.

## Abnahme und Fortsetzung

Vor jeder Runde: Git-Arbeitsbaum, Branches, letzte Commits, Issues und CI prüfen. Regressionen priorisieren; unabhängige freigegebene Arbeiten bei externen Blockern fortsetzen. Ein Paket wird mit Implementierung, positiven und negativen Tests, überprüften Nachweisen, Dokumentation und Commit bewertet. Regeln und Status siehe §§ 13, 14.3 und 16. Fachliche bzw. regulatorische Freigaben bleiben von Code-, CI- und Architekturabnahmen getrennt. Es werden keine Verkaufs-, Freigabe- oder Liefertermine ohne Nachweis angenommen.

Das generierte Paketverzeichnis ist die Auftragsübersicht. Der [Feature-Backlog P00-16](FEATURE-BACKLOG.md) ordnet jeder Anforderung ein federführendes Paket, Prüffälle, Sicherheits- und Dokumentationsaufgaben zu. Implementierung und ausgeführte Prüfungen werden getrennt nachgeführt. Verbindlich sind die bestehenden Anforderungsreferenzen der Feature-Matrix gemäß [Projektauftrag](PROJECT-SCOPE.md).
