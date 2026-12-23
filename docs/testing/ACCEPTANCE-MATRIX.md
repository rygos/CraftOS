# Abnahmematrix

Die Matrix verbindet die [Arbeitspakete](../project/BACKLOG.md) mit ihren Prüfprotokollen. Die Einzelprotokolle geben den jeweiligen Prüfzeitpunkt wieder. Für die gemeinsame Revision und den Übergang zu P01 gilt die [Architekturabnahme P00-18](P00-18-ACCEPTANCE.md). Aktueller Bearbeitungsstand: [Projektstatus](../project/CURRENT-STATUS.md).

## P00 – Projektinitialisierung und Architektur

| Paket | Geprüfter Umfang | Abgrenzung und Folgeprüfung |
| --- | --- | --- |
| [P00-01](P00-01-ACCEPTANCE.md) | Original, Plan, Abhängigkeiten und generierte Verzeichnisse | [Master-Prompt und bestehende Feature-IDs verbindlich](../project/PROJECT-SCOPE.md); BL-001 geschlossen. |
| [P00-02](P00-02-ACCEPTANCE.md) | Monorepo, privates Git-Ziel und PR-Verfahren | Manueller PR-Prozess bestätigt, kein serverseitiger Branchschutz (BL-002). |
| [P00-03](P00-03-ACCEPTANCE.md) | Toolchains, Paketstände, Lizenzen und Kompatibilitätsproben | Distributionsumfang vor Auslieferung neu bewerten. |
| [P00-04](P00-04-ACCEPTANCE.md) | Modulverantwortung, Vertragsentwürfe und Ereignisschemas | Keine Zusage über eine laufende Outbox oder Zustellung. |
| [P00-05](P00-05-ACCEPTANCE.md) | Datenmodell, PostgreSQL-Constraints, RLS und Rollback | P01 prüft Mandantengrenzen zusätzlich im Anwendungskontext. |
| [P00-06](P00-06-ACCEPTANCE.md) | Start, Zugriff und Lebenszyklus der drei Compose-Dienste | Rootless Podman; native Docker Engine optional und nicht geprüft (BL-003). |
| [P00-07](P00-07-ACCEPTANCE.md) | Kestrel, System-API v1 und separater EF-Migrator | Kein fachlicher Endpunkt und keine Benutzerverwaltung. |
| [P00-08](P00-08-ACCEPTANCE.md) | React, Typprüfung und API-Proxy | Systemansicht, keine Fachprozesse. |
| [P00-09](P00-09-ACCEPTANCE.md) | Flutter-Client, System-API und Linux-Build | Android, iOS und Offline-Synchronisation folgen in P06. |
| [P00-10](P00-10-ACCEPTANCE.md) | CI, Scans, Inventare und Build-Kandidaten | Kein Deployment; Entwicklungsimages nicht für Produktion (BL-004). |
| [P00-11](P00-11-ACCEPTANCE.md) | Kompilierte Architekturtests, PostgreSQL-Testcontainers und Browser-Smoke | Der Browser prüft den realen Systemstatus, nicht das vollständige ERP. |
| [P00-12](P00-12-ACCEPTANCE.md) | Zustände, Tastatur, Reflow und automatisierte Barrierefreiheitsprüfungen | Manuelle Screenreader- und Geräteprüfung offen. |
| [P00-13](P00-13-ACCEPTANCE.md) | Lokales Monitoring, OTLP-Korrelation und begrenzte Logdaten | Offene Image-Befunde; kein produktiver Monitoringbetrieb. |
| [P00-14](P00-14-ACCEPTANCE.md) | Bedrohungsmodell, Vertrauensgrenzen und Risikoregister | Externe Sicherheitsprüfung und Wirksamkeitsnachweise getrennt führen. |
| [P00-15](P00-15-ACCEPTANCE.md) | Compliance-Register, Anwendbarkeit und Prüfpflichten | Keine rechtliche oder fachliche Freigabe. |
| [P00-16](P00-16-ACCEPTANCE.md) | Jede vorliegende Anforderungszeile einem konkreten Paket zugeordnet | Zuordnung ist kein Implementierungsnachweis. |
| [P00-17](P00-17-ACCEPTANCE.md) | Synthetische Daten, fünf Lastprofile und isolierte SQL-Messungen | Kein Nachweis von ERP-Latenzen auf Zielhardware. |
| [P00-18](P00-18-ACCEPTANCE.md) | Gemeinsamer Nachweis der sieben Kriterien aus § 11/P00 | Technischer Phasenübergang, keine Freigabe für Produktion. |

