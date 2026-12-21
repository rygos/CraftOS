# Modulgrenzen und Verantwortlichkeiten

Das [Modulregister](module-registry.json) ist die maschinenlesbare Referenz. M01–M37 sind Produktfunktionen; Repository-Kontexte sind Eigentums- und Vertragsgrenzen. Der federführende Kontext legt nicht automatisch alle Daten einer Produktfunktion ab. Die angegebenen Mitwirkenden sind keine impliziten Laufzeitabhängigkeiten.

## Abbildung der Produktmodule

| Modul | Produktfunktion | Federführend | Mitwirkende Kontexte | Grenze |
| --- | --- | --- | --- | --- |
| M01 | Kundenverwaltung und CRM | `CRM` | `Communication`, `Documents` | CRM führt Kunden und Objekte. Kommunikations- und Datei-Originale verbleiben bei ihren jeweiligen Eigentümern. |
| M02 | Angebotswesen und Kalkulation | `Sales` | `Catalog`, `CRM`, `CustomerPortal` | Angebotsrevision und Annahme sind bindende Sales-Daten; das Portal erfasst nur über den Fachvertrag. |
| M03 | Auftrags- und Projektmanagement | `Projects` | `Sales`, `Billing`, `Documents` | Auftrag und Projektzustand gehören zu Projects. Die angenommene Angebotsrevision bleibt bei Sales; ausgestellte Belege bleiben bei Billing. |
| M04 | Rechnungswesen | `Billing` | `Accounting`, `Documents` | Billing verantwortet Ausgangsbelege. Buchung, Nebenbuch und Kontenabgleich gehören nicht zur Rechnung. |
| M05 | Vollständige Finanzbuchhaltung | `Accounting` | `Billing`, `Purchasing`, `Payroll` | Accounting bucht Belegschnappschüsse. Kein Zugriff auf fremde Belegtabellen und keine fachliche Buchung durch KI. |
| M06 | Artikel- und Materialstamm | `Catalog` | `Purchasing`, `Integrations` | Artikel und Preise gehören zu Catalog; Lieferantenbeziehungen und Live-Angebote sind keine zweite Artikelwahrheit. |
| M07 | Einkauf und Lieferanten | `Purchasing` | `Inventory`, `Catalog`, `Accounting` | Der Wareneingangsbeleg gehört zu Purchasing; eine Bestandsbewegung wird separat durch Inventory gebucht. Kreditorische Zahlung gehört zu Accounting. |
| M08 | Großhandels- und Branchenschnittstellen | `Integrations` | `Catalog`, `Purchasing` | Adapter importieren durch versionierte Modulschnittstellen. Externe IDs und Übertragungszustände ersetzen keinen internen Fachzustand. |
| M09 | Lagerverwaltung | `Inventory` | `Purchasing`, `Catalog`, `Fleet` | Lager und Reservierungen gehören zu Inventory, auch wenn Fahrzeug oder Baustelle als Standort referenziert werden. |
| M10 | Disposition und Terminplanung | `Scheduling` | `HumanResources`, `Projects`, `Fleet`, `Tools`, `Maintenance` | Scheduling besitzt Belegungen, nicht Mitarbeiter-, Werkzeug- oder Fahrzeugstammdaten. |
| M11 | Personalverwaltung und Lohnbuchhaltung | `HumanResources` | `Payroll`, `TimeTracking`, `Accounting` | HumanResources führt Personalakte und Vertrag; ausschließlich Payroll berechnet und finalisiert Abrechnungen und Meldungen. Accounting bucht die freigegebene Übergabe. |
| M12 | Zeiterfassung | `TimeTracking` | `HumanResources`, `Projects`, `Payroll` | Freigabestand und Korrekturen gehören zu TimeTracking; Payroll übernimmt einen unveränderlichen Zeitstand. |
| M13 | Mobile Monteur-App | `FieldService` | `Identity`, `TimeTracking`, `Inventory`, `Documents`, `Billing` | FieldService führt Einsatz und Sync-Aufträge. Zeit, Verbrauch, Datei und Vor-Ort-Rechnung werden jeweils beim fachlichen Eigentümer verbucht. |
| M14 | Baustellendokumentation und Aufmaß | `FieldService` | `Projects`, `Documents` | FieldService erfasst Bericht und Aufmaß; Projects führt verbindliche Projektzuordnung und Abnahmen, Documents speichert Originale und Versionen. |
| M15 | Heizungsplanung | `Heating` | `CRM`, `Catalog`, `Documents` | Stamm-Geometrie gehört zu CRM, Heating besitzt versionierten Berechnungseingang, Verfahren, Ergebnis und fachliche Freigabe. |
| M16 | Wärmepumpenplanung | `HeatPumps` | `Heating`, `Funding`, `Catalog`, `Sales` | HeatPumps verantwortet Auswahl, Auslegung und Simulation; Förderung, Artikel und Angebot werden über Verträge referenziert. |
| M17 | Fördermittel und gesetzliche Nachweise | `Funding` | `HeatPumps`, `Documents` | Förderregeln und gewählter Regelstand verbleiben bei Funding, keine Förderzusage durch das Planungsmodul. |
| M18 | 2D- und 3D-Badplaner | `BathroomPlanning` | `Catalog`, `Sales`, `Documents`, `CustomerPortal` | 2D und 3D verwenden dieselbe Planrevision; ein daraus erzeugtes Angebot ist eine eigene Sales-Revision. |
| M19 | Digitale Anlagenakte | `AssetManagement` | `CRM`, `Projects`, `Maintenance` | AssetManagement führt die Anlagenakte unabhängig vom Projekt; Wartungen referenzieren Anlagen per ID. |
| M20 | Wartungsmanagement | `Maintenance` | `AssetManagement`, `FieldService`, `Scheduling`, `Billing` | Wartungsvertrag und Fälligkeit bleiben bei Maintenance; Einsatz, Disposition und Rechnung sind separate Zustände. |
| M21 | Kundendienst und Störungsmanagement | `FieldService` | `AssetManagement`, `Maintenance`, `Scheduling` | FieldService besitzt Störung, Ticket und Ausführung. Wartungsvertrag und Anlagenhistorie verbleiben bei den jeweiligen Eigentümern. |
| M22 | Werkzeug- und Maschinenverwaltung | `Tools` | `Quality`, `Fleet` | Geräteausgabe und Gerätezustand gehören zu Tools; Qualitätsprüfungen hinterlegen einen verknüpften Nachweis. |
| M23 | Fuhrparkverwaltung | `Fleet` | `Scheduling`, `Quality`, `Inventory` | Fleet führt Fahrzeugzustand und Fahrtenbuch; Fahrzeuglager ist ein Inventory-Lager, nicht ein zweiter Fahrzeugstamm. |
| M24 | Qualitätsmanagement und Arbeitssicherheit | `Quality` | `Projects`, `Tools`, `Fleet`, `Documents` | Quality besitzt Prüf- und Freigabenachweise. Die betroffene Anlage, Maschine oder Projektakte bleibt im Quellkontext. |
| M25 | Kommunikationsplattform | `Communication` | `CRM`, `Projects`, `Integrations` | Kommunikationsinhalt und Zustellung in Communication, Kanalverbindung und externe Übertragung in Integrations. |
| M26 | Kundenportal | `CustomerPortal` | `Identity`, `CRM`, `Sales`, `Projects`, `Billing`, `Scheduling`, `AssetManagement`, `Maintenance`, `Documents`, `BathroomPlanning`, `FieldService` | Das Portal arbeitet mit explizit freigegebenen Projektionen und ruft Modul-Commands auf, nie interne DTOs oder Tabellen. |
| M27 | Marketing | `Marketing` | `CRM`, `Communication`, `CustomerPortal` | Marketing besitzt Kampagne und Einwilligungsnachweis; CRM führt Leads, Communication prüft Freigaben beim Versand. |
| M28 | Dokumentenmanagement | `Documents` | `Identity`, `Integrations` | Documents besitzt Inhalt, Version, Archivstatus und Zugriffshüllen. Der aufrufende Kontext muss Datensatzrecht und Zweck selbst prüfen. |
| M29 | Controlling | `Reporting` | `Accounting`, `Projects`, `TimeTracking`, `Inventory`, `Licensing` | Reporting besitzt Projektionen und Kennzahldefinitionen, nie Buchungen oder Verrechnungssätze als zweite Fachwahrheit. |
| M30 | Künstliche Intelligenz | `ArtificialIntelligence` | `Documents`, `Automation`, `Integrations` | KI greift nur über mandantengeprüfte Funktionen zu; keine direkte Datenbank und keine automatischen endgültigen Buchungen. |
| M31 | Workflow-Engine | `Automation` | `Integrations`, `Communication` | Workflow-Version und Ausführung in Automation. Finanzielle oder kritische Wirkungen über geprüfte Fach-Commands mit Freigabe. |
| M32 | Unternehmensstruktur und Mandantenfähigkeit | `Tenancy` | `Identity`, `Licensing`, `Accounting` | Tenancy führt Mandant und rechtliche/organisatorische Struktur. Fachrechte, kommerzielle Berechtigungen und Bücher bleiben getrennt. |
| M33 | Benutzerverwaltung und IT-Sicherheit | `Identity` | `Tenancy`, `Host` | Identity führt Zugang, Sitzungen und zentrale Autorisierungsdaten; jedes Fachmodul entscheidet eigene Objekt- und Feldberechtigungen. |
| M34 | Schnittstellen und Plugins | `Integrations` | `Host`, `Automation`, `Identity` | Schnittstellenadapter in Integrations; PluginSdk beschreibt versionierte Fähigkeiten, nicht freies Ausführen im ERP-Prozess. |
| M35 | Installation, Betrieb und Benutzeroberfläche | `Host` | `Identity`, `Tenancy`, `Reporting` | Runtime, Konfiguration und gemeinsame Bedienhülle im Host; Fachlogik bleibt in Modulen, skalierbare Worker übernehmen keine Fachzustände. |
| M36 | Low-Code und individuelle Anpassbarkeit | `Automation` | `Host`, `Identity`, `Reporting` | Low-Code besitzt Schemata, Versionen und Regeln. Jedes Fachmodul validiert seine zulässigen Erweiterungswerte; keine beliebige Codeausführung. |
| M37 | Kommerzielle Vermarktung | `Licensing` | `Host`, `Tenancy`, `Identity`, `CustomerPortal` | Lizenzen und Betreiber-Onboarding sind vom Kundenportal, Fachrechten und ERP-Daten getrennt. Geregelter Export bleibt bei Lizenzende möglich. |

