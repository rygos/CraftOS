# P06-02 · Individuell zugewiesene Aufgaben und Aufträge

[Issue #285](https://github.com/rygos/CraftOS/issues/285) · [M13, Zeilen 689–691, 708 und 717](../project/feature-backlog/M13.json) · [Entscheidungsbedarf zur Niederlassung](https://github.com/rygos/CraftOS/issues/285#issuecomment-7979063400)

**Interner Teilnachweis aus #286.** Diese Abfrage bleibt intern. Für den ausdrücklich zugeordneten Einsatz gilt inzwischen der [zusätzliche Nachweis aus #294](P06-02-MOBILE-AUFTRAEGE.md). Die interne Abfrage prüft für einen bekannten Mandanten, eine Gesellschaft, einen Kunden und ein Projekt, welche offenen Tätigkeiten dem angemeldeten Nutzer direkt zugewiesen sind. P06-02 bleibt offen.

## Berechtigung und Auswahl

1. Der [Host](../../src/Host/Web/AssignedOrderReader.cs) verlangt eine reguläre Sitzung. Das bestehende [TenantGate](../../src/Host/Web/TenantGate.cs) hält die Mitgliedschaft und die Gesellschaftsfreigabe während des Lesens stabil. Der Aufrufer kann keine Person oder Nutzer-ID angeben.
2. [HumanResources](../../src/Modules/HumanResources/Infrastructure/OwnWorkplace.cs) verwendet das bestehende Recht `scheduling.personal.read` für den eigenen Planungskontext. Nach Erwerb der gemeinsamen Personalsperre muss es genau eine aktive Person zur aktuellen Mitgliedschaft geben. Ihre Niederlassung muss vorhanden und eine etwaige Teamzuordnung mit ihr vereinbar sein. Die Prüfung liefert weder Personaldaten noch Teamlisten an Projects.
3. Die [bestehende Kundenprüfung](../../src/Host/Web/CustomerAccess.cs) verlangt `crm.customers.read`, die Objektprüfung `crm.properties.read`. [Projects](../../src/Modules/Projects/Infrastructure/ProjectActivities.cs) verlangt zusätzlich `projects.directory.read` und `projects.orders.read`. Aktiver Kunde, aktive Standorte, Standortleser und aktueller Projektstand werden bei jedem Abruf unter den bestehenden Sperren geprüft. Für eingeschränkte Standorte müssen Nutzer und Mitgliedschaft zusammen in der Leserliste stehen.
4. Die [Auswahl](../../src/Modules/Projects/Infrastructure/AssignedOrders.cs) vergleicht ausschließlich `WorkTask.Responsible.UserId` mit dem Sitzungskonto. Auftrag und Standort folgen aus der unveränderlichen Paketbindung. Nur offene Einträge der Art `task` in offenen Paketen und Projekten zählen. Verantwortlichkeit für den Gesamtauftrag oder ein Paket, Kalendereinträge und die allgemeine Leseberechtigung allein genügen nicht.

Der [interne Vertrag](../../src/Modules/Projects/Contracts/AssignedOrders.cs) liefert je Aufgabe nur Aufgaben-, Paket-, Auftrags- und Standort-ID sowie die Auftragsnummer. Zwei Aufgaben zum selben Auftrag bleiben unterscheidbar. Maximal 25 Einträge sind aufsteigend nach Aufgaben-ID sortiert. Der Folgeabruf verlangt eine weiterhin sichtbare Aufgabe und denselben Projektstand. Eine fremde oder inzwischen verborgene Aufgabe ist unbekannt. Bei einer veralteten Revision einer noch sichtbaren Aufgabe muss der Abruf von vorn beginnen. Eine leere Auswahl enthält keine Revision. Kunden- und Objektnamen, Anschriften, Kontakte, Freitexte, Projektwerte und Historien bleiben ausgeblendet. Die bestehende Tätigkeitsauswahl für Auftragszeiten bleibt unverändert.

## Ausgangslage vor der Freigabe vom 23.12.2026

Die Niederlassung der Person ist nachweisbar. [Projekt](../../src/Modules/Projects/Infrastructure/ProjectDirectory.cs), [Paket](../../src/Modules/Projects/Contracts/ProjectWork.cs), [Standort](../../src/Modules/Projects/Infrastructure/ProjectJournal.cs) und [CRM-Objekt](../../src/Modules/CRM/Contracts/Properties.cs) enthalten keine Auftragsniederlassung. Ein Ortsname oder das Team einer Person belegt diese Zuordnung nicht.

Eine zusätzliche lokale PostgreSQL-Probe versetzte die synthetische Person von Hamburg nach Kiel und wieder zurück. Bei unveränderten Aufgaben und Standortfreigaben lieferte die interne Abfrage jeweils A-01 und A-02. Das belegt die fehlende Unterscheidungsmöglichkeit im aktuellen Datenmodell. Eine Freigabe für den mobilen Abruf ergibt sich daraus nicht.

| Option | Folge |
| --- | --- |
| Direkte Aufgabe innerhalb der Gesellschaft ausdrücklich als ausreichend freigeben | Kein zusätzliches Datenmodell. Eine bestehende Zuweisung bleibt bei einem Wechsel zwischen zwei gültigen Niederlassungen derselben Gesellschaft sichtbar, solange die übrigen Rechte und Standortfreigaben gelten. |
| Auftrag oder Einsatz explizit und versioniert an eine Niederlassung binden | Für eine verbindliche Niederlassungsgrenze empfohlen. Erfordert eine fachliche Quelle, Pflege und Prüfung des aktuellen Bezugs einschließlich Wechsel, Entzug und Umgang mit Altbeständen. Ohne eindeutige Bindung bleibt der Auftrag verborgen. |

Die zweite Variante wurde am 23.12.2026 für [#294](https://github.com/rygos/CraftOS/issues/294) freigegeben. Die allgemeine Projektakte kann mehr Aufträge zeigen als diese Auswahl. Die [mobilen Einzelrechte](../user/RECHTE.md#mobile-aufträge) bleiben von den Standardrollen getrennt.

## Wiederholen

Nach dem [üblichen Release-Build](../operations/CI.md) im Repository-Root ausführen. Der Host-Test verwendet die reguläre flüchtige PostgreSQL-Umgebung und benötigt deren lokale Voraussetzungen.

```sh
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.AssignedOrdersTests
python3 -B tests/integration/host_smoke.py
```

Die [Unit-Tests](../../tests/unit/CraftOS.Host.Tests/AssignedOrdersTests.cs) prüfen unter anderem 25+1 Aufgaben, eine mehrdeutige Mitarbeiterzuordnung und unvereinbare Team- und Niederlassungsdaten. Die reguläre Personal-API verweigert bereits den Versuch, dieselbe Mitgliedschaft doppelt zu verknüpfen.

Der [Host-Test](../../tests/integration/assigned_orders/verify.py) richtet synthetische Daten über HTTP ein und aktiviert eine echte Sitzung. Für die interne Abfrage verwendet er eine [temporäre Kopie der Host-Komposition](../../tests/integration/assigned_orders/__init__.py) mit derselben Laufzeitrolle und der regulären Zugangsmiddleware. Der [Prüfprozess](../../tests/integration/assigned_orders/Probe.cs) liest und antwortet über private Pipes. Er startet keinen Netzwerkdienst.

Die normale Projektakte enthält drei Aufträge. Die persönliche Auswahl liefert nur A-01 und A-02. Der Test prüft jeden Rechteentzug, gesperrtes Konto, Mandanten- und Gesellschaftswechsel, fehlende oder inaktive Mitarbeiterbindung, fehlende Niederlassung, unzulässige Referenzen, entzogene Standortfreigabe, Archivierung, Aufgabenübertragung und neue Planrevision. Gebuchte Teamaufträge behandelt [#294](P06-02-MOBILE-AUFTRAEGE.md). Eine mobile Gesamtliste, weitere freigegebene Kunden- und Objektinformationen, Historie, Navigation, Offline-Download und Geräteabnahme folgen separat.
