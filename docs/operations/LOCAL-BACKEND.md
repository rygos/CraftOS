# ASP.NET-Core-Host lokal starten

P00-07 · .NET SDK 10.0.405 und die [Podman-Entwicklungsumgebung](INSTALLATION.md). Es ist kein Docker erforderlich. Im Repository-Root ausführen; `dotnet --version` muss den im `global.json` gepinnten Stand melden. Wenn die Systeminstallation abweicht, die freigegebene .NET-10-Version separat installieren und ihr `dotnet` im `PATH` wählen; der vorhandene Systemstand muss nicht ersetzt werden.

```sh
python3 tools/dev.py up
python3 tools/bootstrap_host_db.py
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx -c Release --no-restore

CRAFTOS_DB_MIGRATION_FILE="$PWD/.craftos-dev/host-migration.conn" \
  dotnet src/Host/Migrator/bin/Release/net10.0/CraftOS.Host.Migrator.dll

ASPNETCORE_ENVIRONMENT=Development \
CRAFTOS_DB_RUNTIME_FILE="$PWD/.craftos-dev/host-runtime.conn" \
  dotnet src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll --urls http://127.0.0.1:5180
```

In einem zweiten Terminal:

```sh
curl -fsS http://127.0.0.1:5180/api/v1/system/info
curl -fsS http://127.0.0.1:5180/health/ready
curl -fsS http://127.0.0.1:5180/openapi/v1.json
```

Zum Stoppen `Ctrl+C` im Host-Terminal, danach `python3 tools/dev.py down`. `down` erhält die Datenvolumes. Einen neuen Podman-Hostport nach Einrichtung nicht mit bestehenden Verbindungsdateien vermischen: Der Bootstrap meldet bewusst einen Konflikt, statt bestehende Credentials still zu ersetzen. Für einen zweiten Stack einen separaten Checkout und separate Ports verwenden.

## Lokale Testkonten