## Eigentum und lesende Vertragsabhängigkeiten

Nur die aufgeführten synchronen Modul-zu-Modul-Reads sind für die Erstarchitektur vorgesehen. `–` heißt keine direkte synchrone Lesekante. Mandantenprüfung, Authentifizierung und Audit über Querschnittsports sind in [TENANCY.md](TENANCY.md) beschrieben und erscheinen nicht als Fachlesekanten. Asynchrone Folgen werden in [EVENTS.md](EVENTS.md) und im [Ereigniskatalog](../api/events/catalog.v1.json) geführt.

| Kontext | Fachliches Eigentum | Synchrone Reads zu |
| --- | --- | --- |
| `Accounting` | Buchungssätze, Nebenbücher, Kontenplan, Perioden und buchhalterischer Zahlungsabgleich | `Billing`, `Purchasing` |
| `ArtificialIntelligence` | Mandantengebundene Modellkonfiguration, KI-Ausführungen, Budget und Quellenverweise | – |
| `AssetManagement` | Anlagenidentität, Komponenten, Seriennummer und Lebenszyklus | `CRM` |
| `Automation` | Formular- und Workflow-Versionen, Ausführungen und Freigabezustand | – |
| `BathroomPlanning` | Planvarianten, Revisionen, kanonische Geometrie und Auswertung der Mengen | `CRM`, `Catalog` |
| `Billing` | Ausgestellte Ausgangsrechnungen, Korrekturdokumente, Belegnummer und Mahnstufen | `CRM`, `Projects` |
| `CRM` | Kunden, Kontakte, Objektstruktur und Vertrieb vor dem Angebot | – |
| `Catalog` | Artikelvarianten, Hersteller, Einheiten, Staffelpreise und Katalogversionen | – |
| `Communication` | Nachrichten, Konversationen, Versandversuche und Kommunikationspräferenzen | `CRM` |
| `CustomerPortal` | Portal-Leseansichten, Freigabezuordnungen und kanalspezifischer Ablauf | `CRM`, `Sales`, `Projects`, `Billing`, `Documents`, `AssetManagement`, `Maintenance`, `BathroomPlanning`, `Scheduling`, `FieldService` |
| `Documents` | Objektreferenzen, Dokumentversionen, Archivierungs- und Freigabestatus | – |
| `FieldService` | Kundendiensttickets, Außendienst-Ausführung, Arbeitsberichte und erlaubte Offline-Zuweisungen | `CRM`, `Projects`, `AssetManagement`, `Maintenance` |
| `Fleet` | Fahrzeuge, Flottenkosten, Übergaben und Prüfzustand | – |
| `Funding` | Förderprogramme, versionierte Bedingungen, Förderfälle und Nachweise | `CRM` |
| `HeatPumps` | Geräteauswahl, Simulation, Herstellerdatenstand und Freigabe der Auslegung | `Heating`, `Catalog` |
| `Heating` | Gebäude-Berechnungsstände, Heizlast, Hydraulik und fachlicher Prüfstatus | `CRM` |
| `Host` | Bereitstellungskonfiguration, Betriebsoberfläche und mandantengebundene Prozesskomposition | – |
| `HumanResources` | Mitarbeiter, Personalakte, Verträge, Abwesenheiten und Qualifikationen | `Tenancy`, `Identity` |
| `Identity` | Benutzeridentität, Zugangsmittel, Sitzungen, Rollen und Rechtezuweisung | – |
| `Integrations` | Externe Verbindungsdefinitionen, Adapterläufe, Zuordnung und Übertragungszustände | – |
| `Inventory` | Lagerorte, Bestandsbewegungen, Reservierungen und Inventuren | `Catalog` |
| `Licensing` | Abonnements, Lizenzen und Modulberechtigungen; keine Fachrechte | `Tenancy` |
| `Maintenance` | Wartungsverträge, Fälligkeiten, Wartungsaufträge und Wartungszustand | `AssetManagement` |
| `Marketing` | Kampagnen, Einwilligungsnachweis und Referenzfreigaben | `CRM` |
| `Payroll` | Lohnarten, Regelversionen, Abrechnungsläufe, Korrekturen und Meldestatus | `HumanResources`, `TimeTracking` |
| `Projects` | Aufträge, Projektakte, Arbeitspakete, Soll-/Ist-Verknüpfungen, Nachträge und Abnahmen | `CRM`, `Sales` |
| `Purchasing` | Lieferantenbeziehung, Bestellungen, Wareneingangsbelege, Retouren und Rechnungsabgleich | `Catalog`, `Projects`, `Inventory` |
| `Quality` | Prüfprogramme, Abweichungen, Nachweise zur Arbeitssicherheit und Prüffreigaben | `Projects`, `Tools`, `Fleet` |
| `Reporting` | Versionierte Kennzahlen, mandantengebundene Projektionen und Berichtssnapshots | – |
| `Sales` | Kalkulation, Angebotsrevision und unwiderruflicher Annahmenachweis je Revision | `CRM`, `Catalog` |
| `Scheduling` | Kalender, Ressourcenbelegung und Konfliktprüfung | `CRM`, `HumanResources`, `Projects`, `Maintenance`, `Fleet`, `Tools` |
| `Tenancy` | Mandanten, Zugehörigkeit, Unternehmensgruppen, Gesellschaften und organisatorische Einheiten | – |
| `TimeTracking` | Arbeitszeiten, Zuordnung, Korrekturen, Zeitfreigaben und Abrechnungssnapshots | `HumanResources`, `Projects`, `FieldService` |
| `Tools` | Werkzeuge, Ausgabe, Rückgabe und Prüf- bzw. Kalibrierzustand | – |

