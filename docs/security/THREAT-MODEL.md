# Initiales Sicherheits- und Bedrohungsmodell (P00-14)

Geltungsbereich: CraftOS bis P00-13 in `main`. Maßgeblich sind [§ 9 des Auftrags](../requirements/MASTER-PROMPT.md#L1543), [§ 10.3](../requirements/MASTER-PROMPT.md#L1693) und [P00-14](../project/BACKLOG.md#p00-14). Die [Zielarchitektur](../architecture/OVERVIEW.md), [Mandantenkonventionen](../architecture/TENANCY.md) und [Ereignisverträge](../architecture/EVENTS.md) sind Entwurfsgrundlagen, keine laufenden Sicherheitskontrollen. OWASP ASVS und für mobile Clients MASVS dienen als Prüfreferenzen, nicht als Konformitätsaussage.

Nachtrag P01-01: Für die lokale Mandantenverwaltung gelten die [konkreten Grenzen des Testzugangs und der Datenbankisolation](TENANT-ISOLATION.md). Der historische Prüfstand dieses Modells bleibt unverändert.

## Schutzgüter und Akteure

Zu schützen sind Firmen- und Mandantendaten, Kundendokumente, Personal- und Lohninformationen, Identitäten und Schlüssel, geschäftliche Integrität, Beweiswert von Auditdaten und Wiederanlauffähigkeit. Nutzer A und B, Portalnutzer, Betreiber, Hintergrunddienst, Deployment-Identität und externe Anbieter besitzen getrennte Rechte; weder ein Netzstandort noch eine vom Client gelieferte ID beweist Berechtigung. Betrachtet werden nicht angemeldete Akteure, berechtigte Nutzer mit zu engem Zugriff, kompromittierte Clients/Integrationen, Fehlkonfigurationen und Lieferkettenrisiken. OS-/DB-Superuser sind ein besonders zu kontrollierender Betriebszugriff, kein Gegner, den RLS allein isoliert.

## Datenflüsse und Vertrauensgrenzen

| Grenze | Datenfluss | Ist-Zustand und erlaubter Umfang |
| --- | --- | --- |
| G01 Client → Host | Browser/Flutter → ASP.NET → erlaubte Systemantwort | Lokal erreichbar. Technische Vertrags- und Healthchecks, keine Anmeldung, keine Fach-API. Ein produktiver Eingang ist nicht freigegeben. |
| G02 Host/Migrator → PostgreSQL | Getrennte Verbindungsdateien und Logins → Laufzeitabfrage bzw. DDL | Lokal geprüft. Host startet keine Migration; Produkt-Mandantentrennung ist damit nicht bewiesen. |
| G03 Mandant/Gesellschaft → Fachkontext | Verifizierter Scope → Objekt-/Feldkontrolle → modulbezogene Daten | Zielarchitektur. RLS-Referenz läuft mit synthetischen Mandanten; echte Anwendungsfälle fehlen. |
| G04 Fachkontext → Worker/Projektion | Fachtransaktion → Outbox → zustellungsbezogener Consumer | Zielarchitektur; Schema- und Vertragsprüfung, keine Zustellungsruntime. Suche, Cache, Events, Exporte und Push erfordern denselben Scope. |
| G05 Host → Datei-/Objektdienste | Metadaten → Quarantäne → autorisierter Download | Lokal existieren S3/Valkey nur als Dev-Dienste. Keine Anwendungsuploads oder Kundendaten freigegeben. |
| G06 Gerät → Offline/Sync | beschränkter lokaler Bestand → Synchronisation → serverseitige Reautorisierung | Flutter-Linux-Grundansicht; kein SQLCipher, kein Geräteschutz oder Sync nachgewiesen. |
| G07 Anwendung ↔ Partnersystem | explizite Verbindung zu freigegebenen Partnern/Plugins/KI | Zukunft. Keine ungeprüfte Egress- oder Plugin-Ausführung, keine wirksame Autorisierung durch Modellantworten. |
| G08 Quelle → CI → Artefakt → Betrieb | PR, gepinnte Builds, Scan-Berichte, Build-Kandidat | CI und Scans laufen; BL-002 verhindert serverseitig verbindliche Regeln. Kandidat ist keine Freigabe. |
| G09 Host → Telemetrie → Betreiber | Betriebslog und beschränkte Metrik/Trace → lokale Anzeige | Lokal und gehostet geprüfter Entwicklungsstand; kein Audit-Journal, kein produktiver Fernzugriff. Monitoring-Images mit offenen Befunden. |
| G10 Betrieb → Sicherung/Wiederherstellung | DB, Objekte, Konfiguration und Schlüssel → getrenntes Sicherungsziel → Restore | Zielarchitektur; lokale persistente Volumes und Rollback-Proben sind kein Backup oder Restore. |

## Rückverfolgung zu § 9

| Anforderungsgruppe | Register |
| --- | --- |
| Zugriffskontrolle, IDOR/BOLA, Felder, Mandanten | TM-01, TM-03, TM-04, TM-05, TM-06, TM-08 |
| SQL-Injection; Datenbankmandat und DDL-Trennung | TM-03, TM-04 |
| XSS, CSRF, Sitzungen, Anmeldemissbrauch, API-Limits | TM-02, TM-06 |
| SSRF und Missbrauch von Integration/KI/Plugins, einschließlich Prompt-Injection | TM-08 |
| Unsichere Uploads und Path Traversal | TM-06 |
| Abhängigkeiten, Build und Distribution | TM-09 |
| Datenschutz, Protokollierung und Aufbewahrung | TM-07, TM-10, TM-11, TM-12 |

## Priorisierung und Prüftore

Das [Risiko- und Kontrollregister](risk-register.json) ist die maßgebliche Liste. `critical` bedeutet mögliche Mandantenüberschreitung, unberechtigte Autorität oder existenzielle Daten-/Geschäftsschäden; `high` bedeutet ernsthafte Offenlegung, Manipulation oder Betriebsunterbrechung; `medium` betrifft primär begrenzte betriebliche Auswirkungen. Die Priorität ist keine CVSS-Bewertung. Zustände: `local` (begrenzte lokale Evidenz), `reference` (synthetische Referenz statt Fachruntime), `candidate` (außerhalb der geprüften Basis), `planned` und `external` (externe Entscheidung/Nachweis nötig). Keiner davon ist eine Risikoakzeptanz.

Standard: serverseitig standardmäßig verweigern; Mandant/Gesellschaft, Objekt und Felder nicht aus Client-Claims oder Cache ableiten. Negative Autorisierungsprüfungen müssen mit mindestens zwei unabhängigen Mandanten, mehreren Gesellschaften und unterschiedlichen Rollenzuweisungen stattfinden; eine berechtigte Kontrollanfrage muss erfolgreich bleiben. Die Prüfungen gelten separat für synchrone API, Hintergrundaufgaben, Cache, Suche, Dateien, Benachrichtigungen, Export, KI, Plugins und Echtzeit. Für Rollenwechsel, Sperrungen und Entzug ist zu belegen, dass zuvor zulässiger Zugriff anschließend nicht mehr möglich ist.

Vor Veröffentlichung: offene kritische/hohe Risiken entscheiden und mit Nachweis schließen oder durch den zuständigen Auftraggeber ausdrücklich befristet akzeptieren; keine pauschale Akzeptanz aus einem grünen CI-Lauf. Produktive Freigabe verlangt die [1.0-Prüftore](../project/RELEASE-CRITERIA.md), unabhängige Sicherheitsprüfung und die jeweiligen Fach-/Betriebsnachweise. Sicherheitshinweise nur privat gemäß [SECURITY.md](../../SECURITY.md) melden. Aktualisieren bei neuen Datenarten, Identitäten, Netzwerkgrenzen, Abhängigkeiten, Berechtigungsmodellen und vor Releases. Personenbezogene und betriebliche Details gehören nicht in dieses Register.