Optional für die [Mandantenverwaltung](LOCAL-WEB.md#mandantenverwaltung): Nach dem Bootstrap und der Migration statt des normalen Hoststarts im Repository-Root ausführen. Nur lokal mit synthetischen Daten, ohne externe Weiterleitung oder Tunnel.

```sh
python3 -B tools/dev_accounts.py
DOTNET_ENVIRONMENT=Development ASPNETCORE_ENVIRONMENT=Development \
CRAFTOS_DEV_ACCOUNTS="$PWD/.craftos-dev/accounts/accounts.json" \
CRAFTOS_DB_RUNTIME_FILE="$PWD/.craftos-dev/host-runtime.conn" \
  dotnet src/Host/Web/bin/Release/net10.0/CraftOS.Host.dll --urls http://127.0.0.1:5180
```

Die Zugangsdateien `a` und `b` liegen in `.craftos-dev/accounts/` (Verzeichnis `0700`, Dateien `0600`). Ein neuer Aufruf des Generators ersetzt beide Zugänge bei gleichbleibenden Konto-IDs. Den Host dafür nicht neu starten. Das Manifest enthält Prüfsummen, IDs, Ablauf und das separate Verwaltungsmerkmal. Für dieselben Zuordnungen nicht löschen. Ohne konfiguriertes Manifest oder außerhalb von `Development` ist kein Zugang zur Mandanten-API möglich. [Sicherheitsgrenzen](../security/TENANT-ISOLATION.md).

Für P01-04 den Bootstrap und Migrator erneut ausführen und die Testzugänge neu ausstellen. Testkonto `a` erhält das Entwicklungsrecht zur [Benutzerverwaltung](../user/BENUTZER.md), `b` kann das eigene Profil pflegen. Bei alten Manifesten ohne dieses Merkmal fehlt das Verwaltungsrecht. Die erste berechtigte Anfrage registriert die beiden Testkonten. Erneuern der Zugänge hebt keine Sperren auf.

Für die [Anmeldung](../api/ACCESS-V1.md) ebenfalls Bootstrap und Migrator bis einschließlich `MembershipBinding` und `LoginAccess` ausführen. Konten für lokale Versuche über `a` anlegen und aktivieren. Keine Passwörter oder Einmalwerte in Argumenten oder Protokollen ablegen. Das Entwicklungsprofil erlaubt HTTP nur direkt auf Loopback. Keine öffentliche Weiterleitung oder Weitergabe der Datenbankdateien.

## Anmeldesicherheit

Für [P01-08](../testing/P01-08-ACCEPTANCE.md) Bootstrap und Migration bis `LoginFactors` ausführen. Für lokale Passkeys zusätzlich beim Start des Entwicklungs-Webhosts `CRAFTOS_PASSKEY_ORIGIN=http://localhost:5173` setzen und die Vite-Anwendung unter `http://localhost:5173/mandanten` öffnen. Diese Adresse muss mit dem im Browser verwendeten Ursprung einschließlich Port übereinstimmen. Eine IP-Adresse genügt nicht. Außerhalb von Development ist eine kanonische HTTPS-Adresse mit DNS-Namen ohne Pfad, Query oder abschließenden Schrägstrich erforderlich. Ohne Konfiguration bleibt WebAuthn abgeschaltet.

Die lokale [ASP.NET-Core-Schlüsselablage](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0) liegt im Verzeichnis `identity-keys` neben der Runtime-Datei. Der Entwicklungsprozess braucht darauf Schreibzugriff. Den privaten Elternordner mit Modus 0700 und die Schlüssel unabhängig vom Datenbankzugang schützen. Die XML-Schlüssel sind im lokalen Profil nicht zusätzlich verschlüsselt. Weder in Git aufnehmen noch weitergeben. Bei Verlust lassen sich bestehende App-Schlüssel nicht mehr lesen. Vor produktivem Betrieb braucht es einen geschützten gemeinsamen Schlüsselspeicher, getestete Sicherung und Wiederherstellung, synchronisierte Uhren und eine feste HTTPS-Adresse.

## Offline-Freigabe

Für die [persönliche Gerätefreigabe](../api/OFFLINE-ACCESS-V1.md) gilt ohne Konfiguration eine Dauer von 72 verstrichenen Stunden. `CRAFTOS_OFFLINE_HOURS` akzeptiert ganze Stunden von 1 bis 720. Dieser technische Rahmen folgt dem bestehenden Stundenbereich für Zugänge. Ein leerer oder ungültiger Wert verhindert den Hoststart. Eine Änderung gilt nur für neue Freigaben. Vor der Inbetriebnahme den [Wiederanlauf](RECOVERY.md#offline-geräte) und den Umgang mit verlorenen Geräten prüfen.

Die [serverseitige mobile Anwesenheitszustellung](../api/MOBILE-ATTENDANCE-V1.md) benötigt zusammen mit der Hostversion die additive Migration `MobileAttendanceReceipts` und die Readiness `time_tracking.mobile_attendance_grants_ok()`. Alte Web-Zeiterfassung und mobile terminale Konfliktreservierung werden nur gemeinsam in diesem Modellstand betrieben; keine unvollständige Migration oder Löschung der Journale. Die eigentliche native Queue-Zustellung bleibt ein separater P06-Nachweis.

## Datenbankrollen und Konfiguration

`bootstrap_host_db.py` ist ausschließlich für diesen lokalen Rootless-Podman-Checkout vorgesehen. Es ermittelt den PostgreSQL-Container anhand der projektspezifischen Compose-Labels und stellt die Rollen vom Container aus bereit. Die beiden zufälligen Passwörter werden in separaten, Git-ignorierten Dateien mit Modus `0600` gespeichert. Die Rollenprovisionierung sendet nur gesalzene SCRAM-Verifier an PostgreSQL, keine Klartextpasswörter. Verifier bleiben vertraulich und dürfen auch durch externe SQL- oder Audit-Logger nicht aufgezeichnet werden. `CRAFTOS_DB_RUNTIME_FILE` und `CRAFTOS_DB_MIGRATION_FILE` enthalten nur Dateipfade. Keine Dateiwerte in Logs, Tickets oder Shell-Argumente kopieren. Der Host bekommt nur den Pfad zur Runtime-Datei; derselbe lokale Unix-Benutzer kann technisch beide Dateien lesen. Für echte Betriebssystem-Isolation sind getrennte Dienstidentitäten oder getrennte Secret-Mounts nötig.

- `postgres`: lokaler Entwicklungs-Bootstrap; nicht als ERP-Verbindung verwendbar.
- `craftos_host_owner`: `NOLOGIN`, Eigentümer des Schemas und der Objekte. `craftos_host_migrator` kann die Rolle gezielt annehmen; er erbt ihre Rechte nicht.
- `craftos_tenancy_owner`: separater `NOLOGIN`-Owner von `tenancy`. Der Migrator wechselt nach dem Hostschritt gezielt auf diese Rolle.
- `craftos_identity_owner` ist der getrennte `NOLOGIN`-Owner des Schemas `identity`. Der Migrator übernimmt diese Rolle nach dem Tenancy-Schritt. Für Konten und die Änderungshistorie gelten die [Identity-Regeln](../architecture/IDENTITY.md).
- `craftos_crm_owner` ist der `NOLOGIN`-Owner des Schemas `crm`. Der Migrator übernimmt diese Rolle nach Identity. [Kunden und Kontaktrechte](../api/CRM-V1.md) liegen getrennt vom Kontenbestand.
- `craftos_projects_owner`, `craftos_communication_owner` und `craftos_portal_owner` verwalten die Schemata `projects`, `communication` und `portal` als getrennte Rollen ohne Login. Der Host verwendet fünf Pools mit jeweils maximal 19 Verbindungen für Host und Tenancy, Identity, CRM, CustomerPortal und die übrigen Fachquellen. Die eigene Portalverbindung kann eine Freigabe während des Zugriffs auf Projects sperren.
- `craftos_catalog_owner`, `craftos_documents_owner` und `craftos_assets_owner` besitzen `catalog`, `documents` und `assets` jeweils ohne Login. Sie nutzen denselben abgegrenzten Pool für Fachquellen.
- Vor `AcceptedOrders` die Rollen abgleichen. `projects.order_origin_grants_ok()` prüft Zeilenschutz, Berechtigungen und eindeutige Referenzen der [Auftragsumwandlung](../api/ORDERS-V1.md). Bereits erfasste manuelle Aufträge behalten ihre Nummer.
- Vor `OrderDocuments`, `OrderPost` und `ProjectWork` einen zusammenhängenden Sicherungssatz anlegen, die Rollen aktualisieren und den Migrator für Projects und CustomerPortal ausführen. Die Bereitschaft prüft `projects.order_documents_grants_ok()`, `portal.confirmation_grants_ok()` und `projects.project_work_grants_ok()`. Bestehende Projektakten beginnen ohne neue Einträge. Die Nummernvergabe beachtet übernommene Aufträge. Eigene Formate verlangen M36, der Standard AU bleibt ohne eigene Konfiguration verfügbar. [Projektvertrag](../api/PROJECTS-V1.md) · [Auftragsvertrag](../api/ORDERS-V1.md).
- Vor `Schedules` und `InternalTasks` Vollsicherung prüfen, Rollen abgleichen und anschließend Projects und Communication migrieren. Das Projektjournal akzeptiert fünf weitere Vorgangsarten. `communication.task_grants_ok()` prüft die Rechte und den Zeilenschutz für Zuweisung und Erledigung. Beide Module gemeinsam mit der neuen Hostversion betreiben. [Rückfall und Wiederanlauf](RECOVERY.md).
- `craftos_sales_owner` besitzt `sales` ohne Login. Kalkulation und Angebote haben getrennte Operations- und Zeilenrechte. Interne Angebotszugriffe benötigen zusätzlich die aktuelle Gesellschaft. Das [Kundenportal](../api/QUOTES-V1.md#im-kundenportal) erhält nur eigens freigegebene Kopien in persönlicher Sitzung. Vor der Migration `QuoteApprovals` den Rollenabgleich durchführen. Die Prüfung `sales.quote_approval_grants_ok()` muss für die Laufzeitrolle wahr liefern.
- `craftos_host_runtime`: liest im Host-Schema nur die Capability. Im Schema `tenancy` gelten RLS und gezielte Rechte für Stamm, Mitgliedschaften, Audit und Outbox. Keine Journalrechte, kein DDL und keine Rollenmitgliedschaft. Readiness und Bootstrap prüfen auch unerwartete Spaltenrechte. Der Host migriert beim Start nicht.[1]

Lokal wird eine numerische Loopback-Adresse verwendet. Verbindungen außerhalb des numerischen Loopbacks verlangen `SSL Mode=VerifyFull` in der Connection-Datei; optional `Root Certificate`. Npgsql prüft bei `VerifyFull` Zertifikat und Hostnamen.[3] Ein externes TLS-Deployment wurde in diesem Paket nicht abgenommen.

Der Migrator hält die Sperre auf genau einer offenen, nicht gepoolten PostgreSQL-Verbindung. Eine konkurrierende Instanz beendet sich mit Exitcode `2`; Fehler beenden sich mit `1`. Die Session-Sperre endet automatisch mit der Verbindung.[2] EF führt `__ef_migrations_history` getrennt in `craftos_host`, `tenancy`, `identity`, `crm`, `projects`, `communication`, `portal`, `catalog`, `documents` und `assets`. Bei bestehenden Stacks den Bootstrap erneut ausführen, dann den Migrator. Weder `EnsureCreated` noch Auto-Apply im Webprozess verwenden. Nach einem Teilfehler die Ursache klären und den Migrator erneut starten; bereits bestätigte Schritte bleiben erhalten. Keine Tabellen oder Journalstände manuell löschen.

Neue Migrationen mit `dotnet tool restore` und `dotnet ef migrations add <Name> --context TenancyDbContext --project src/Modules/Tenancy/Infrastructure --startup-project src/Host/Migrator` generieren. Für die Benutzerverwaltung `IdentityDbContext` und `src/Modules/Identity/Infrastructure` einsetzen. Für das CRM `CrmDbContext` und `src/Modules/CRM/Infrastructure` einsetzen. Die Kontexte `ProjectsDbContext`, `CommunicationDbContext`, `CustomerPortalDbContext`, `CatalogDbContext`, `DocumentsDbContext`, `AssetManagementDbContext` und `SalesDbContext` liegen im jeweiligen `src/Modules/<Modul>/Infrastructure`-Projekt. Für den Host `HostDbContext` und `src/Host/Persistence` einsetzen. Nach dem Release-Build mit `dotnet ef migrations has-pending-model-changes --configuration Release --no-build` und denselben Kontext- und Projektparametern prüfen. Anwenden nur über den CraftOS-Migrator mit eigenen Rechten.

## Abnahme reproduzieren

Nach dem Release-Build:

```sh
dotnet test --solution CraftOS.slnx --configuration Release --no-build
python3 tests/integration/host_smoke.py
```

Für den Integrationstest `dotnet` aus dem gepinnten SDK und `psql` im `PATH` halten. Der Test erzeugt einen separaten Stack mit temporären Daten und prüft die tatsächliche Kommunikation über HTTP und PostgreSQL. [Abnahmeprotokoll](../testing/P00-07-ACCEPTANCE.md).

Für die Integrationstests zusätzlich `clamd` und `bubblewrap` mit Benutzer-Namensräumen installieren. Der Host kann ohne [konfigurierten Dokumentenspeicher](DOCUMENT-STORAGE.md) starten. Für `/documents` und die Artikelmedien den Prüfdienst bereitstellen. Freigegebene Dokumente benötigen zudem den privaten S3-Speicher. Für die [Dokumentverarbeitung](DOCUMENT-PROCESSING.md) Tesseract mit deutschen und englischen Daten sowie Poppler einrichten. Die Integrationstests benötigen auch Ghostscript und URW-Schriften. Für [PDF-Briefe](../api/TEMPLATES-V1.md#ausgabe-auf-linux) DejaVu Sans in Normalschrift und Fett installieren, auf Ubuntu über `fonts-dejavu-core`.

## Modulzuordnung

Für die [Unternehmenskonfiguration](../api/COMPANY-SETTINGS-V1.md) liest der Host beim Start `CRAFTOS_COMPANY_ENTITLEMENTS`. Das Format ist `Mandanten-UUID/Gesellschafts-UUID/Modulcode`. Mehrere Einträge werden mit einem Semikolon ohne Leerzeichen getrennt. Erlaubt sind M36 für eigene Nummernkreise und Rechenbelege und M28 für zusätzliche Belegkopien. Die Kopie erfordert beide Freischaltungen. Leere IDs, doppelte Zuordnungen, unbekannte Codes oder ungültige Einträge verhindern den Start. Änderungen auf allen Hosts einheitlich ausrollen. Erst danach die benötigten Module in der Gesellschaft aktivieren.

Ohne gesetzte Zuordnung ist kein Modul lizenziert. Nur in Development mit konfiguriertem lokalem Testmanifest erhält jede Testgesellschaft ohne explizite Liste eine M36-Testzuordnung. Eine explizite Liste ersetzt diese Vorgabe. Die synthetischen XZ-Prüfprofile sind ausschließlich in diesem Entwicklungsmodus verfügbar. Diese Betreiberangaben sind ein technischer Eingang für die isolierte Entwicklungsumgebung. Die kommerzielle Bereitstellung und Vertragsprüfung bleiben P18 vorbehalten.

## Sources

[1] https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying
[2] https://www.postgresql.org/docs/18/explicit-locking.html
[3] https://www.npgsql.org/doc/security.html

Mit `OrderContracts` erhält Projects ein [Vertragsjournal](../api/CONTRACTS-V1.md) und eine eigene Tabelle für die Urkundenabschriften. Die Bereitschaftsprüfung `projects.order_contract_grants_ok()` schließt die bisherigen Projektprüfungen ein. Rolleninitialisierung, Migrator und Host zusammen aktualisieren. Die Betriebsrolle hat auf beiden Tabellen nur Lese- und Einfügerechte unter erzwungenen Zeilenrichtlinien. Die Portalansicht ist auf die Ereignisse der persönlichen Vorlage begrenzt. Für den Nachweis der Freigabe muss das Portal die Zuordnung während der Verarbeitung sperren können.

## Ausgangsrechnungen

Das lokale Bootstrap richtet `craftos_billing_owner` ohne Login und das Schema `billing` ein. Der Migrator übernimmt die Rolle für `InvoiceLedger`. Die Bereitschaftsprüfung `billing.invoice_grants_ok()` schließt die Tabellen für Regeln, Adressprüfungen, Bearbeitungsstände, Originale, Versandversuche und Empfangskopien ein. Eine bereits eingerichtete lokale Umgebung vor der Migration mit den oben beschriebenen Bootstrap-Schritten aktualisieren. Die API selbst migriert beim Start keine Datenbank.

Das lokale Testpostfach kopiert die Belegdatei innerhalb von Billing. Die optionale Einstellung `Billing__TestInterruptDelivery=true` simuliert nur in Development vor dem ersten Empfang eine Störung und beim folgenden Versuch einen Verlust der Bestätigung. Sie ist standardmäßig ausgeschaltet. Die [Testanleitung](../testing/TEST-INFRASTRUCTURE.md#lokale-rechnungsprüfung) beschreibt den Wiederholungsnachweis und die Ausgabe synthetischer Muster.

### Abrechnungsreihen

Nach `InvoiceLedger` führt der Migrator `ProgressInvoices` aus. Die [Erweiterung der Abrechnung](../api/PROGRESS-BILLING-V1.md) verwendet dieselben Rollen. Die Bereitschaft ruft `billing.payment_grants_ok()` auf und prüft darüber die bisherigen Tabellen sowie das neue Zahlungsjournal. Vor dem Start Bootstrap und Migrator aus dem passenden Stand ausführen, anschließend API und Webclient gemeinsam aktualisieren. Frühere Einzelrechnungen, Prüfsummen und Pläne bleiben lesbar. Das neue Recht `billing.payments.record` gezielt der Person zuweisen, die Testeingänge dokumentieren darf.

### Steuerregeln

Für [Steuerprüfung V1](../api/TAX-RULES-V1.md) Host und Webclient gemeinsam aktualisieren. Die Steuerprüfung allein benötigt keine weitere Migration nach `ProgressInvoices`. Regelzeitraum und Zuordnung werden in den vorhandenen versionierten Belegständen geführt. Prüfen Sie beim Testkonto die Rechte `billing.tax.publish` und `billing.tax.assess` getrennt von allgemeiner Regelpflege und Entwurfsbearbeitung. Die Oberfläche zeigt neue Rechte erst nach erneuter Abfrage an. Nach dem Anlegen befristeter Regeln oder steuerlich zugeordneter Belege kein Downgrade auf ältere Leser vornehmen.

### Elektronische Rechnungen

Nach `ProgressInvoices` die Rolleninitialisierung ausführen und die Migration `ElectronicInvoices` anwenden. Web, Host und [Dokumentverarbeitung](DOCUMENT-PROCESSING.md) gemeinsam aktualisieren. Die Betriebsbereitschaft des Hosts prüft auch `billing.electronic_grants_ok()`. Für den Empfang ist der [Dateiprüfdienst](DOCUMENT-STORAGE.md) erforderlich. Ohne laufenden Dokumentprozessor stehen die Erstellung und das Einlesen von ZUGFeRD nicht zur Verfügung. Ein fehlender Dienst ergibt beim betroffenen Vorgang 503. Die isolierte Testsignatur ist ausschließlich für erzeugte Musterdaten bestimmt. [Berechtigungen und Dateigrenzen](../api/ELECTRONIC-INVOICES-V1.md) vor dem Versuch prüfen.

Für [Rechnungskorrekturen](../api/CORRECTIONS-V1.md) vor der Umstellung sichern. Nach `ElectronicInvoices` die Migration `InvoiceCorrections` anwenden und Host und Web gemeinsam aktualisieren. Sie ergänzt die Referenz auf das Original, Eindeutigkeit und Berechtigungskontexte in der vorhandenen Akte. Frühere Rechnungen bleiben ohne Quellverweis lesbar. Nach ersten Korrekturen einen Rückfall nur über eine abgeglichene Sicherung planen, damit neu hinzugekommene Belege erhalten bleiben.

### Zahlungskonto und Testadapter

Nach `InvoiceCorrections` richtet `InvoiceAccounts` das Zahlungsjournal ein. Die Bereitschaft nutzt `billing.account_grants_ok()` einschließlich der bisherigen Prüfungen. Vorab die lokale Rolleneinrichtung aktualisieren. Für die automatisierte [Zahlungsprüfung](../testing/P03-14-ACCEPTANCE.md) das Programm `zbarimg` installieren, unter Debian und Ubuntu im Paket `zbar-tools`.

Nur mit Development und der bereits beschriebenen lokalen Kontendatei sind die Testanbieter und der simulierte Stichtag verfügbar. Die Schlüssel entstehen bei jedem Start neu. Nach einem Neustart für eine offene Anfrage die Testantwort neu abrufen. Ein realer Zahlungsdienst oder eine elektronische Kasse werden hier nicht konfiguriert. [Ablauf und Rechte](../api/PAYMENTS-V1.md)

Für [Leistungsverzeichnisse](../api/GAEB-V1.md) folgt `GaebDrafts` in Sales auf `QuoteApprovals`. Sie ergänzt die Tabelle `sales.gaeb_draft` und die Bereitschaftsprüfung `sales.gaeb_grants_ok()`. Vor dem Wechsel sichern und den Migrator vor dem Host ausführen. [Hinweise zur Wiederherstellung](RECOVERY.md). Die XML-Verarbeitung benötigt keine externen Dienste.

## Abnahmen und Gewährleistung

Nach `OrderContracts` die Projects-Migration `ProjectInspections` anwenden. Sie erweitert die zulässigen Eintragsarten im vorhandenen Projektjournal. Host und Web gemeinsam aktualisieren. [Zugriffsrechte](../api/ABNAHMEN-V1.md) getrennt vergeben. Für Fotoablage und Abruf die [Dokumentdienste](DOCUMENT-STORAGE.md) betreiben und den Schlüsselbund für die geschützten Unterschriften dauerhaft sichern.

## Lieferanten

Vor dem Einsatz von [Purchasing V1](../api/PURCHASING-V1.md) die Rolleninitialisierung erneut ausführen. Sie legt `craftos_purchasing_owner` ohne Anmeldung an und ordnet das Schema `purchasing` zu. Die Migration `SupplierDirectory` legt Nummern und drei getrennte Verläufe an. Die Bereitschaft prüft `purchasing.supplier_grants_ok()` und die Abschottung der Migrationshistorie. Die Tagesgrenze für Bewertungen und das vorgeschlagene Bestelldatum ist Mitternacht in Europe/Berlin.

## Bestellwesen

Nach der Rolleninitialisierung die Migration `PurchaseOrders` mit dem Migrator anwenden. Sie ergänzt sechs Tabellen im vorhandenen Schema `purchasing`. Die Bereitschaft kontrolliert auch die neuen Tabellen und Rechte. Vor dem Test den [Vertrag](../api/BESTELLUNGEN-V1.md) für die benötigten Leserechte und die Gesellschaftszuordnung beachten.

Der Host aktiviert das lokale Testpostfach ausschließlich unter `Development` mit konfiguriertem `CRAFTOS_DEV_ACCOUNTS`. In anderen Umgebungen ist `testEnabled` falsch. Zum Test keine echten Lieferantendaten oder Postfächer verwenden.

## Rechnungsabgleich

Vor dem [Abgleich](../api/RECHNUNGSABGLEICH-V1.md) die [Rolleninitialisierung](#datenbankrollen-und-konfiguration) aktualisieren und die Migration `20261221131236_InvoiceMatching` im Purchasing-Kontext anwenden. Sie ergänzt `purchasing.invoice_match` und beschränkt die Einsicht in historische Lieferantenangaben beim Abgleich auf die zur Bestellung gehörende Fassung. Der Laufzeitzugang benötigt Leserecht und darf Zuordnungen nur einfügen. Die Bereitschaft prüft `purchasing.match_grants_ok()`.

Die [Anleitung](../user/RECHNUNGSABGLEICH.md) verwendet synthetische Belege. Ein fehlgeschlagener zweiter Schreibschritt kann eine gespeicherte Zuordnung mit offenen Kosten hinterlassen. Den aktuellen Stand der Rechnung und der Projektakte prüfen und die Übernahme mit den gespeicherten Zielen fortsetzen. Vor einem Versionswechsel die [Wiederherstellung](RECOVERY.md#bestellungen) berücksichtigen. Keine Tabelle mit belegten Zuordnungen zurücksetzen.

## Lagerbestand und Bedarf

Der Migrator führt `StockLevels` unter der eigenen Rolle für Inventory und `StockCoverage` für Purchasing aus. Der lokale Bootstrap ergänzt die Rolle auch bei einer vorhandenen Entwicklungsdatenbank. [Bereitschaft und Integration](../../tests/integration/host_smoke.py) prüfen den Tabellenzugriff, erzwungene Zeilenrichtlinien sowie fehlende Änderungsrechte. Bei einer fehlerhaften Rollenkonfiguration meldet der Host fehlende Bereitschaft. Die [Bedarfsermittlung V1](../api/BEDARFSERMITTLUNG-V1.md) nutzt vorhandene Artikelvarianten und die Einkaufsdaten der eigenen Gesellschaft.

## Lagerstruktur

Nach `StockLevels` führt der Migrator `Warehouses` aus. Die [Lager-API](../api/LAGERSTRUKTUR-V1.md) nutzt die Niederlassungen aus Tenancy und die aktiven Lieferanten aus Purchasing. Die bisherigen Lagerkonten bleiben erhalten. Die Lagerverwaltung ordnet vorhandene Kürzel einzeln einer Niederlassung und einem ersten Platz zu. Die Bereitschaftsprüfung kontrolliert die sechs zusätzlichen Tabellen, ihre Richtlinien und Berechtigungen. Die Laufzeitrolle darf neue Fassungen anfügen, aber bestehende weder überschreiben noch entfernen.

Die folgende Migration `MaterialJournal` erweitert die Buchungen und ergänzt fünf fortgeschriebene Tabellen. Der Bereitschaftstest prüft die Richtlinien und Zugriffsrechte. Für einen [Auftragsbezug](../api/BESTANDSBEWEGUNGEN-V1.md) liest der Host den Auftrag über Projects. Die Buchung selbst bleibt in Inventory. Für den lokalen Test zwei Lager mit derselben Variante und Einheit, einen Auftrag derselben Gesellschaft und einen zweiten Benutzer mit Zugang zu nur einem Lager verwenden.

`ReservationPicking` ergänzt `picked_delta` mit dem Anfangswert null Stück für alle vorhandenen Reservierungen und Freigaben. Die Datenbankrichtlinie lässt Ausgaben nur im Buchungsmodus, andere Reservierungsschritte nur im Reservierungsmodus zu. Vorhandene Mengenbindungen bleiben erhalten. Nach einer Ausgabe den [Reservierungsverlauf](../api/RESERVIERUNGEN-V1.md) und die Sequenznummer im Journal vergleichen.

Vor der Migration `GoodsReceipts` die Rolleninitialisierung ausführen. Die Bereitschaft prüft die drei zusätzlichen Tabellen mit ihren Zugriffen. Die Migration ergänzt das Bedarfsdatum als berechnete Spalte. Eine vorhandene Testbestellung mit Status `sent` oder `confirmed` erscheint unter [Liefertermine](../api/WARENEINGANG-V1.md) auch ohne neuen Beleg. Für die spätere Buchung einen passenden Lagerartikel mit derselben Einheit am Ziel einrichten.

Vor `StockCounts` die Rolleninitialisierung ausführen. Nach der Migration prüft die Bereitschaft die Rechte auf `inventory.stock_count`. Für den [Inventurtest](../testing/P04-08-ACCEPTANCE.md) brauchen Sie ein Etikett für eine bereits im Lager geführte Variante und zwei Personen mit Zugriff auf das Lager. Die Freigabe ist getrennt von der Erfassung zu vergeben.

Vor `SupplierReturns` die Rolleninitialisierung ausführen. Die Bereitschaft prüft mit `purchasing.claim_grants_ok()` die beiden zusätzlichen Tabellen. Der [Retourentest](../testing/P04-09-ACCEPTANCE.md) verwendet einen Wareneingang mit zwei getrennten Konten für Erfassung und Entscheidung. Für eine gebuchte Teilretoure braucht das erfassende Konto zusätzlich die Berechtigung zur Bestandsbuchung.

## Nachfüllung

Die [Nachfüllvorschläge](../api/NACHFUELLUNG-V1.md) berechnet Inventory beim Laden eines Fahrzeug- oder Baustellenlagers. Die vorhandenen Tabellen und Rechte reichen aus. Weder eine neue Migration noch ein Hintergrunddienst ist nötig. Eine Bestätigung verwendet die vorhandene Umlagerung mit zwei zusätzlichen Schwellenrevisionen. Prüfen Sie beim Test beide Salden und die Herkunft im Journal.

## DATANORM 4 und 5

Das [DATANORM-Profil](../api/DATANORM-V1.md) nutzt die vorhandenen Tabellen und den Schlüsselspeicher des Hosts. Für die Artikelsätze ist keine neue Migration erforderlich. Anfragen enthalten Dateidaten und Einkaufskonditionen. Protokollieren Sie weder Anfragekörper noch Tickets oder Anmeldeinformationen. Bei einer Unterbrechung zuerst den Preisverlauf prüfen. Eine erneute Vorschau zeigt nur die noch wirksamen Änderungen.

## IDS Connect

Im Entwicklungsbetrieb mit eingerichteten lokalen Konten ist für berechtigte Nutzer mit `purchasing.orders.test` ein Testshop verfügbar. Er setzt einen HTTP-Ursprung auf der Loopback-Adresse und einen Lieferanten ohne konfigurierte Shopadresse voraus. Für das [IDS-Profil](../api/IDS-CONNECT-V1.md) ist keine Datenbankmigration nötig.

Für einen vereinbarten Shop hinterlegen Sie in der Hostkonfiguration `Ids:Origin` als exakten öffentlichen HTTPS-Ursprung von CraftOS ohne abschließenden Schrägstrich. Der Schlüssel `Ids:Shops:{Mandant}:{Gesellschaft}:{Lieferant}` enthält die vollständige HTTPS-Adresse des vereinbarten Shop-Einstiegs. Jede ID steht im GUID-Format N mit 32 Hexadezimalzeichen ohne Bindestriche. Bei Umgebungsvariablen trennt ein doppelter Unterstrich die Segmente. Keine Zugangsdaten, Abfrageparameter, Fragmente oder Loopback-Adressen beim Shop hinterlegen. Die Rückgabe muss vom gleichen Ursprung wie der eingetragene Shop kommen. Die direkte Verbindung zum Host muss die geltenden TLS- und Netzwerkregeln erfüllen.

Die drei Schritte Start, Rückgabe und Abruf benötigen denselben laufenden Host. Ein Neustart beendet offene Sitzungen. Nach 15 Minuten ist ein neuer Start nötig. Anfragen an den Rückgabepfad enthalten einen Einmalschlüssel. Protokollieren Sie weder den konkreten Pfad noch Formularinhalte oder das Ergebnis der Prüfung. Prüfen Sie vor der Anbindung eines Lieferanten gemeinsam das [unterstützte Profil](../api/IDS-CONNECT-V1.md#unterstütztes-xml-profil) und einen Rücklauf ohne Bestellung. Ein produktiver Shop wurde in P04-12 nicht abgenommen.

## Lieferantenabfragen

Der [Adapter für Preis und Verfügbarkeit](../api/PREISABFRAGE-V1.md) verwendet ein serverseitig eingerichtetes Konto je Mandant, Gesellschaft und Lieferant. Die drei Schlüssel im Abschnitt `Wholesale` sind die jeweiligen GUIDs im Format `N` ohne Bindestriche.

| Umgebungsschlüssel mit Platzhaltern | Inhalt |
| --- | --- |
| `Wholesale__<Mandant>__<Gesellschaft>__<Lieferant>__Url` | Fest vereinbarte HTTPS-Adresse für den POST-Aufruf ohne Benutzerinfo, Query oder Fragment. |
| `Wholesale__<Mandant>__<Gesellschaft>__<Lieferant>__Account` | Kundennummer dieses Betriebs beim Lieferanten. |
| `Wholesale__<Mandant>__<Gesellschaft>__<Lieferant>__Token` | Nur für diesen Zugang ausgestelltes Bearer-Token mit Leserecht für die Abfrage. |

Zugangsdaten über die geschützte Hostkonfiguration bereitstellen. Keine Zugangsdaten in URL, Frontend, eingecheckten Dateien oder Protokollen. Ausgehende Verbindungen auf die vereinbarten Anbieter beschränken. Nach einer Änderung der Umgebung den Host neu starten. Anschließend die Zuordnung und das Antwortprofil für jedes freigegebene Konto mit dem Partner prüfen. Der Browser erhält weder URL noch Token oder Kundennummer. Bei unvollständiger Konfiguration zeigt er **Kein Zugang**.

Ohne Abschnitt `Wholesale` steht ausschließlich unter `Development` mit `CRAFTOS_DEV_ACCOUNTS` und dem Recht `purchasing.orders.test` zusätzlich zu den Einkaufsrechten der [Testadapter](LOCAL-WEB.md#lieferantenabfragen) bereit. Sobald der Abschnitt vorhanden ist, gibt es auch für fehlende Konten keinen Ersatz durch Testwerte. Der Abruf benötigt keine Schemaänderung und speichert keine Kopie eines Angebots.

## Lieferantendienste

Die [neun Profile](../api/LIEFERANTENDIENSTE-V1.md) trennen zwei lokale Katalogimporte und sieben Online-Testadapter. Die Migration `20261219012439_TradeReplySupplier` erweitert die Leseregel für Lieferantenrevisionen bei einer Bestellantwort. Führen Sie die Migration mit dem üblichen Migrator aus. Bei einer Rücknahme zuerst den neuen Antwortweg stilllegen. Das Zurücksetzen der Leseregel löscht keine Einkaufsnachweise.

### Einen Testadapter einrichten

1. Verwenden Sie einen isolierten Entwicklungsmandanten mit synthetischen Daten. Der Host benötigt `Development`, eingerichtete lokale Konten über `CRAFTOS_DEV_ACCOUNTS` und die [passenden Rechte](../api/LIEFERANTENDIENSTE-V1.md#artikel-und-warenkorb). Bei anderer Umgebung oder fehlenden Konten bleibt die Testverbindung gesperrt.
2. Ohne den Abschnitt `TradeAdapters` antwortet im Entwicklungsbetrieb die lokale Simulation. Sie verwendet das Musterkonto `HK100` sowie die Lieferantennummer als Partner, bei SHK-Connect `4711` und bei Open Connect `4812`. Sobald der Abschnitt Einträge enthält, sind **ausschließlich** einzeln freigegebene Testverbindungen aktiv. Es gibt dann keinen Rückfall auf die Simulation für fehlende Profile.
3. Hinterlegen Sie im geschützten Hostbetrieb für jede Kombination den Konfigurationspfad `TradeAdapters:{Mandant}:{Gesellschaft}:{Lieferant}:{Profil}`. Die drei IDs haben GUID-Format N, jeweils 32 Hexadezimalzeichen ohne Bindestriche. Bei Umgebungsvariablen trennen zwei Unterstriche die Pfadteile. Verwenden Sie als Profil `omd`, `shk`, `open`, `ugl`, `oci`, `opd` oder `edi`.

| Schlüssel unter diesem Pfad | Inhalt |
| --- | --- |
| `Mode` und `Approved` | Exakt `test` und `true`. Die Freigabe gilt nur für den bezeichneten Testanschluss. |
| `Contract` und `Release` | `craftos.trade/1` und eine kompatible Adapterversion wie `1.0` oder `1.8.2`. Die Version der Fachnachricht ist davon unabhängig. |
| `Url` | Vollständiger HTTPS-Endpunkt des vereinbarten Testadapters ohne Benutzerdaten, Query, Fragment oder Loopback-Adresse. Zielnetz und Zertifikatskette vor der Freigabe separat kontrollieren. |
| `Account` und `Partner` | Abgestimmte Kontonummer und externe Lieferantenkennung, bei den Verzeichnissen numerische Unternehmens-ID. Jeweils maximal 35 Zeichen, bei UGL zehn. |
| `Token` | Getrennter Bearer-Zugang für genau diesen Testadapter. Nur im Secret Store oder der geschützten Prozessumgebung setzen. Keine Ablage in Projektdateien, URLs oder Prüfprotokollen. |

Der Host sendet nur an das konfigurierte Ziel. Der Client folgt keinen Weiterleitungen, führt keine Cookies und protokolliert weder Header noch Nutzdaten. Zeitlimit fünf Sekunden, Antwortheader höchstens 16 KiB, Antwortkörper höchstens 750.000 Bytes. Betreiben Sie die Gegenstelle mit einem eigenen Testkonto und beschränken Sie ausgehende Verbindungen auf vereinbarte Ziele. Ein konfigurierter Testadapter erhält bei der expliziten EDIFACT-Antwortabfrage die vollständige synthetische Bestellnachricht.

### Wechsel und Rücknahme

Vor einem Wechsel laufende EDI-Rückmeldungen mit der ursprünglichen Bindung abschließen. Sichern Sie die funktionierende Konfiguration einschließlich Verweis auf die Zugangsversion. Stellen Sie den Adapter getrennt vom CraftOS-Host bereit. Ändern Sie nur den betreffenden Eintrag und laden Sie die Konfiguration neu. Bei Umgebungsvariablen den Host neu starten. Prüfen Sie mit derselben Artikelzuordnung Version, Gegenkonto, Referenz, Positionen, Summe und Testkennzeichnung. Ein neuer Host-Build ist für einen kompatiblen Adapterwechsel nicht erforderlich.

Bei einem Fehler `Approved` auf `false` setzen. Zur Rückkehr den vorigen Endpunkt, Vertrag, Version und Konten wiederherstellen und erneut prüfen. Den gesamten Abschnitt zu entfernen würde im Entwicklungsbetrieb wieder die lokale Simulation aktivieren. Bei einer abweichenden Hauptversion bleibt das einzelne Profil inaktiv. Eine geänderte Bindung entwertet offene Übernahmetickets und sperrt Antworten zur früheren EDI-Konfiguration. Andere Profile behalten ihre eigene Freigabe.

### Offene Voraussetzungen je Profil

| Profil | Vor einer echten Anbindung zu beschaffen und zu prüfen |
| --- | --- |
| Open Masterdata | Vollständige Partnerspezifikation, Produkt- und Herstellerkennungen, Zugangsverfahren, Nutzungsrechte für Dokumente und Bilder sowie freigegebene Dateitypen. |
| SHK-Connect | Testzugang und Unternehmens-ID des Verzeichnisses, freigegebene Dienstbeschreibung und Beispiele mit Statuscodes. |
| Open Connect | Separater Verzeichniszugang, Unternehmens-ID, Dienstbeschreibung und Berechtigung zur Auskunft. |
| UGL | Vereinbarte Dateifassung, Kundennummer, Lieferantenkennung, Preis- und Einheitencodes und zugelassener Transport. |
| OCI | Shopfreigabe, Testkonto, Rückgabefelder, Einheitencodes und abgestimmter Übergabeweg. Ein Shop-Login ist nicht Teil dieses Tests. |
| ELDANORM | Freigegebene Lieferantendatei mit passendem Satzprofil, Bezugsdatum, Preisschlüssel und belegtem Nutzungsrecht. |
| BMEcat | Freigegebener Katalog mit Schemafassung, Lieferantenzuordnung, Preiseinheiten und Nutzungsrecht. |
| EDIFACT/EDI | Partnervereinbarung für ORDERS und ORDRSP, Kennungen, Testpostfach, Referenz- und Wiederholungsregeln, Transport- und Empfangsnachweise. |
| Herstellerkonfiguration / xi:opd | Freigabe des Herstellers, verbindliches Schema, eindeutige Variantenabbildung, Preisbasis, Testkonto und Referenzrückgabe. |

Die lokalen Katalogtests belegen nur die dokumentierten Teilprofile. Erfolgreiche Tests setzen keine Produktionsfreigabe. Die Online-Adapter dieses Pakets bieten keinen Produktivmodus.

## P05-01

[Mitarbeiterstammdaten](../api/MITARBEITENDE-V1.md)

Für bestehende Instanzen die Rollen mit der versionierten `host-roles.sql` aktualisieren und den Migrator vor dem Webhost ausführen. Die Migration `20261221153008_EmployeeDirectory` richtet das Schema `personnel` mit eigener Versionshistorie ein. Der Laufzeitzugang benötigt SELECT und INSERT auf `employee` und `employee_revision`. Die Bereitschaftsprüfung kontrolliert die Rechte und erzwungene Zeilensicherheit über `personnel.directory_grants_ok()`.

Die drei Rechte zum Lesen, Ändern und Verknüpfen getrennt zuweisen. Im Testsystem mit zwei Konten eine Person ohne Anmeldung anlegen, den Eintrag in einer zweiten Gesellschaft suchen und den Lesezugriff ohne Kontodaten prüfen.

## P05-02

[Kalender](../api/KALENDER-V1.md)

Der Migrator führt die eigene Versionshistorie im Schema `scheduling`. Nach Änderung der Rollen und Migration muss `/health/ready` auch die Tabellen für Termine und Kanalnachweise bestätigen. Die Datenbank braucht keine Mail-Verbindung. Das lokale Postfach speichert nur den geprüften Testtext. Fehlerfälle über den Status am Termin prüfen. Keine echten Adressen für Tests hinterlegen.

## P05-12 · Dedizierte Testkalender

Voraussetzung ist ein isolierter Linux-Host im Entwicklungsmodus mit synthetischen Testdaten. Die Rollen und [Sicherung](RECOVERY.md#p05-12--kalenderverbindungen) vor der Migration prüfen. `20261223071500_DedicatedCalendars` folgt auf `MobileOrderAssignments`. Nach der Migration Rollenbootstrap, `scheduling.calendar_grants_ok()` und `/health/ready` erneut prüfen. Der Host benötigt keine weitere Dienstregistrierung. Ohne Einrichtung erfolgt kein Kalenderverkehr.

Die [Integrationsprüfung](../testing/P05-12-KALENDERABGLEICH.md) erstellt mit Laufzeitwerten zwei kurzlebige TLS-Anbieter auf Loopback. Die privaten Dateien liegen ausschließlich im temporären Verzeichnis des Tests. Die normale Laborinstallation liefert keine echten Konten, Autorisierungsdaten oder App-Schlüssel aus.

### Voraussetzungen für eine später gesondert freigegebene Anbieterprobe

Vor einem externen Versuch sind je Anbieter Testkonto, Testkalender, App-Registrierung, Rechte, Rücksprungadresse und Entfernung der Freigabe separat zu bestätigen. Weder persönliche noch gemeinsam verwendete Kalender zulassen. Das delegierte Outlook-Recht kann technisch mehr Kalender bearbeiten. Das Konto darf deshalb ausschließlich synthetische Testinhalte besitzen. Ein Google-Kalender muss zuvor von derselben App erzeugt worden sein. Das Testprofil legt keine Kalender an und sucht nicht im Kontobestand.

`DOTNET_ENVIRONMENT` und `ASPNETCORE_ENVIRONMENT` müssen beide `Development` sein. `CRAFTOS_DEDICATED_CALENDARS_FILE` benennt eine absolute reguläre JSON-Datei außerhalb von Repository, Webroot, Protokoll- und Exportverzeichnissen, ohne symbolischen Link. Das private Verzeichnis gehört dem Dienstkonto (0700), die Datei hat Modus 0400 oder 0600. Bei Änderungen eine vollständig vorbereitete Datei atomar ersetzen. Keine Zugangsdaten über Shellargumente, Telemetrie, Bildschirmaufnahmen oder Fehlerberichte weitergeben.

Die Datei enthält ein Array mit höchstens einem Eintrag je Anbieter. Je Eintrag gelten diese Felder.

| Feld | Inhalt |
| --- | --- |
| `tenant`, `company`, `owner` | UUIDs des Mandanten, der Gesellschaft und des ausdrücklich autorisierten Inhaberkontos |
| `connection`, `provider` | Bleibende zufällige UUID je Verbindung und `google` oder `outlook` |
| `calendarId` | Feste sekundäre Google-ID mit Endung `@group.calendar.google.com` und Kalenderzeitzone UTC oder die ID eines bearbeitbaren, nicht als Standard verwendeten Outlook-Kalenders. Name in beiden Fällen genau `CraftOS Test`. |
| `clientId`, `clientSecret` | Kennung und vertraulicher Wert der eigenen Web-App. Google-ID endet auf `.apps.googleusercontent.com`, Outlook-ID ist eine UUID. Getrennte App-Geheimnisse. |
| `directory` | Nur Outlook, feste UUID des Microsoft-Verzeichnisses |
| `origin` | Eigener HTTPS-Ursprung ohne Pfad und abschließenden Schrägstrich. Rückgabe genau `/calendar-google.html` bzw. `/calendar-outlook.html` am Ursprung registrieren. |
| `key`, optional `previousKey` | Jeweils 32 zufällige Bytes in Base64, für jede Verbindung unabhängig aus geschützter Ablage bereitgestellt. Separat von Datenbank und Backups verwalten. |

Das zusätzliche Feld `syntheticPort` wird ausschließlich vom lokalen HTTPS-Test verwendet. Die lokalen Entwicklungszugänge sind nur für diesen synthetischen Modus zulässig. Eine externe Anbieterprobe erfordert eine regulär angemeldete persönliche Sitzung, deren Gültigkeit vor jedem Anbieteraufruf und dem lokalen Ergebnis erneut geprüft wird. Es lässt nur einen nicht privilegierten Port an 127.0.0.1 und eine separate Loopback-Weboberfläche zu. Für eine externe Testeinrichtung muss es fehlen. Keine Weiterleitung an private Proxys oder alternative Endpunkte. Ausgehende Ziele sind je nach Freigabe ausschließlich `accounts.google.com`, `oauth2.googleapis.com`, `www.googleapis.com` oder `login.microsoftonline.com`, `graph.microsoft.com`, jeweils über HTTPS. Bei der Rückgabe Abfrageparameter aus Zugriffsprotokollen ausschließen, Antworten nicht zwischenspeichern und keine Analyse-Skripte einfügen. Die Rückgabeseiten entfernen die URL-Parameter und übergeben einen kurzlebigen Code an das ursprüngliche Fenster.

Zur Schlüsselrotation den bisherigen Schlüssel in `previousKey` übernehmen, einen neuen `key` setzen, jede Verbindung erfolgreich prüfen und danach den alten Schlüssel entfernen. Die Anwendung versiegelt die Zugangsdaten bei Erfolg erneut. Bei Entzug zuerst lokal trennen und die App-Einwilligung im jeweiligen Testkonto aufheben. Das Entfernen der Datei sperrt weitere Vorgänge, löscht aber keinen bestehenden verschlüsselten Datensatz. Bei vermutetem Abfluss auch das App-Geheimnis beim Anbieter ersetzen. [Betriebsgrenzen und Wiederanlauf](../testing/P05-12-KALENDERABGLEICH.md) beachten.

## P05-03

[Plantafel](../api/PLANTAFEL-V1.md)

Die Plantafel verwendet das Kalenderjournal ohne eigene Kopie. Nach der Aktualisierung die zentrale Berechtigung nur dem dafür zuständigen Personenkreis zuweisen. Bei fehlenden Einträgen zuerst Gesellschaft, aktive Kontoverknüpfung, Niederlassung sowie die Filter prüfen.

## P05-04

[Team- und Ressourcenplanung](../api/RESSOURCEN-V1.md)

Nach der Migration ResourcePlanning die Bereitschaft und die Rechte für Disposition, Ressourcen und Gesellschaften prüfen. Für einen Testbetrieb Wetterwerte am Einsatzort manuell anlegen. Zu alte Berichte ergeben unbekanntes Wetter. Bei konkurrierenden Buchungen zuerst Auslastung und Kalenderrevision laden. Keine direkte Änderung an den Journaltabellen vornehmen.

## P06-02 · Mobile Aufträge

Vor dem Wechsel den [Gesamtstand sichern](RECOVERY.md#p06-02--mobile-aufträge) und die Rollen wie oben einrichten. Der Migrator ergänzt `20261223062602_MobileOrderAssignments` nach `ResourcePlanning` im Journal `scheduling.__ef_migrations_history`. Der bestehende Kalender und die Besetzungen bleiben unverändert. Es gibt keine automatische Zuordnung für Altbestände.

Migration wiederholen, Rollenbootstrap nochmals ausführen und `scheduling.mobile_orders_grants_ok()` sowie `/health/ready` prüfen. Erst anschließend die [Einzelrechte](../user/RECHTE.md#mobile-aufträge) gezielt vergeben und mit synthetischen Konten [prüfen](../testing/P06-02-MOBILE-AUFTRAEGE.md). Ein früherer Host kennt die neuen Routen nicht. Für die Rückkehr zum vorigen Host das Journal erhalten. Eine datenlöschende Rückmigration ist ausgeschlossen.

## P05-05

[Pflichtqualifikation](../api/RESSOURCEN-V1.md#pflichtqualifikation)

Vor dem Wechsel sichern, bisherige Hosts anhalten, den versionierten Bootstrap und anschließend den Migrator ausführen. `20261222063312_EmployeeQualifications` ergänzt die leere Tabelle `personnel.employee_qualification`. Bestehende Reservierungen brauchen keine Nachpflege. Erst nach Umstellung aller Hosts und erfolgreichem `/health/ready` Anforderungen mit der neuen Kennung senden. Ältere Hosts kennen das erweiterte Reservierungsformat nicht.

Bootstrap und Bereitschaft prüfen weiterhin die Leserechte an den bisherigen Zeitfenstern über `personnel.qualification_grants_ok()`. Die additive Migration `20261222094346_QualificationDirectory` legt `personnel.qualification_kind` und `personnel.qualification_assignment` an. Sie übernimmt keine Namen oder Gültigkeitstage aus alten Zeitfenstern und verändert keine Buchung. Der Host prüft bei der Bereitschaft zusätzlich `personnel.qualification_directory_grants_ok()` für die neuen Spaltenrechte und RLS.

Nach der Migration mit getrennten synthetischen [Fachrollen](../user/RECHTE.md#qualifikationen) eine Art und Zuordnung anlegen. Die [Prüffälle](../testing/P05-05-QUALIFIKATION.md) einschließlich Widerruf und erneuter Deckung im isolierten Testbestand ausführen. Es gibt keine automatische Rollenerweiterung oder Zuweisung. Bei einem widersprüchlichen Stand die Umstellung anhalten und den [Gesamtsatz prüfen](RECOVERY.md#p05-05).

## P05-08 · Abwesenheiten

Vor dem Wechsel den [Gesamtstand sichern](RECOVERY.md#p05-08--abwesenheiten) und die alten Hosts anhalten. Den versionierten Rollenbootstrap und anschließend den CraftOS-Migrator ausführen. `20261222120353_AbsenceDirectory` legt im vorhandenen Schema `personnel` die zwei leeren Tabellen `absence_period` und `absence_detail` an. Der bisherige Kalender bleibt erhalten. Alle Hosts gemeinsam umstellen, da ältere Versionen neue Sperren nicht prüfen.

`/health/ready` und der erneute Bootstrap prüfen die Spaltenrechte und Zeilenisolation über `personnel.absence_grants_ok()`. Erst nach erfolgreicher Prüfung die [HR-Rechte](../user/RECHTE.md#abwesenheiten) gezielt vergeben. Den [Funktionsnachweis](../testing/P05-08-ACCEPTANCE.md) mit isolierten synthetischen Konten durchführen. Bei einem abweichenden Stand die Umstellung anhalten und den vollständigen Sicherungsstand prüfen.

## P05-06 · Eigene Zeiten

Vor dem Wechsel den Gesamtstand [sichern](RECOVERY.md#p05-06--eigene-zeiten) und die bisherigen Hosts anhalten. Mit `python3 tools/bootstrap_host_db.py` zuerst die Rollen und Schemata aktualisieren. Der neue Eigentümer `craftos_time_tracking_owner` hat keinen Login. Nur der Migrator übernimmt diese Rolle für sein Fachschema.

Den Migrator wie oben ausführen. Das Journal `time_tracking.__ef_migrations_history` enthält anschließend `20261221212611_InitialTimeTracking`, `20261222100712_OwnTimesheets`, `20261222135325_OwnAllocations`, `20261222152228_TimeCorrections`, `20261222190159_MonthlyPeriods` und `20261222195005_PeriodWithdrawal`. Der zweite Lauf meldet den aktuellen Stand. Eine Aufzeichnung aus dem ersten Schema behält ihre Zeiten und hat keine Anfragekennung. Bereits vorhandene Anfragekennungen bleiben beim Upgrade erhalten. Es gibt keine datenlöschende Rückmigration.

Vor der Freigabe des Hosts `/health/ready` prüfen. `time_tracking.own_grants_ok()` kontrolliert Eigentümer, erzwungene Zeilenisolation, Richtlinien und Spaltenrechte. Die Laufzeit kann weder Zeitdaten ändern oder löschen noch das Migrationsjournal lesen. Die [persönlichen Rechte](../user/RECHTE.md#eigene-zeiten) und die aktive Zuordnung werden gesondert eingerichtet. Für die [Abnahme](../testing/P05-06-EIGENERFASSUNG.md) ausschließlich synthetische Daten verwenden.

## P05-06 · Wochenmodelle

Vor dem Wechsel den [Gesamtstand sichern](RECOVERY.md#p05-06--wochenmodelle) und alte Hosts anhalten. Nach dem Rollenbootstrap den Migrator mit der additiven [HR-Migration WorkModels](../../src/Modules/HumanResources/Infrastructure/Migrations/20261222223502_WorkModels.cs) ausführen. Die bestehende Zeiterfassung bleibt unverändert. Die Migration legt keine Profile oder Zuordnungen an.

Für die [Kenntnisnahme](../api/WOCHENMODELLE-V1.md#warnungen-prüfen) beide Modulstände gemeinsam aktualisieren. [WarningRules](../../src/Modules/HumanResources/Infrastructure/Migrations/20261223062841_WarningRules.cs) ergänzt im HR-Journal als sechste Migration die begrenzte Regelabfrage. [WarningAcknowledgements](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261223062837_WarningAcknowledgements.cs) ergänzt als achte Migration der Zeiterfassung die Protokolltabelle. Es werden keine älteren Warnungen pauschal als bestätigt übernommen.

Nach zweitem Migratorlauf und erneutem Bootstrap die Bereitschaft unter `/health/ready` prüfen. `personnel.work_model_grants_ok()`, `personnel.warning_rules_ok()` und `time_tracking.warning_grants_ok()` prüfen zusammen Eigentümer, Spaltenrechte, erzwungene Zeilenisolation und Richtlinien. Bei einem unvollständigen Stand den Host noch nicht freigeben. Für die [Abnahme](../testing/P05-06-WOCHENMODELL.md) die [Fachrechte](../user/RECHTE.md#wochenmodelle) getrennt und ausschließlich synthetischen Konten zuweisen.

## P05-07 · Auftragszeiten

Die [dritte Migration](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222135325_OwnAllocations.cs) ergänzt `time_tracking.allocation` ohne Übernahme oder Umbuchung vorhandener Zeitabschnitte. Für das Upgrade dieselbe Reihenfolge aus Sicherung, angehaltenen Hosts, Bootstrap und Migrator wie [oben](#p05-06--eigene-zeiten) einhalten. Anschließend den aktuellen Migrationsstand beim zweiten Lauf, die Rechte beim erneuten Bootstrap und `/health/ready` prüfen. `time_tracking.allocation_grants_ok()` prüft die zusätzliche Tabelle. Abweichungen vor dem Wiederanlauf klären.

Die [Fachrechte](../api/AUFTRAGSZEITEN-V1.md#zugriff) gezielt zuweisen und mit [synthetischen Konten](../testing/P05-07-AUFTRAGSZEITEN.md) die Zuordnungen und den getrennten Projektstand prüfen. Bei Rückbau den [vollständigen Sicherungsstand](RECOVERY.md#p05-07--auftragszeiten) verwenden.

## P05-09 · Zeitkorrekturen

Vor der [vierten Migration](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222152228_TimeCorrections.cs) den [Gesamtstand sichern](RECOVERY.md#p05-09--zeitkorrekturen) und alle bisherigen Hosts anhalten. Die alten Hosts berücksichtigen weder wirksame Korrekturen noch Änderungen während einer Prüfung. Ein Mischbetrieb kann daher zu überlappenden Zeiten führen.

Nach Rollenbootstrap und Migrator den zweiten Migrationslauf, den erneuten Bootstrap und `/health/ready` prüfen. `time_tracking.correction_grants_ok()` kontrolliert die drei neuen Tabellen samt Spaltenrechten und erzwungener Zeilenisolation. Die bestehenden Richtlinien auf Originalen und Zuordnungen bleiben erhalten. Den gemeinsamen Host- und Webstand mit [synthetischen Konten](../testing/P05-09-ZEITKORREKTUREN.md) prüfen. Die [Rechte](../user/RECHTE.md#zeitkorrekturen) werden einzeln vergeben.

Für die [Rücknahme](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222210223_CorrectionWithdrawal.cs) ebenfalls vorab sichern, alte Hosts anhalten und Web sowie Host zusammen aktualisieren. Ein alter Host erkennt zurückgenommene Anträge weiterhin als offen. Der Migrator ergänzt `20261222210223_CorrectionWithdrawal` im gemeinsamen Journal. Vorhandene Anträge und Entscheidungen bleiben erhalten. Der erneute Migrationslauf meldet einen aktuellen Stand. Bootstrap und Bereitschaft prüfen zusätzlich `time_tracking.correction_withdrawal_grants_ok()`. Nach einem Niederlassungswechsel die [Rücknahme und den Folgeantrag](../user/ZEITKORREKTUREN.md#eigenen-offenen-antrag-zurücknehmen) mit synthetischen Daten prüfen.

## P05-09 · Monatszeiten

Vor der [Migration für Monatsstände](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222190159_MonthlyPeriods.cs) den [Gesamtstand sichern](RECOVERY.md#p05-09--monatszeiten) und alle bisherigen Hosts anhalten. Vermeiden Sie Mischbetrieb. Bisherige Hosts erkennen spätere Zeitänderungen oder zurückgenommene Anträge nicht zuverlässig. `MonthlyPeriods` ergänzt vier Tabellen und die Rechteprüfung. Die [Migration `PeriodWithdrawal`](../../src/Modules/TimeTracking/Infrastructure/Migrations/20261222195005_PeriodWithdrawal.cs) ergänzt die Rücknahmen und schließt Entscheidungen über zurückgenommene Anträge aus. Bestehende offene Anträge und Entscheidungen bleiben erhalten.

Auf einem Bestand mit `CorrectionWithdrawal` ergänzt der Migrator die beiden fehlenden Monatsmigrationen in der Reihenfolge `MonthlyPeriods`, `PeriodWithdrawal`. Die vorhandenen Kennungen bleiben erhalten. Auf einer leeren Datenbank folgt `CorrectionWithdrawal` in Kennungsreihenfolge als letzte Migration. Prüfen Sie in beiden Fällen alle sieben TimeTracking-Einträge im Journal und alle drei Rücknahme- und Monatsprüfungen.

Wie [oben](#p05-06--eigene-zeiten) Rollenbootstrap, Migrator, zweiten Migrationslauf und erneuten Bootstrap ausführen. `time_tracking.period_grants_ok()`, `time_tracking.withdrawal_grants_ok()` und `/health/ready` prüfen. Die Rollenprüfung erfasst Eigentümer, erzwungene Zeilenisolation, Richtlinien und Spaltenrechte. Die Laufzeit darf den vollständigen Quellenstand nur einfügen. Erst den zusammengehörigen Host- und Webstand mit [synthetischen Daten](../testing/P05-09-MONATSZEITEN.md) prüfen und dann die [Einzelrechte](../user/RECHTE.md#monatszeiten) gezielt zuweisen.

## P05-09 · Interne Monatsübergabe

Vor dem Wechsel den [Gesamtstand sichern](RECOVERY.md#p05-09--interne-monatsübergabe) und die bisherigen Hosts anhalten. Der Rollenbootstrap richtet den anmeldelosen Eigentümer `craftos_payroll_owner`, das Schema `payroll` und die Mitgliedschaft für den Migrator ein. Nur der Migrator wechselt in die neue Rolle. Host-Geheimnisse oder Standardrollen ändern sich nicht.

Der Migrator führt `ProjectsPeriodReceipts` und nach `WarningAcknowledgements` die TimeTracking-Migration `PeriodHandoffs` aus. Der Schemaeigentümer bereitet ältere offene und bestätigte Monate ausschließlich während des [Upgrades](../testing/P05-09-MONATSUEBERGABE.md#stichtag-und-betrieb) auf. Ein unplausibler Stand stoppt die Verarbeitung. Solange `time_tracking.period_upgrade` existiert, bleibt die Bereitschaft gesperrt. Die Markierung nie manuell entfernen. Ursache anhand des gesicherten Bestands klären und den Migrator erneut ausführen. Anschließend folgt `PayrollPeriodReceipts` im Schema `payroll`.

Zweiten Migrationslauf, erneuten Bootstrap und `/health/ready` prüfen. `time_tracking.period_handoff_grants_ok()`, `projects.period_receipt_grants_ok()` und `payroll.period_receipt_grants_ok()` kontrollieren die drei Bereiche. Eine Leseberechtigung der Laufzeit auf auch nur eine Spalte von `time_tracking.period_source` sperrt die Bereitschaft. Das Zurücksetzen einzelner Migrationen würde Belege gefährden. Bei einer erforderlichen Rückkehr den vollständigen kompatiblen Stand wiederherstellen.
