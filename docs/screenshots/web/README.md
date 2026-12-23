# Web-Oberfläche · echte Bildschirmaufnahmen

**23. Dezember 2026 · [Quellstand 5ce5cb2f](https://github.com/rygos/CraftOS/commit/5ce5cb2ff586e75357b412c5e4cdea5e35e03f12)**

51 echte Chromium-Aufnahmen aus einer frisch migrierten synthetischen PostgreSQL-/Kestrel-/Vite-Integration; kein Mockup und keine echten Kunden-/Personaldaten. 50 reguläre Browser-Ansichten plus ein nachgewiesener Testlabor-Monatsstand. Der [Aufnahmelauf](https://github.com/rygos/CraftOS/actions/runs/51396968555) war erfolgreich, einschließlich 87 Browser-Integrationsfällen nach Migration und zwei tatsächlichen Podman-Testlaborstarts. [Exaktes Manifest mit Viewports, Teststellen und SHA-256](manifest.json).

Die Bilder zeigen unterschiedliche synthetische Mandanten, Prozesszustände und Fenstergrößen. Eine schmale Web-Ansicht ist **nicht** das native Monteur-App-UI. Die Aufnahmen sind eine visuelle Galerie, keine Produktiv- oder Fachabnahme sämtlicher Funktionen. Klicken auf ein Bild öffnet die Originalaufnahme.

## Einrichtung und Verwaltung

[![Fortsetzbarer Assistent: Gesellschaft angelegt, Gruppen optional](02-einrichtungsassistent.png)](02-einrichtungsassistent.png)

- [Dashboard eines neuen synthetischen Mandanten](01-dashboard.png)
- [Fortsetzbarer Assistent: Gesellschaft angelegt, Gruppen optional](02-einrichtungsassistent.png)
- [Mandantenmitglieder mit Anzeigename und Benutzername statt nur ID](03-mandanten-mitglieder.png)
- [Bestehende Plattform-Benutzerverwaltung: angelegtes Konto, kein Aktivierungscode sichtbar (neue geführte Anlage #395 noch nicht abgebildet)](04-benutzer.png) · [Aktuelle Anleitung zur geführten Benutzeranlage](../../user/BENUTZER.md)
- [Gezielte persönliche Rechte, Übernahme aus Rollen](05-rollen-rechte.png)
- [Bestehender konfigurierbarer Rechenbeleg-Nummernkreis (WE, nächste 120)](06-nummernkreise.png)
- [Module, Briefkopf und Ausschnitt der zentralen Nummernkreisübersicht; nicht alle Kreise konfigurierbar](07-briefkopf.png)
- [Kontexthilfe: Unternehmensgruppen sind optional (schmale Web-Ansicht)](50-kontexthilfe-gruppen.png)

## Kunden, Artikel und Dokumente

[![Kundenstamm und Ansprechpartner](08-kunden-kontakte.png)](08-kunden-kontakte.png)

- [Kundenstamm und Ansprechpartner](08-kunden-kontakte.png)
- [Gebäude, Geschoss, Raum und frühere Objektbeziehungen](09-objekte-gebaeude.png)
- [Rechnungs- und Baustellenadresse sowie Geschäftsrollen](10-adressen-vertragspartner.png)
- [Artikelstamm mit Varianten und getrennten Nummern](11-artikel-varianten.png)
- [Preisversion und Preisverlauf (schmale Web-Ansicht)](12-artikel-verkaufspreis.png)
- [Leistungspaket: Material- und Montagezeitbedarf für zwei Sets](13-stuecklisten.png)
- [Verkaufschancen und Wiedervorlagen (schmal)](14-kundenaktivitaeten.png)
- [Dokumentablage, geprüfte Version und Wiedervorlage](15-dokumente.png)
- [Globale Kunden- und Dokumentensuche mit Texttreffern](16-suche.png)
- [Kundenliste nach synthetischer Übernahme (schmal)](17-import-dubletten.png)

## Kalkulation, Angebote, Aufträge und Rechnungen

[![Angebotsentwurf, Basis/erweitert und Auswahlberechnung](20-angebot-varianten.png)](20-angebot-varianten.png)

- [Kalkulation mit Gesamtnetto, Kosten und Marge](18-kalkulation.png)
- [GAEB-Verzeichnis mit Positionen und Änderungsstand](19-gaeb.png)
- [Angebotsentwurf, Basis/erweitert und Auswahlberechnung](20-angebot-varianten.png)
- [Angebotsvergleich zweier Versionen (schmal)](21-angebotsversionen.png)
- [Aus Annahme angelegter Auftrag AU-000001 (schmal)](22-auftrag.png)
- [Mangel in der Teilabnahme mit Verlauf (schmal)](23-abnahme-maengel.png)
- [Terminplan mit Abhängigkeit und Vertragsfrist (schmal)](24-projektplanung.png)
- [Synthetischer Rechnungsentwurf mit Empfängerprüfung und Nettosumme/Steuer/Brutto; keine echte Rechnung versandt](25-rechnung.png)
- [Projekt-Soll-Ist-Ansicht (schmal)](46-projektzeiten.png)

## Einkauf und Lager

[![Bestellentwurf mit Positionen und Nettobetrag](27-einkauf-bestellungen.png)](27-einkauf-bestellungen.png)

- [Lieferantenbewertung und Rahmenvertrag](26-lieferanten.png)
- [Bestellentwurf mit Positionen und Nettobetrag](27-einkauf-bestellungen.png)
- [Drei Stück zur Wareneingangsprüfung (schmal)](28-wareneingang.png)
- [Lagerplätze und Platzfreigabe](29-lagerplaetze.png)
- [Bedarfsermittlung mit Mindest-, Melde- und Zielbestand](30-bestandsbedarf.png)
- [Materialabgang und Rücknahme (schmal)](31-lagerbewegungen.png)
- [Materialreservierung: verfügbare und reservierte Bestände](32-materialreservierung.png)

## Personal, Planung und Zeiterfassung

[![Plantafel-Tagesansicht mit geplantem Termin](33-plantafel.png)](33-plantafel.png)

- [Plantafel-Tagesansicht mit geplantem Termin](33-plantafel.png)
- [Ressourcen-Zeitfenster-Eingabe (schmal)](34-ressourcen.png)
- [Personalverfügbarkeit im Bereitschaftstestfall; keine Dienstlücke im konkreten Bild](35-bereitschaft.png)
- [Personalverzeichnis](36-mitarbeiter.png)
- [Qualifikationsarten](37-qualifikationen.png)
- [Neutrale Personalverfügbarkeit in der Disposition](38-abwesenheiten-disposition.png)
- [Eigene Zeiten: Zeitumstellung 02:30 → 02:30 ergibt eine Stunde (schmal)](39-eigene-zeiten.png)
- [Zuordnung eigener Auftragszeiten und Abrechenbarkeit, ungeprüft (schmal)](40-auftragszeiten.png)
- [Wochenmodell-Zuordnung und Versionen](41-wochenmodell.png)
- [Tagesauswertung mit Modell und Zeitarten (schmal)](42-tagesauswertung.png)
- [Arbeitszeitbewertung Soll/Ist/+10 Minuten; die Warnung selbst liegt außerhalb des Bildes](43-arbeitszeitwarnung.png)
- [Eigene Monatszeiten nach Zeitarten (schmal)](44-monatszeiten.png)
- [Minimierte getrennte interne Übergaben an Lohn und Projekt, keine Abrechnung](45-monatsuebergabe.png)
- [Tatsächlich genehmigter synthetischer Monatsstand im Testlabor](54-labor-monatsfreigabe.png)
- [Manuelle Routenvorschau, 15 Minuten Fahrt und 10 Minuten Warten; keine automatische Buchung](47-routenvorschau.png)
- [Kalender mit zwei synthetischen Terminen (schmal), kein Nachweis echter externer Synchronisation](48-kalender.png)
- [Wirksames mobiles Zuweisungsrecht in der Verwaltung; keine Monteur-App-Ansicht](49-mobile-rechte.png)

## Selbst ausprobieren und Grenzen

- [Web-Testlabor starten (`./test.sh`)](../../operations/TESTLABOR.md). Beispiele, Anleitungen und Demo-Daten sind dort beschrieben. Nicht jede Browser-Integrationstest-Aufnahme ist ein unveränderter Testlabor-Seed.
- Im Testlabor: [Monatswerk – Monatsfreigabe](../../operations/TESTLABOR.md#monatswerk--monatsfreigabe); 120 Minuten Arbeit, 30 Minuten Fahrt, 15 Minuten Pause, 5 Minuten Lücke im Seed; echte getrennte Genehmigung in der Galerie.
- Die fünf geplanten zusätzlichen Laborbilder für PR-52 (AU-207/AU-208), Dienstabdeckung, Lager und Lieferungen wurden in diesem Lauf **nicht** aufgenommen. Die [Testlabor-Anleitung](../../operations/TESTLABOR.md) beschreibt die Szenarien; die regulären Projektzeiten-, Ressourcen-, Lager- und Wareneingangsaufnahmen oben sind andere Testzustände.
- [Android-Galerie](../mobile/README.md), tatsächliches isoliertes Aufmaß. Keine echte Anmeldung oder Synchronisation im isolierten Android-Labor behauptet.
- Reproduzierbarer optionaler Aufnahmeweg: [exakte QA-Workflowversion](https://github.com/rygos/CraftOS/blob/042948442bbb491af3cf0845f4789bee361aab12/.github/workflows/qa-392-web-gallery.yml) mit strengem Sichtbarkeits-/Artefaktfilter. Bilder vor Veröffentlichung visuell prüfen; keine automatische tägliche Aufnahme.

[Zur Übersicht](../README.md)
