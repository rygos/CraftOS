# Abnahmekriterien für Version 1.0

Maßgeblich sind [Originalauftrag](../requirements/MASTER-PROMPT.md) §§ 8–14 und P19. Der folgende Überblick legt Prüftore fest, keine bereits erfolgte Freigabe.

| Prüftor | Erforderlicher Nachweis | Bezug |
| --- | --- | --- |
| Umfang und Belegbarkeit | Alle 37 Module und sechs verbindlichen End-to-End-Prozesse auf Implementierung, Tests und Abnahmen rückverfolgbar; offene externe Nachweise nicht als implementiert behandeln | P19-01, P19-02 |
| Sicherheit und Datenschutz | Getrennte Mandanten in relevanten Zugriffs- und Verarbeitungspfaden, externe Sicherheitsprüfung, Datenschutzbewertung, nachvollziehbare Behebung blockierender Findings | P19-03–P19-06 |
| Regulierte und sicherheitsrelevante Fachfunktionen | Fachliche und erforderliche regulatorische Freigaben für Finanzbuchhaltung, Lohn und technische SHK-Funktionen; validierter Badplaner; versionierte Referenzfälle, Toleranzen und Quellen | P19-07–P19-10 |
| Betrieb und Leistung | Lastprofile, Hochverfügbarkeit, getestete Wiederherstellung und versionierte Upgrade-/Migrationspfade. Für entsprechend ausgestattetes SaaS/Enterprise gelten RPO ≤ 15 Minuten und RTO ≤ 4 Stunden als vorläufige Referenzziele | P19-11–P19-14, § 10 |
| Zugänglichkeit und Clients | WCAG-2.2-AA-Ziel prüfen; Android und iOS getrennt freigeben, einschließlich Offline- und Wiederanlauftests | P19-15, P19-16 |
| Betriebsübergabe | Installations- und Benutzerdokumentation, Pilotbelege, Fehlerbehebungen, autorisierte Produktivfreigabe und versionierte Release-Artefakte mit Prüfsummen | P19-17–P19-22, § 14.2 |

Die Definition of Done gilt je Arbeitspaket. `TECHNICALLY_COMPLETE` ist kein Synonym für produktiv freigegeben. Ein erfolgreicher Build ersetzt weder fachliche Abnahmen noch Mandanten-, Sicherheits-, Restore- oder Geräteprüfungen. Nicht ausgeführte Prüfungen werden explizit mit Grund ausgewiesen.

Vor Freigabe den betroffenen Funktions- und Vertriebsumfang gegen das [Compliance-Register](../compliance/REGISTER.md) prüfen. Anwendbarkeit, aktuelle Quellenstände, fachliche Prüfungen und gegebenenfalls externe Freigaben nachvollziehbar belegen. Ein Registereintrag oder eine technische Teilprüfung ersetzt keinen dieser Nachweise.