## P01 – Mandanten, Benutzer und Berechtigungen

| Paket | Nachweis | Grenze |
| --- | --- | --- |
| [P01-01](P01-01-ACCEPTANCE.md) | Zwei unabhängige Mandanten, Zugehörigkeit, Kontextwechsel, Entzug und konkurrierende Änderungen | Lokal mit Testkonten. Keine Produktividentitäten oder vollständige P01-Abnahme. |
| [P01-02](P01-02-ACCEPTANCE.md) | Gruppenwechsel, getrennte Rechtsdaten und Niederlassungen, Freigabe und Entzug, Upgrade | Lokale Konten. Keine Vollmacht durch Gruppenzugehörigkeit. |
| [P01-03](P01-03-ACCEPTANCE.md) | Zwei Niederlassungen mit Abteilungen und Teams, Wechsel, unzulässige Zuordnung, Upgrade | Keine Personalzuweisung oder Rollenerteilung. |
| [P01-04](P01-04-ACCEPTANCE.md) | Plattformkonto, Benutzerverwaltung und Profil, Sperre und Reaktivierung, Farbschema und Layout | Lokale Identitäten. Keine produktive Anmeldung, Sitzung oder Rollenfreigabe. |
| [P01-05](P01-05-ACCEPTANCE.md) | Erstzugang, zwei Geräte, Erneuerung, Widerruf, Rotation, Ablauf, Mitgliedschaftswechsel und Upgrade | Lokale Web- und HTTP-Clients. Echtzeitkanäle und mobile Nutzung separat prüfen. |
| [P01-06](P01-06-ACCEPTANCE.md) | Rollen, persönliche Ausnahmen, Entzug, konkurrierende Änderungen und IP-Regeln | Mandantenname und Gruppen. Lokaler Host mit direkter Verbindung. |
| [P01-07](P01-07-ACCEPTANCE.md) | Feldrechte für Rechtsform und Sitz, Einzelfeldänderung, Suche und JSON-Export nach Rechtewechsel | Gesellschaften im Tenancy-Modul. Weitere Fachmodule separat prüfen. |
| [P01-08](P01-08-ACCEPTANCE.md) | TOTP, Wiederherstellung, Passkey-Registrierung und Anmeldung mit Benutzerverifikation | Virtueller CTAP2-Authentifikator. Physische Geräte und produktive Schlüsselablage offen. |
| [P01-09](P01-09-ACCEPTANCE.md) | Anmeldung mit OIDC, SAML, LDAP und AD-Attributen. Zusätzlich LDAPS gegen Samba AD. | Lokale Testanbieter. Abnahme der produktiven Verzeichnisse und Anbieter offen. |
| [P01-10](P01-10-ACCEPTANCE.md) | Mandantenänderungen, Rechtehistorie und Plattformereignisse. Rücknahme, Lesekontext und Schutz der Basistabellen. | Synthetische Daten. Produktive Aufbewahrungsregeln und externe Prüfung offen. |
| [P01-11](P01-11-ACCEPTANCE.md) | Gesellschaftsspezifische Module, Nummern, Briefköpfe, Konfigurationsfassungen und interne Rechenbelege. | Deutscher Referenzfall und synthetische Versionen. Fachfreigabe für Deutschland offen. |
| [P01-12](P01-12-ACCEPTANCE.md) | Fortsetzbare Ersteinrichtung mit privatem Entwurf, Niederlassung und optionaler Modulwahl. | Erstellerkonto, Konflikte, Lizenzwechsel, Rücknahme und parallele Abschlüsse mit synthetischen Konten. |
| [P01-13](P01-13-ACCEPTANCE.md) | Eigenauskunft für Identity und Tenancy, begrenzte Löschung, Sperrprüfung und Nachweise. | Technische Prüfung mit synthetischen Konten. Datenschutzfachprüfung und weitere Datenquellen separat. |
| [P01-14](P01-14-ACCEPTANCE.md) | Verschlüsselte Sicherung, Wiederherstellungsübung, einzelner Mandant, RPO und RTO sowie PostgreSQL-Zeitpunkt. | Lokales Profil mit synthetischen Daten. Externe Betriebsabnahme und produktive Umschaltung offen. |
| [P01-15](P01-15-ACCEPTANCE.md) | Zwei selbstständig betriebene Mandanten, gleiche Geschäftsschlüssel, Datenbankverbindung, parallele Aufträge, Cache, Suche, Export und Dateien. | Lokale [Prüfmatrix](../security/TENANT-ISOLATION.md#gemeinsame-prüfung-p01-15). Dauerhafte externe Zustellung und produktive Abnahme separat. |

## P02 – CRM, Artikelstamm und Dokumente

| Paket | Nachweis | Grenze |
| --- | --- | --- |
| [P02-01](P02-01-ACCEPTANCE.md) | Drei Kundenarten, mehrere zentrale Kontakte, Rechte, Archiv und Wiederherstellung. | Mandantenweiter Kundenstamm. Adressen und Geschäftsrollen folgen in P02-02. |
| [P02-02](P02-02-ACCEPTANCE.md) | Vier Adressarten, getrennte Voreinstellungen, drei Parteien, Wechsel und unzulässige Zuordnungen. | Keine externe Adressprüfung und keine Vollmacht durch Geschäftsrollen. |
| [P02-03](P02-03-ACCEPTANCE.md) | Gebäudestruktur, zeitliche Beziehungen, Mieterwechsel und gemeinsamer Bezug in Vertrieb und Kundendienst. | Eine aktive Partei pro Rolle und Objekt. Vorschauen ohne Belegerstellung oder Disposition. |
| [P02-04](P02-04-ACCEPTANCE.md) | Historie, Konditionen, Pipeline und Feedback mit Auftrags- und Portalbezug. Lokaler Testadapter geprüft. | Kein realer Bonitätsanbieter freigegeben. Auftragsabwicklung und Nachrichtenversand folgen gesondert. |
| [P02-05](P02-05-ACCEPTANCE.md) | Drei Nummernkreise, Merkmale, Varianten, Medien, Freigaben, Kennzeichnungen und Ersatzteile an Anlagen. | Tastaturscanner-Eingabe und lokale Datenbankprüfung. Geräteeinsatz und Produktionslast separat. |
| [P02-06](P02-06-ACCEPTANCE.md) | Einheiten und Gebinde, Versionen von Ein- und Verkaufspreisen, atomare Listenübernahme und Stichtagsvergleich. | Katalogpreise in einer Währung je Variante. Liveangebote folgen in P04-14. |
| [P02-07](P02-07-ACCEPTANCE.md) | Versionierte Stücklisten und Leistungspakete, Bedarfsauflösung, gewichtete Montagezeiten und Rekursionssperren. | Mengen und Personenminuten. Keine Einsatzplanung oder Angebotskalkulation. |
| [P02-08](P02-08-ACCEPTANCE.md) | Zentrale Ablage, vier Mappenbezüge, Klassifizierung, Wiedervorlagen, isolierter Scanner und S3-Wiederherstellung. | Eigene Testsignatur. Aktuelle Signaturen und Betriebsfreigabe separat prüfen. |
| [P02-09](P02-09-ACCEPTANCE.md) | Unveränderliche Versionen, getrennte OCR, Offline-Office-Übergabe, Konflikt und Wiederherstellung. | PNG, PDF und einfache ODT-Dateien. Keine Qualitätsgarantie für reale Belege oder externe Office-Anbieter. |
| [P02-10](P02-10-ACCEPTANCE.md) | Gesellschaftsspezifische Briefvorlagen, Freigaben, Feldrechte, PDF-Ausgabe und Wiederherstellung. | A4-Briefe auf Linux mit DejaVu Sans. Kein PDF/A-, PDF/UA- oder Rechnungsnachweis. |
| [P02-11](P02-11-ACCEPTANCE.md) | Suche über aktive Kunden, sichtbare Kontaktnamen und aktuelle Dokumente mit Rechteentzug, Versionswechsel und Navigation. | Ganze Wörter, TXT und OCR. Keine allgemeine Office-Inhaltssuche oder Leistungsabnahme. |
| [P02-12](P02-12-ACCEPTANCE.md) | Dublettenvergleich, erhaltene Objekt- und Dokumentbezüge, getrennte Herstellernummern, Mehrmillionenprofil und Dateirundläufe. | Synthetisches ToolTime-Zuordnungsprofil und lokale Messung. Kein Livekonto oder Produktivlastnachweis. |

## P03 – Angebote, Aufträge und Rechnungen

| Paket | Nachweis | Grenze |
| --- | --- | --- |
| [P03-01](P03-01-ACCEPTANCE.md) | Zwei Sollrechnungen um die Staffelgrenze, Margensperre und automatische Voranschläge aus fester Stückliste. Berechtigungen, PDF und Historie geprüft. | Nettobeträge. Keine Steuerprüfung oder Angebotsannahme. |
| [P03-02](P03-02-ACCEPTANCE.md) | Zwei Angebotsvarianten mit übernommenen Bausteinen, Auswahlregeln, Firmenlogo und zweisprachigem PDF. Änderungen und spätere Feldsperren geprüft. | Nettoentwürfe. Keine Annahme oder Versandfreigabe. |
| [P03-03](P03-03-ACCEPTANCE.md) | Begründete Angebotsfassungen, unveränderter Altbestand, zwei gleichzeitige Bearbeitungen, Versionsvergleich und historische PDF-Ausgabe. | Teilnachweis für Freigabe und Annahme. Keine Unterschrift. |
| [P03-04](P03-04-ACCEPTANCE.md) | Freigabe und Annahme der gewählten Angebotsfassung im Kundenportal, Einzelberechtigung und Nachweis. | Interne Signaturdokumentation. Form und Vertretung fachlich prüfen. |
| [P03-05](P03-05-ACCEPTANCE.md) | Einmalige Umwandlung der angenommenen Fassung, Nummernkreise und unveränderte Bestätigungen. | Zustellung auf den eingerichteten Testkanal begrenzt. |
| [P03-06](P03-06-ACCEPTANCE.md) | Projektleitung, Baustellen, Arbeitspakete, Fremdleistungen, Messwerte und Nachkalkulation. | Geräte- und Außendienstabläufe folgen in P06. |
| [P03-07](P03-07-ACCEPTANCE.md) | Abhängigkeiten, Prognose, Verzögerungen, Prüfpunkte und gesondert bestätigte Vertragsfristen. | Kein externer Bauzeitenplan oder rechtliche Terminprüfung. |
| [P03-08](P03-08-ACCEPTANCE.md) | Annahme und Ablehnung von Nachträgen, Vertragsstände und getrennte Sicherheitsleistungen. | Vertrags- und Bürgschaftsprüfung offen. |
| [P03-09](P03-09-ACCEPTANCE.md) | Rechnungsfassungen, Nummern, Empfänger und Vergleich der ausgegebenen Belege. | Testpostfach. Steuer- und Betriebsfreigabe offen. |
| [P03-10](P03-10-ACCEPTANCE.md) | Anzahlungen, Abschlags-, Teil- und Schlussrechnungen einschließlich Teilzahlung, Rest und Belegbezug. | Keine Finanzbuchhaltung. Fachliche Einzelfälle gesondert prüfen. |
| [P03-11](P03-11-ACCEPTANCE.md) | Steuergruppen, begründete Ausnahmen, Arbeitskosten und Gültigkeit. | Fachliche Steuerprüfung und Nachweise bleiben erforderlich. |
| [P03-12](P03-12-ACCEPTANCE.md) | XRechnung, hybride Ausgabe, Prüfläufe, Eingangsablage und Übergabe an den Einkauf. | Beschriebene Formate und Profile, keine Freigabe eines Übertragungsnetzes. |
| [P03-13](P03-13-ACCEPTANCE.md) | Vollstorno, Einzelkorrektur, Ersatzrechnung und Verknüpfung zum unveränderten Original. | Steuerliche Einordnung und Buchungsperioden offen. |
| [P03-14](P03-14-ACCEPTANCE.md) | Zahlungsvereinbarungen, Teilzahlungen, Mahnsperre und Zustellnachweis, QR und Anbieterrückmeldung. | Lokale Testadapter. Keine echte Zahlung oder automatische Verzugsfeststellung. |
| [P03-15](P03-15-ACCEPTANCE.md) | Leistungsverzeichnisse, Aufmaßänderung, Angebotskopie und unabhängige XSD-Prüfungen. | Teilprofil für X81 und X83. Kein X84 oder Zertifikat. |
| [P03-16](P03-16-ACCEPTANCE.md) | Teil- und Gesamtabnahme, Fristbezug, Fotoversionen und unabhängige Bestätigung der Behebung. | Keine automatische rechtliche Abnahme oder Berechnung der Verjährung. |

[Phasenprüfung P03](P03-ACCEPTANCE.md) · Von der angenommenen Angebotsvariante bis zum strukturierten Rechnungsoriginal.

## P04 – Einkauf und Lager

| Paket | Nachweis | Grenze |
| --- | --- | --- |
| [P04-01](P04-01-ACCEPTANCE.md) | Lieferantenstamm, Bewertung und Rahmenverträge am Bestelldatum. | Keine Ausführung einer Bestellung oder Berechnung von Freitextbedingungen. |
| [P04-02](P04-02-ACCEPTANCE.md) | Lager- und Projektbedarf, Sammelbestellung, Planübernahme, Freigabegrenze, Sendebeleg und Klärung. | Nur Testpostfach. Eigenständige Fachplanung folgt. |
| [P04-03](P04-03-ACCEPTANCE.md) | Schwellen je Lagerartikel, Mengenjournal, offene Zugänge und einmalige Übernahme des Vorschlags. | Platzzuordnung, Reservierungen und Wareneingang siehe P04-04 bis P04-07. |
| [P04-04](P04-04-ACCEPTANCE.md) | Niederlassungen, vier Lagertypen, Orte und Plätze, Zugriffsstände, Gefahrstoff- und Platzfreigaben, Konsignation und Eigentumswechsel. | Betriebsinterne Angaben und fiktive Sicherheitsinformationen. [PR #128](https://github.com/rygos/CraftOS/pull/128) mit lokaler Prüfung nach BL-005 integriert. |
| [P04-05](P04-05-ACCEPTANCE.md) | Buchungspaare, Serien und Chargen, Auftragsausgabe, Restmaterial, Berichtigung, Einstandspreise und FIFO zum Stichtag. | Interne Materialbewertung. Gleichzeitige Reservierungen über die API geprüft. Kommissionierung siehe P04-06. |
| [P04-06](P04-06-ACCEPTANCE.md) | Auftragsreservierung, Bereitstellung am Platz, Rücklage, Teilausgabe, Freigabe und Verlauf. | Erst Ausgabe verändert Eigenbestand und Bewertung. Wareneingang siehe P04-07. |
| [P04-07](P04-07-ACCEPTANCE.md) | Liefertermine, Teillieferung und Rückstand, Qualitätsprüfung, direkte Baustellenlieferung und gebuchter Zugang. | Eigener Freigabeschritt vor der Lagerbuchung. Testbestellungen ohne externen Versand. |
| [P04-08](P04-08-ACCEPTANCE.md) | Barcode und QR-Code am Lagerplatz, Nachzählung, unabhängige Freigabe und Korrekturbuchung samt Herkunft. | Simulierte Kamera im Browser. Physische Geräte und manuelle Screenreader-Prüfung offen. |
| [P04-09](P04-09-ACCEPTANCE.md) | Reklamation zur Lieferscheinzeile, Teilretoure aus dem ursprünglichen Zugang und Gutschrift mit unabhängiger Freigabe. | Ohne Lagerzugang kein Abgang. Kein Versand, keine Zahlung oder automatische Ersatzbestellung. |
| [P04-10](P04-10-ACCEPTANCE.md) | Fahrzeug- und Baustellenlager mit Nachfüllvorschlag aus berechtigter Quelle, Teilmenge und bestätigter Umlagerung. | Nur aktiver Zielbestand. Mindestbestand und Reservierungen geschützt. Keine Buchung beim Lesen. |
| [P04-11](P04-11-ACCEPTANCE.md) | DATANORM 4 und 5 mit Artikelzuordnung, Preisbasis, Gruppenrabatt und Zeilenprotokoll. | Unterstütztes Artikelprofil. Keine Löschungen, keine gesonderten Rabattdateien und keine vollständige Normzertifizierung. |
| [P04-12](P04-12-ACCEPTANCE.md) | IDS Connect 2.5 mit einmaliger Warenkorbrückgabe, Artikelabgleich, Preisbasis und bestätigter Übernahme als Bedarfe. | Testshop und lokal nachgestellter Lieferant. Keine automatische Bestellung, kein produktiver Shopzugang. |
| [P04-13](P04-13-ACCEPTANCE.md) | Versionierte Adapter, Produktunterlagen, zwei Verzeichnisse, Preisangebot, Warenkorb, Herstellerkonfiguration, zwei Katalogimporte und EDIFACT am Bestellvorgang. | Lokale Dateien und isolierte Testadapter. Keine Herstellerfreigabe, Zertifizierung, produktive Anbindung oder echte Bestellung. |
| [P04-14](P04-14-ACCEPTANCE.md) | Aktuelle Nettopreise und Verfügbarkeit je Lieferant und Bedarf mit Gebindevergleich, Abbruch, Datenstand und Teilausfall. | Lokale Testkonten und nachgestellte HTTPS-Gegenstelle. Keine Bestellung, Reservierung oder Freigabe eines echten Lieferantenkontos. |
| [P04-15](P04-15-ACCEPTANCE.md) | Bestell-, Liefer- und Rechnungsabgleich mit Teilmengen, Retouren, Klärung und einmaligen Projektkosten je Auftragsposition. | Unterstütztes Rechnungsprofil. Keine Zahlung, Finanzbuchung oder automatische Gutschrift. |

[Phasenprüfung P04](P04-ACCEPTANCE.md) · Vom Auftragsbedarf über Bestellung, Einlagerung und Reservierung bis zum freigegebenen Istwert.

## P05 – Einsatzplanung und Zeiterfassung

| Paket | Technisch geprüft | Grenze |
| --- | --- | --- |
| [P05-01](P05-01-ACCEPTANCE.md) | Personalnummer, Einsatzbereich, Status und getrennte Kontoverknüpfung mit Versionsprüfung. | Stammdaten einer Stammgesellschaft. Personalakte, Arbeitsvertrag und Lohnabrechnung folgen in P12. |
| [P05-02](P05-02-ACCEPTANCE.md) | Betriebliche, persönliche und private Termine, wöchentliche Serien mit Ausnahmen und Kundenhinweise über ein lokales Testpostfach. | Betriebszeit Berlin, drei unterstützte Zeitzonen und begrenzte Wochenserien. Der Kundenkanal ist ein lokales Testprofil ohne externen Versand. |
| [P05-03](P05-03-ACCEPTANCE.md) | Grafische Tages-, Wochen- und Monatsansicht, versioniertes Verschieben, Ortsfilter und zentrale Disposition mehrerer Niederlassungen. | Die freigegebene Gesellschaft und der eigene Standort beziehungsweise die zentrale Disposition bestimmen die Sicht. Die Plantafel zeigt Berliner Ortszeit. Betriebsmittel und Teamkapazität folgen in P05-04. |
| [P05-04](P05-04-ACCEPTANCE.md) | Teambelegung, Fahrzeug-, Werkzeug- und Mengenplanung mit gesellschaftsübergreifender Freigabe und einzeln bestätigten Vorschlägen. | Die Tätigkeit der verantwortlichen Person dient als erster Filter. Die Prüfung der Pflichtqualifikation folgt in P05-05. Es gelten Berliner Ortszeit und manuell erfasste Testwetterdaten. Eine Fahrzeug- oder Werkzeugakte ist nicht Teil dieses Pakets. |
| [P05-05](P05-05-ACCEPTANCE.md) | REQ-M10-L598 · HR-Pflege, lückenlose Gültigkeit der verantwortlichen Person bei Vorschlag, Buchung und Änderung sowie Wiedervorlage nach Widerruf. | Technisch mit synthetischen Daten geprüft. Nachweisverwaltung und gesonderte Rechte folgen in P12-04. Keine Fach- oder Produktivfreigabe. |
| [P05-06 · Teilabnahme](P05-06-ACCEPTANCE.md) | REQ-M12-L670 und L671 · Fahrt, Pause und Überstunden im gültigen Wochenmodell. | Nur Tagesauswertung. Warnungsbearbeitung, Stempelwege und Standortnachweise bleiben offen. |
| [P05-07](P05-07-ACCEPTANCE.md) | REQ-M12-L669 und L672 · Eigene Arbeit nach Projekt, Teilauftrag und Tätigkeit auswerten und abrechenbare Anteile getrennt ausweisen. REQ-M12-L668 aus P05-06 ist ohne Doppelzählung belegt. | Nur sichtbare Zuordnungen. Keine automatische Übernahme in Projekt-Ist, Rechnung oder Lohn. P05-06 insgesamt und P05-09 bleiben offen. |
| [P05-08](P05-08-ACCEPTANCE.md) | REQ-M10-L596 · Urlaub, Krankheit und Berufsschule sperren betroffene Zeitfenster. Die Disposition sieht nur die Verfügbarkeit und prüft betroffene Buchungen erneut. | Synthetische Konten und getrennte Rollen. Anträge, Urlaubssalden und Zeitkonten bleiben separat. Keine Fach- oder Produktivfreigabe. |
| [P05-09 · Teilabnahme](P05-09-ACCEPTANCE.md) | REQ-M12-L676 · Arbeitsende mit begründetem Antrag und unveränderlicher Freigabehistorie korrigieren. | Letzter Arbeitsabschnitt. Keine Übergabe an Lohn oder Projekt (L679). |
| [P05-10](P05-10-ACCEPTANCE.md) | REQ-M10-L601 · Bereitschaft und Notdienst mit Einzel- und Teambesetzung, Übergabe an ein zweites Team, sichtbarer Lücke und ungeklärter Besetzung. | Nur bei vollständiger Sicht ist eine Aussage zur gesamten Gesellschaft möglich. Ticketzuweisung und Eskalation folgen in P11-11. |

## Fortschreibung

Für jedes weitere Paket den tatsächlichen Prüfstand, positive und negative Fälle, Ergebnis und offene Nachweise verlinken. Die [Feature-Zuordnung](../project/FEATURE-BACKLOG.md) führt Implementierungen und ausgeführte Nachweise je Anforderung. Die Abnahme einer Phase ersetzt keine Einzelprüfung in den Folgephasen. Für die Produktfreigabe gelten die [Kriterien für 1.0](../project/RELEASE-CRITERIA.md).
