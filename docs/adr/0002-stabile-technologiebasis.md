# ADR-0002: Unterstützte Toolchain und getrennte Laufzeitadapter

Status: angenommen für die Entwicklungsbasis; keine Produktions- oder Lizenzfreigabe · P00-03 · 2026-12-15

## Entscheidung

- ASP.NET Core/.NET 10 LTS bleibt der Backend-Pfad. EF Core und Npgsql bleiben auf Major 10; die aktuelle STS-Linie .NET 11 und das installierte ältere SDK ersetzen nicht die gewählte LTS-Basis. PostgreSQL 18 ist für die erste Baseline statt des jüngeren Major 19 gewählt. Für Web verwenden wir React, TypeScript, Vite und Tailwind; keine React Server Components, kein zusätzlicher SSR-Host.
- Geschäftstransaktionen und persistente Hintergrundarbeit nutzen PostgreSQL als Quelle der Wahrheit. Outbox und Jobzustände sind persistent; Valkey ist optionaler Cache, keine alleinige Ereignis- oder Queue-Persistenz. Tabellen, Sperr- und Wiederanlaufregeln werden in P00-04/P00-05 spezifiziert.
- S3 bleibt die Schnittstelle, SeaweedFS der bevorzugte selbst hostbare Adapter. Keine verpflichtende Cloud- oder Anbieterabhängigkeit. Protokoll- und Registry-Nachweis ersetzen keine S3-Vertragstests.
- Mobile verwendet Flutter Stable mit verschlüsselter SQLite-Datenbank. Die [native Prüfung](../testing/P06-04-NATIVE.md) identifiziert SQLCipher Community. Android Keystore und iOS Keychain schützen getrennte Profilschlüssel. Eine lokale Bestätigung ersetzt keine serverseitige Freigabe. Bei fehlendem Schlüssel, unklarer Startkontinuität oder nicht verifizierbarem Schutz bleibt der Zugriff gesperrt. Der [Gerätenachweis](../testing/P06-04-GERAET.md) grenzt virtuelle Tests von der physischen Abnahme ab.
- OpenAPI 3.1 ist der Vertrag für versionierte REST-Endpunkte, SignalR für Echtzeit. Docker Engine/Compose sind die Referenz für Self-Hosting; Kubernetes/Helm dienen dem Enterprise-Profil und sind keine Voraussetzung für Einzelbetriebe. Das lokale Podman-Setup ersetzt die Docker-Abnahme nicht.
- Grafana OSS ist ein separat betriebener Observability-Dienst, kein eingebetteter ERP-Bestandteil. Jaeger- und automatische Fremdplugins sind nicht Bestandteil der Baseline. Distribution und Produktivbetrieb erfordern die in P00-13/P00-15 dokumentierten Sicherheits- und Lizenznachweise.
- Die kompatiblen Versions-, Quellen- und Prüfnachweise stehen in der [Technologiebaseline](../project/TECHNOLOGY-BASELINE.md), die Einsatzbedingungen in der [Lizenzprüfung](../compliance/THIRD-PARTY-LICENSES.md).

### Anmeldefaktoren in P01-08

[Identity](../architecture/IDENTITY.md#zweiter-faktor-und-passkeys) verwendet die stabilen .NET-Pakete [Fido2 4.3.3](https://www.nuget.org/packages/Fido2/4.3.3) für WebAuthn und [Otp.NET 1.4.1](https://www.nuget.org/packages/Otp.NET/1.4.1) für TOTP. Die Prüfung bleibt im Infrastrukturprojekt. Die Webanwendung verwendet native Browser-APIs. Die bestehenden Konten, Sitzungen und Zeilenrichtlinien bleiben maßgeblich. Eine zweite Benutzerdatenbank entsteht nicht. Für die kryptografischen Abhängigkeiten gelten die [Lizenz- und Distributionsprüfungen](../compliance/THIRD-PARTY-LICENSES.md#anmeldefaktoren-p01-08) einschließlich nativer Zielplattformen.

### Externe Identitäten in P01-09

Die [Anbieteradapter](../operations/EXTERNAL-IDENTITY.md) bleiben im Infrastrukturprojekt von Identity. Für die begrenzten, administrativ festgelegten Profile setzen wir auf Microsoft.IdentityModel.JsonWebTokens für ID-Token, ITfoxtec.Identity.Saml2 für die SAML-Bindung und Novell.Directory.Ldap.NETStandard für verwaltetes LDAPS. Eine zusätzliche Identitätsplattform ist keine Voraussetzung. Die feste Zuordnung reduziert die übertragenen Identitätsdaten und erfordert bei Änderungen einen kontrollierten Neustart. Dynamische Metadaten, automatische Kontoanlage und fremde Rollenübernahme sind nicht Teil dieses Profils.

Zwischen Anmeldung und Rückgabe ordnet ASP.NET Core Data Protection den Vorgang mit kurzlebigen HttpOnly-Cookies dem Browser zu. Die vorhandenen Identity-Tabellen tragen Verbrauchsbelege, Audit und Sitzungen. Es ist keine weitere Datenbankmigration erforderlich. [Paket- und Distributionshinweise](../compliance/THIRD-PARTY-LICENSES.md#externe-anmeldung-p01-09).

## Folgen und Alternativen

Die Wahl eines modularen Monolithen mit Bounded Contexts bleibt unberührt. Zusätzliche Broker, eine verpflichtende Cloud, nicht freigegebene kommerzielle Distributionen und experimentelle Versionen werden nicht als Voraussetzungen eingeführt. Gepinnte Pakete und Images müssen vor Verwendung auf aktuelle Security-Patches geprüft werden. Versionen werden mit dokumentiertem Diff, Audit und Tests aktualisiert, nicht automatisch durch `latest`.
