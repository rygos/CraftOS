# Abnahmeprotokoll P00-07 – ASP.NET-Core-Grundanwendung

Prüfdatum: 2026-12-15 · Basis P00-06 · Linux/amd64, .NET SDK 10.0.405 / ASP.NET Core 10.0.16, EF Core 10.0.16, PostgreSQL 18.7 in Rootless Podman 6.2.1 / podman-compose 1.6.0. Das lokal nicht ausreichende System-SDK wurde nicht verändert; verwendet wurde das bereits per Hersteller-SHA-512 geprüfte SDK aus P00-03.

| Prüfpunkt | Ergebnis |
| --- | --- |
| Locked Restore und Release-Build | Alle fünf Projekte erfolgreich, ohne Buildwarnungen. `dotnet ef migrations has-pending-model-changes` meldete keine Abweichung vom Snapshot. |
| xUnit und Projektbasis | 16 xUnit-Tests zu Zugangsdaten, Rollen und Verbindungsoptionen; zusätzlich 27 Projekt- und 6 bisherige Ereignisvertragstests. |
| HTTP und OpenAPI | Kestrel tatsächlich gestartet; System-API, OpenAPI v1, Liveness ohne Migration, Readiness vor und nach Migration sowie bei falscher Schemaversion geprüft. Die gebündelte Konfiguration wird auch bei Start aus einem anderen Verzeichnis geladen. |
| Datenbank und Migrationen | PostgreSQL-Anmeldung und Rechte, getrennte lokale Verbindungsdateien, einmalige Migration und leerer Wiederholungslauf, konkurrierender Lauf mit belegter Sperre, absichtlicher SQLSTATE `42P07` ohne Journaleintrag, verwehrte DDL-/Schreib-/Owner-Rechte und Ablehnung einer zusätzlich gewährten DDL-Berechtigung im Healthcheck. Separate synthetische Umgebung nach dem Lauf bereinigt. |
| Sicherheits-/Paketnachweis | Im Bootstrap-SQL nur SCRAM-Verifier, keine Klartextpasswörter; keine geprüften Datenbank-Secrets in Host-, Migrator- und PostgreSQL-Ausgaben, einschließlich aktivierter PostgreSQL-Dauerprotokollierung. `dotnet package list --project CraftOS.slnx --include-transitive --vulnerable --format json` meldete keinen Treffer für den Projektgraphen (56 unterschiedliche aufgelöste Pakete laut Paketliste ohne `--vulnerable`). Die beiden neuen EF-Entwicklungsartefakte `Microsoft.EntityFrameworkCore.Design` und `dotnet-ef` 10.0.16 deklarieren MIT in ihren Paketmetadaten.[4][5] Keine Aussage über Runtime-/OCI-Layer oder vollständige Distributionsfreigabe. |

`tests/integration/host_smoke.py` protokolliert 38 Prüfungen in einer echten HTTP-/DB-Integration, darunter die Ablehnung einer zusätzlich gewährten Rollenmitgliedschaft ohne Rechtevererbung. Das ist kein Browser- oder ERP-Fach-End-to-End-Test. Noch offen: produktiver TLS-/Deployment-Nachweis, Anwendungsautorisierung, Mandanten-/Gesellschafts-RLS der späteren Fachkontexte, Upgrades zwischen Produktständen, Restore und GitHub-CI (P00-10/P00-11/P01/P19). Kein Docker verwendet.

## Sources

[4] https://api.nuget.org/v3-flatcontainer/microsoft.entityframeworkcore.design/10.0.16/microsoft.entityframeworkcore.design.nuspec
[5] https://api.nuget.org/v3-flatcontainer/dotnet-ef/10.0.16/dotnet-ef.nuspec
