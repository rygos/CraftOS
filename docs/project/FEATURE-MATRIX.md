# Feature-Matrix M01–M37

Automatisch aus § 6 der [Anforderungsbaseline](../requirements/MASTER-PROMPT.md) erzeugt.
`REQ-Mnn-L<Zeile>` ist eine lokale Referenz auf die eingefrorene Quellzeile, keine historische Feature-ID.
Strukturüberschriften, leere Zeilen und reine Listeneinleitungen sind keine eigenen Anforderungen.
Die Backlog-Verknüpfung gilt hier auf Modulebene (Kandidatenbereich, kein Nachweis einer 1:1-Zuordnung).
[Feature-Backlog](FEATURE-BACKLOG.md): konkrete Pakete, Prüffälle und Nachweise je Anforderung. Original-IDs: [BL-001](BLOCKERS.md).

## M01 – Kundenverwaltung und CRM

Quelle: [Original, Z. 359](../requirements/MASTER-PROMPT.md#L359). Backlog: [**P02**](BACKLOG.md#p02) ([P02-01](BACKLOG.md#p02-01)–[P02-12](BACKLOG.md#p02-12)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M01.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M01-L363](../requirements/MASTER-PROMPT.md#L363) | Privat- und Geschäftskunden, Interessenten und mehrere Ansprechpartner. |
| [REQ-M01-L364](../requirements/MASTER-PROMPT.md#L364) | Rechnungs-, Liefer-, Objekt- und Baustellenadressen. |
| [REQ-M01-L365](../requirements/MASTER-PROMPT.md#L365) | Immobilien, Eigentümer, Mieter und Hausverwaltungen. |
| [REQ-M01-L366](../requirements/MASTER-PROMPT.md#L366) | Unterschiedliche Rollen wie Auftraggeber, Eigentümer und Rechnungsempfänger. |
| [REQ-M01-L367](../requirements/MASTER-PROMPT.md#L367) | Vollständige Kunden-, Auftrags- und Kommunikationshistorie. |
| [REQ-M01-L368](../requirements/MASTER-PROMPT.md#L368) | Gesprächsnotizen, individuelle Preise, Rabatte und Kundengruppen. |
| [REQ-M01-L369](../requirements/MASTER-PROMPT.md#L369) | Vertriebspipeline, Wiedervorlagen und Interessentenqualifizierung. |
| [REQ-M01-L370](../requirements/MASTER-PROMPT.md#L370) | Dublettenerkennung und kontrollierte Zusammenführung. |
| [REQ-M01-L371](../requirements/MASTER-PROMPT.md#L371) | Optionale externe Bonitätsprüfung. |
| [REQ-M01-L372](../requirements/MASTER-PROMPT.md#L372) | Kundenzufriedenheit und Kundenbewertungen. |
| [REQ-M01-L374](../requirements/MASTER-PROMPT.md#L374) | Sämtliche kundenbezogenen Module müssen auf denselben zentralen Kunden- und Objektstamm zugreifen. |

## M02 – Angebotswesen und Kalkulation

Quelle: [Original, Z. 376](../requirements/MASTER-PROMPT.md#L376). Backlog: [**P03**](BACKLOG.md#p03) ([P03-01](BACKLOG.md#p03-01)–[P03-16](BACKLOG.md#p03-16)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M02.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M02-L380](../requirements/MASTER-PROMPT.md#L380) | Professionelle, individualisierbare Angebotsdokumente. |
| [REQ-M02-L381](../requirements/MASTER-PROMPT.md#L381) | Material-, Lohn-, Fahrt-, Fremdleistungs- und Gemeinkostenkalkulation. |
| [REQ-M02-L382](../requirements/MASTER-PROMPT.md#L382) | Gewinn-, Risiko- und Gemeinkostenzuschläge. |
| [REQ-M02-L383](../requirements/MASTER-PROMPT.md#L383) | Individuelle Stundenverrechnungssätze und Mindestmargen. |
| [REQ-M02-L384](../requirements/MASTER-PROMPT.md#L384) | Rabatte, Zuschläge, Preiseinheiten und Mengenstaffeln. |
| [REQ-M02-L385](../requirements/MASTER-PROMPT.md#L385) | Angebote mit Alternativ-, Optional- und Bedarfspositionen. |
| [REQ-M02-L386](../requirements/MASTER-PROMPT.md#L386) | Angebotsvarianten und unterschiedliche Ausstattungspakete. |
| [REQ-M02-L387](../requirements/MASTER-PROMPT.md#L387) | Stücklisten, Leistungspakete, Vorlagen und Textbausteine. |
| [REQ-M02-L388](../requirements/MASTER-PROMPT.md#L388) | Versionierung und Freigabeprozesse. |
| [REQ-M02-L389](../requirements/MASTER-PROMPT.md#L389) | Digitale Angebotsannahme und Unterschriften. |
| [REQ-M02-L390](../requirements/MASTER-PROMPT.md#L390) | Automatische Angebotserinnerungen. |
| [REQ-M02-L391](../requirements/MASTER-PROMPT.md#L391) | GAEB-Import und -Export. |
| [REQ-M02-L392](../requirements/MASTER-PROMPT.md#L392) | Mehrsprachige Angebote. |
| [REQ-M02-L393](../requirements/MASTER-PROMPT.md#L393) | Angebotsstatistiken und Abschlussquoten. |
| [REQ-M02-L394](../requirements/MASTER-PROMPT.md#L394) | Automatische Kostenvoranschläge. |
| [REQ-M02-L396](../requirements/MASTER-PROMPT.md#L396) | Ein Angebot muss in einen Auftrag umgewandelt werden können, ohne die Daten erneut erfassen zu müssen. |
| [REQ-M02-L398](../requirements/MASTER-PROMPT.md#L398) | Die akzeptierte Angebotsrevision muss als verbindliche Grundlage des Auftrags erhalten bleiben. |

## M03 – Auftrags- und Projektmanagement

Quelle: [Original, Z. 400](../requirements/MASTER-PROMPT.md#L400). Backlog: [**P03**](BACKLOG.md#p03) ([P03-01](BACKLOG.md#p03-01)–[P03-16](BACKLOG.md#p03-16)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M03.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M03-L404](../requirements/MASTER-PROMPT.md#L404) | Auftragsbestätigungen und frei konfigurierbare Auftragsnummern. |
| [REQ-M03-L405](../requirements/MASTER-PROMPT.md#L405) | Zentrale Projektakten. |
| [REQ-M03-L406](../requirements/MASTER-PROMPT.md#L406) | Projektleiter, Teilaufträge, Arbeitspakete und Verantwortlichkeiten. |
| [REQ-M03-L407](../requirements/MASTER-PROMPT.md#L407) | Projektphasen, Aufgaben, Checklisten und Meilensteine. |
| [REQ-M03-L408](../requirements/MASTER-PROMPT.md#L408) | Gantt-Diagramme und Abhängigkeiten. |
| [REQ-M03-L409](../requirements/MASTER-PROMPT.md#L409) | Nachtragsmanagement und Kundenfreigaben. |
| [REQ-M03-L410](../requirements/MASTER-PROMPT.md#L410) | Änderungs- und Vertragsmanagement. |
| [REQ-M03-L411](../requirements/MASTER-PROMPT.md#L411) | Soll-Ist-Vergleiche für Zeit, Material und Kosten. |
| [REQ-M03-L412](../requirements/MASTER-PROMPT.md#L412) | Subunternehmer- und Fremdleistungsverwaltung. |
| [REQ-M03-L413](../requirements/MASTER-PROMPT.md#L413) | Baustellenübergreifende Projektplanung. |
| [REQ-M03-L414](../requirements/MASTER-PROMPT.md#L414) | Vertragsfristen und Bauverzögerungen. |
| [REQ-M03-L415](../requirements/MASTER-PROMPT.md#L415) | Mängelmanagement. |
| [REQ-M03-L416](../requirements/MASTER-PROMPT.md#L416) | Abnahme und Teilabnahme. |
| [REQ-M03-L417](../requirements/MASTER-PROMPT.md#L417) | Gewährleistungsverfolgung. |
| [REQ-M03-L418](../requirements/MASTER-PROMPT.md#L418) | Sicherheitseinbehalte und Bürgschaften. |
| [REQ-M03-L419](../requirements/MASTER-PROMPT.md#L419) | Projektabschluss und automatische Nachkalkulation. |
| [REQ-M03-L421](../requirements/MASTER-PROMPT.md#L421) | Unterstütze insbesondere mehrmonatige Bauprojekte mit unterschiedlichen Gewerken und parallelen Bauabschnitten. |

## M04 – Rechnungswesen

Quelle: [Original, Z. 423](../requirements/MASTER-PROMPT.md#L423). Backlog: [**P03**](BACKLOG.md#p03) ([P03-01](BACKLOG.md#p03-01)–[P03-16](BACKLOG.md#p03-16)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M04.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M04-L427](../requirements/MASTER-PROMPT.md#L427) | Standardrechnungen. |
| [REQ-M04-L428](../requirements/MASTER-PROMPT.md#L428) | Anzahlungs-, Abschlags-, Teil- und Schlussrechnungen. |
| [REQ-M04-L429](../requirements/MASTER-PROMPT.md#L429) | Kumulative Abrechnung. |
| [REQ-M04-L430](../requirements/MASTER-PROMPT.md#L430) | Wiederkehrende Rechnungen. |
| [REQ-M04-L431](../requirements/MASTER-PROMPT.md#L431) | Storno- und Korrekturdokumente. |
| [REQ-M04-L432](../requirements/MASTER-PROMPT.md#L432) | Automatischen Rechnungsversand. |
| [REQ-M04-L433](../requirements/MASTER-PROMPT.md#L433) | XRechnung und ZUGFeRD gemäß den jeweils unterstützten Spezifikationen. |
| [REQ-M04-L434](../requirements/MASTER-PROMPT.md#L434) | Empfang, Prüfung, Anzeige und Archivierung elektronischer Rechnungen. |
| [REQ-M04-L435](../requirements/MASTER-PROMPT.md#L435) | Unterschiedliche Umsatzsteuersätze und Steuerbefreiungen. |
| [REQ-M04-L436](../requirements/MASTER-PROMPT.md#L436) | Kleinunternehmerregelungen. |
| [REQ-M04-L437](../requirements/MASTER-PROMPT.md#L437) | Relevante Reverse-Charge-Fälle gemäß § 13b UStG. |
| [REQ-M04-L438](../requirements/MASTER-PROMPT.md#L438) | Gesonderten Ausweis steuerlich begünstigter Arbeitskosten gemäß § 35a EStG. |
| [REQ-M04-L439](../requirements/MASTER-PROMPT.md#L439) | Zahlungsbedingungen, Skonto und Ratenzahlungen. |
| [REQ-M04-L440](../requirements/MASTER-PROMPT.md#L440) | Zahlungserinnerungen und mehrstufiges Mahnwesen. |
| [REQ-M04-L441](../requirements/MASTER-PROMPT.md#L441) | Überweisungs-QR-Codes. |
| [REQ-M04-L442](../requirements/MASTER-PROMPT.md#L442) | Online-Zahlungsmöglichkeiten und Kassenanbindungen. |
| [REQ-M04-L443](../requirements/MASTER-PROMPT.md#L443) | Rechnungsfreigaben. |
| [REQ-M04-L445](../requirements/MASTER-PROMPT.md#L445) | Die Software muss B2B-, B2C- und relevante B2G-Rechnungsprozesse unterstützen. |
| [REQ-M04-L447](../requirements/MASTER-PROMPT.md#L447) | Erstelle eine versionierbare Regelbasis für Rechnungsanforderungen. Implementiere keine pauschalen, dauerhaft fest codierten Annahmen über gesetzliche Übergangsfristen. |

## M05 – Vollständige Finanzbuchhaltung

Quelle: [Original, Z. 449](../requirements/MASTER-PROMPT.md#L449). Backlog: [**P07**](BACKLOG.md#p07) ([P07-01](BACKLOG.md#p07-01)–[P07-22](BACKLOG.md#p07-22)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M05.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M05-L451](../requirements/MASTER-PROMPT.md#L451) | Entwickle eine eigenständige Finanzbuchhaltungsengine. |
| [REQ-M05-L455](../requirements/MASTER-PROMPT.md#L455) | Doppelte Buchführung und EÜR. |
| [REQ-M05-L456](../requirements/MASTER-PROMPT.md#L456) | Kontenrahmen SKR03 und SKR04. |
| [REQ-M05-L457](../requirements/MASTER-PROMPT.md#L457) | Individuelle Sachkonten und Kontenpläne. |
| [REQ-M05-L458](../requirements/MASTER-PROMPT.md#L458) | Debitoren- und Kreditorenbuchhaltung. |
| [REQ-M05-L459](../requirements/MASTER-PROMPT.md#L459) | Buchungsjournale, Hauptbuch und Nebenbücher. |
| [REQ-M05-L460](../requirements/MASTER-PROMPT.md#L460) | Eingangs- und Ausgangsrechnungen. |
| [REQ-M05-L461](../requirements/MASTER-PROMPT.md#L461) | Offene Posten und Zahlungszuordnungen. |
| [REQ-M05-L462](../requirements/MASTER-PROMPT.md#L462) | Teilzahlungen, Überzahlungen und Rückzahlungen. |
| [REQ-M05-L463](../requirements/MASTER-PROMPT.md#L463) | Bankkontenanbindung und Kontoauszugsimporte. |
| [REQ-M05-L464](../requirements/MASTER-PROMPT.md#L464) | SEPA-Überweisungen und Lastschriften. |
| [REQ-M05-L465](../requirements/MASTER-PROMPT.md#L465) | Digitales Kassenbuch. |
| [REQ-M05-L466](../requirements/MASTER-PROMPT.md#L466) | Anbindung geeigneter Kassensysteme. |
| [REQ-M05-L467](../requirements/MASTER-PROMPT.md#L467) | Umsatzsteuervoranmeldung. |
| [REQ-M05-L468](../requirements/MASTER-PROMPT.md#L468) | BWA, GuV und Bilanz. |
| [REQ-M05-L469](../requirements/MASTER-PROMPT.md#L469) | Jahresabschlussvorbereitung. |
| [REQ-M05-L470](../requirements/MASTER-PROMPT.md#L470) | Anlagenbuchhaltung und Abschreibungen. |
| [REQ-M05-L471](../requirements/MASTER-PROMPT.md#L471) | Kostenstellen und Kostenträger. |
| [REQ-M05-L472](../requirements/MASTER-PROMPT.md#L472) | Rechnungsfreigaben und OCR-Belegerkennung. |
| [REQ-M05-L473](../requirements/MASTER-PROMPT.md#L473) | Automatische Buchungsvorschläge. |
| [REQ-M05-L474](../requirements/MASTER-PROMPT.md#L474) | Wiederkehrende Buchungen. |
| [REQ-M05-L475](../requirements/MASTER-PROMPT.md#L475) | Periodenabgrenzung und Abschlussbuchungen. |
| [REQ-M05-L476](../requirements/MASTER-PROMPT.md#L476) | Geschäftsjahreswechsel und Eröffnungsbuchungen. |
| [REQ-M05-L477](../requirements/MASTER-PROMPT.md#L477) | Liquiditäts- und Budgetplanung. |
| [REQ-M05-L478](../requirements/MASTER-PROMPT.md#L478) | Kredit- und Darlehensverwaltung. |
| [REQ-M05-L479](../requirements/MASTER-PROMPT.md#L479) | DATEV-Import und -Export. |
| [REQ-M05-L480](../requirements/MASTER-PROMPT.md#L480) | Steuerberaterportal. |
| [REQ-M05-L481](../requirements/MASTER-PROMPT.md#L481) | ELSTER-/ERiC-Integration im vorgesehenen Funktionsumfang. |
| [REQ-M05-L482](../requirements/MASTER-PROMPT.md#L482) | GoBD-gerechte Aufbewahrungsprozesse und Verfahrensdokumentation. |
| [REQ-M05-L483](../requirements/MASTER-PROMPT.md#L483) | Betriebsprüfungs- und Datenexportfunktionen. |
| [REQ-M05-L487](../requirements/MASTER-PROMPT.md#L487) | Jede Buchung muss ausgeglichen sein. |
| [REQ-M05-L488](../requirements/MASTER-PROMPT.md#L488) | Journal und Nebenbücher müssen konsistent bleiben. |
| [REQ-M05-L489](../requirements/MASTER-PROMPT.md#L489) | Buchungen müssen eindeutig auf ihre Belege zurückführbar sein. |
| [REQ-M05-L490](../requirements/MASTER-PROMPT.md#L490) | Abgeschlossene Perioden dürfen nicht unkontrolliert verändert werden. |
| [REQ-M05-L491](../requirements/MASTER-PROMPT.md#L491) | Buchungskorrekturen müssen vollständig nachvollziehbar sein. |
| [REQ-M05-L492](../requirements/MASTER-PROMPT.md#L492) | Automatisierte Buchungen müssen gegen doppelte Verarbeitung abgesichert sein. |
| [REQ-M05-L493](../requirements/MASTER-PROMPT.md#L493) | Steuerregeln und Kontenzuordnungen müssen versioniert werden. |
| [REQ-M05-L495](../requirements/MASTER-PROMPT.md#L495) | Die Software darf erst nach fachlicher Prüfung als für die produktive Finanzbuchhaltung freigegeben gekennzeichnet werden. |

## M06 – Artikel- und Materialstamm

Quelle: [Original, Z. 497](../requirements/MASTER-PROMPT.md#L497). Backlog: [**P02**](BACKLOG.md#p02) ([P02-01](BACKLOG.md#p02-01)–[P02-12](BACKLOG.md#p02-12)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M06.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M06-L501](../requirements/MASTER-PROMPT.md#L501) | Zentralen Artikelstamm. |
| [REQ-M06-L502](../requirements/MASTER-PROMPT.md#L502) | Hersteller-, Lieferanten- und interne Artikelnummern. |
| [REQ-M06-L503](../requirements/MASTER-PROMPT.md#L503) | Einkaufspreise, Verkaufspreise und Preisänderungshistorien. |
| [REQ-M06-L504](../requirements/MASTER-PROMPT.md#L504) | Preiseinheiten, Verpackungseinheiten und Umrechnungsfaktoren. |
| [REQ-M06-L505](../requirements/MASTER-PROMPT.md#L505) | Artikelbilder, technische Datenblätter und Varianten. |
| [REQ-M06-L506](../requirements/MASTER-PROMPT.md#L506) | Artikelgruppen und frei definierbare Merkmale. |
| [REQ-M06-L507](../requirements/MASTER-PROMPT.md#L507) | Stücklisten und Leistungspakete. |
| [REQ-M06-L508](../requirements/MASTER-PROMPT.md#L508) | Barcodes und QR-Codes. |
| [REQ-M06-L509](../requirements/MASTER-PROMPT.md#L509) | Chargen und Seriennummern. |
| [REQ-M06-L510](../requirements/MASTER-PROMPT.md#L510) | Automatische Preisaktualisierung. |
| [REQ-M06-L511](../requirements/MASTER-PROMPT.md#L511) | Alternativ- und Ersatzartikel. |
| [REQ-M06-L512](../requirements/MASTER-PROMPT.md#L512) | Durchschnittliche Montagezeiten. |
| [REQ-M06-L513](../requirements/MASTER-PROMPT.md#L513) | Lieferantenübergreifenden Preisvergleich. |
| [REQ-M06-L514](../requirements/MASTER-PROMPT.md#L514) | Dublettenerkennung. |
| [REQ-M06-L515](../requirements/MASTER-PROMPT.md#L515) | Anlagenbezogene Ersatzteilzuordnungen. |
| [REQ-M06-L517](../requirements/MASTER-PROMPT.md#L517) | Unterstütze umfangreiche Artikelkataloge mit mehreren Millionen Datensätzen. |

## M07 – Einkauf und Lieferanten

Quelle: [Original, Z. 519](../requirements/MASTER-PROMPT.md#L519). Backlog: [**P04**](BACKLOG.md#p04) ([P04-01](BACKLOG.md#p04-01)–[P04-15](BACKLOG.md#p04-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M07.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M07-L523](../requirements/MASTER-PROMPT.md#L523) | Lieferantenstammdaten. |
| [REQ-M07-L524](../requirements/MASTER-PROMPT.md#L524) | Bestellwesen und automatische Bedarfsermittlung. |
| [REQ-M07-L525](../requirements/MASTER-PROMPT.md#L525) | Projekt-, Lager- und Sammelbestellungen. |
| [REQ-M07-L526](../requirements/MASTER-PROMPT.md#L526) | Bestellfreigaben. |
| [REQ-M07-L527](../requirements/MASTER-PROMPT.md#L527) | Lieferterminüberwachung. |
| [REQ-M07-L528](../requirements/MASTER-PROMPT.md#L528) | Wareneingang und Qualitätskontrolle. |
| [REQ-M07-L529](../requirements/MASTER-PROMPT.md#L529) | Teillieferungen und Lieferrückstände. |
| [REQ-M07-L530](../requirements/MASTER-PROMPT.md#L530) | Retouren und Lieferantenreklamationen. |
| [REQ-M07-L531](../requirements/MASTER-PROMPT.md#L531) | Abgleich zwischen Bestellung, Wareneingang und Rechnung. |
| [REQ-M07-L532](../requirements/MASTER-PROMPT.md#L532) | Lieferantenbewertungen. |
| [REQ-M07-L533](../requirements/MASTER-PROMPT.md#L533) | Rahmenverträge, Sonderkonditionen und Rabatte. |
| [REQ-M07-L534](../requirements/MASTER-PROMPT.md#L534) | Preisanfragen bei mehreren Lieferanten. |
| [REQ-M07-L535](../requirements/MASTER-PROMPT.md#L535) | Direktlieferungen an Baustellen. |
| [REQ-M07-L536](../requirements/MASTER-PROMPT.md#L536) | Automatische Übernahme bestellbezogener Kosten in Projekte. |

## M08 – Großhandels- und Branchenschnittstellen

Quelle: [Original, Z. 538](../requirements/MASTER-PROMPT.md#L538). Backlog: [**P04**](BACKLOG.md#p04) ([P04-01](BACKLOG.md#p04-01)–[P04-15](BACKLOG.md#p04-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M08.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M08-L540](../requirements/MASTER-PROMPT.md#L540) | Implementiere eine erweiterbare Integrationsplattform für: |
| [REQ-M08-L542](../requirements/MASTER-PROMPT.md#L542) | DATANORM 4 und 5. |
| [REQ-M08-L543](../requirements/MASTER-PROMPT.md#L543) | IDS Connect. |
| [REQ-M08-L544](../requirements/MASTER-PROMPT.md#L544) | Open Masterdata. |
| [REQ-M08-L545](../requirements/MASTER-PROMPT.md#L545) | SHK-Connect. |
| [REQ-M08-L546](../requirements/MASTER-PROMPT.md#L546) | UGL. |
| [REQ-M08-L547](../requirements/MASTER-PROMPT.md#L547) | OCI. |
| [REQ-M08-L548](../requirements/MASTER-PROMPT.md#L548) | Open Connect. |
| [REQ-M08-L549](../requirements/MASTER-PROMPT.md#L549) | ELDANORM. |
| [REQ-M08-L550](../requirements/MASTER-PROMPT.md#L550) | EDIFACT/EDI. |
| [REQ-M08-L551](../requirements/MASTER-PROMPT.md#L551) | BMEcat. |
| [REQ-M08-L552](../requirements/MASTER-PROMPT.md#L552) | Herstellerkonfigurationen, einschließlich xi:opd, sofern verfügbar. |
| [REQ-M08-L553](../requirements/MASTER-PROMPT.md#L553) | Echtzeitpreise und Verfügbarkeiten. |
| [REQ-M08-L554](../requirements/MASTER-PROMPT.md#L554) | Warenkorbübernahme. |
| [REQ-M08-L555](../requirements/MASTER-PROMPT.md#L555) | Elektronische Bestellungen. |
| [REQ-M08-L556](../requirements/MASTER-PROMPT.md#L556) | Produktdatenblätter. |
| [REQ-M08-L557](../requirements/MASTER-PROMPT.md#L557) | Explosionszeichnungen und Ersatzteillisten. |
| [REQ-M08-L559](../requirements/MASTER-PROMPT.md#L559) | Externe Schnittstellen müssen unabhängig vom Anwendungskern aktualisiert werden können. |
| [REQ-M08-L561](../requirements/MASTER-PROMPT.md#L561) | Fehlende Spezifikationen, Herstellerfreigaben oder Zugangsdaten sind als externe Abhängigkeit zu dokumentieren. |
| [REQ-M08-L563](../requirements/MASTER-PROMPT.md#L563) | Verwende Testadapter für isolierte Tests. Bezeichne simulierte Integrationen niemals als produktiv funktionsfähig. |

## M09 – Lagerverwaltung

Quelle: [Original, Z. 565](../requirements/MASTER-PROMPT.md#L565). Backlog: [**P04**](BACKLOG.md#p04) ([P04-01](BACKLOG.md#p04-01)–[P04-15](BACKLOG.md#p04-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M09.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M09-L569](../requirements/MASTER-PROMPT.md#L569) | Hauptlager, Außenlager, Fahrzeuglager und Baustellenlager. |
| [REQ-M09-L570](../requirements/MASTER-PROMPT.md#L570) | Lagerorte und Lagerplätze. |
| [REQ-M09-L571](../requirements/MASTER-PROMPT.md#L571) | Wareneingänge, Ausgänge und Umlagerungen. |
| [REQ-M09-L572](../requirements/MASTER-PROMPT.md#L572) | Mindest- und Meldebestände. |
| [REQ-M09-L573](../requirements/MASTER-PROMPT.md#L573) | Automatische Bestellvorschläge. |
| [REQ-M09-L574](../requirements/MASTER-PROMPT.md#L574) | Inventuren mit Barcode- und Smartphone-Unterstützung. |
| [REQ-M09-L575](../requirements/MASTER-PROMPT.md#L575) | Materialreservierungen. |
| [REQ-M09-L576](../requirements/MASTER-PROMPT.md#L576) | Kommissionierung. |
| [REQ-M09-L577](../requirements/MASTER-PROMPT.md#L577) | Bestands- und Bewegungsverläufe. |
| [REQ-M09-L578](../requirements/MASTER-PROMPT.md#L578) | Lagerbewertung. |
| [REQ-M09-L579](../requirements/MASTER-PROMPT.md#L579) | Seriennummern- und Chargenverfolgung. |
| [REQ-M09-L580](../requirements/MASTER-PROMPT.md#L580) | Restmaterial. |
| [REQ-M09-L581](../requirements/MASTER-PROMPT.md#L581) | Gefahrstoffe. |
| [REQ-M09-L582](../requirements/MASTER-PROMPT.md#L582) | Konsignationslager. |
| [REQ-M09-L583](../requirements/MASTER-PROMPT.md#L583) | Automatische Nachfüllvorschläge für Fahrzeuge. |
| [REQ-M09-L585](../requirements/MASTER-PROMPT.md#L585) | Lagerbestände müssen aus nachvollziehbaren Lagerbewegungen entstehen. Verhindere doppelte Abbuchungen und konkurrierende Überreservierungen. |

## M10 – Disposition und Terminplanung

Quelle: [Original, Z. 587](../requirements/MASTER-PROMPT.md#L587). Backlog: [**P05**](BACKLOG.md#p05) ([P05-01](BACKLOG.md#p05-01)–[P05-12](BACKLOG.md#p05-12)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M10.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M10-L591](../requirements/MASTER-PROMPT.md#L591) | Betriebskalender und Mitarbeiterkalender. |
| [REQ-M10-L592](../requirements/MASTER-PROMPT.md#L592) | Grafische Drag-and-drop-Plantafel. |
| [REQ-M10-L593](../requirements/MASTER-PROMPT.md#L593) | Tages-, Wochen- und Monatsansichten. |
| [REQ-M10-L594](../requirements/MASTER-PROMPT.md#L594) | Team-, Fahrzeug-, Werkzeug- und Ressourcenplanung. |
| [REQ-M10-L595](../requirements/MASTER-PROMPT.md#L595) | Kapazitätsplanung. |
| [REQ-M10-L596](../requirements/MASTER-PROMPT.md#L596) | Berücksichtigung von Urlaub, Krankheit und Berufsschule. |
| [REQ-M10-L597](../requirements/MASTER-PROMPT.md#L597) | Wiederkehrende Termine. |
| [REQ-M10-L598](../requirements/MASTER-PROMPT.md#L598) | Qualifikationsabhängige Einsatzplanung. |
| [REQ-M10-L599](../requirements/MASTER-PROMPT.md#L599) | Routenoptimierung und Fahrzeitberechnung. |
| [REQ-M10-L600](../requirements/MASTER-PROMPT.md#L600) | Terminkonflikterkennung. |
| [REQ-M10-L601](../requirements/MASTER-PROMPT.md#L601) | Notdienst- und Bereitschaftsplanung. |
| [REQ-M10-L602](../requirements/MASTER-PROMPT.md#L602) | Automatische Kundenbenachrichtigungen. |
| [REQ-M10-L603](../requirements/MASTER-PROMPT.md#L603) | Outlook- und Google-Kalenderintegration. |
| [REQ-M10-L604](../requirements/MASTER-PROMPT.md#L604) | Automatische Terminvorschläge. |
| [REQ-M10-L605](../requirements/MASTER-PROMPT.md#L605) | Wetterabhängige Planung. |
| [REQ-M10-L607](../requirements/MASTER-PROMPT.md#L607) | Ermögliche eine zentrale Disposition mehrerer Niederlassungen. |

## M11 – Personalverwaltung und Lohnbuchhaltung

Quelle: [Original, Z. 609](../requirements/MASTER-PROMPT.md#L609). Backlog: [**P05**](BACKLOG.md#p05) ([P05-01](BACKLOG.md#p05-01)–[P05-12](BACKLOG.md#p05-12)), [**P12**](BACKLOG.md#p12) ([P12-01](BACKLOG.md#p12-01)–[P12-22](BACKLOG.md#p12-22)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M11.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M11-L615](../requirements/MASTER-PROMPT.md#L615) | Digitale Personalakten und Arbeitsverträge. |
| [REQ-M11-L616](../requirements/MASTER-PROMPT.md#L616) | Qualifikationen, Führerscheine und Zertifikate. |
| [REQ-M11-L617](../requirements/MASTER-PROMPT.md#L617) | Fristen für Qualifikationen und Unterweisungen. |
| [REQ-M11-L618](../requirements/MASTER-PROMPT.md#L618) | Urlaub, Krankheit und weitere Abwesenheiten. |
| [REQ-M11-L619](../requirements/MASTER-PROMPT.md#L619) | Arbeitszeitmodelle und Überstundenkonten. |
| [REQ-M11-L620](../requirements/MASTER-PROMPT.md#L620) | Mitarbeitergespräche. |
| [REQ-M11-L621](../requirements/MASTER-PROMPT.md#L621) | Schulungen und Ausbildungsverwaltung. |
| [REQ-M11-L622](../requirements/MASTER-PROMPT.md#L622) | Digitales Berichtsheft. |
| [REQ-M11-L623](../requirements/MASTER-PROMPT.md#L623) | Bewerbermanagement. |
| [REQ-M11-L624](../requirements/MASTER-PROMPT.md#L624) | Reisekosten, Spesen und Zuschläge. |
| [REQ-M11-L625](../requirements/MASTER-PROMPT.md#L625) | Mitarbeiter-Self-Service. |
| [REQ-M11-L626](../requirements/MASTER-PROMPT.md#L626) | Onboarding und Offboarding. |
| [REQ-M11-L630](../requirements/MASTER-PROMPT.md#L630) | Implementiere ein eigenständiges, versioniertes Lohnabrechnungssystem mit: |
| [REQ-M11-L632](../requirements/MASTER-PROMPT.md#L632) | Stundenlohn und Festgehalt. |
| [REQ-M11-L633](../requirements/MASTER-PROMPT.md#L633) | Brutto-Netto-Berechnungen. |
| [REQ-M11-L634](../requirements/MASTER-PROMPT.md#L634) | Lohnartenverwaltung. |
| [REQ-M11-L635](../requirements/MASTER-PROMPT.md#L635) | Steuerklassen und steuerlichen Merkmalen. |
| [REQ-M11-L636](../requirements/MASTER-PROMPT.md#L636) | Sozialversicherungsbeiträgen. |
| [REQ-M11-L637](../requirements/MASTER-PROMPT.md#L637) | Minijobs und Midijobs. |
| [REQ-M11-L638](../requirements/MASTER-PROMPT.md#L638) | Auszubildenden. |
| [REQ-M11-L639](../requirements/MASTER-PROMPT.md#L639) | Teilzeit- und Vollzeitbeschäftigung. |
| [REQ-M11-L640](../requirements/MASTER-PROMPT.md#L640) | Überstunden, Zuschlägen und Sonderzahlungen. |
| [REQ-M11-L641](../requirements/MASTER-PROMPT.md#L641) | Sachbezügen, Firmenwagen und geldwerten Vorteilen. |
| [REQ-M11-L642](../requirements/MASTER-PROMPT.md#L642) | Betrieblicher Altersvorsorge. |
| [REQ-M11-L643](../requirements/MASTER-PROMPT.md#L643) | Entgeltfortzahlung. |
| [REQ-M11-L644](../requirements/MASTER-PROMPT.md#L644) | Einmalzahlungen. |
| [REQ-M11-L645](../requirements/MASTER-PROMPT.md#L645) | Arbeitgeberkosten. |
| [REQ-M11-L646](../requirements/MASTER-PROMPT.md#L646) | Pfändungen und Vorschüssen. |
| [REQ-M11-L647](../requirements/MASTER-PROMPT.md#L647) | Branchenspezifischen Tarif- und Abrechnungsregeln. |
| [REQ-M11-L648](../requirements/MASTER-PROMPT.md#L648) | Digitalen Lohnabrechnungen. |
| [REQ-M11-L649](../requirements/MASTER-PROMPT.md#L649) | Lohnjournal. |
| [REQ-M11-L650](../requirements/MASTER-PROMPT.md#L650) | Zahlungsdateien. |
| [REQ-M11-L651](../requirements/MASTER-PROMPT.md#L651) | Automatischer Übergabe in die Finanzbuchhaltung. |
| [REQ-M11-L652](../requirements/MASTER-PROMPT.md#L652) | Korrektur- und Rückrechnungsprozessen. |
| [REQ-M11-L653](../requirements/MASTER-PROMPT.md#L653) | ELStAM und relevanten ELSTER-Verfahren. |
| [REQ-M11-L654](../requirements/MASTER-PROMPT.md#L654) | Relevanten Sozialversicherungsmeldungen. |
| [REQ-M11-L655](../requirements/MASTER-PROMPT.md#L655) | DEÜV, Beitragsnachweisen, AAG und eAU, soweit jeweils anwendbar. |
| [REQ-M11-L656](../requirements/MASTER-PROMPT.md#L656) | Schnittstellen zu externen Lohnabrechnungssystemen. |
| [REQ-M11-L658](../requirements/MASTER-PROMPT.md#L658) | Steuerwerte, Beitragsgrenzen, Beitragssätze und Meldeverfahren müssen mit ihrem jeweiligen Gültigkeitszeitraum verwaltet werden. |
| [REQ-M11-L660](../requirements/MASTER-PROMPT.md#L660) | Berücksichtige die für den elektronischen Datenaustausch vorgeschriebenen Systemuntersuchungen und gegebenenfalls weitere Zulassungs- und Freigabeverfahren. |
| [REQ-M11-L662](../requirements/MASTER-PROMPT.md#L662) | Eine nicht ausreichend geprüfte Lohnabrechnungsengine darf ausschließlich als Test- beziehungsweise Berechnungsumgebung eingesetzt werden. |

## M12 – Zeiterfassung

Quelle: [Original, Z. 664](../requirements/MASTER-PROMPT.md#L664). Backlog: [**P05**](BACKLOG.md#p05) ([P05-01](BACKLOG.md#p05-01)–[P05-12](BACKLOG.md#p05-12)), [**P12**](BACKLOG.md#p12) ([P12-01](BACKLOG.md#p12-01)–[P12-22](BACKLOG.md#p12-22)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M12.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M12-L668](../requirements/MASTER-PROMPT.md#L668) | Arbeitszeit- und Auftragszeiterfassung. |
| [REQ-M12-L669](../requirements/MASTER-PROMPT.md#L669) | Projekt- und Tätigkeitszeiten. |
| [REQ-M12-L670](../requirements/MASTER-PROMPT.md#L670) | Fahrzeiten und Pausen. |
| [REQ-M12-L671](../requirements/MASTER-PROMPT.md#L671) | Überstundenberechnung. |
| [REQ-M12-L672](../requirements/MASTER-PROMPT.md#L672) | Abrechenbare und nicht abrechenbare Zeiten. |
| [REQ-M12-L673](../requirements/MASTER-PROMPT.md#L673) | Mobile und stationäre Zeiterfassung. |
| [REQ-M12-L674](../requirements/MASTER-PROMPT.md#L674) | NFC-Stempelkarten. |
| [REQ-M12-L675](../requirements/MASTER-PROMPT.md#L675) | Optional aktivierbare Standortnachweise. |
| [REQ-M12-L676](../requirements/MASTER-PROMPT.md#L676) | Zeitkorrekturen mit Freigabehistorie. |
| [REQ-M12-L677](../requirements/MASTER-PROMPT.md#L677) | Plausibilitätskontrollen. |
| [REQ-M12-L678](../requirements/MASTER-PROMPT.md#L678) | Warnungen zu Arbeitszeit- und Ruhezeitvorgaben. |
| [REQ-M12-L679](../requirements/MASTER-PROMPT.md#L679) | Übergabe an Lohnbuchhaltung und Projektkalkulation. |
| [REQ-M12-L681](../requirements/MASTER-PROMPT.md#L681) | Vermeide standardmäßig eine permanente Standortüberwachung von Mitarbeitern. |

## M13 – Mobile Monteur-App

Quelle: [Original, Z. 683](../requirements/MASTER-PROMPT.md#L683). Backlog: [**P06**](BACKLOG.md#p06) ([P06-01](BACKLOG.md#p06-01)–[P06-17](BACKLOG.md#p06-17)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M13.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M13-L685](../requirements/MASTER-PROMPT.md#L685) | Entwickle eigenständige Android- und iOS-Apps mit Flutter. |
| [REQ-M13-L689](../requirements/MASTER-PROMPT.md#L689) | Anzeige zugewiesener Aufträge. |
| [REQ-M13-L690](../requirements/MASTER-PROMPT.md#L690) | Kunden- und Objektinformationen. |
| [REQ-M13-L691](../requirements/MASTER-PROMPT.md#L691) | Navigation. |
| [REQ-M13-L692](../requirements/MASTER-PROMPT.md#L692) | Starten, Pausieren und Abschließen von Tätigkeiten. |
| [REQ-M13-L693](../requirements/MASTER-PROMPT.md#L693) | Zeiterfassung. |
| [REQ-M13-L694](../requirements/MASTER-PROMPT.md#L694) | Digitale Arbeitsberichte. |
| [REQ-M13-L695](../requirements/MASTER-PROMPT.md#L695) | Foto- und Videodokumentation. |
| [REQ-M13-L696](../requirements/MASTER-PROMPT.md#L696) | Materialverbrauchserfassung. |
| [REQ-M13-L697](../requirements/MASTER-PROMPT.md#L697) | Barcode- und QR-Code-Scanner. |
| [REQ-M13-L698](../requirements/MASTER-PROMPT.md#L698) | Montage-, Prüf- und Wartungschecklisten. |
| [REQ-M13-L699](../requirements/MASTER-PROMPT.md#L699) | Zugriff auf technische Dokumente. |
| [REQ-M13-L700](../requirements/MASTER-PROMPT.md#L700) | Kundenunterschriften. |
| [REQ-M13-L701](../requirements/MASTER-PROMPT.md#L701) | Digitale Abnahmen. |
| [REQ-M13-L702](../requirements/MASTER-PROMPT.md#L702) | Zusatzarbeiten und Nachträge. |
| [REQ-M13-L703](../requirements/MASTER-PROMPT.md#L703) | Mängelerfassung. |
| [REQ-M13-L704](../requirements/MASTER-PROMPT.md#L704) | Sprachnotizen und Transkription. |
| [REQ-M13-L705](../requirements/MASTER-PROMPT.md#L705) | Kommunikation mit Büro und Projektleitung. |
| [REQ-M13-L706](../requirements/MASTER-PROMPT.md#L706) | Bestellung fehlender Materialien. |
| [REQ-M13-L707](../requirements/MASTER-PROMPT.md#L707) | Rechnungsstellung und Zahlungsannahme vor Ort. |
| [REQ-M13-L708](../requirements/MASTER-PROMPT.md#L708) | Zugriff auf freigegebene Anlagen- und Auftragshistorien. |
| [REQ-M13-L712](../requirements/MASTER-PROMPT.md#L712) | Wesentliche Außendienstfunktionen müssen ohne Internetverbindung verwendbar sein. |
| [REQ-M13-L716](../requirements/MASTER-PROMPT.md#L716) | Verschlüsselte lokale Datenbank. |
| [REQ-M13-L717](../requirements/MASTER-PROMPT.md#L717) | Selektiven Download benötigter Aufträge. |
| [REQ-M13-L718](../requirements/MASTER-PROMPT.md#L718) | Lokale Datenerfassung und Warteschlangen. |
| [REQ-M13-L719](../requirements/MASTER-PROMPT.md#L719) | Automatische Synchronisation. |
| [REQ-M13-L720](../requirements/MASTER-PROMPT.md#L720) | Wiederaufnahme unterbrochener Dateiübertragungen. |
| [REQ-M13-L721](../requirements/MASTER-PROMPT.md#L721) | Konflikterkennung. |
| [REQ-M13-L722](../requirements/MASTER-PROMPT.md#L722) | Idempotente Änderungsoperationen. |
| [REQ-M13-L723](../requirements/MASTER-PROMPT.md#L723) | Eindeutige lokale und serverseitige Statusanzeigen. |
| [REQ-M13-L724](../requirements/MASTER-PROMPT.md#L724) | Manuelle Konfliktauflösung bei fachlich kritischen Änderungen. |
| [REQ-M13-L725](../requirements/MASTER-PROMPT.md#L725) | Zugriffsschutz und konfigurierbare Offline-Gültigkeit. |
| [REQ-M13-L727](../requirements/MASTER-PROMPT.md#L727) | Die App muss bei einem mehrtägigen Baustelleneinsatz ohne Mobilfunkverbindung zuverlässig funktionieren. |
| [REQ-M13-L729](../requirements/MASTER-PROMPT.md#L729) | Finanzielle oder lagerrelevante Konflikte dürfen nicht durch unkontrolliertes Überschreiben gelöst werden. |

## M14 – Baustellendokumentation und Aufmaß

Quelle: [Original, Z. 731](../requirements/MASTER-PROMPT.md#L731). Backlog: [**P06**](BACKLOG.md#p06) ([P06-01](BACKLOG.md#p06-01)–[P06-17](BACKLOG.md#p06-17)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M14.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M14-L735](../requirements/MASTER-PROMPT.md#L735) | Digitales Bautagebuch. |
| [REQ-M14-L736](../requirements/MASTER-PROMPT.md#L736) | Vorher-Nachher-Fotos. |
| [REQ-M14-L737](../requirements/MASTER-PROMPT.md#L737) | Raum- und bauteilbezogene Dokumentation. |
| [REQ-M14-L738](../requirements/MASTER-PROMPT.md#L738) | Markierungen und Zeichnungen auf Fotos. |
| [REQ-M14-L739](../requirements/MASTER-PROMPT.md#L739) | Digitale Mängellisten. |
| [REQ-M14-L740](../requirements/MASTER-PROMPT.md#L740) | Dokumentation verdeckter Leitungen. |
| [REQ-M14-L741](../requirements/MASTER-PROMPT.md#L741) | Aufmaß mit Längen, Flächen und Volumen. |
| [REQ-M14-L742](../requirements/MASTER-PROMPT.md#L742) | Bluetooth-Lasermessgeräte. |
| [REQ-M14-L743](../requirements/MASTER-PROMPT.md#L743) | Grundrissimport und einfache Skizzen. |
| [REQ-M14-L744](../requirements/MASTER-PROMPT.md#L744) | LiDAR- und AR-Integration auf unterstützten Geräten. |
| [REQ-M14-L745](../requirements/MASTER-PROMPT.md#L745) | Automatische Übernahme in Angebote und Rechnungen. |
| [REQ-M14-L746](../requirements/MASTER-PROMPT.md#L746) | Behinderungs- und Verzögerungsdokumentation. |
| [REQ-M14-L747](../requirements/MASTER-PROMPT.md#L747) | Wetterdaten. |
| [REQ-M14-L748](../requirements/MASTER-PROMPT.md#L748) | Baupläne und Planrevisionen. |
| [REQ-M14-L749](../requirements/MASTER-PROMPT.md#L749) | IFC-/BIM-Schnittstellen. |
| [REQ-M14-L750](../requirements/MASTER-PROMPT.md#L750) | Automatische Abschlussdokumentationen. |
| [REQ-M14-L752](../requirements/MASTER-PROMPT.md#L752) | Bewahre originale Dokumentationsdateien und nachträgliche Bearbeitungen nachvollziehbar auf. |

## M15 – Heizungsplanung

Quelle: [Original, Z. 754](../requirements/MASTER-PROMPT.md#L754). Backlog: [**P08**](BACKLOG.md#p08) ([P08-01](BACKLOG.md#p08-01)–[P08-15](BACKLOG.md#p08-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M15.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M15-L756](../requirements/MASTER-PROMPT.md#L756) | Entwickle eigenständige, testbare technische Berechnungsbibliotheken. |
| [REQ-M15-L760](../requirements/MASTER-PROMPT.md#L760) | Digitale Bestandsaufnahme vorhandener Heizungsanlagen. |
| [REQ-M15-L761](../requirements/MASTER-PROMPT.md#L761) | Gebäude-, Geschoss-, Raum- und Bauteildaten. |
| [REQ-M15-L762](../requirements/MASTER-PROMPT.md#L762) | Verbrauchsbasierte Heizlastabschätzung. |
| [REQ-M15-L763](../requirements/MASTER-PROMPT.md#L763) | Normgerechte Heizlastberechnung nach den anwendbaren Fassungen der DIN EN 12831 und nationalen Ergänzungen. |
| [REQ-M15-L764](../requirements/MASTER-PROMPT.md#L764) | Heizkörperdimensionierung. |
| [REQ-M15-L765](../requirements/MASTER-PROMPT.md#L765) | Fußbodenheizungsauslegung. |
| [REQ-M15-L766](../requirements/MASTER-PROMPT.md#L766) | Rohrnetzberechnung. |
| [REQ-M15-L767](../requirements/MASTER-PROMPT.md#L767) | Druckverlustberechnung. |
| [REQ-M15-L768](../requirements/MASTER-PROMPT.md#L768) | Hydraulischen Abgleich. |
| [REQ-M15-L769](../requirements/MASTER-PROMPT.md#L769) | Umwälzpumpenauslegung. |
| [REQ-M15-L770](../requirements/MASTER-PROMPT.md#L770) | Ausdehnungsgefäßberechnung. |
| [REQ-M15-L771](../requirements/MASTER-PROMPT.md#L771) | Puffer- und Warmwasserspeicherauslegung. |
| [REQ-M15-L772](../requirements/MASTER-PROMPT.md#L772) | Heizkurven. |
| [REQ-M15-L773](../requirements/MASTER-PROMPT.md#L773) | Hydraulische Schaltbilder. |
| [REQ-M15-L774](../requirements/MASTER-PROMPT.md#L774) | Trinkwarmwasserbedarf. |
| [REQ-M15-L775](../requirements/MASTER-PROMPT.md#L775) | Wirtschaftlichkeitsvergleich verschiedener Heizsysteme. |
| [REQ-M15-L776](../requirements/MASTER-PROMPT.md#L776) | Heizungswasserqualität. |
| [REQ-M15-L777](../requirements/MASTER-PROMPT.md#L777) | Inbetriebnahmeprotokolle. |
| [REQ-M15-L778](../requirements/MASTER-PROMPT.md#L778) | Gas-, Öl-, Pellet- und Hybridheizungsspezifische Funktionen. |
| [REQ-M15-L782](../requirements/MASTER-PROMPT.md#L782) | Jede technische Berechnung muss speichern: |
| [REQ-M15-L784](../requirements/MASTER-PROMPT.md#L784) | Eingabedaten. |
| [REQ-M15-L785](../requirements/MASTER-PROMPT.md#L785) | Maßeinheiten. |
| [REQ-M15-L786](../requirements/MASTER-PROMPT.md#L786) | Berechnungsverfahren. |
| [REQ-M15-L787](../requirements/MASTER-PROMPT.md#L787) | Versionsstand der Berechnungsengine. |
| [REQ-M15-L788](../requirements/MASTER-PROMPT.md#L788) | Verwendete Norm beziehungsweise Referenz. |
| [REQ-M15-L789](../requirements/MASTER-PROMPT.md#L789) | Annahmen. |
| [REQ-M15-L790](../requirements/MASTER-PROMPT.md#L790) | Zwischenergebnisse. |
| [REQ-M15-L791](../requirements/MASTER-PROMPT.md#L791) | Endergebnisse. |
| [REQ-M15-L792](../requirements/MASTER-PROMPT.md#L792) | Warnungen und Gültigkeitsgrenzen. |
| [REQ-M15-L793](../requirements/MASTER-PROMPT.md#L793) | Verantwortlichen Bearbeiter. |
| [REQ-M15-L794](../requirements/MASTER-PROMPT.md#L794) | Fachlichen Freigabestatus. |
| [REQ-M15-L796](../requirements/MASTER-PROMPT.md#L796) | Normtexte und geschützte Berechnungsunterlagen dürfen nur im zulässigen Lizenzumfang verarbeitet werden. |

## M16 – Wärmepumpenplanung

Quelle: [Original, Z. 798](../requirements/MASTER-PROMPT.md#L798). Backlog: [**P09**](BACKLOG.md#p09) ([P09-01](BACKLOG.md#p09-01)–[P09-19](BACKLOG.md#p09-19)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M16.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M16-L800](../requirements/MASTER-PROMPT.md#L800) | Entwickle einen vollständigen herstellerübergreifenden Wärmepumpen-Planungsassistenten. |
| [REQ-M16-L804](../requirements/MASTER-PROMPT.md#L804) | Luft-Wasser-, Sole-Wasser- und Wasser-Wasser-Wärmepumpen. |
| [REQ-M16-L805](../requirements/MASTER-PROMPT.md#L805) | Monoblock- und Split-Systeme. |
| [REQ-M16-L806](../requirements/MASTER-PROMPT.md#L806) | Herstellerübergreifende Produktdatenbank. |
| [REQ-M16-L807](../requirements/MASTER-PROMPT.md#L807) | Heizlast- und Leistungsauswahl. |
| [REQ-M16-L808](../requirements/MASTER-PROMPT.md#L808) | Modulationsbereiche und Teillastverhalten. |
| [REQ-M16-L809](../requirements/MASTER-PROMPT.md#L809) | COP, SCOP und JAZ-Berechnungen beziehungsweise Abschätzungen. |
| [REQ-M16-L810](../requirements/MASTER-PROMPT.md#L810) | Bivalenzpunkt. |
| [REQ-M16-L811](../requirements/MASTER-PROMPT.md#L811) | Heizstabauslegung. |
| [REQ-M16-L812](../requirements/MASTER-PROMPT.md#L812) | Schallimmissionsabschätzung. |
| [REQ-M16-L813](../requirements/MASTER-PROMPT.md#L813) | Aufstellortplanung. |
| [REQ-M16-L814](../requirements/MASTER-PROMPT.md#L814) | Sicherheitsbereiche und Mindestabstände. |
| [REQ-M16-L815](../requirements/MASTER-PROMPT.md#L815) | Prüfung vorhandener Heizflächen. |
| [REQ-M16-L816](../requirements/MASTER-PROMPT.md#L816) | Vorlauftemperaturoptimierung. |
| [REQ-M16-L817](../requirements/MASTER-PROMPT.md#L817) | Jahresstromverbrauchssimulation. |
| [REQ-M16-L818](../requirements/MASTER-PROMPT.md#L818) | Betriebskosten- und Amortisationsberechnung. |
| [REQ-M16-L819](../requirements/MASTER-PROMPT.md#L819) | Berücksichtigung von Photovoltaik und Batteriespeichern. |
| [REQ-M16-L820](../requirements/MASTER-PROMPT.md#L820) | Dynamische Stromtarife. |
| [REQ-M16-L821](../requirements/MASTER-PROMPT.md#L821) | Netzbetreiberanmeldungen und Anforderungen gemäß § 14a EnWG. |
| [REQ-M16-L822](../requirements/MASTER-PROMPT.md#L822) | Automatische Materialstücklisten. |
| [REQ-M16-L823](../requirements/MASTER-PROMPT.md#L823) | Montagechecklisten. |
| [REQ-M16-L824](../requirements/MASTER-PROMPT.md#L824) | Inbetriebnahmeprotokolle. |
| [REQ-M16-L825](../requirements/MASTER-PROMPT.md#L825) | Kältemittel und Füllmengen. |
| [REQ-M16-L826](../requirements/MASTER-PROMPT.md#L826) | Überwachung erforderlicher Kältemittelprüfungen. |
| [REQ-M16-L827](../requirements/MASTER-PROMPT.md#L827) | Herstellerabhängige Fernüberwachung. |
| [REQ-M16-L828](../requirements/MASTER-PROMPT.md#L828) | Auswertung tatsächlicher Betriebsdaten. |
| [REQ-M16-L829](../requirements/MASTER-PROMPT.md#L829) | Erkennung ineffizienter Betriebszustände. |
| [REQ-M16-L830](../requirements/MASTER-PROMPT.md#L830) | Vergleich von Prognose und tatsächlichem Verbrauch. |
| [REQ-M16-L831](../requirements/MASTER-PROMPT.md#L831) | Wärmepumpenkaskaden. |
| [REQ-M16-L835](../requirements/MASTER-PROMPT.md#L835) | Der Planungsassistent muss vom ersten Beratungstermin bis zum fertigen Angebot führen: |
| [REQ-M16-L837](../requirements/MASTER-PROMPT.md#L837) | Gebäude erfassen. |
| [REQ-M16-L838](../requirements/MASTER-PROMPT.md#L838) | Bestehende Heizung dokumentieren. |
| [REQ-M16-L839](../requirements/MASTER-PROMPT.md#L839) | Heizlast bestimmen. |
| [REQ-M16-L840](../requirements/MASTER-PROMPT.md#L840) | Vorhandene Heizflächen bewerten. |
| [REQ-M16-L841](../requirements/MASTER-PROMPT.md#L841) | Wärmepumpen auswählen und vergleichen. |
| [REQ-M16-L842](../requirements/MASTER-PROMPT.md#L842) | Technische Voraussetzungen prüfen. |
| [REQ-M16-L843](../requirements/MASTER-PROMPT.md#L843) | Aufstellort und Sicherheitsanforderungen bewerten. |
| [REQ-M16-L844](../requirements/MASTER-PROMPT.md#L844) | Verbrauch und Wirtschaftlichkeit berechnen. |
| [REQ-M16-L845](../requirements/MASTER-PROMPT.md#L845) | Förderung berücksichtigen. |
| [REQ-M16-L846](../requirements/MASTER-PROMPT.md#L846) | Materialstückliste erzeugen. |
| [REQ-M16-L847](../requirements/MASTER-PROMPT.md#L847) | Angebot generieren. |
| [REQ-M16-L848](../requirements/MASTER-PROMPT.md#L848) | Auftrag, Montage und Inbetriebnahme vorbereiten. |
| [REQ-M16-L850](../requirements/MASTER-PROMPT.md#L850) | Die KI darf keine fehlenden technischen Herstellerwerte erfinden. |
| [REQ-M16-L852](../requirements/MASTER-PROMPT.md#L852) | Sicherheitsrelevante Auslegungen benötigen nachvollziehbare Referenzen und fachliche Freigaben. |

## M17 – Fördermittel und gesetzliche Nachweise

Quelle: [Original, Z. 854](../requirements/MASTER-PROMPT.md#L854). Backlog: [**P09**](BACKLOG.md#p09) ([P09-01](BACKLOG.md#p09-01)–[P09-19](BACKLOG.md#p09-19)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M17.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M17-L858](../requirements/MASTER-PROMPT.md#L858) | Versionierte Förderprogrammdatenbank. |
| [REQ-M17-L859](../requirements/MASTER-PROMPT.md#L859) | Fördervoraussetzungen und Förderbetragsabschätzungen. |
| [REQ-M17-L860](../requirements/MASTER-PROMPT.md#L860) | Kundennachweise. |
| [REQ-M17-L861](../requirements/MASTER-PROMPT.md#L861) | Fachunternehmerdokumente. |
| [REQ-M17-L862](../requirements/MASTER-PROMPT.md#L862) | Förderanträge und Bearbeitungsstände. |
| [REQ-M17-L863](../requirements/MASTER-PROMPT.md#L863) | Fristen und Vertragsvoraussetzungen. |
| [REQ-M17-L864](../requirements/MASTER-PROMPT.md#L864) | Fördermittelchecklisten. |
| [REQ-M17-L865](../requirements/MASTER-PROMPT.md#L865) | GEG-relevante Nachweise. |
| [REQ-M17-L866](../requirements/MASTER-PROMPT.md#L866) | Energieberaterzugänge. |
| [REQ-M17-L867](../requirements/MASTER-PROMPT.md#L867) | Hinweise auf geänderte Förderbedingungen. |
| [REQ-M17-L868](../requirements/MASTER-PROMPT.md#L868) | Regionale und kommunale Förderprogramme. |
| [REQ-M17-L869](../requirements/MASTER-PROMPT.md#L869) | Externe Förderportalschnittstellen, soweit verfügbar. |
| [REQ-M17-L871](../requirements/MASTER-PROMPT.md#L871) | Förderregeln müssen Quelle, Gültigkeitszeitraum, letzte Überprüfung und Freigabestatus enthalten. |
| [REQ-M17-L873](../requirements/MASTER-PROMPT.md#L873) | Änderungen an Förderprogrammen dürfen bereits abgeschlossene Förderfälle nicht unbemerkt verändern. |
| [REQ-M17-L875](../requirements/MASTER-PROMPT.md#L875) | Förderfähigkeitsabschätzungen dürfen nicht als verbindliche Förderzusage dargestellt werden. |

## M18 – 2D- und 3D-Badplaner

Quelle: [Original, Z. 877](../requirements/MASTER-PROMPT.md#L877). Backlog: [**P10**](BACKLOG.md#p10) ([P10-01](BACKLOG.md#p10-01)–[P10-21](BACKLOG.md#p10-21)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M18.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M18-L879](../requirements/MASTER-PROMPT.md#L879) | Entwickle einen eigenen vollständigen Badplaner. |
| [REQ-M18-L885](../requirements/MASTER-PROMPT.md#L885) | Räume mit frei definierbaren Wandverläufen. |
| [REQ-M18-L886](../requirements/MASTER-PROMPT.md#L886) | Türen, Fenster, Nischen und Dachschrägen. |
| [REQ-M18-L887](../requirements/MASTER-PROMPT.md#L887) | Maßstabsgerechte Darstellung. |
| [REQ-M18-L888](../requirements/MASTER-PROMPT.md#L888) | Bemaßungen. |
| [REQ-M18-L889](../requirements/MASTER-PROMPT.md#L889) | Freies Platzieren von Sanitärobjekten. |
| [REQ-M18-L890](../requirements/MASTER-PROMPT.md#L890) | Fangpunkte und optionales Raster. |
| [REQ-M18-L891](../requirements/MASTER-PROMPT.md#L891) | Ebenen und Objektgruppen. |
| [REQ-M18-L892](../requirements/MASTER-PROMPT.md#L892) | Wasser- und Abwasseranschlüsse. |
| [REQ-M18-L893](../requirements/MASTER-PROMPT.md#L893) | Elektroanschlüsse. |
| [REQ-M18-L894](../requirements/MASTER-PROMPT.md#L894) | Heizungs- und Lüftungselemente. |
| [REQ-M18-L895](../requirements/MASTER-PROMPT.md#L895) | Fliesenplanung und Verschnittberechnung. |
| [REQ-M18-L896](../requirements/MASTER-PROMPT.md#L896) | Bewegungsflächen und Kollisionsprüfung. |
| [REQ-M18-L897](../requirements/MASTER-PROMPT.md#L897) | Barrierefreie Badplanung. |
| [REQ-M18-L898](../requirements/MASTER-PROMPT.md#L898) | Unterschiedliche Planungsvarianten. |
| [REQ-M18-L899](../requirements/MASTER-PROMPT.md#L899) | Druckfähige technische Zeichnungen. |
| [REQ-M18-L905](../requirements/MASTER-PROMPT.md#L905) | Synchronisierte 2D- und 3D-Ansichten. |
| [REQ-M18-L906](../requirements/MASTER-PROMPT.md#L906) | Perspektivische Raumdarstellung. |
| [REQ-M18-L907](../requirements/MASTER-PROMPT.md#L907) | Sanitärobjekte mit realistischen Abmessungen. |
| [REQ-M18-L908](../requirements/MASTER-PROMPT.md#L908) | Herstellerbezogene 3D-Modelle. |
| [REQ-M18-L909](../requirements/MASTER-PROMPT.md#L909) | Materialien und Texturen. |
| [REQ-M18-L910](../requirements/MASTER-PROMPT.md#L910) | Physikalisch basierte Materialien. |
| [REQ-M18-L911](../requirements/MASTER-PROMPT.md#L911) | Beleuchtung und Schatten. |
| [REQ-M18-L912](../requirements/MASTER-PROMPT.md#L912) | Kamerapositionen. |
| [REQ-M18-L913](../requirements/MASTER-PROMPT.md#L913) | Realistische Kundenvisualisierung. |
| [REQ-M18-L914](../requirements/MASTER-PROMPT.md#L914) | Bildexport und hochwertige Präsentationsrenderings. |
| [REQ-M18-L915](../requirements/MASTER-PROMPT.md#L915) | Perspektivisch VR-Unterstützung. |
| [REQ-M18-L921](../requirements/MASTER-PROMPT.md#L921) | Herstellerübergreifende Produktkataloge. |
| [REQ-M18-L922](../requirements/MASTER-PROMPT.md#L922) | Ausstattungsvarianten. |
| [REQ-M18-L923](../requirements/MASTER-PROMPT.md#L923) | Trinkwasser- und Abwasserleitungsplanung. |
| [REQ-M18-L924](../requirements/MASTER-PROMPT.md#L924) | Trinkwasserhygiene und Leitungsdimensionierung. |
| [REQ-M18-L925](../requirements/MASTER-PROMPT.md#L925) | Abdichtungsplanung und Nachweise. |
| [REQ-M18-L926](../requirements/MASTER-PROMPT.md#L926) | Elektro-, Beleuchtungs-, Heizungs- und Lüftungsplanung. |
| [REQ-M18-L927](../requirements/MASTER-PROMPT.md#L927) | Automatische Materialmengenermittlung. |
| [REQ-M18-L928](../requirements/MASTER-PROMPT.md#L928) | Kundenfreigaben. |
| [REQ-M18-L929](../requirements/MASTER-PROMPT.md#L929) | Koordination weiterer Gewerke. |
| [REQ-M18-L930](../requirements/MASTER-PROMPT.md#L930) | Badsanierungsablaufplanung. |
| [REQ-M18-L931](../requirements/MASTER-PROMPT.md#L931) | Abnahmen und digitale Badmappen. |
| [REQ-M18-L932](../requirements/MASTER-PROMPT.md#L932) | Bestellung direkt aus der Planung. |
| [REQ-M18-L936](../requirements/MASTER-PROMPT.md#L936) | 2D und 3D müssen auf demselben kanonischen Planungsdatenmodell basieren. |
| [REQ-M18-L938](../requirements/MASTER-PROMPT.md#L938) | Plane standardisierte Längeneinheiten und eindeutige Koordinatensysteme ein. |
| [REQ-M18-L940](../requirements/MASTER-PROMPT.md#L940) | Unterstütze Undo/Redo, automatische Zwischenspeicherung und Planrevisionen. |
| [REQ-M18-L942](../requirements/MASTER-PROMPT.md#L942) | Jedes platzierte Produkt soll, soweit vorhanden, mit Artikelstamm, Preis, Lieferant, Abmessungen und technischen Daten verbunden sein. |
| [REQ-M18-L944](../requirements/MASTER-PROMPT.md#L944) | Änderungen an der Planung müssen die Materialmengenermittlung und Kalkulation nachvollziehbar aktualisieren. |
| [REQ-M18-L946](../requirements/MASTER-PROMPT.md#L946) | Verwende nur rechtmäßig nutzbare 3D-Modelle und Texturen. |

## M19 – Digitale Anlagenakte

Quelle: [Original, Z. 948](../requirements/MASTER-PROMPT.md#L948). Backlog: [**P11**](BACKLOG.md#p11) ([P11-01](BACKLOG.md#p11-01)–[P11-14](BACKLOG.md#p11-14)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M19.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M19-L952](../requirements/MASTER-PROMPT.md#L952) | Kundenanlagen und Anlagenkomponenten. |
| [REQ-M19-L953](../requirements/MASTER-PROMPT.md#L953) | Hersteller, Modell und Seriennummer. |
| [REQ-M19-L954](../requirements/MASTER-PROMPT.md#L954) | Installationsdatum und Aufstellort. |
| [REQ-M19-L955](../requirements/MASTER-PROMPT.md#L955) | Technische Daten. |
| [REQ-M19-L956](../requirements/MASTER-PROMPT.md#L956) | Reparatur- und Wartungshistorien. |
| [REQ-M19-L957](../requirements/MASTER-PROMPT.md#L957) | Garantie und Gewährleistung. |
| [REQ-M19-L958](../requirements/MASTER-PROMPT.md#L958) | Bedienungsanleitungen und Schaltpläne. |
| [REQ-M19-L959](../requirements/MASTER-PROMPT.md#L959) | Ersatzteillisten. |
| [REQ-M19-L960](../requirements/MASTER-PROMPT.md#L960) | QR-Code-Aufkleber. |
| [REQ-M19-L961](../requirements/MASTER-PROMPT.md#L961) | Fremdinstallierte Anlagen. |
| [REQ-M19-L962](../requirements/MASTER-PROMPT.md#L962) | Anlagen mit mehreren Einzelgeräten. |
| [REQ-M19-L963](../requirements/MASTER-PROMPT.md#L963) | Lebensdauer- und Modernisierungsprognosen. |
| [REQ-M19-L964](../requirements/MASTER-PROMPT.md#L964) | Ausbau- und Entsorgungsdokumentation. |
| [REQ-M19-L966](../requirements/MASTER-PROMPT.md#L966) | Eine Anlage muss unabhängig von einzelnen Aufträgen über ihren vollständigen Lebenszyklus verwaltet werden können. |

## M20 – Wartungsmanagement

Quelle: [Original, Z. 968](../requirements/MASTER-PROMPT.md#L968). Backlog: [**P11**](BACKLOG.md#p11) ([P11-01](BACKLOG.md#p11-01)–[P11-14](BACKLOG.md#p11-14)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M20.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M20-L972](../requirements/MASTER-PROMPT.md#L972) | Wartungsverträge. |
| [REQ-M20-L973](../requirements/MASTER-PROMPT.md#L973) | Individuelle Wartungsintervalle. |
| [REQ-M20-L974](../requirements/MASTER-PROMPT.md#L974) | Automatische Generierung fälliger Wartungsaufträge. |
| [REQ-M20-L975](../requirements/MASTER-PROMPT.md#L975) | Kundenerinnerungen. |
| [REQ-M20-L976](../requirements/MASTER-PROMPT.md#L976) | Herstellerspezifische Checklisten. |
| [REQ-M20-L977](../requirements/MASTER-PROMPT.md#L977) | Digitale Wartungsprotokolle. |
| [REQ-M20-L978](../requirements/MASTER-PROMPT.md#L978) | Historische Messwertvergleiche. |
| [REQ-M20-L979](../requirements/MASTER-PROMPT.md#L979) | Wartungsabrechnungen. |
| [REQ-M20-L980](../requirements/MASTER-PROMPT.md#L980) | Vertragslaufzeiten und Kündigungsfristen. |
| [REQ-M20-L981](../requirements/MASTER-PROMPT.md#L981) | Wartungspakete. |
| [REQ-M20-L982](../requirements/MASTER-PROMPT.md#L982) | Vertraglich zulässige Preisanpassungen. |
| [REQ-M20-L983](../requirements/MASTER-PROMPT.md#L983) | Regionale Wartungsplanung. |
| [REQ-M20-L984](../requirements/MASTER-PROMPT.md#L984) | Wartungsaufkleber. |
| [REQ-M20-L985](../requirements/MASTER-PROMPT.md#L985) | Überfällige Wartungen. |
| [REQ-M20-L986](../requirements/MASTER-PROMPT.md#L986) | Auslastungsprognosen. |
| [REQ-M20-L987](../requirements/MASTER-PROMPT.md#L987) | Zustandsbasierte Wartung. |

## M21 – Kundendienst und Störungsmanagement

Quelle: [Original, Z. 989](../requirements/MASTER-PROMPT.md#L989). Backlog: [**P11**](BACKLOG.md#p11) ([P11-01](BACKLOG.md#p11-01)–[P11-14](BACKLOG.md#p11-14)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M21.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M21-L993](../requirements/MASTER-PROMPT.md#L993) | Zentrales Ticketsystem. |
| [REQ-M21-L994](../requirements/MASTER-PROMPT.md#L994) | Störungsmeldungen. |
| [REQ-M21-L995](../requirements/MASTER-PROMPT.md#L995) | Priorisierung und Dringlichkeit. |
| [REQ-M21-L996](../requirements/MASTER-PROMPT.md#L996) | Zuordnung zur betroffenen Anlage. |
| [REQ-M21-L997](../requirements/MASTER-PROMPT.md#L997) | Herstellerspezifische Fehlercodes. |
| [REQ-M21-L998](../requirements/MASTER-PROMPT.md#L998) | Fehlerursachen und Reparaturhistorien. |
| [REQ-M21-L999](../requirements/MASTER-PROMPT.md#L999) | Bereitschaftsdienstzuweisung. |
| [REQ-M21-L1000](../requirements/MASTER-PROMPT.md#L1000) | Reaktionszeitüberwachung. |
| [REQ-M21-L1001](../requirements/MASTER-PROMPT.md#L1001) | Notdienstzuschläge. |
| [REQ-M21-L1002](../requirements/MASTER-PROMPT.md#L1002) | Eskalationsregeln. |
| [REQ-M21-L1003](../requirements/MASTER-PROMPT.md#L1003) | Herstellerabhängige Fernwartung. |
| [REQ-M21-L1004](../requirements/MASTER-PROMPT.md#L1004) | Video-Support. |
| [REQ-M21-L1005](../requirements/MASTER-PROMPT.md#L1005) | Fehlerstatistiken. |
| [REQ-M21-L1006](../requirements/MASTER-PROMPT.md#L1006) | Garantie- und Reklamationsbearbeitung. |
| [REQ-M21-L1007](../requirements/MASTER-PROMPT.md#L1007) | Ersatzteilvorschläge. |

## M22 – Werkzeug- und Maschinenverwaltung

Quelle: [Original, Z. 1009](../requirements/MASTER-PROMPT.md#L1009). Backlog: [**P13**](BACKLOG.md#p13) ([P13-01](BACKLOG.md#p13-01)–[P13-15](BACKLOG.md#p13-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M22.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M22-L1013](../requirements/MASTER-PROMPT.md#L1013) | Inventarisierung. |
| [REQ-M22-L1014](../requirements/MASTER-PROMPT.md#L1014) | QR-Code- und Barcode-Kennzeichnung. |
| [REQ-M22-L1015](../requirements/MASTER-PROMPT.md#L1015) | Werkzeugausgabe und Rücknahme. |
| [REQ-M22-L1016](../requirements/MASTER-PROMPT.md#L1016) | Mitarbeiter-, Fahrzeug- und Baustellenzuordnung. |
| [REQ-M22-L1017](../requirements/MASTER-PROMPT.md#L1017) | Reservierungen. |
| [REQ-M22-L1018](../requirements/MASTER-PROMPT.md#L1018) | Verlust- und Schadensmeldungen. |
| [REQ-M22-L1019](../requirements/MASTER-PROMPT.md#L1019) | Wartungsplanung. |
| [REQ-M22-L1020](../requirements/MASTER-PROMPT.md#L1020) | Elektrische Betriebsmittelprüfungen. |
| [REQ-M22-L1021](../requirements/MASTER-PROMPT.md#L1021) | Kalibrierung von Messgeräten. |
| [REQ-M22-L1022](../requirements/MASTER-PROMPT.md#L1022) | Mietgeräte. |
| [REQ-M22-L1023](../requirements/MASTER-PROMPT.md#L1023) | Prüffristenerinnerungen. |
| [REQ-M22-L1024](../requirements/MASTER-PROMPT.md#L1024) | Werkzeugkosten je Auftrag. |
| [REQ-M22-L1025](../requirements/MASTER-PROMPT.md#L1025) | Bluetooth- und RFID-Integrationen. |

## M23 – Fuhrparkverwaltung

Quelle: [Original, Z. 1027](../requirements/MASTER-PROMPT.md#L1027). Backlog: [**P13**](BACKLOG.md#p13) ([P13-01](BACKLOG.md#p13-01)–[P13-15](BACKLOG.md#p13-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M23.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M23-L1031](../requirements/MASTER-PROMPT.md#L1031) | Fahrzeugstammdaten. |
| [REQ-M23-L1032](../requirements/MASTER-PROMPT.md#L1032) | Mitarbeiter- und Teamzuordnung. |
| [REQ-M23-L1033](../requirements/MASTER-PROMPT.md#L1033) | Wartungen, Inspektionen und HU-Fristen. |
| [REQ-M23-L1034](../requirements/MASTER-PROMPT.md#L1034) | Digitales Fahrtenbuch. |
| [REQ-M23-L1035](../requirements/MASTER-PROMPT.md#L1035) | Tank- und Ladekosten. |
| [REQ-M23-L1036](../requirements/MASTER-PROMPT.md#L1036) | Kilometerstände. |
| [REQ-M23-L1037](../requirements/MASTER-PROMPT.md#L1037) | Schadens- und Unfallmanagement. |
| [REQ-M23-L1038](../requirements/MASTER-PROMPT.md#L1038) | Fahrzeugkosten. |
| [REQ-M23-L1039](../requirements/MASTER-PROMPT.md#L1039) | Reservierung. |
| [REQ-M23-L1040](../requirements/MASTER-PROMPT.md#L1040) | Datenschutzkonformes GPS-Flottenmanagement. |
| [REQ-M23-L1041](../requirements/MASTER-PROMPT.md#L1041) | Versicherungen und Leasing. |
| [REQ-M23-L1042](../requirements/MASTER-PROMPT.md#L1042) | Übergabeprotokolle. |
| [REQ-M23-L1043](../requirements/MASTER-PROMPT.md#L1043) | Verbrauchs- und Wirtschaftlichkeitsanalysen. |

## M24 – Qualitätsmanagement und Arbeitssicherheit

Quelle: [Original, Z. 1045](../requirements/MASTER-PROMPT.md#L1045). Backlog: [**P13**](BACKLOG.md#p13) ([P13-01](BACKLOG.md#p13-01)–[P13-15](BACKLOG.md#p13-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M24.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M24-L1049](../requirements/MASTER-PROMPT.md#L1049) | Individuelle Qualitätschecklisten. |
| [REQ-M24-L1050](../requirements/MASTER-PROMPT.md#L1050) | Gefährdungsbeurteilungen. |
| [REQ-M24-L1051](../requirements/MASTER-PROMPT.md#L1051) | Sicherheitsunterweisungen. |
| [REQ-M24-L1052](../requirements/MASTER-PROMPT.md#L1052) | Betriebsanweisungen. |
| [REQ-M24-L1053](../requirements/MASTER-PROMPT.md#L1053) | Persönliche Schutzausrüstung. |
| [REQ-M24-L1054](../requirements/MASTER-PROMPT.md#L1054) | Gefahrstoffverzeichnisse und Sicherheitsdatenblätter. |
| [REQ-M24-L1055](../requirements/MASTER-PROMPT.md#L1055) | Unfall- und Beinaheunfallmeldungen. |
| [REQ-M24-L1056](../requirements/MASTER-PROMPT.md#L1056) | Verpflichtende Abschlussprüfungen. |
| [REQ-M24-L1057](../requirements/MASTER-PROMPT.md#L1057) | Fotopflichten. |
| [REQ-M24-L1058](../requirements/MASTER-PROMPT.md#L1058) | Vier-Augen-Freigaben. |
| [REQ-M24-L1059](../requirements/MASTER-PROMPT.md#L1059) | Interne Qualitätsaudits. |
| [REQ-M24-L1060](../requirements/MASTER-PROMPT.md#L1060) | Reklamationsstatistiken. |
| [REQ-M24-L1061](../requirements/MASTER-PROMPT.md#L1061) | Mess- und Prüfprotokolle. |
| [REQ-M24-L1062](../requirements/MASTER-PROMPT.md#L1062) | Entsorgungsnachweise. |
| [REQ-M24-L1063](../requirements/MASTER-PROMPT.md#L1063) | Gesetzliche und betriebliche Prüffristen. |
| [REQ-M24-L1064](../requirements/MASTER-PROMPT.md#L1064) | Betriebliche Zertifizierungen. |

## M25 – Kommunikationsplattform

Quelle: [Original, Z. 1066](../requirements/MASTER-PROMPT.md#L1066). Backlog: [**P14**](BACKLOG.md#p14) ([P14-01](BACKLOG.md#p14-01)–[P14-18](BACKLOG.md#p14-18)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M25.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M25-L1070](../requirements/MASTER-PROMPT.md#L1070) | Integrierte E-Mail-Verwaltung. |
| [REQ-M25-L1071](../requirements/MASTER-PROMPT.md#L1071) | Automatische Zuordnung von Nachrichten zu Kunden und Projekten. |
| [REQ-M25-L1072](../requirements/MASTER-PROMPT.md#L1072) | Gemeinsame Postfächer. |
| [REQ-M25-L1073](../requirements/MASTER-PROMPT.md#L1073) | Mitarbeiter-Chat. |
| [REQ-M25-L1074](../requirements/MASTER-PROMPT.md#L1074) | Projektbezogene Kommunikationskanäle. |
| [REQ-M25-L1075](../requirements/MASTER-PROMPT.md#L1075) | SMS-Benachrichtigungen. |
| [REQ-M25-L1076](../requirements/MASTER-PROMPT.md#L1076) | WhatsApp-Business-Anbindung. |
| [REQ-M25-L1077](../requirements/MASTER-PROMPT.md#L1077) | CTI- und Telefonanlagenintegration. |
| [REQ-M25-L1078](../requirements/MASTER-PROMPT.md#L1078) | Kundenanzeige bei eingehenden Anrufen. |
| [REQ-M25-L1079](../requirements/MASTER-PROMPT.md#L1079) | Gesprächsnotizen. |
| [REQ-M25-L1080](../requirements/MASTER-PROMPT.md#L1080) | Kommunikationsvorlagen. |
| [REQ-M25-L1081](../requirements/MASTER-PROMPT.md#L1081) | Push-Benachrichtigungen. |
| [REQ-M25-L1082](../requirements/MASTER-PROMPT.md#L1082) | Interne Aufgaben. |
| [REQ-M25-L1083](../requirements/MASTER-PROMPT.md#L1083) | Mitarbeiterankündigungen. |
| [REQ-M25-L1084](../requirements/MASTER-PROMPT.md#L1084) | Erreichbarkeitsstatistiken. |
| [REQ-M25-L1086](../requirements/MASTER-PROMPT.md#L1086) | Externe Kommunikationskanäle müssen deaktivierbar sein. Einwilligungen und Kommunikationspräferenzen sind zu berücksichtigen. |

## M26 – Kundenportal

Quelle: [Original, Z. 1088](../requirements/MASTER-PROMPT.md#L1088). Backlog: [**P14**](BACKLOG.md#p14) ([P14-01](BACKLOG.md#p14-01)–[P14-18](BACKLOG.md#p14-18)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M26.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M26-L1092](../requirements/MASTER-PROMPT.md#L1092) | Eigene Kundenzugänge. |
| [REQ-M26-L1093](../requirements/MASTER-PROMPT.md#L1093) | Angebotsanzeige und digitale Annahme. |
| [REQ-M26-L1094](../requirements/MASTER-PROMPT.md#L1094) | Projektfortschrittsanzeige. |
| [REQ-M26-L1095](../requirements/MASTER-PROMPT.md#L1095) | Rechnungsdownload. |
| [REQ-M26-L1096](../requirements/MASTER-PROMPT.md#L1096) | Offene Zahlungen. |
| [REQ-M26-L1097](../requirements/MASTER-PROMPT.md#L1097) | Online-Terminbuchung. |
| [REQ-M26-L1098](../requirements/MASTER-PROMPT.md#L1098) | Störungsmeldungen. |
| [REQ-M26-L1099](../requirements/MASTER-PROMPT.md#L1099) | Datei- und Fotouploads. |
| [REQ-M26-L1100](../requirements/MASTER-PROMPT.md#L1100) | Freigabe zusätzlicher Arbeiten. |
| [REQ-M26-L1101](../requirements/MASTER-PROMPT.md#L1101) | Anlagenübersichten. |
| [REQ-M26-L1102](../requirements/MASTER-PROMPT.md#L1102) | Bedienungsanleitungen und Wartungsprotokolle. |
| [REQ-M26-L1103](../requirements/MASTER-PROMPT.md#L1103) | Abschluss von Wartungsverträgen. |
| [REQ-M26-L1104](../requirements/MASTER-PROMPT.md#L1104) | Badplanungsansichten und Kundenfreigaben. |
| [REQ-M26-L1105](../requirements/MASTER-PROMPT.md#L1105) | Kommunikation mit dem Betrieb. |
| [REQ-M26-L1106](../requirements/MASTER-PROMPT.md#L1106) | Kundenzufriedenheit. |
| [REQ-M26-L1107](../requirements/MASTER-PROMPT.md#L1107) | Online-Zahlung. |
| [REQ-M26-L1108](../requirements/MASTER-PROMPT.md#L1108) | Separate Zugänge für Hausverwaltungen. |
| [REQ-M26-L1110](../requirements/MASTER-PROMPT.md#L1110) | Interne Kalkulationen, Einkaufspreise, Personalinformationen und vertrauliche Projektnotizen dürfen für Kunden nicht sichtbar sein. |

## M27 – Marketing

Quelle: [Original, Z. 1112](../requirements/MASTER-PROMPT.md#L1112). Backlog: [**P18**](BACKLOG.md#p18) ([P18-01](BACKLOG.md#p18-01)–[P18-15](BACKLOG.md#p18-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M27.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M27-L1116](../requirements/MASTER-PROMPT.md#L1116) | CRM-angebundene Websiteformulare. |
| [REQ-M27-L1117](../requirements/MASTER-PROMPT.md#L1117) | Wärmepumpen-Anfrageassistenten. |
| [REQ-M27-L1118](../requirements/MASTER-PROMPT.md#L1118) | Badsanierungs-Anfrageassistenten. |
| [REQ-M27-L1119](../requirements/MASTER-PROMPT.md#L1119) | Unverbindliche Online-Preisindikatoren. |
| [REQ-M27-L1120](../requirements/MASTER-PROMPT.md#L1120) | Werbekampagnenverwaltung. |
| [REQ-M27-L1121](../requirements/MASTER-PROMPT.md#L1121) | Newsletter und Einwilligungsmanagement. |
| [REQ-M27-L1122](../requirements/MASTER-PROMPT.md#L1122) | Automatische Bewertungsanfragen. |
| [REQ-M27-L1123](../requirements/MASTER-PROMPT.md#L1123) | Empfehlungsprogramme. |
| [REQ-M27-L1124](../requirements/MASTER-PROMPT.md#L1124) | Herkunftsanalysen von Neukunden. |
| [REQ-M27-L1125](../requirements/MASTER-PROMPT.md#L1125) | Zulässige Kundenreaktivierung. |
| [REQ-M27-L1126](../requirements/MASTER-PROMPT.md#L1126) | Modernisierungsvorschläge. |
| [REQ-M27-L1127](../requirements/MASTER-PROMPT.md#L1127) | Referenzprojektverwaltung. |
| [REQ-M27-L1128](../requirements/MASTER-PROMPT.md#L1128) | Website-Integration freigegebener Referenzprojekte. |

## M28 – Dokumentenmanagement

Quelle: [Original, Z. 1130](../requirements/MASTER-PROMPT.md#L1130). Backlog: [**P02**](BACKLOG.md#p02) ([P02-01](BACKLOG.md#p02-01)–[P02-12](BACKLOG.md#p02-12)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M28.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M28-L1134](../requirements/MASTER-PROMPT.md#L1134) | Zentrale Dokumentenablage. |
| [REQ-M28-L1135](../requirements/MASTER-PROMPT.md#L1135) | Kunden-, Objekt-, Projekt- und Anlagenzuordnung. |
| [REQ-M28-L1136](../requirements/MASTER-PROMPT.md#L1136) | Dokumentenversionierung. |
| [REQ-M28-L1137](../requirements/MASTER-PROMPT.md#L1137) | Volltextsuche. |
| [REQ-M28-L1138](../requirements/MASTER-PROMPT.md#L1138) | OCR. |
| [REQ-M28-L1139](../requirements/MASTER-PROMPT.md#L1139) | Mobile Dokumentenscanner. |
| [REQ-M28-L1140](../requirements/MASTER-PROMPT.md#L1140) | Dokumentenvorlagen. |
| [REQ-M28-L1141](../requirements/MASTER-PROMPT.md#L1141) | Corporate Design und Briefköpfe. |
| [REQ-M28-L1142](../requirements/MASTER-PROMPT.md#L1142) | PDF-Generierung. |
| [REQ-M28-L1143](../requirements/MASTER-PROMPT.md#L1143) | Dokumentenfreigaben. |
| [REQ-M28-L1144](../requirements/MASTER-PROMPT.md#L1144) | Elektronische Unterschriften. |
| [REQ-M28-L1145](../requirements/MASTER-PROMPT.md#L1145) | Revisionsgerechte Archivierungsprozesse. |
| [REQ-M28-L1146](../requirements/MASTER-PROMPT.md#L1146) | Aufbewahrungs- und Löschfristen. |
| [REQ-M28-L1147](../requirements/MASTER-PROMPT.md#L1147) | Dokumentenklassifizierung. |
| [REQ-M28-L1148](../requirements/MASTER-PROMPT.md#L1148) | Wiedervorlagen. |
| [REQ-M28-L1149](../requirements/MASTER-PROMPT.md#L1149) | Geschützte externe Freigabelinks. |
| [REQ-M28-L1150](../requirements/MASTER-PROMPT.md#L1150) | Office-Integration. |
| [REQ-M28-L1151](../requirements/MASTER-PROMPT.md#L1151) | Automatische Projekt- und Kundenmappen. |
| [REQ-M28-L1152](../requirements/MASTER-PROMPT.md#L1152) | Qualifizierte elektronische Signaturen über geeignete externe Anbieter. |
| [REQ-M28-L1154](../requirements/MASTER-PROMPT.md#L1154) | Behandle einfache digitale Unterschriften und qualifizierte elektronische Signaturen als unterschiedliche Verfahren. |
| [REQ-M28-L1156](../requirements/MASTER-PROMPT.md#L1156) | Scanne hochgeladene Dokumente auf Schadsoftware und verarbeite nicht vertrauenswürdige Dateiinhalte isoliert. |

## M29 – Controlling

Quelle: [Original, Z. 1158](../requirements/MASTER-PROMPT.md#L1158). Backlog: [**P15**](BACKLOG.md#p15) ([P15-01](BACKLOG.md#p15-01)–[P15-14](BACKLOG.md#p15-14)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M29.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M29-L1162](../requirements/MASTER-PROMPT.md#L1162) | Personalisierbare Dashboards. |
| [REQ-M29-L1163](../requirements/MASTER-PROMPT.md#L1163) | Umsatz-, Kosten- und Gewinnanalysen. |
| [REQ-M29-L1164](../requirements/MASTER-PROMPT.md#L1164) | Deckungsbeitragsrechnungen. |
| [REQ-M29-L1165](../requirements/MASTER-PROMPT.md#L1165) | Projektrentabilität. |
| [REQ-M29-L1166](../requirements/MASTER-PROMPT.md#L1166) | Nachkalkulationen. |
| [REQ-M29-L1167](../requirements/MASTER-PROMPT.md#L1167) | Soll-Ist-Vergleiche. |
| [REQ-M29-L1168](../requirements/MASTER-PROMPT.md#L1168) | Kapazitäts- und Produktivitätsauswertungen. |
| [REQ-M29-L1169](../requirements/MASTER-PROMPT.md#L1169) | Abrechenbare Arbeitszeiten. |
| [REQ-M29-L1170](../requirements/MASTER-PROMPT.md#L1170) | Materialkosten. |
| [REQ-M29-L1171](../requirements/MASTER-PROMPT.md#L1171) | Angebotsabschlussquoten. |
| [REQ-M29-L1172](../requirements/MASTER-PROMPT.md#L1172) | Umsätze nach Gewerk und Niederlassung. |
| [REQ-M29-L1173](../requirements/MASTER-PROMPT.md#L1173) | Kundenrentabilität. |
| [REQ-M29-L1174](../requirements/MASTER-PROMPT.md#L1174) | Lieferantenkosten. |
| [REQ-M29-L1175](../requirements/MASTER-PROMPT.md#L1175) | Liquiditätsprognosen. |
| [REQ-M29-L1176](../requirements/MASTER-PROMPT.md#L1176) | Break-even-Berechnung. |
| [REQ-M29-L1177](../requirements/MASTER-PROMPT.md#L1177) | Auftragsbestände. |
| [REQ-M29-L1178](../requirements/MASTER-PROMPT.md#L1178) | Personal- und Materialbedarfsprognosen. |
| [REQ-M29-L1179](../requirements/MASTER-PROMPT.md#L1179) | Monats- und Jahresberichte. |
| [REQ-M29-L1180](../requirements/MASTER-PROMPT.md#L1180) | Excel- und PDF-Exporte. |
| [REQ-M29-L1181](../requirements/MASTER-PROMPT.md#L1181) | Individuelle Berichtseditoren. |
| [REQ-M29-L1182](../requirements/MASTER-PROMPT.md#L1182) | Warnungen bei drohenden Projektverlusten. |
| [REQ-M29-L1183](../requirements/MASTER-PROMPT.md#L1183) | Berechnung kostendeckender Stundenverrechnungssätze. |
| [REQ-M29-L1184](../requirements/MASTER-PROMPT.md#L1184) | Szenarioplanung für Investitionen und Personal. |
| [REQ-M29-L1186](../requirements/MASTER-PROMPT.md#L1186) | Kennzahlen müssen über nachvollziehbare Definitionen verfügen. Berücksichtige Berechtigungen auch bei aggregierten und exportierten Daten. |

## M30 – Künstliche Intelligenz

Quelle: [Original, Z. 1188](../requirements/MASTER-PROMPT.md#L1188). Backlog: [**P17**](BACKLOG.md#p17) ([P17-01](BACKLOG.md#p17-01)–[P17-18](BACKLOG.md#p17-18)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M30.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M30-L1190](../requirements/MASTER-PROMPT.md#L1190) | Entwickle eine anbieterunabhängige KI-Plattform. |
| [REQ-M30-L1194](../requirements/MASTER-PROMPT.md#L1194) | Lokale KI-Modelle. |
| [REQ-M30-L1195](../requirements/MASTER-PROMPT.md#L1195) | Ollama. |
| [REQ-M30-L1196](../requirements/MASTER-PROMPT.md#L1196) | LM Studio. |
| [REQ-M30-L1197](../requirements/MASTER-PROMPT.md#L1197) | OpenAI-kompatible Schnittstellen. |
| [REQ-M30-L1198](../requirements/MASTER-PROMPT.md#L1198) | Externe KI-Anbieter über Adapter. |
| [REQ-M30-L1199](../requirements/MASTER-PROMPT.md#L1199) | Lokale und externe Embedding-Modelle. |
| [REQ-M30-L1200](../requirements/MASTER-PROMPT.md#L1200) | Retrieval-Augmented Generation. |
| [REQ-M30-L1201](../requirements/MASTER-PROMPT.md#L1201) | Lokale und externe Transkription. |
| [REQ-M30-L1202](../requirements/MASTER-PROMPT.md#L1202) | Kontrollierte Tool-Aufrufe. |
| [REQ-M30-L1206](../requirements/MASTER-PROMPT.md#L1206) | Integrierter KI-Chat. |
| [REQ-M30-L1207](../requirements/MASTER-PROMPT.md#L1207) | Angebotstexte. |
| [REQ-M30-L1208](../requirements/MASTER-PROMPT.md#L1208) | Kundenanschreiben. |
| [REQ-M30-L1209](../requirements/MASTER-PROMPT.md#L1209) | Arbeitsberichte aus Sprachnotizen. |
| [REQ-M30-L1210](../requirements/MASTER-PROMPT.md#L1210) | Kommunikationszusammenfassungen. |
| [REQ-M30-L1211](../requirements/MASTER-PROMPT.md#L1211) | Dokumentenextraktion. |
| [REQ-M30-L1212](../requirements/MASTER-PROMPT.md#L1212) | Belegerkennung. |
| [REQ-M30-L1213](../requirements/MASTER-PROMPT.md#L1213) | Buchungsvorschläge. |
| [REQ-M30-L1214](../requirements/MASTER-PROMPT.md#L1214) | Materialvorschläge. |
| [REQ-M30-L1215](../requirements/MASTER-PROMPT.md#L1215) | Einkaufspreisanalysen. |
| [REQ-M30-L1216](../requirements/MASTER-PROMPT.md#L1216) | Technischer Monteur-Assistent. |
| [REQ-M30-L1217](../requirements/MASTER-PROMPT.md#L1217) | Suche in Herstellerdokumentationen. |
| [REQ-M30-L1218](../requirements/MASTER-PROMPT.md#L1218) | Fehlerdiagnoseunterstützung. |
| [REQ-M30-L1219](../requirements/MASTER-PROMPT.md#L1219) | Intelligente Einsatzplanung. |
| [REQ-M30-L1220](../requirements/MASTER-PROMPT.md#L1220) | Baustellenfotoauswertung. |
| [REQ-M30-L1221](../requirements/MASTER-PROMPT.md#L1221) | Kosten- und Projektdauerprognosen. |
| [REQ-M30-L1222](../requirements/MASTER-PROMPT.md#L1222) | Prozessoptimierung. |
| [REQ-M30-L1223](../requirements/MASTER-PROMPT.md#L1223) | KI-Telefonassistent. |
| [REQ-M30-L1224](../requirements/MASTER-PROMPT.md#L1224) | Website-Chatbot. |
| [REQ-M30-L1225](../requirements/MASTER-PROMPT.md#L1225) | KI-gestützte Badgestaltung. |
| [REQ-M30-L1226](../requirements/MASTER-PROMPT.md#L1226) | Nutzungs- und Kostenkontrolle. |
| [REQ-M30-L1227](../requirements/MASTER-PROMPT.md#L1227) | Quellenangaben. |
| [REQ-M30-L1231](../requirements/MASTER-PROMPT.md#L1231) | Keine mandantenübergreifende Datenfreigabe. |
| [REQ-M30-L1232](../requirements/MASTER-PROMPT.md#L1232) | Berechtigungen vor jeder Dokumenten- und Datenabfrage prüfen. |
| [REQ-M30-L1233](../requirements/MASTER-PROMPT.md#L1233) | KI-generierte Inhalte als solche kennzeichnen, soweit erforderlich. |
| [REQ-M30-L1234](../requirements/MASTER-PROMPT.md#L1234) | Keine ungeprüfte Übermittlung vertraulicher Daten an externe Modelle. |
| [REQ-M30-L1235](../requirements/MASTER-PROMPT.md#L1235) | Keine automatische endgültige Finanzbuchung durch KI. |
| [REQ-M30-L1236](../requirements/MASTER-PROMPT.md#L1236) | Keine ungeprüfte Ausführung sicherheitskritischer technischer Entscheidungen. |
| [REQ-M30-L1237](../requirements/MASTER-PROMPT.md#L1237) | Keine direkte KI-Verbindung mit uneingeschränkten Datenbankrechten. |
| [REQ-M30-L1238](../requirements/MASTER-PROMPT.md#L1238) | Tool-Aufrufe anhand serverseitiger Schemas und Berechtigungen validieren. |
| [REQ-M30-L1239](../requirements/MASTER-PROMPT.md#L1239) | Schutz gegen Prompt-Injection aus Dokumenten und externen Daten. |
| [REQ-M30-L1240](../requirements/MASTER-PROMPT.md#L1240) | Protokollierung relevanter KI-Aktionen unter Beachtung des Datenschutzes. |
| [REQ-M30-L1241](../requirements/MASTER-PROMPT.md#L1241) | Menschliche Freigaben bei risikoreichen und finanziell wirksamen Aktionen. |
| [REQ-M30-L1243](../requirements/MASTER-PROMPT.md#L1243) | Die Software muss vollständig ohne aktivierte KI betrieben werden können. |

## M31 – Workflow-Engine

Quelle: [Original, Z. 1245](../requirements/MASTER-PROMPT.md#L1245). Backlog: [**P16**](BACKLOG.md#p16) ([P16-01](BACKLOG.md#p16-01)–[P16-17](BACKLOG.md#p16-17)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M31.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M31-L1249](../requirements/MASTER-PROMPT.md#L1249) | Grafischen Workflow-Editor. |
| [REQ-M31-L1250](../requirements/MASTER-PROMPT.md#L1250) | Ereignis- und zeitgesteuerte Prozesse. |
| [REQ-M31-L1251](../requirements/MASTER-PROMPT.md#L1251) | Freigabeworkflows. |
| [REQ-M31-L1252](../requirements/MASTER-PROMPT.md#L1252) | Automatische Aufgaben. |
| [REQ-M31-L1253](../requirements/MASTER-PROMPT.md#L1253) | Erinnerungen. |
| [REQ-M31-L1254](../requirements/MASTER-PROMPT.md#L1254) | Dokumentenversand. |
| [REQ-M31-L1255](../requirements/MASTER-PROMPT.md#L1255) | Eskalationen. |
| [REQ-M31-L1256](../requirements/MASTER-PROMPT.md#L1256) | Bedingungen und Verzweigungen. |
| [REQ-M31-L1257](../requirements/MASTER-PROMPT.md#L1257) | Wiederkehrende Prozesse. |
| [REQ-M31-L1258](../requirements/MASTER-PROMPT.md#L1258) | Ausführungshistorie. |
| [REQ-M31-L1259](../requirements/MASTER-PROMPT.md#L1259) | Wiederholungsversuche. |
| [REQ-M31-L1260](../requirements/MASTER-PROMPT.md#L1260) | Fehlerwarteschlangen. |
| [REQ-M31-L1261](../requirements/MASTER-PROMPT.md#L1261) | Webhooks. |
| [REQ-M31-L1262](../requirements/MASTER-PROMPT.md#L1262) | Import und Export von Workflow-Vorlagen. |
| [REQ-M31-L1264](../requirements/MASTER-PROMPT.md#L1264) | Workflows müssen versioniert werden. |
| [REQ-M31-L1266](../requirements/MASTER-PROMPT.md#L1266) | Bereits laufende Workflow-Instanzen müssen ihre gültige Version nachvollziehbar beibehalten. |
| [REQ-M31-L1268](../requirements/MASTER-PROMPT.md#L1268) | Verhindere Endlosschleifen, doppelte Ausführungen und unkontrollierte Seiteneffekte. |

## M32 – Unternehmensstruktur und Mandantenfähigkeit

Quelle: [Original, Z. 1270](../requirements/MASTER-PROMPT.md#L1270). Backlog: [**P01**](BACKLOG.md#p01) ([P01-01](BACKLOG.md#p01-01)–[P01-15](BACKLOG.md#p01-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M32.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M32-L1274](../requirements/MASTER-PROMPT.md#L1274) | Mehrmandantenfähigkeit. |
| [REQ-M32-L1275](../requirements/MASTER-PROMPT.md#L1275) | Unternehmensgruppen und rechtlich eigenständige Gesellschaften. |
| [REQ-M32-L1276](../requirements/MASTER-PROMPT.md#L1276) | Niederlassungen, Abteilungen und Teams. |
| [REQ-M32-L1277](../requirements/MASTER-PROMPT.md#L1277) | Niederlassungsbezogene Lager. |
| [REQ-M32-L1278](../requirements/MASTER-PROMPT.md#L1278) | Eigene Nummernkreise und Briefköpfe. |
| [REQ-M32-L1279](../requirements/MASTER-PROMPT.md#L1279) | Separate Buchhaltungen. |
| [REQ-M32-L1280](../requirements/MASTER-PROMPT.md#L1280) | Unternehmensübergreifende Auswertungen. |
| [REQ-M32-L1281](../requirements/MASTER-PROMPT.md#L1281) | Gruppenverwaltung. |
| [REQ-M32-L1282](../requirements/MASTER-PROMPT.md#L1282) | Modulaktivierung und -deaktivierung. |
| [REQ-M32-L1283](../requirements/MASTER-PROMPT.md#L1283) | Unternehmenskonfiguration. |
| [REQ-M32-L1284](../requirements/MASTER-PROMPT.md#L1284) | Unternehmensübergreifende Ressourcenplanung. |
| [REQ-M32-L1285](../requirements/MASTER-PROMPT.md#L1285) | Mehrere Währungen. |
| [REQ-M32-L1286](../requirements/MASTER-PROMPT.md#L1286) | Erweiterbare länderspezifische Steuer- und Rechtskonfigurationen. |
| [REQ-M32-L1288](../requirements/MASTER-PROMPT.md#L1288) | Deutschland ist die erste vollständig fachlich unterstützte Rechtsordnung. |

## M33 – Benutzerverwaltung und IT-Sicherheit

Quelle: [Original, Z. 1290](../requirements/MASTER-PROMPT.md#L1290). Backlog: [**P01**](BACKLOG.md#p01) ([P01-01](BACKLOG.md#p01-01)–[P01-15](BACKLOG.md#p01-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M33.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M33-L1294](../requirements/MASTER-PROMPT.md#L1294) | RBAC. |
| [REQ-M33-L1295](../requirements/MASTER-PROMPT.md#L1295) | Individuelle Rechte. |
| [REQ-M33-L1296](../requirements/MASTER-PROMPT.md#L1296) | Datensatz- und Feldberechtigungen. |
| [REQ-M33-L1297](../requirements/MASTER-PROMPT.md#L1297) | Zwei-Faktor-Authentifizierung. |
| [REQ-M33-L1298](../requirements/MASTER-PROMPT.md#L1298) | Passkeys und WebAuthn. |
| [REQ-M33-L1299](../requirements/MASTER-PROMPT.md#L1299) | Single Sign-on. |
| [REQ-M33-L1300](../requirements/MASTER-PROMPT.md#L1300) | LDAP und Active Directory. |
| [REQ-M33-L1301](../requirements/MASTER-PROMPT.md#L1301) | OpenID Connect und SAML. |
| [REQ-M33-L1302](../requirements/MASTER-PROMPT.md#L1302) | Audit-Protokollierung. |
| [REQ-M33-L1303](../requirements/MASTER-PROMPT.md#L1303) | Verschlüsselung bei Übertragung und Speicherung. |
| [REQ-M33-L1304](../requirements/MASTER-PROMPT.md#L1304) | Backups. |
| [REQ-M33-L1305](../requirements/MASTER-PROMPT.md#L1305) | Wiederherstellungstests. |
| [REQ-M33-L1306](../requirements/MASTER-PROMPT.md#L1306) | Disaster Recovery. |
| [REQ-M33-L1307](../requirements/MASTER-PROMPT.md#L1307) | Sitzungs- und Geräteverwaltung. |
| [REQ-M33-L1308](../requirements/MASTER-PROMPT.md#L1308) | Sitzungswiderruf. |
| [REQ-M33-L1309](../requirements/MASTER-PROMPT.md#L1309) | Angriffserkennung und Sicherheitswarnungen. |
| [REQ-M33-L1310](../requirements/MASTER-PROMPT.md#L1310) | DSGVO-Auskunfts- und Löschfunktionen. |
| [REQ-M33-L1311](../requirements/MASTER-PROMPT.md#L1311) | Mandantentrennung. |
| [REQ-M33-L1312](../requirements/MASTER-PROMPT.md#L1312) | API-Tokens. |
| [REQ-M33-L1313](../requirements/MASTER-PROMPT.md#L1313) | IP-basierte Zugriffspolitiken. |

## M34 – Schnittstellen und Plugins

Quelle: [Original, Z. 1315](../requirements/MASTER-PROMPT.md#L1315). Backlog: [**P16**](BACKLOG.md#p16) ([P16-01](BACKLOG.md#p16-01)–[P16-17](BACKLOG.md#p16-17)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M34.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M34-L1319](../requirements/MASTER-PROMPT.md#L1319) | Dokumentierte REST-API. |
| [REQ-M34-L1320](../requirements/MASTER-PROMPT.md#L1320) | OpenAPI. |
| [REQ-M34-L1321](../requirements/MASTER-PROMPT.md#L1321) | Webhooks. |
| [REQ-M34-L1322](../requirements/MASTER-PROMPT.md#L1322) | Plugin-System und SDK. |
| [REQ-M34-L1323](../requirements/MASTER-PROMPT.md#L1323) | Microsoft 365. |
| [REQ-M34-L1324](../requirements/MASTER-PROMPT.md#L1324) | Google Workspace. |
| [REQ-M34-L1325](../requirements/MASTER-PROMPT.md#L1325) | SMTP, IMAP und OAuth-Mailintegration. |
| [REQ-M34-L1326](../requirements/MASTER-PROMPT.md#L1326) | DATEV. |
| [REQ-M34-L1327](../requirements/MASTER-PROMPT.md#L1327) | ELSTER. |
| [REQ-M34-L1328](../requirements/MASTER-PROMPT.md#L1328) | Online-Banking. |
| [REQ-M34-L1329](../requirements/MASTER-PROMPT.md#L1329) | Karten- und Navigationsdienste. |
| [REQ-M34-L1330](../requirements/MASTER-PROMPT.md#L1330) | Zahlungsdienstleister. |
| [REQ-M34-L1331](../requirements/MASTER-PROMPT.md#L1331) | CSV-, Excel- und JSON-Importe und -Exporte. |
| [REQ-M34-L1332](../requirements/MASTER-PROMPT.md#L1332) | Migration aus bestehenden Handwerkerprogrammen. |
| [REQ-M34-L1333](../requirements/MASTER-PROMPT.md#L1333) | Smart-Home- und IoT-Anbindungen. |
| [REQ-M34-L1334](../requirements/MASTER-PROMPT.md#L1334) | MCP-Schnittstelle für externe KI-Assistenten. |
| [REQ-M34-L1335](../requirements/MASTER-PROMPT.md#L1335) | Hausverwaltungsplattformen wie Mareon. |
| [REQ-M34-L1336](../requirements/MASTER-PROMPT.md#L1336) | Automatisierungsplattformen wie n8n. |
| [REQ-M34-L1337](../requirements/MASTER-PROMPT.md#L1337) | Vollständigen Datenexport. |
| [REQ-M34-L1339](../requirements/MASTER-PROMPT.md#L1339) | Plugins müssen versionierte Schnittstellen, Berechtigungsanforderungen und Kompatibilitätsangaben besitzen. |
| [REQ-M34-L1341](../requirements/MASTER-PROMPT.md#L1341) | Nicht vertrauenswürdige Drittanbieter-Plugins dürfen nicht unbeschränkt im ERP-Prozess ausgeführt werden. |

## M35 – Installation, Betrieb und Benutzeroberfläche

Quelle: [Original, Z. 1343](../requirements/MASTER-PROMPT.md#L1343). Backlog: [**P01**](BACKLOG.md#p01) ([P01-01](BACKLOG.md#p01-01)–[P01-15](BACKLOG.md#p01-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M35.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M35-L1347](../requirements/MASTER-PROMPT.md#L1347) | Browserbasierte ERP-Oberfläche. |
| [REQ-M35-L1348](../requirements/MASTER-PROMPT.md#L1348) | Unterstützung für Windows, Linux und macOS. |
| [REQ-M35-L1349](../requirements/MASTER-PROMPT.md#L1349) | Mobile und Tablet-Oberflächen. |
| [REQ-M35-L1350](../requirements/MASTER-PROMPT.md#L1350) | Self-Hosting. |
| [REQ-M35-L1351](../requirements/MASTER-PROMPT.md#L1351) | SaaS-Betrieb. |
| [REQ-M35-L1352](../requirements/MASTER-PROMPT.md#L1352) | Docker-basierte Installation. |
| [REQ-M35-L1353](../requirements/MASTER-PROMPT.md#L1353) | Kubernetes und Helm. |
| [REQ-M35-L1354](../requirements/MASTER-PROMPT.md#L1354) | Automatische beziehungsweise kontrolliert auslösbare Updates. |
| [REQ-M35-L1355](../requirements/MASTER-PROMPT.md#L1355) | Versionierte Datenbankmigrationen. |
| [REQ-M35-L1356](../requirements/MASTER-PROMPT.md#L1356) | DEV-, QA-, STAGING- und PROD-Umgebungen. |
| [REQ-M35-L1357](../requirements/MASTER-PROMPT.md#L1357) | Systemmonitoring. |
| [REQ-M35-L1358](../requirements/MASTER-PROMPT.md#L1358) | Horizontale Skalierbarkeit. |
| [REQ-M35-L1359](../requirements/MASTER-PROMPT.md#L1359) | Hochverfügbarkeit für Großinstallationen. |
| [REQ-M35-L1360](../requirements/MASTER-PROMPT.md#L1360) | Dark- und Light-Mode. |
| [REQ-M35-L1361](../requirements/MASTER-PROMPT.md#L1361) | Personalisierbare Benutzeroberflächen. |
| [REQ-M35-L1362](../requirements/MASTER-PROMPT.md#L1362) | Globale berechtigungsabhängige Suche. |
| [REQ-M35-L1363](../requirements/MASTER-PROMPT.md#L1363) | Tastatursteuerung. |
| [REQ-M35-L1364](../requirements/MASTER-PROMPT.md#L1364) | Barrierefreiheit. |
| [REQ-M35-L1365](../requirements/MASTER-PROMPT.md#L1365) | Mehrsprachigkeit. |
| [REQ-M35-L1366](../requirements/MASTER-PROMPT.md#L1366) | Hilfe und Benutzerdokumentation. |
| [REQ-M35-L1367](../requirements/MASTER-PROMPT.md#L1367) | Einrichtungsassistent. |
| [REQ-M35-L1368](../requirements/MASTER-PROMPT.md#L1368) | Demo-Mandant. |
| [REQ-M35-L1369](../requirements/MASTER-PROMPT.md#L1369) | Automatisierte Tests. |

## M36 – Low-Code und individuelle Anpassbarkeit

Quelle: [Original, Z. 1371](../requirements/MASTER-PROMPT.md#L1371). Backlog: [**P16**](BACKLOG.md#p16) ([P16-01](BACKLOG.md#p16-01)–[P16-17](BACKLOG.md#p16-17)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M36.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M36-L1375](../requirements/MASTER-PROMPT.md#L1375) | Benutzerdefinierte Datenfelder. |
| [REQ-M36-L1376](../requirements/MASTER-PROMPT.md#L1376) | Grafischen Formulareditor. |
| [REQ-M36-L1377](../requirements/MASTER-PROMPT.md#L1377) | Individuelle Checklisten. |
| [REQ-M36-L1378](../requirements/MASTER-PROMPT.md#L1378) | Eigene Auftragsarten. |
| [REQ-M36-L1379](../requirements/MASTER-PROMPT.md#L1379) | Eigene Projektstatus. |
| [REQ-M36-L1380](../requirements/MASTER-PROMPT.md#L1380) | Eigene Nummernkreise. |
| [REQ-M36-L1381](../requirements/MASTER-PROMPT.md#L1381) | Konfigurierbare Pflichtfelder. |
| [REQ-M36-L1382](../requirements/MASTER-PROMPT.md#L1382) | Dokumentenvorlagen. |
| [REQ-M36-L1383](../requirements/MASTER-PROMPT.md#L1383) | Berichtseditor. |
| [REQ-M36-L1384](../requirements/MASTER-PROMPT.md#L1384) | Dashboard-Widgets. |
| [REQ-M36-L1385](../requirements/MASTER-PROMPT.md#L1385) | Erweiterbare Gewerke. |
| [REQ-M36-L1386](../requirements/MASTER-PROMPT.md#L1386) | Import und Export von Unternehmenskonfigurationen. |
| [REQ-M36-L1387](../requirements/MASTER-PROMPT.md#L1387) | Benutzerdefinierte Kalkulationsformeln. |
| [REQ-M36-L1388](../requirements/MASTER-PROMPT.md#L1388) | Mandantenspezifische Plugins. |
| [REQ-M36-L1390](../requirements/MASTER-PROMPT.md#L1390) | Benutzerdefinierte Formeln müssen in einer begrenzten, sicheren Ausführungsumgebung verarbeitet werden. Erlaube keine unkontrollierte Ausführung beliebigen Betriebssystem- oder Datenbankcodes. |

## M37 – Kommerzielle Vermarktung

Quelle: [Original, Z. 1392](../requirements/MASTER-PROMPT.md#L1392). Backlog: [**P18**](BACKLOG.md#p18) ([P18-01](BACKLOG.md#p18-01)–[P18-15](BACKLOG.md#p18-15)), [**P19**](BACKLOG.md#p19) ([P19-01](BACKLOG.md#p19-01)–[P19-22](BACKLOG.md#p19-22)).
[Paketzuordnung und Prüffälle](feature-backlog/M37.json)

| Anforderungsreferenz | Anforderung laut Quelle |
| --- | --- |
| [REQ-M37-L1396](../requirements/MASTER-PROMPT.md#L1396) | Selbstständige Registrierung von Unternehmen. |
| [REQ-M37-L1397](../requirements/MASTER-PROMPT.md#L1397) | Automatisierte Mandantenbereitstellung. |
| [REQ-M37-L1398](../requirements/MASTER-PROMPT.md#L1398) | Abonnementverwaltung. |
| [REQ-M37-L1399](../requirements/MASTER-PROMPT.md#L1399) | Lizenzmodelle. |
| [REQ-M37-L1400](../requirements/MASTER-PROMPT.md#L1400) | Modulbasierte Lizenzierung. |
| [REQ-M37-L1401](../requirements/MASTER-PROMPT.md#L1401) | Softwaregebühren und Abrechnung. |
| [REQ-M37-L1402](../requirements/MASTER-PROMPT.md#L1402) | Testzeiträume. |
| [REQ-M37-L1403](../requirements/MASTER-PROMPT.md#L1403) | Betreiber-Dashboard. |
| [REQ-M37-L1404](../requirements/MASTER-PROMPT.md#L1404) | Support-Ticketsystem. |
| [REQ-M37-L1405](../requirements/MASTER-PROMPT.md#L1405) | White-Label-Funktionen. |
| [REQ-M37-L1406](../requirements/MASTER-PROMPT.md#L1406) | Eigene Kundendomains. |
| [REQ-M37-L1407](../requirements/MASTER-PROMPT.md#L1407) | Plugin-Marktplatz. |
| [REQ-M37-L1408](../requirements/MASTER-PROMPT.md#L1408) | Self-Hosting-Lizenzverwaltung. |
| [REQ-M37-L1412](../requirements/MASTER-PROMPT.md#L1412) | Fachliche ERP-Berechtigungen und kommerzielle Lizenzberechtigungen getrennt behandeln. |
| [REQ-M37-L1413](../requirements/MASTER-PROMPT.md#L1413) | Lizenzprüfungen serverseitig durchsetzen. |
| [REQ-M37-L1414](../requirements/MASTER-PROMPT.md#L1414) | Betreiberzugriffe auf Kundendaten begrenzen und protokollieren. |
| [REQ-M37-L1415](../requirements/MASTER-PROMPT.md#L1415) | Selbstgehostete Installationen dürfen nicht unbemerkt Geschäftsdaten an den Softwareanbieter übertragen. |
| [REQ-M37-L1416](../requirements/MASTER-PROMPT.md#L1416) | Eine abgelaufene Lizenz darf nicht zu Datenverlust führen. |
| [REQ-M37-L1417](../requirements/MASTER-PROMPT.md#L1417) | Geregelten Datenexport auch bei Vertragsbeendigung ermöglichen. |
| [REQ-M37-L1418](../requirements/MASTER-PROMPT.md#L1418) | Konfigurierbare Lizenzmodelle ohne voreilig festgelegte Verkaufspreise. |
