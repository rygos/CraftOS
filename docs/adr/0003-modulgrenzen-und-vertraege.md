# ADR-0003: Modularer Monolith und veröffentlichte Fachverträge

Status: angenommen für die Zielarchitektur · P00-04 · 2026-12-15

Grundlage: [Master-Prompt §§ 4.2, 4.3, 5 und 9](../requirements/MASTER-PROMPT.md#L148), [ADR-0002](0002-stabile-technologiebasis.md)

## Entscheidung

- Eine Backend-Komposition mit Modulen; Domain und Application besitzen die Fachregeln. Infrastructure implementiert Adapter. `Contracts` enthält veröffentlichte, versionierte DTOs und Ports ohne EF-Modelle und Runtime-Abhängigkeit auf einen anderen Kontext. Host/Worker sind Eintrittspunkte, nicht Eigentümer beliebiger Fachdaten. Host besitzt ausschließlich technische Betriebs- und Kompositionszustände.
- [Modulregister](../architecture/module-registry.json) ordnet alle Fachmodule einem federführenden Kontext zu. Für geteilte Produktfunktionen werden weitere Eigentümer explizit dokumentiert. Nur aufgeführte synchrone Lesebeziehungen; der Graph ist azyklisch. Commands mit fachlicher Wirkung immer beim einzigen verantwortlichen Modul ausführen und dort autorisieren.
- Jedes Modul besitzt seine Daten, Persistenzarrangements und Migrationsverantwortung. Keine SQL-Verknüpfungen zu fremden internen Tabellen. Physische Konventionen und zulässige Datenbank-Constraints werden in P00-05 innerhalb dieser Grenzen konkretisiert. Verteilte Workflows verwenden eine verbuchte Prozessfolge statt einer gemeinsamen Transaktion über die Eigentümergrenzen.
- Mandant, Gesellschaft und Fachautorisation sind unabhängig von der Host-/Instanzgrenze. APIs, Jobs, Cache, Blob, Portale und Auswertungen müssen ihren [Scope](../architecture/TENANCY.md) eigenständig bewahren und prüfen.

## Unternehmenskonfiguration ab P01-11

Der Host stellt Tenancy zwei getrennte Adapter zur Verfügung. [Licensing](../../src/Modules/Licensing/Domain/ModuleEntitlements.cs) prüft explizite Modulzuordnungen des Betreibers. [Automation](../../src/Modules/Automation/Domain/NumberRules.cs) prüft Präfix und Wertebereich und formatiert die Nummer. Beide Bibliotheken sind unabhängig von der Datenbank und anderen Fachprojekten. Die Architekturtests prüfen die Referenzen der Projekte und der gebauten Assemblies.

[Tenancy](../api/COMPANY-SETTINGS-V1.md) verwaltet die Auswahl der Firma und die atomare Vergabe für interne Rechenbelege. Der zuständige Fachkontext bleibt später für die Ausgabe seiner eigenen Geschäftsbelege, deren Zustandsübergänge und Berechtigungen verantwortlich. Dokumentkopien der internen Probe ersetzen weder ein DMS noch die Lizenzverwaltung des Betreiberportals. Das fachliche Prüftor für Deutschland bleibt offen.

## Personal und Zugangsbezug

[HumanResources](../api/MITARBEITENDE-V1.md) führt die Personalidentität und ihre Fassungen. Der Host setzt den Leseport `IWorkplaceDirectory` mit den Verträgen von Tenancy und Identity um. Er zeigt nur passende Einheiten der angeforderten Gesellschaft und löst Kontonamen nur für die berechtigte Verknüpfung auf. Eine Personaländerung schreibt weder in Tenancy noch in Identity. Die Mitgliedschaft bleibt ein optionaler Bezug. Bei erneuter Aufnahme in den Mandanten wird der Bezug nicht automatisch auf die neue Mitgliedschaft übertragen.

Für [eigene Zeitaufzeichnungen](../api/EIGENERFASSUNG-V1.md) liefert HumanResources über `IOwnTimeEmployee.Resolve` ausschließlich die ID der eindeutig aktiven Person zur geprüften Mitgliedschaft und Gesellschaft. TimeTracking verwendet den Vertrag, liest keine Personaltabellen und erhält weder Personalstammdaten noch Kontenlisten. Die Aufzeichnungen verbleiben in TimeTracking.

Für [Auftragszeiten](../api/AUFTRAGSZEITEN-V1.md) verbindet der [Host-Adapter](../../src/Host/Web/TimeProjects.cs) den TimeTracking-Port `ITimeProjects` mit `IProjectActivities.WithPlan`. Projects prüft die Kette aus Aufgabe, Paket, Teilauftrag und Baustelle in der aktuellen Kunden- und Gesellschaftsakte. CRM bestätigt über `WithActiveSites` ausschließlich aktive IDs aus den bereits sichtbaren Baustellen. Der Adapter gibt Projektstand und Tätigkeitsbezüge ohne Werte, Personen oder Leserlisten weiter. Nur TimeTracking speichert die Zuordnung. Der bestehende Projekt-Freigabeweg erhält daraus keine Quelle.

## Interne Monatsübergabe

[TimeTracking](../api/MONATSUEBERGABE-V1.md) bleibt für Einreichung, Entscheidung und getrennte Zustellaufträge zuständig. Der [Host](../../src/Host/Web/PeriodRecipients.cs) übersetzt die beiden versionierten Verträge in unabhängige Empfangsbefehle. Jeder Empfänger prüft seine eigenen Rechte und speichert ausschließlich seinen Beleg und die zugehörige Versionsfolge.

Unter der gemeinsamen Personalsperre prüft der [Zugangsadapter](../../src/Host/Web/PeriodDeliveryScope.cs) die antragstellende Person und das Empfängerkonto. Payroll kann die Zugehörigkeit einer einzelnen Person zur Niederlassung zusätzlich bestätigen lassen. Projects erhält je Prüfung oder Empfang eine einmalig nutzbare Berechtigung für Konto, Mandant, Gesellschaft, Niederlassung und Freigabe. Damit benötigt Projects keinen eigenen Lesezugriff auf HumanResources. Projects prüft seine Versionen und die aktuellen Einsatzortrechte selbst und verwendet für die aktiven Kunden und Objekte den [CRM-Vertrag](../../src/Modules/CRM/Contracts/ActiveProjectSites.cs).

## Kalender und Kontakte

[Scheduling](../api/KALENDER-V1.md) liest Personal und Einsatzorte über `IPlanningRoster`. Das Modul erhält den Eigenbezug, aber keine Kontenliste. Kundenkontakte stammen aus `ICustomers`. Der gemeinsame Zugang über `ITenantGate` hält die geprüfte Mandantenzugehörigkeit für den gesamten Vorgang stabil, auch beim Lesen im CRM. Der lokale Testkanal schreibt nur einen Nachweis pro Terminfassung. Er hat keinen externen Versandweg.

Für [mobile Aufträge](../api/MOBILE-AUFTRAEGE-V1.md) verbindet der [Host](../../src/Host/Web/MobileOrderSource.cs) den Scheduling-Port mit den Sitzungs-, Konto-, Mitgliedschafts- und Projektprüfungen. Projects prüft die offene Aufgabe und Standortfreigabe innerhalb der aktuellen CRM- und Projektakte. HumanResources liefert über `IMobileWorkforce` die eindeutige aktive Bindung der einzelnen Person. Scheduling bestätigt die Besetzung aus der konkreten Buchung und speichert als einziges Modul die Zuordnungen und Entzüge. Es gibt keine Übernahme aus dem heutigen Personalplan.

Für [Einsätze mit Pflichtqualifikation](../api/RESSOURCEN-V1.md#pflichtqualifikation) fragt Scheduling über `IPlanningQualifications.Covers` die Gültigkeit für die bereits ausgewählte verantwortliche Person, die geforderte Kennung und das gesamte Einsatzfenster ab. HumanResources prüft die Planungsrechte und Sichtbarkeit der aktiven Person erneut und gibt ausschließlich einen Wahrheitswert zurück. Die Zuordnungen bleiben im HR-Modul.

`IQualificationDirectory` gehört zur [Personalverwaltung](../api/MITARBEITENDE-V1.md#qualifikationen). Für Qualifikationen verwendet die Disposition ausschließlich `IPlanningQualifications`. `Choices` liefert mit Auswahlrecht aktive Arten als ID und Name, unabhängig von einer Person. `Check` liefert für bereits sichtbare Einsatzfenster je eine Entscheidung in Eingabereihenfolge. Aus ihr leitet Scheduling beim Lesen den Prüfhinweis ab. Es gibt keine Kopie der Zuordnungen im Kalender und keine automatische Umbuchung.

[Abwesenheiten](../api/MITARBEITENDE-V1.md#abwesenheiten) werden nur über `IAbsenceDirectory` in HumanResources gepflegt. Scheduling bezieht über `IPlanningAvailability.Unavailable` ausschließlich die Personenkennung und zusammengefasste, auf das benötigte Fenster begrenzte UTC-Intervalle. HumanResources prüft Gesellschaft und sichtbare Personenauswahl wie in `IPlanningRoster`. Die Schnittstelle ist intern. Es gibt weder eine Kopie im Kalender noch eine Übernahme in TimeTracking. Private Kalenderbelegungen bleiben eine separate Quelle.

## Eigener Offline-Zugang

Für [Gerätefreigaben](../api/OFFLINE-ACCESS-V1.md) ist Identity für Anmeldebezug, Gerätebindung, Ablauf und Widerruf zuständig. Der Host prüft mit den vorhandenen Mandanten- und Arbeitsplatzverträgen den aktuellen mobilen Zugriff. An Identity geht nur die Mitgliedschaft im angefragten Kontext. Die Auftragsprüfung verbleibt beim Abruf und bei jeder späteren fachlichen Aktion. Eine Gerätefreigabe ist kein neuer Anmeldeweg.

## Alternativen und Folgen

Ein unstrukturierter Monolith würde kurzfristig direkte Joins erleichtern, aber Querveränderungen, Mandantentrennung und spätere Extraktion erschweren. Sofortige Microservices zwingten auch den Einzelbetrieb zu verteiltem Betrieb, Deployments und Fehlerbehandlung. Eine spätere Extraktion eines Moduls bleibt möglich, wenn sein Vertrags-, Daten- und Betriebsverhalten unabhängig nachgewiesen ist. P00-11 ergänzt echte Referenztests; die P00-04-Prüfungen prüfen nur die vereinbarte Architektur und referenzierte Verzeichnisse.