## Bewusst geteilte Verantwortlichkeiten

- **Mandant und Zugang:** Tenancy besitzt die Mandantenzugehörigkeit und Organisation; Identity besitzt Zugangsmittel und fachliche Grundrechte. Der Host verbindet beide auf Grundlage vertrauenswürdiger Kennungen. Licensing ergänzt nur kommerzielle Berechtigungen. Eines ersetzt niemals das andere.
- **Angebot zu Auftrag:** Sales ist die Rechtsgrundlage für den angenommenen Angebotsstand. Projects erstellt den Auftrag aus der referenzierten angenommenen Revision, nicht aus einem späteren Entwurf. Die Übernahme ist als Fachoperation pro Annahme einmalig; ein erneuter Eventempfang darf keinen zweiten Auftrag erzeugen.
- **Eingangsrechnung und Lager:** Purchasing bindet Annahmebelege an Lieferantenbestellungen; Inventory allein bewegt Bestand. Accounting allein nimmt buchhalterische Änderungen vor. Teilfehler erzeugen nachvollziehbare Prozesszustände, keine stillen Korrekturen an Beständen oder Journalen.
- **Person und Abrechnung:** Mitarbeiter und Benutzer sind unterschiedliche Konzepte. Payroll arbeitet auf freigegebenen Zeit- und Vertragsschnappschüssen statt auf jederzeit änderbaren Personalakten. Reporting übernimmt keine Gesundheits-, Personal- oder Lohndetails ohne ausdrückliches Feld- und Zweckkonzept.
- **Frontend und Fachgrenze:** `apps/*` und `packages/*` sind Präsentation bzw. Clientcode. `PluginSdk` ist eine separate öffentliche Vertragsoberfläche. Weder UI noch SDK erhalten Infrastrukturzugriff oder eine Abkürzung an den Fachanwendungsfällen vorbei.

Änderungen an Eigentum, synchronen Kanten oder Exportverträgen benötigen eine dokumentierte ADR-Entscheidung und die zugehörigen Prüfungen. Die erste Fassung legt weder konkrete Tabellennamen noch APIs für alle Funktionen fest.
