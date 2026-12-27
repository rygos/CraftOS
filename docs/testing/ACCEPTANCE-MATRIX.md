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

## P06 – Mobile Monteur-App · Teilnachweise

**Stand 27.12.2026 · Nachweisbasis [`main 0cc7ce4a`](https://github.com/rygos/CraftOS/tree/0cc7ce4a46b26e8aee937101504e9422c8cbd5dd)**

**P05 · 8/12 Pakete laut Matrix technisch vollständig. P06 · 0/17 formal abgenommen.** Alle [17 P06-Pakete](../project/BACKLOG.md#p06) bleiben trotz integrierter Teilnachweise offen. Die technische Zählung erteilt keine Fach- oder Produktfreigabe. Der [Meilenstein](../project/P06-MEILENSTEIN.md) führt Prüfgrenzen und Einzelläufe zu [#267](https://github.com/rygos/CraftOS/issues/267).

Die verlinkte PR-CI gilt jeweils für den damaligen PR-Head. Sie belegt weder die aktuelle Gesamt-CI noch eine Phasenabnahme. [#420](https://github.com/rygos/CraftOS/issues/420) blockiert die Integration. Die Prüfungen verwenden synthetische Daten. Über den Feldtest ist gesondert zu entscheiden.

Die Zeilen aus [M13](../project/feature-backlog/M13.json), [M14](../project/feature-backlog/M14.json), [M28](../project/feature-backlog/M28.json) und [M35](../project/feature-backlog/M35.json) zählen einmal je federführendem Paket. 15 Pakete verantworten 53 Anforderungen. Die beiden Beiträge brauchen eigene Nachweise.

| Paket | Federführung | Teilnachweis in `main` | Nächste Abnahme |
| --- | --- | --- | --- |
| P06-01 Anmeldung | M13 L725 | [Persönliche Sitzung](P06-01-MOBILE-ONLINE-SITZUNG.md), [gebundene Offline-Freigabe](P06-01-GRANT-SESSION.md) und [Sitzung bei Navigation · PR #417](https://github.com/rygos/CraftOS/actions/runs/51512179448). | Am Gerät vor Ablauf offline arbeiten, bei Ablauf die Sperre prüfen und online neu autorisieren. |
| P06-02 Aufträge | M13 L689–691, 708, 717 | [Auftragsindex](P06-02-AUFTRAGSINDEX.md) und [Paketgrundlage](P06-02-OFFLINE-DOWNLOAD.md). [PR #401 · CI](https://github.com/rygos/CraftOS/actions/runs/51420484942) setzt intern das Manifest zusammen, ohne Veröffentlichung, Download oder Autorisierung. [PR #410 · CI](https://github.com/rygos/CraftOS/actions/runs/51503201916) prüft isoliertes verschlüsseltes Zwischenspeichern und Rücklesen. Der Offline-Download ist offen. | Zwei zugewiesene Aufträge herunterladen, Kunde, Objekt, Navigation und freigegebene Historie prüfen. Fremde und entzogene Aufträge ausschließen. |
| P06-03 Zeiten | M13 L692–693 | [Eigene Intervalle](P06-03-TYPISIERTE-ERFASSUNG.md) und [Zustellung](P06-03-GESCHUETZTE-ZUSTELLUNG.md) mit synthetischen Antworten der nativen Schnittstelle, ohne native Schlüssel ([PR #406 · CI](https://github.com/rygos/CraftOS/actions/runs/51448238173)). | Start, Pause und Ende am Gerät gegen Nettozeit und Tätigkeit prüfen. Doppelstart abweisen. |
| P06-04 Lokale Datenbank | Beitrag zu P06-01 und P06-05 sowie P00-07 ([M33](../project/feature-backlog/M33.json) L1303, Verschlüsselung) | [SQLCipher](P06-04-SQLCIPHER.md) und [native Proben](P06-04-NATIVE.md) auf Android-Emulator und iOS-Simulator. | Auf echten Geräten Profilwechsel, Schlüsselbindung und [Neustart](P06-04-GERAET.md) ohne Fremdzugriff prüfen. |
| P06-05 Offline-Abgleich | M13 L712, 716, 718–719, 727 | [Drei App-Prozesse](P06-05-NATIVE.md) mit simulierter Zeit und synthetischem Empfänger, kein realer 72-Stunden-Lauf. [Serverabgleich](P06-05-MOBILE-ABGLEICH-KERN.md) für eigene Anwesenheit. | Zeiten, Material und Berichte nach Netzabbruch automatisch und verlustfrei genau einmal abgleichen. |
| P06-06 Konflikte | M13 L721–724, 729 | [Interner Entscheidungskern](P06-06-MANUELLE-KONFLIKTE.md) für Material und Geld. | Lokalen Stand mit dem Server vergleichen. Berechtigte Person entscheidet manuell. Abgleich ohne Überschreiben oder Doppelbuchung wiederholen. |
| P06-07 Material | M13 L696–697, 706 | Isolierte [Vorschaukomponente](P06-07-MOBILE-MATERIALVORSCHAU.md) mit eingegebenen Codes, ohne App-Registrierung. | Barcode und QR scannen, Verbrauch buchen und Fehlmenge mit getrenntem Bestellrecht anfordern. Unbekannten Code abweisen. |
| P06-08 Medien | M13 L695, 720 · M14 L736, 738 · M28 L1139 | Isolierte Komponenten ohne registrierten Gesamtablauf für [Transfer](P06-08-MEDIENTRANSFER.md), [verschlüsselten Puffer](P06-08-MEDIENABLAGE.md) und [interne Zuordnung](P06-08-MEDIENZUORDNUNG.md). | Foto, Video und Mehrseitenscan nach Unterbrechung vollständig zuordnen. Prüfsummen, Seitenfolge, Vorher/Nachher und getrennte Markierungen prüfen. |
| P06-09 Berichte | M13 L694, 704–705 · M14 L750 | [Berichtskern](P06-09-ARBEITSBERICHT.md) und [isolierte Vorschau](P06-09-MOBILE-REPORT-PREVIEW.md). | Freigegebene Sprachnotiz und korrigiertes Transkript bestätigen, Büroantwort zuordnen und Abschlussmappe mit Versionsbezügen erstellen. |
| P06-10 Unterschrift | Beitrag zu P06-11 und P14-09 (M28, getrennte Signaturverfahren) | [Synthetische Unterschriftsvorschau](P06-10-SYNTHETIC-SIGNATURE-PREVIEW.md) im Testziel, kein Kundenabschluss. | Bestätigung an die geprüfte Berichtsfassung binden und nach Änderung erneut verlangen. |
| P06-11 Abnahme | M13 L700–703 · M14 L739 | [P03-16](P03-16-ACCEPTANCE.md) als fachliche Grundlage. Mobiler Abschluss unbelegt. | Nachtrag mit Vorbehalt bestätigen, Beleg abrufen und Mangel bis zur Nachprüfung verfolgen. |
| P06-12 Checklisten | M13 L698–699 | [Listenkern](P06-12-CHECKLISTEN.md) und [isolierte Vorschau](P06-12-MOBILE-CHECKLIST-PREVIEW.md). | Bei Montage, Prüfung und Wartung gültige Unterlagen offline öffnen. Fehlende Pflichtangaben müssen den Abschluss sperren. |
| P06-13 Bautagebuch | M14 L735, 737, 740, 746–748, 752 | Mobiler Ablauf unbelegt. | Tagesbericht mit Wetterquelle und Behinderung dokumentieren. Verdeckte Leitungen nach Raum und Bauteil wiederfinden, Planrevisionen und Originale vergleichen. |
| P06-14 Aufmaß | M14 L741, 743, 745, 749 | [Manuelles Rechteck](P06-14-AUFMASS.md). | Grundriss kalibrieren, für 4 × 3 × 2,5 m die 12 m² und 30 m³ nachrechnen, IFC/BIM austauschen und freigegebene Positionen einmal in Angebots- und Rechnungsentwürfe übernehmen. |
| P06-15 Messgeräte | M14 L742, 744 | Geräteübernahme unbelegt. | Bluetooth-Laser und LiDAR/AR mit Quelle und Einheit bestätigen. Bei Abbruch oder fehlender Freigabe manuell erfassen. |
| P06-16 Rechnung | M13 L707 | Mobile Zahlungskette unbelegt. | Vor-Ort-Rechnung mit genau einer Testzahlung und Beleg abstimmen. Abbruch bleibt unbezahlt. |
| P06-17 Geräte | M13 L685 · M35 L1349 | [Android API 34, Emulator](https://github.com/rygos/CraftOS/actions/runs/51265026619/job/158355963392) und [iOS 18.5, Simulator](https://github.com/rygos/CraftOS/actions/runs/51268227259/job/158366457966) im Warteschlangentest mit simulierter Zeit. | Vollständigen Heizungseinsatz auf physischen Smartphones und Tablets beider Plattformen mit Touch und Screenreader prüfen. |

**Offene Drafts · unintegrierte Teilkandidaten ohne Produktabnahme.** P06-02 [#456](https://github.com/rygos/CraftOS/pull/456#issuecomment-8104088442) zeigt Kunde und Baustelle nur online. Am Stand `762ce4d0` bestanden im [Flutter-Job 160821424360](https://github.com/rygos/CraftOS/actions/runs/51887169342/job/160821424360) 226 Tests. Fünf wurden planmäßig übersprungen (vier benötigen den Host, einer die separate Drei-Prozess-Fixture). Linux-Build und Scan waren grün. Kein ausführbares Paket wurde hochgeladen. Kein physischer Gerätetest. Die Gesamt-CI scheiterte im Backend an #420.

P06-06 [Konfliktvergleich](https://github.com/rygos/CraftOS/pull/462) · P06-08 [Medienregression](https://github.com/rygos/CraftOS/pull/447) · P06-09 [Berichtsfelder](https://github.com/rygos/CraftOS/pull/458) · P06-11 [Vergleichsgrundlage für Arbeitsberichte](https://github.com/rygos/CraftOS/pull/448) · P06-12 [Checklisten](https://github.com/rygos/CraftOS/pull/445) · P06-13 [Bautagebuch](https://github.com/rygos/CraftOS/pull/451) · P06-14 [Geometrie](https://github.com/rygos/CraftOS/pull/444) und [Maßstab](https://github.com/rygos/CraftOS/pull/460) · P06-15 [Messwerte](https://github.com/rygos/CraftOS/pull/454) · P06-16 [Zahlungsanzeige](https://github.com/rygos/CraftOS/pull/461) und [Regression zu verspäteten Zahlungsbestätigungen](https://github.com/rygos/CraftOS/pull/455).

**Geräteprüfung geplant.** Das [Prüfblatt](https://github.com/rygos/CraftOS/blob/d1a03e07c8855e0ac7547dd07b6b6c65015500d8/docs/testing/P06-17-GERAETEPRUEFUNG.md) trennt mindestens 72 reale Stunden ohne Netz ab Netztrennung von der Sperre 72 Stunden nach Freigabe. App-Prozess am zweiten Tag bei gleichem Gerätestart neu starten. Nach Wiederanmeldung alle Vorgänge und Belege mit dem Büro abgleichen. Betriebssystemneustart und Zuordnungsentzug vor dem ersten Abgleich gesondert prüfen.

## Fortschreibung

Für jedes weitere Paket den tatsächlichen Prüfstand, positive und negative Fälle, Ergebnis und offene Nachweise verlinken. Die [Feature-Zuordnung](../project/FEATURE-BACKLOG.md) führt Implementierungen und ausgeführte Nachweise je Anforderung. Die Abnahme einer Phase ersetzt keine Einzelprüfung in den Folgephasen. Für die Produktfreigabe gelten die [Kriterien für 1.0](../project/RELEASE-CRITERIA.md).
