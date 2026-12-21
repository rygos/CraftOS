# CraftOS · Bedienung und Gestaltung

## 1. Leitbild und Menschen

Im Büro fragt die Sachbearbeitung zuerst nach dem nächsten Vorgang. Die Betriebsleitung sieht Fristen und den Verlauf der Angebote ihrer Gesellschaft. Unterwegs erreicht die Montage eine Kundenadresse mit einer Hand. Die Administration findet Rechte beim Mandanten und persönliche Sicherheit beim Konto. Ein Portalzugang führt nur zu freigegebenen Vorgängen.

Die vom Auftraggeber gezeigte Finlytics-Übersicht gibt die Richtung vor. Links steht eine schmale gruppierte Navigation, oben eine Werkzeugleiste. Die Arbeitsfläche nutzt mehrere Spalten, leichte Linien und gut lesbare Kontraste. Drei kompakte Kennzahlen stehen neben einem Zeitvergleich. Darunter folgen die Vorgänge. CraftOS hat eine eigene Bildmarke, deutsche Beschriftungen, größere Berührungsflächen und aufgabenbezogene Daten aus dem Handwerksbetrieb. Die Finanzkennzahlen, Weltkarte und Fremdmarke aus der Vorlage entfallen.

Der bisherige Einstieg auf Stand `7eb18a3` ordnete Konto, Sitzungen, Sicherheit, Mandanten, Fachbereiche und Protokolle untereinander auf 56 rem an. Die dunkle Systemvorgabe dominierte die schmale Spalte. Die bestehenden Bausteine `Panel`, `StatusNotice`, `ActionButton`, Eingabefelder und Material-Steuerelemente bleiben der Ausgangspunkt. Alle neuen Module verwenden das folgende System.

## 2. Farben

Die Weboberfläche definiert Rollen einmal als CSS-Variablen mit dem Präfix `--craft-`. Flutter verwendet die Gegenstücke aus `CraftDesign` und dem aktiven Farbschema. Die erste Seite öffnet hell. Dunkelmodus, Profilpräferenz und Betriebssystemwahl verwenden dieselbe Rollenliste.

| Rolle | Hell | Dunkel | Einsatz |
| --- | --- | --- | --- |
| canvas | #f5f7f8 | #10171b | Arbeitsfläche |
| surface | #ffffff | #192327 | Inhalte und Navigation |
| ink | #142125 | #f1f6f5 | Überschriften, Zahlen und Text |
| muted | #56656d | #b3c2c6 | Ergänzungen und Achsen |
| border | #dde4e7 | #33454c | dekorative Begrenzungen |
| control | #77868d | #7b929a | Eingaben und Auswahlen |
| brand | #06634e | #82e4bc | Verweise, Auswahl, Markenstrich |
| accent | #c6f36b | #c6f36b | wichtigste Aktion |
| on-accent | #16291b | #16291b | Schrift auf der Akzentfläche |
| active | #eaf8d3 | #31432b | gewähltes Ziel |
| focus | #1558bd | #90caff | Tastaturfokus |
| chart, comparison | #12ce8b, #ffcb41 | #38d99f, #f8c857 | Zeitraum und Vergleich, auch in Form und Text unterscheidbar |
| neutral | #eef2f4 / #46575e | #26373e / #d8e4e6 | Prüfung |
| success | #def8eb / #085c40 | #163f34 / #9ceeca | Erfolg |
| warning | #fff3d4 / #744506 | #47391e / #ffdc8c | Frist und Warnung |
| danger | #ffe9e8 / #932c2b | #4a282c / #ffc0bb | Fehler und Verlust |

## 3. Schrift und Symbole

DM Sans Variable, lokal ausgeliefert, gefolgt von der Systemschrift. Flutter nutzt die Material-Typografie der Plattform. Texte in der Webansicht meist 15 px, Steuerelemente 14–16 px, Hinweise ab 13 px und Gruppenbezeichnungen ab 12 px. Überschriften von 17 bis 30 px, mittlere und kräftige Schnitte. Maße in rem skalieren mit der Browser-Einstellung. Zahlen in Tabellen verwenden gleich breite Ziffern. Lange Namen und Werte dürfen umbrechen. Lucide-Liniensymbole begleiten die Beschriftung. Alleinstehende Symbole besitzen einen zugänglichen Namen und eine sichtbare Erklärung bei Bedarf.

Die kompakte Typografie von Personal und Planung unterscheidet Arbeitsbereich, Panelüberschrift und Tagesmarke. Am Desktop gelten die Seitengröße aus Abschnitt 3, 17 px für das Panel, 16 px für die Tagesmarke, 15 px für den Inhalt und 14 px für Hinweise. Bis 48 rem gelten 25, 19, 17, 17 und 15 px. Die Tagesmarke führt eine Gruppe wie ein Tabellenkopf auf getönter Fläche an. Ihr kräftiger Schnitt und die Fläche halten sie auch bei gleicher Schriftgröße vom Inhalt getrennt. Das erhält Platz für mehrere Einsätze und volle Kontaktangaben im Blickfeld. Die Gruppen folgen dem Panelabstand von 16 px, in kompakter Dichte 12 px. Zwischen Tagesmarke und Liste liegen 8 px, zwischen Daten einer Buchung 3 px. Termine erhalten die normale Mindestzielgröße von 44 px. Rot markiert eine endgültige Absage. Der Fokus liegt zunächst auf der Überschrift.

## 4. Raum und Raster

Grundabstand 4 px mit Stufen 8, 12, 16, 20, 24, 32 und 40. Flächen mit 12 px und Eingaben mit 8 px Radius. Außenabstand auf schmalen Geräten 12–16 px, auf breiten Geräten 20–32 px. Arbeitsbereich maximal 100 rem. Im Web mindestens 44 CSS-Pixel hohe Bedienelemente, in Flutter 48 logische Pixel. Kompakte Darstellung reduziert Abstände zwischen Einträgen und in Gruppen. Klickziele bleiben groß.

Layout: Arbeitsfenster - Navigation und Werkzeugleiste bleiben erreichbar → [Holy Grail](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/viewport-shell/holy-grail.md). Im Arbeitsbereich liegen Kopfzeile und Inhalt in getrennten Rasterzeilen. Unter der Kopfzeile scrollt der Hauptbereich, daneben bei Bedarf die Navigation. Bis 28 rem Fensterhöhe oder 18 rem Breite scrollt die Kopfzeile mit dem Dokument.

Layout: Navigation - beschriftete Seitenleiste ab 64 rem und modaler Auszug darunter → [Sidebar](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/split-sidebar/sidebar.md). Der offene Auszug besitzt die Scrollfläche und den Fokus. Kein zweiter sichtbarer Navigationsbaum. An breiten Bildschirmen lässt sich die Leiste reduzieren.

Layout: Übersicht - Kennzahlen und Diagramm, Vorgänge und Gliederung nebeneinander → [Twelve span grid](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/twelve-span-grid.md). Die Übersicht nutzt die Scrollfläche des Hauptbereichs. Schmale Arbeitsflächen ordnen dieselben Bereiche untereinander an. Diagramme passen sich dem Platz an.

Layout: Anmeldung, Wechsel, Formulare und Detailansichten - nach Inhalt umfließende Spalten → [RAM grid](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Öffentliche Seiten scrollen mit dem Dokument, Formulare im Arbeitsbereich mit dem Hauptbereich. Breite Gruppen werden in logischer Reihenfolge einspaltig. Keine abgeschnittenen Feldnamen oder horizontalen Seitenleisten.

Layout: Lieferanten - Verzeichnis oder Profil mit Bewertung und Rahmenvertrag nebeneinander → [RAM grid](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Im schmalen Hauptbereich folgen Bewertung und Vertragsbedingungen untereinander. Die Seite hat keine weitere Scrollfläche.

Layout: Bestellungen - die Bedarfs- und Bestelllisten stehen auf breiten Arbeitsflächen nebeneinander → [RAM grid](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Mobil folgen sie aufeinander. Auf kleine Breiten wechseln die Positionszeilen in beschriftete Karten. Im Arbeitsbereich scrollt der Hauptinhalt.

Layout: [Bedarfsermittlung](docs/user/BEDARFSERMITTLUNG.md) - Saldo und Bestellvorschlag stehen im [RAM-Raster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md) nebeneinander. Darunter folgen Buchungen und Schwellenverlauf. Auf schmalen Geräten wechselt das Raster in eine Spalte. Die Liste zeigt Mengen dann mit eigenen Feldnamen je Artikel. Der Hauptbereich bleibt die einzige Scrollfläche des Inhalts. Textauswahl verwendet in beiden Modi die Markenfarbe mit der Flächenfarbe als Schrift. Bei erzwungenen Farben übernimmt das System die Auswahl.

Layout: [Lager](docs/user/LAGERSTRUKTUR.md) - ab 64 rem Arbeitsbreite stehen die Plätze links und die Bestände rechts im [Raster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Auf kleineren Flächen folgen die Bestände dem Platzfilter. Der Hauptbereich bleibt die einzige Scrollfläche. Am Artikel stehen eigener Bestand und Lieferantenware getrennt über der Buchungsliste.

Layout: [Bewegungsjournal](docs/user/BESTANDSBEWEGUNGEN.md) - die Filter für Kennzeichen und Auftrag stehen über dem Verlauf. Zusammengehörige Buchungen verwenden die Kombination aus Lagerkürzel und laufender Nummer. Auf kleinen Bildschirmen wird jede Zeile zur beschrifteten Karte. Für den Lagerwert stehen Stichtag, Mengen und Nettowerte über den zugehörigen Zugängen. Fehlende Einstandspreise werden textlich ausgewiesen.

Layout: [DATANORM](docs/user/DATANORM.md) - Lieferant, Hersteller und Artikelgruppe stehen neben der Preisliste und ihren Konditionen. Bei schmalem Platz folgen die Felder untereinander. Der Hauptbereich scrollt. Die Vorschau zeigt je Artikel die Preisbasis, den Rabatt und den Nettopreis pro Einheit. Unter 42 rem erscheinen beschriftete Karten. Das Fehlerprotokoll springt zur betroffenen Eingabe und lässt sich als Text speichern.

Layout: [Nachfüllvorschläge](docs/user/NACHFUELLUNG.md) - bei Fahrzeugen und Baustellen steht der Bedarf über dem Platzfilter und gilt für das ganze Lager. Die Liste lässt sich einklappen. Ihre Zeilen werden auf kleinen Bildschirmen zu beschrifteten Karten. Das [Formularraster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md) stellt Quelle und Ziel nebeneinander oder auf schmalen Flächen nacheinander dar. Die Mengen stehen über der Platzwahl. Es scrollt nur der Hauptinhalt.

Layout: [Inventur](docs/user/INVENTUR.md) - der Hauptbereich scrollt. Auf die Filter für offene und abgeschlossene Zählungen folgt die Liste je Platz. Bei geringer Breite wechseln ihre Zeilen und die des Verlaufs zu beschrifteten Karten. Platzwahl, Scanner und Code stehen vor dem [Formularraster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md) für Kennzeichen, Menge und Grund. Auf dem Telefon liegen die Felder untereinander. Im Detail folgen auf Soll, Ist und Differenz die erlaubten Aktionen und der Verlauf. Eine Freigabe zeigt vor der Buchung die Auswirkung am Platz.

Layout: [Wareneingang](docs/user/WARENEINGANG.md) und [Retouren](docs/user/RETOUREN.md) - der Hauptbereich scrollt. Auf breiten Flächen stehen Eingänge und Liefertermin nebeneinander, mobil untereinander. Von der Lieferscheinzeile geht es zur Mengenübersicht und zur Reklamationsliste. Ihre Tabelle wird bei geringer Breite zu beschrifteten Karten. Im Vorgang stehen Grund, Menge und erlaubte Entscheidung vor dem Verlauf. Die Formulare nutzen dasselbe [adaptive Raster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md) wie der Einkauf. Bezugsdaten und Buchungswirkung stehen vor der Bestätigung.

Layout: [Rechnungsabgleich](docs/user/RECHNUNGSABGLEICH.md) - die Positionen stehen auf breiten Flächen in einer Tabelle mit Bestell-, Liefer- und Rechnungsdaten. Auf kleinen Geräten zeigt eine Karte pro Position dieselben beschrifteten Werte. Die Projektzuordnung verwendet das [Formularraster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Die Bestätigung folgt der Zuordnung im Hauptinhalt, der die einzige Scrollfläche bleibt.

## 5. Ansichten und Bausteine

| Ansicht | Primäraktion | Inhalte in Lesereihenfolge | Bewusst weggelassen |
| --- | --- | --- | --- |
| System | Verbindung erneut prüfen | System-API, erreichbarer Zustand mit Version, Weg zur Anmeldung | interne Serverantworten |
| Anmeldung | Anmelden | Benutzername, Passwort, Gerätename und gegebenenfalls App-Code. Alternative Wege über Passkey, Firmenkonto, Aktivierung, Wiederherstellung oder lokalen Zugang | Erinnern von Geheimnissen |
| Mandantenauswahl | Mandant öffnen, bei leerer Liste anlegen | Name und unterscheidbare Kennung, Zugang und Profil, neuer Mandantenname | technische Kennung als alleinige Bezeichnung, automatische Wahl eines fremden Kontexts |
| Kopf und Navigation | Bereich öffnen | Mandant, gruppierte Ziele, globale Suche und persönliches Menü mit Profil, Modus und Abmeldung | nicht freigegebene oder geplante Ziele |
| Übersicht | zum nächsten Vorgang | persönliche Wiedervorlagen und Fristen, Angebotsentwicklung der gewählten Gesellschaft, Kundenbestand und Angebote mit Fassung und Gültigkeit | erfundene Umsätze, Geodaten und leere Musterdiagramme |
| Suche | Suchen | Suchbegriff, Bereiche, Trefferzahl und anklickbare Treffer mit Herkunft | Suchverlauf auf dem Gerät |
| Stammdaten | Datensatz öffnen | Suchfelder und Filter, gefundene Nummern und Bezeichnungen, Detailansicht mit Bearbeitung und Unterbereichen | Aktionsleisten für andere Datensätze |
| Bestellungen | Bedarf erfassen oder Auswahl bestellen | Gesellschaft, offene Bedarfe, Bestellakten mit Fassung, Preis, Freigabe und Versandstand | Außenversand, Zugangsbuchung und Rechnung |
| Bedarfsermittlung | Lagerartikel einrichten oder ermittelten Bedarf vorbereiten | Gesellschaft und angewandtes Lager, Kennzahlen für die geladenen Positionen, Artikel und Bestände, Rechenweg, Schwellen und Bewegungen | Preise ohne Einkaufsrecht, automatische Bestellfreigabe und Versand |
| Lager | Lager anlegen oder Bestand am Platz buchen | Niederlassung und Zuordnung, Plätze, eigener und fremder Bestand, Sicherheitsinformation und Änderungen | Lieferantendaten ohne Leserecht, Gleichsetzung von Platzfreigabe und Stofffreigabe |
| Wareneingang | Termin und Eingänge der Bestellposition prüfen | Offene Menge, Liefertermin, Lieferscheinzeile, Platz, Prüfung und Übernahme | Automatischer Lagerzugang und Zahlung |
| Retouren | Reklamation zur Lieferscheinzeile erfassen oder den nächsten erlaubten Schritt prüfen | Beleg, Platz, Mengen, Reklamationsgrund, Rücksendung und Verlauf mit gesonderter Gutschrift | Außenversand, eigener Freigabeschritt der erfassenden Person und Zahlung |
| Nachfüllung | Quelle und Ziel prüfen und die Umlagerung bestätigen | Artikel, verfügbarer Bestand, Soll, Fehlmenge und Vorschlag mit freiem Quellplatz und zulässigem Zielplatz | Automatische Buchung, Lieferantenbestand und unberechtigte Quelllager |
| Inventur | Artikel zählen oder als zweite Person die Differenz prüfen | Lagerplatz, Code, Artikel und Zählmenge. Nach dem Speichern Differenz, gegebenenfalls Nachzählung, Entscheidung und Sprung ins Journal | Sollvorgabe beim ersten Zählen, Bilder im Serverprotokoll, eigene Freigabe und automatische Buchung |
| Bewegungsjournal und Lagerwert | Auftrag zurückverfolgen, Ware umlagern oder Rest zurücknehmen | Kennzeichen, Quell- und Zielplatz, Bezugsbuchung und Teilmengen. Unter Lagerwert zusätzlich Stichtag, offene Mengen und Preisverlauf | Fremde Lager, Aufträge oder Preise ohne Leserecht, Gleichsetzung fehlender Preise mit null |
| Lieferanten | Lieferant anlegen, im Formular speichern | Verzeichnis mit Suche, Profil mit Gesellschaft und Bestelldatum, Bewertung und Vertrag | Rabatte ohne Freigabe und branchenfremde Vergleichswerte |
| Kalkulation und Angebote | aktuellen Schritt speichern | Gesellschaft, Kosten oder Varianten mit Positionen und Summen, Verlauf, Vergleich und PDF | fiktive Freigabe und Platzhalterbeträge |
| Ablage und Vorlagen | Dokument öffnen | Filter oder Gesellschaft, Dokument mit Version und Prüfstatus, erlaubte Aktionen | Dateien ohne Leserecht |
| Datenaustausch | Vorschau prüfen | Quelle, Zuordnung, Prüfergebnis und Bestätigung | Import ohne Vorschau |
| DATANORM | Preisliste prüfen, danach Übernahme bestätigen | Verzeichnisse, Datei, Gültigkeit, Konditionen, durchsuchbare Vorschau oder Fehlerprotokoll, Sprung zum Artikel | Automatische Preisübernahme und Überschreiben des Artikelstamms |
| Organisation und Einrichtung | aktuellen Schritt sichern | Gesellschaften und Gruppen, Niederlassungen und Teams, Konfiguration und Assistent | Schritte außerhalb des Rechtskontexts |
| Verwaltung | Änderung speichern | Mandantenname, Mitglieder und Rollen, Zugänge, Netzregeln und getrennte Protokolle | technische Administration auf der Startseite |
| Persönlicher Bereich | gewählte Änderung bestätigen | Profil, Darstellungswahl, Kontoverwaltung, Faktoren, Sitzungen, Portal, Auskunft und Löschvorgang je Zugang | Geheimnisse in Statusmeldungen |

Wiederkehrende Bausteine sind der gemeinsame Rahmen, Beschriftung mit Symbol, Ansichtsüberschrift mit kontextbezogenen Aktionen, benannte Gruppe, Suchleiste, Liste mit Detailansicht, Statusmeldung und beschriftete Eingabe. Eigene Statusfarben oder eine eigene Seitenleiste je Modul sind ausgeschlossen.

### Umsetzung für alle Arbeitsbereiche

- Fachbereiche werden im [gemeinsamen Rahmen](apps/web/src/Shell.tsx) geöffnet. Der Name der Ansicht und die wichtigsten Aktionen stehen im Kopf. Zulässige Wege hängen von Sitzung, Mitgliedschaft und konkreten Rechten ab.
- Die [gemeinsamen Bausteine](apps/web/src/design.tsx) stellen Überschrift, Erklärung, Symbol und Aktionen mit `Panel` bereit. `Tag` benennt den Zustand auch in Textform. `EmptyState` erklärt eine leere Liste. `Launcher` öffnet eine Verwaltungseinstellung und ordnet deren Kurzbeschreibung dem Auslöser zu.
- Für mehrspaltige Verzeichnisse ist [RecordTable](apps/web/src/RecordTable.tsx) vorgesehen. Gebraucht werden eine Tabellenbezeichnung, Spaltentitel und ein stabiler Schlüssel je Zeile. Die erste Spalte kennzeichnet den Datensatz. Bei maximal 42 rem verfügbarer Tabellenbreite sind Beschriftung und Wert unter jedem Datensatz lesbar. Die Daten und Bedienelemente stehen im Dokument nur einmal.
- [Arbeitsflächen und Formulare](apps/web/src/workspaces.css) verwenden `work-pair` für zwei inhaltlich verbundene Bereiche und `workspace-stack` für die vertikale Abfolge. Zusammengehörige Felder erhalten gemeinsame Bezeichnungen. Lange Bezeichner dürfen umbrechen. Versionsvergleiche zeigen Alt und Neu in Leserichtung mit genauer Betragsdifferenz.
- Eine Suche innerhalb eines Formulars darf bestehende Auswahlen nicht zurücksetzen. Im Rechteeditor bleiben auch aktuell ausgeblendete Werte Bestandteil des zu speichernden Formulars. Ein Speicherfehler außerhalb des sichtbaren Ausschnitts erhält den Fokus.

### Verhalten bei Änderungen

| Zustand und Auslöser | Sichtbar | Nächste Aktion | Anfragen | Nie zeigen | Übergang |
| --- | --- | --- | --- | --- | --- |
| unbekannt, Seite öffnet | Anmeldung oder laufende technische Prüfung | anmelden oder warten | öffentliche Systemprüfung nur auf der Statusseite | letzte Sitzung oder Beispielwerte | bereit oder Fehler |
| Anmeldung läuft | Wartehinweis und gesperrte Aktion | Antwort abwarten | gewählter Anmeldeweg, Profil und eigene Zugehörigkeiten | Klartext-Geheimnis | Auswahl oder Fehler |
| keine Zugehörigkeit | Angebot zur Anlage und persönliche Bereiche | anlegen oder aktualisieren | keine Fachdaten | fremde Namen | Mandant gewählt |
| Auswahl oder Wechsel | neue Auswahl, Ladehinweis | Auswahl abschließen | Mitgliedschaft und Berechtigungen | vorherige Detailansicht | Übersicht oder Hinweis |
| Daten werden geladen | benannte Warteanzeige | abwarten | nur erlaubte Module | Zwischenwert null als Ergebnis | Daten, leer oder Fehler |
| bereit | erlaubte Zahlen, Zeitraum, Aktionen | Zeitraum oder Datensatz wählen | Details erst beim Öffnen | verborgene Felder | Arbeitsbereich |
| leer | Erklärung und passender Einstieg | Stammdaten oder Einrichtung öffnen | keine Wiederholungsschleife | erdachte Werte | Arbeitsbereich |
| kein Zugriff oder Entzug | Hinweis und gültige Navigation | Zugehörigkeiten aktualisieren | erneute Serverprüfung | Daten des abgewiesenen Bereichs | Auswahl |
| offline oder Fehler | verständlicher Hinweis | erneut versuchen | erst auf Anforderung | ungeprüfte Bestätigung | erneuter Abruf |
| Speicherung läuft oder Versionskonflikt | gesperrte Aktion oder Korrekturhinweis | abwarten oder Stand laden | genau die angeforderte Änderung | automatische Wiederholung | Ergebnis oder Eingabe |
| Farbschema gewechselt | wirksame Wahl mit Schalterzustand | weiterarbeiten | bei Anmeldung Profiländerung mit Version | alte Profildaten nach Kontowechsel | gleiche Ansicht |
| Navigation geöffnet | Ziele, Schließen und aktueller Bereich | wählen, Schließen oder Escape | keine bis zur Auswahl | Fokus hinter dem Dialog | Fokus zum Ziel oder Auslöser |
| Sitzungsende, Ablauf oder erneuter Aufruf | leere Anmeldung | neu anmelden | bei aktiver Abmeldung Sitzung beenden | letzter Mandant und Vorgänge | Anmeldung |

### Lieferanten im Einkauf

Das Verzeichnis verwendet wie der Kundenstamm die gemeinsame Datentabelle. Die Nummer ist zugleich der Lieferantenschlüssel im Katalog. Im Profil stehen Name, Anschrift, Kontaktperson, Telefon, E-Mail, Sperrstatus und die ungekürzte Nummer. Der Verlauf zeigt frühere Fassungen mit Änderungsgrund. Die Artikelsuche führt über die Lieferantenartikelnummer zu interner Nummer, Name und verfügbaren Varianten.

Gesellschaft und Bestelldatum gelten zusammen. Die Bewertung zeigt Datum, Mittelwert, Qualität, Termintreue und Service mit Zahlen und Balken sowie die Begründung. Der Vertrag nennt Referenz, Laufzeit, Rabatt und Sonderkonditionen. Eine aufgehobene Fassung darf auch bei Rückdatierung keine ältere Fassung reaktivieren.

| Zustand und Auslöser | Sichtbar | Nächste Aktion | Anfragen | Nie zeigen | Übergang |
| --- | --- | --- | --- | --- | --- |
| Öffnen | Wartehinweis | warten | Verzeichnis mit Rechten | alte Auswahl | Treffer oder Fehler |
| Keine Treffer | Suchbegriff, Hinweis | Suche ändern oder bei Recht anlegen | Suche oder Anlage | erfundene Lieferanten | Treffer oder Profil |
| Treffer | Tabelle mit Nummer, Name, Ort und Status | öffnen oder weitere laden | Profil oder nächste Seite | Daten anderer Mandanten | Profil oder Treffer |
| Ohne Gesellschaft | Stammdaten und Hinweis | Stammdaten prüfen | nur Stammdaten | Vertrag und Bewertung | Profil oder Liste |
| Profil | Stichtag, erlaubte Bewertung und Konditionen, Kontakt | Datum oder Gesellschaft wechseln, bei Recht bearbeiten | erneuter Profilabruf | Konditionen bei fehlendem Leserecht oder für abweichende Auswahl | Profil oder Formular |
| Gesperrt oder außerhalb der Laufzeit | Sperre oder Hinweis auf fehlende Konditionen | Verlauf prüfen | keine | anwendbarer Rabatt | Profil |
| Bearbeitung | benannte Felder und Abbrechen | speichern | genau eine Änderung, dann erneuter Abruf | parallele Aktion | gespeicherte Fassung oder Eingabefehler |
| Konflikt oder Verbindungsfehler | Hinweis, Eingaben bleiben bei fehlender Bestätigung | prüfen und neu laden | kein automatisches Wiederholen | ungeprüfte Erfolgsmeldung | Profil oder Formular |
| Zugang entzogen | Fehlermeldung im Rahmen | Zugang neu wählen | keine weitere Fachabfrage | vorheriges Profil | Mandantenauswahl |

### Rechnungen im Einkauf abgleichen

Die Sachbearbeitung braucht vor der Bestätigung drei Antworten. Passen Rechnung und Bestellung zusammen? Welche geprüften Lieferungen decken die Menge? Welcher Auftrag trägt den Projektanteil? Die Ansicht nutzt die Belege und den Soll-Ist-Vergleich des bestehenden Dashboards. Sie zeigt weder Kontoverbindung noch eine Aktion zum Bezahlen.

| Zustand | Anzeige | Primäraktion | Ergebnis |
| --- | --- | --- | --- |
| Eingang ohne Übergabe | Leere Liste mit Hinweis | Aktualisieren | Nur übergebene Eingänge der gewählten Gesellschaft |
| Liste | Bestellnummer, Lieferant und Rechnungsnummer | Abgleichen | Der Fokus wechselt zur gewählten Rechnung |
| Öffnen oder Speichern | Auftrag bleibt erkennbar, Eingaben und Folgeaktionen gesperrt | Warten | Antwort oder verständliche Fehlermeldung im Arbeitsbereich |
| Abweichung | Betroffene Zeile, Sollbetrag, Istbetrag und Klärungshinweis | Erneut prüfen | Keine Kostenübernahme |
| Übereinstimmung | Positionen mit Lieferscheinen und Kontierung | Abgleich bestätigen | Zuordnung und Projektkosten einmalig erfassen |
| Übernahme unterbrochen | Bereits erfasste und offene Anteile getrennt | Übernahme fortsetzen | Offene Anteile nachholen |
| Bestätigt | Zeitpunkt, Auftrag und Stand der Kostenfreigabe | Zurück zur Liste | Projektquelle in „Soll und Ist“ wiederfinden |
| Fehler | Letzte bestätigte Daten und Meldung, keine automatische Wiederholung | Erneut prüfen | Den aktuellen Stand der Belege laden |
| Lesekonto | Nur freigegebene Belege und Zustände | Zurück zur Liste | Keine Schreibaktion |


### Bestellungen im Einkauf

Die Arbeitsliste zeigt offene Bedarfe und bisherige Bestellungen der gewählten Gesellschaft. Die erste Auswahl legt einen Lieferanten fest. Die Bestellakte nennt zuerst Status, Lieferant, Nettowert und nächste Aktion. Danach folgen Positionen mit Menge, Einheit, Preis, Wunschtermin und Herkunft. Der Verlauf führt Freigabe und Lieferantenantwort zur jeweiligen Fassung. Der elektronische Testversand bleibt als solcher erkennbar.

Die [Lieferantendienste](docs/user/LIEFERANTENDIENSTE.md) verwenden das Raster des Artikelstamms. Die sechs Schaltflächen stehen je nach Platz in sechs, drei, zwei oder einer Spalte. Ein Häkchen und eine getönte Fläche markieren den aktiven Dienst auch auf schmalen Geräten. Datenblatt und Explosionszeichnung stehen nebeneinander oder folgen einander. Darunter verbindet die Positionsnummer die Zeichnung mit der Ersatzteilliste. Auf schmalen Flächen sind Seitentitel 25 px, Abschnittstitel 20 px, Dokumentüberschriften, Daten und Eingaben 17 px und ergänzende Beschriftungen 15 px groß. Die Positionsprüfung übernimmt bei einer gültigen Rückgabe die Hauptaktion. Ein erneuter Abruf hält die Bedienposition, leert den Prüfhaken und lässt Lager sowie Termin stehen. Farbwechsel, Auswahl und hoher Kontrast folgen dem Dashboard.

Bei der [Preisabfrage](docs/user/PREISABFRAGE.md) stehen Artikel und Menge auf breiten Flächen neben den Lieferanten. Auf schmalen Flächen folgen erst die Auswahl und dann die Beträge mit eigenen Feldnamen je Lieferant. Die schmale Ansicht behält den Seitentitel mit 22 px. Die Überschriften der Preisabfrage sind 20 px, Beträge und Eingaben 17 px und ergänzende Beschriftungen 15 px groß. Zwischen den anklickbaren Lieferanten und Suchtreffern bleiben mindestens 8 px Abstand. Die Zusammenfassung nennt den günstigsten Gesamtpreis für die vollständige Menge. Text kennzeichnet Teilmengen und Fehler auch ohne Farbe. Ein erneuter Abruf hält den Platz des Vergleichs frei, während die neuen Antworten eintreffen. Bei unterbrochener Verbindung erscheint der Hinweis direkt unter der Auswahl. Die Abrufschaltfläche bleibt erreichbar.

Layout: Im [IDS-Warenkorb](docs/user/IDS-CONNECT.md) stehen Lieferant, Gesellschaft und Ablaufzeit vor der Prüfung. Die beiden Positionen im lokalen Testshop stehen auf breiten Flächen nebeneinander und auf schmalen untereinander. Bei der Prüfung folgen auf die Gegenüberstellung von Shopartikel und Artikelstamm Menge, Preisbasis und Betrag. Die mobile Karte beschriftet die Werte einzeln. Der Bereich für die Übernahme erscheint erst bei geklärten Positionen. Der Hauptinhalt bleibt die Scrollfläche.

| Zustand und Auslöser | Sichtbar | Nächste Aktion | Anfragen | Nie zeigen | Übergang |
| --- | --- | --- | --- | --- | --- |
| Öffnen | erlaubte Gesellschaften, Datum | Gesellschaft auswählen | Rechte, Listen | fremde Gesellschaft | Arbeitsliste |
| Leere Liste | Hinweis zu Bedarf und Bestellung | Bedarf erfassen | Lieferant und ggf. Projekt | Musterwerte | Erfassung |
| Bedarf erfassen | Lieferant, Artikelnummer, Preis, Termin, Lager oder Projekt, ggf. Planposition | prüfen und übernehmen | Artikel und Plan am Server prüfen | freie Menge als freigegebene Planmenge | offener Bedarf |
| Lieferantendienste | Artikel, Bezugsquelle und Testkennzeichnung | Daten abrufen | Dienst, ggf. Variante und Testfall | Zugangsdaten, ungeprüfte Übernahme | Produktunterlagen, Auskunft oder Positionsprüfung |
| Positionsprüfung | Herkunft, Referenz, Menge und Nettobetrag | Bedarfe übernehmen | Lager und Termin ergänzen und Prüfung bestätigen | automatische Bestellung | offener Bedarf |
| Preisabfrage | offener Bedarf oder Suche mit Vorschlägen | Artikel wählen | ab zwei Zeichen suchen, leere Suche manuell starten | fremde Gesellschaft | Lieferantenauswahl |
| Lieferantenauswahl | Menge, Einheit, Bezugsnummern und fehlende Zugänge | bis zu acht Anbieter auswählen | Auswahl allein fragt keinen Lieferanten an | Zugangsdaten | Abruf |
| Abruf | Fortschritt und Abbruch, Fokus bleibt am Auslöser | abbrechen oder warten | eine getrennte Anfrage je Lieferant | bisherige Angebote | Vergleich oder erneuter Abruf |
| Vergleich | Preisbasis, Gesamtpreis, Deckung, Quelle und Datenstand | neu abrufen oder zur Arbeitsliste | kein automatischer Abruf | alte Werte nach Fehler oder Ablauf | erneuter Abruf oder Arbeitsliste |
| IDS-Warenkorb | Lieferant, Ablaufzeit und Shop | zurückgeben oder abrufen | Sitzung starten und Rückgabe prüfen | externe Zugangsdaten | Warenkorbprüfung |
| Warenkorbprüfung | Artikel, Einheit, Preisbasis, Zuordnung und Sperrgründe | erneut prüfen oder Ziel angeben und bestätigen | alle Positionen gemeinsam übernehmen | Bestellung ohne gesonderte Auswahl | offene Bedarfe |
| Sitzung beenden | Warnung und farblich hervorgehobene Aktion zum Verwerfen | zurück zum Warenkorb oder verwerfen | erst nach Bestätigung verwerfen | stiller Datenverlust | bisheriger Warenkorb oder Lieferantenauswahl |
| Auswahl | gewählte Bedarfe eines Lieferanten | Bestellung vorbereiten | eine Bestellung mit Ursprungspositionen | doppelte Auswahl | Entwurf |
| Entwurf oder neue Fassung | Rabatt, Betrag, Bestelldatum und Freigabegrenze | freigeben, ändern oder zurück | gewählte Aktion je Fassung | Versand | Freigabe oder neue Fassung |
| Freigegeben | bestätigte Fassung, Testempfänger | Testversand bestätigen | einmal übermitteln | echter Versand | gesendet oder unklar |
| Unklar | Referenz und Erklärung | Eingang abgleichen | Testpostfach lesen | erneuter Versand | gesendet |
| Gesendet | Sendebeleg und Testantwort | Rückmeldung erfassen | Antwort für Fassung und Referenz | fremde Bestätigung | bestätigt oder abgelehnt |
| Fehler | Ursache, sichere nächste Aktion | prüfen, anschließend bewusst wiederholen | kein automatisches Wiederholen | unbestätigter Erfolg | aktueller Stand |
| Rechte entzogen oder Mandant gewechselt | Wechsel oder Hinweis | neu auswählen | neue Berechtigungen prüfen | vorherige Auswahl | Arbeitsliste |

### Mitarbeiterstamm

Layout: Ressourcen - Gesellschaft und Zeitfenster stehen vor der Verfügbarkeit. Fahrzeug, Werkzeug und weitere Kapazitäten zeigen eine Zahl und einen Belegungsbalken. Die Personalzeilen benennen Person, Tätigkeit, Team und Verfügbarkeit. Zwei [Spalten im Raster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md) stellen Bestand und verfügbare Personen gegenüber. Auf kleineren Geräten stehen die Listen untereinander, darunter die Buchungen. Die Eingabe wechselt in ein eigenes Formular im Hauptbereich. Der Hauptbereich bleibt die einzige Scrollfläche.

Die Disposition wählt zuerst Gesellschaft und Zeitraum, prüft die tatsächliche Belegung und plant dann die benötigten Einheiten und Personen. Die Hauptaktionen heißen **Einsatz planen**, **Zeiten prüfen** und nach Auswahl **Einsatz buchen**. Wetter, Tätigkeit und Bedarfe sind Bedingungen. Die Bestätigung zeigt Personen, Einheiten, Standort und Zeitpunkt. Panel, ActionButton, Tag, EmptyState sowie die gemeinsame Rückmeldung verwenden die vorhandenen Zustände für Licht, Dunkel, Fokus, Fortschritt, Druck und reduzierte Bewegung. Freigaben kennzeichnen Auswahl durch Häkchen und Tönung. Der Testbetrieb holt kein Livewetter. Dekorative Kacheln und schwebende Bedienelemente entfallen.

| Zustand und Auslöser | Sichtbar | Nächste Aktion | Anfragen | Nie zeigen | Übergang |
| --- | --- | --- | --- | --- | --- |
| Aufruf oder Gesellschaft wechseln | Zugriff und Auswahl | Gesellschaft wählen | Rechte und aktuelles Fenster | alte Gesellschaft als neue | geladene Auslastung |
| Keine Freigabe oder kein Mandat | Navigation oder Leerzustand | Zugang wechseln | Rechte | frühere Personendaten | Kontext neu öffnen |
| Kapazität ansehen | Uhrzeit, Bestand, Personen und Buchungen | Zeit ändern, filtern oder planen | beim Laden oder Anzeigen | ausgeblendete Fremdaufträge | aktuelle oder leere Liste |
| Keine Einheiten oder Treffer | Hinweis | Suchbegriff löschen oder Bestand anlegen | keine | erfundene Belegung | Liste oder Erfassung |
| Fahrzeug, Werkzeug oder Freigabe | Art, Menge, Gesellschaften mit Häkchen | Änderung speichern oder abbrechen | eine Änderung | Freigabe an Unberechtigte | Ergebnis oder Fehler |
| Testwetter | Ort, Uhrzeit und lokale Werte | speichern oder abbrechen | ein Bericht | Echtwetter | Ergebnis oder Fehler |
| Planung | Verantwortung, Zeitraum, Bedarf und Bedingungen | Zeiten prüfen | eine Vorschau | vorzeitige Reservierung | passend oder ausgeschlossen |
| Vorschläge prüfen | freie Zeitfenster und Ausschlussgründe | auswählen oder Eingaben prüfen | keine | unbekanntes Wetter als geeignet | Bestätigung oder Bearbeitung |
| Verbindlich buchen | Zusammenfassung und Fortschritt | warten | eine Anfrage mit Wiederholschutz | Doppelbuchung | Ergebnis oder Konflikt |
| Konflikt oder unterbrochene Verbindung | Erklärung und erhaltener Entwurf | neu prüfen oder Stand laden | auf Wunsch | vorgetäuschter Erfolg | Prüfung oder Übersicht |
| Gespeichert | bestätigte Änderung | Auslastung öffnen | neuer Stand | ungeprüfte Buchung | aktualisierte Kapazitäten |

Layout: Plantafel - Im Hauptbereich stehen die Ansichtswechsel und Standortfilter über dem [Tages- und Wochenraster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Am breiten Bildschirm zeigt die Woche sieben Spalten, der Monat dieselben Wochentage in mehreren Zeilen. Auf schmalen Geräten werden die Tage untereinander gelesen. Die Tagesansicht ordnet Termine in Stundenzeilen ein. Der Hauptbereich bleibt die einzige Scrollfläche.

Die Disposition findet eine Belegung über Person, Titel oder Standort und verschiebt sie nach Prüfung. Sichtbar sind Gesellschaft, Zeitraum, Ansicht, Datum, Einsatzort, Trefferanzahl, Beginn und Ende, Person, Heimatort, Ziel und Status. Das Hauptziel ist **Verschiebung speichern**. Grundlage sind `Panel`, `ActionButton`, `Tag`, `EmptyState` und die gemeinsame Rückmeldung. Beim Ziehen markiert ein Umriss das Ziel. Quelle und Raster bleiben an ihrem Platz. Erst das Ablegen öffnet die Vorschau. Ein Klick, Tippen oder die Eingabetaste führt zur gleichen Eingabe. Die Ansicht wechselt ohne Bewegung der Termine. Farbübergänge entfallen bei reduzierter Bewegung.

| Zustand und Auslöser | Sichtbar | Nächste Aktion | Anfragen | Nie zeigen | Übergang |
| --- | --- | --- | --- | --- | --- |
| Öffnen | Gesellschaftswahl oder Fortschritt | Gesellschaft wählen | Kalenderrechte und Zeitraum | fremde Standorte | verfügbare Tage oder Hinweis |
| Keine Gesellschaft oder keine Rechte | verfügbare Navigation | Kontext ändern | Zugriffsprüfung | Termine des letzten Kontexts | Auswahl |
| Geladen | Tag, Woche oder Monat mit Zeiten und Orten | suchen, filtern oder Termin wählen | Zeitraum bei Wechsel | private Details Dritter | Treffer oder leere Ansicht |
| Keine Treffer | Zeitraum mit Hinweis | Auswahl löschen oder Tag wechseln | nur bei Zeitwechsel | falsche Belegung | aktuelle Auswahl |
| Ziehen | Quelle und Zielmarkierung | ablegen oder abbrechen | keine | vorgetäuschte Buchung | Vorschau oder Tafel |
| Verschiebung | bisherige Zeit und Ziel, neue Zeit und Ziel | prüfen und bestätigen oder abbrechen | keine | Freigabe privater oder gesperrter Termine | Tafel oder Prüfung |
| Bestätigen | Fortschritt und gewählte Eingabe | warten | eine versionierte Änderung | doppelte Buchung | Erfolg oder Konflikt |
| Gespeichert | neuer Termin und Ort | zur Plantafel | neuer Zeitraum | veraltete Vorschau | aktuelle Belegung |
| Konflikt | Hinweis und neu geladene Belegung | erneut prüfen | betroffener Zeitraum | überschriebenes Update | Tafel |
| Antwort fehlt | Warnung und erhaltene Eingabe | neu laden | erneuter Abruf auf Wunsch | unbestätigter Erfolg | geprüfter Stand |

Layout: Kalender - Zeitraum, Kalender und neue Termine vor den nach Tagen gruppierten Einträgen. Zeit, Anlass und Aktionen stehen in drei Spalten des [RAM-Rasters](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Mobil stehen sie in Lesereihenfolge untereinander. Private Zeiten anderer bleiben namenlos als „Belegt“ erkennbar. Eine Absage verlangt eine zweite Entscheidung. Nach dem Speichern zeigt der Kalender das betroffene Datum, die lokale Uhrzeit und gegebenenfalls das Ergebnis im Testpostfach.

Die Einsatzleitung prüft Zeit und Belegung, bevor sie einen [Termin](docs/user/KALENDER.md) zusagt. Im eigenen Kalender lässt sich Zeit privat sperren. `Panel`, `ActionButton`, `Tag`, `EmptyState` und die Rückmeldung der Anwendung bilden die Ansicht. Zum Termin gehören Titel, Kalender, Einsatzort, Status, Datum, Beginn, Dauer, Zeitzone, Wiederholung und gegebenenfalls Sichtbarkeit, Kunde, Kontakt und Versand.

| Zustand und Auslöser | Sichtbar | Nächste Aktion | Anfragen | Nie zeigen | Übergang |
| --- | --- | --- | --- | --- | --- |
| Öffnen | Gesellschaftswahl oder Fortschritt | Gesellschaft wählen | Rechte und Termine | fremder Kontext | Liste oder Zugangsfehler |
| Leerer Zeitraum | Hinweis und Datumswahl | Tag oder Kalender wechseln | Terminliste | erfundene Buchung | neuer Zeitraum |
| Geladen | Termine nach Tag mit Zeit und Ort, Privatbelegung ohne Inhalt | filtern oder Termin anlegen | beim Zeitwechsel neue Liste | verdeckte Personendetails | Liste oder Eingabe |
| Entwurf | Pflichtfelder, Zeitzone und optionale Serienregel | eingeben oder abbrechen | noch keine Buchung | angenommene Verfügbarkeit | Prüfung oder Liste |
| Kundenbezug | Testpostfach oder deaktivierter Kanal, Kontaktwahl | Kunde suchen und Kontakt bestimmen | Kunden und Details | externe Zustellzusage | Treffer, leer oder Suchfehler |
| Absage | einzelner Termin und Warnung | beibehalten oder bestätigen | erst bei Bestätigung eine Änderung | Löschung der ganzen Serie | Liste oder Prüfung |
| Speichern | Eingabe und Fortschritt | warten | eine versionierte Änderung oder Serienanlage | doppelte Anforderung | Ergebnis oder Fehler |
| Bestätigt | betroffener Zeitraum und Versandstatus | im Kalender anzeigen | Terminliste nach Aktion | vergangene Daten als Erfolg | neuer Stand |
| Belegt oder Antwort fehlt | Fehlermeldung und erhaltene Eingabe | Zeit korrigieren oder neu laden | erneuter Abruf auf Wunsch | falscher Speichererfolg | Eingabe oder aktueller Stand |
| Zugang entfällt | Hinweis und verfügbare Navigation | Kontext neu öffnen | Rechte prüfen | alte Belegung | neue Auswahl |

Layout: Mitarbeitende finden und zuordnen - Die Gesellschaft, die Anzahl aktiver und inaktiver Personen sowie die Suche stehen über dem Verzeichnis. Die Eingaben zum Einsatzbereich folgen im [RAM-Raster](https://raw.githubusercontent.com/changeroa/StyleGallery/main/patterns/grid-repetition/ram-grid.md). Der Hauptbereich bleibt die Scrollfläche. Schmale Ansichten verwenden beschriftete Karten und ordnen die Eingaben untereinander. Keine zweite Liste oder horizontale Seitenbewegung. Im Bereich Personal und Planung verwenden schmale Ansichten bis 48 rem Breite 17 px für Werte und Fließtext, 15 px für Hinweise und Beschriftungen sowie 25 und 19 px für die Überschriften. Größen bleiben über rem skalierbar.

| Zustand und Auslöser | Sichtbar | Nächste Aktion | Anfragen | Nie zeigen | Übergang |
| --- | --- | --- | --- | --- | --- |
| Öffnen | Fortschritt und gewählte Gesellschaft | Gesellschaft wählen | Zugriff und Verzeichnis | unbestätigte Daten | Liste oder Fehler |
| Ohne Gesellschaft | Hinweis auf fehlende Freigabe | Unternehmensstruktur öffnen | Zugriff | freie Anlage | Navigation |
| Leeres Verzeichnis | Erklärung und bei Schreibrecht Neuanlage | Person anlegen | keine | Beispieldaten | Eingabe |
| Aktuelle Liste | Anzahl, Suche und Status, Person, Tätigkeit, Einsatzbereich | filtern, bearbeiten oder nachladen | begrenzte Treffer | Kontoverknüpfungen ohne Recht | Liste oder Eingabe |
| Kein Treffer | angewandte Suche und Filter | Filter zurücksetzen | Verzeichnis | Behauptung, es gebe kein Personal | Liste |
| Eingabe | Stammfelder und zugehörige Niederlassungen und Teams | speichern oder abbrechen | keine bis zum Speichern | nicht zugehörige Teams | Prüfung oder Liste |
| Speichern | Angaben und Fortschritt | warten | genau eine geprüfte Änderung | doppelte Anforderung | bestätigter Stand oder Fehler |
| Erfolgreich | Bestätigung und neuer Stand | Verzeichnis öffnen | keine automatische Wiederholung | alter Stand als aktuell | erneutes Laden |
| Fehler oder unbekannter Stand | Hinweis zum Konflikt oder Verbindungsabbruch | Eingabe prüfen oder Stand neu laden | nur nach Aktion | falsche Erfolgsmeldung | Liste oder neue Eingabe |
| Mandant oder Rechte gewechselt | freigegebene Navigation | neuen Bereich öffnen | Zugriffsprüfung | Daten der alten Gesellschaft | neue Auswahl |

## 6. Interaktion

Tab und Umschalt-Tab folgen der Lesereihenfolge. Der Sprunglink erreicht den Hauptinhalt. Der Modusschalter reagiert auch auf Leertaste. Dialoge schließen mit Escape. Beim Wechsel eines Hauptbereichs rückt die Überschrift in den sichtbaren Bereich. Ein Wechsel der Farben lässt Formularinhalt und Fokus bestehen. Kurze Übergänge bis 160 ms dienen der Orientierung. Reduzierte Bewegung schaltet sie ab.

## 7. Oberflächen

Helle bzw. schieferfarbene Arbeitsflächen mit dünnen Linien. Ein leichter Schatten ist für überlagernde Elemente und die Eingrenzung von Arbeitsflächen vorgesehen. Die Akzentfarbe markiert die wichtigste Aktion. Diagramme verwenden Textlegenden und eine alternative Wertedarstellung. Fortschritt, Auswahl und Fehler besitzen jeweils eine Beschreibung. Keine Darstellung finanzieller Sicherheit durch eine Farbe.

## 8. Zugänglichkeit

Prüfziel [WCAG 2.2 AA](https://www.w3.org/TR/WCAG22/). Textkontrast mindestens 4,5 zu 1, große Schrift und bedeutungstragende Konturen mindestens 3 zu 1. Prüfgrößen ab 320 CSS-Pixeln, vergrößerte Schrift, hoher Kontrast, Tastatur, beide Farbmodi und mobile Geräte in Hoch- und Querformat. Maßgeblich sind erreichbare Funktionen und gut lesbare Inhalte. Bei Diagrammen gibt es dieselben Zahlen in Textform. Screenreader und physische Geräte bedürfen gesonderter Abnahme.

## 9. Prüfliste zum Umbau

Ausgangsaufnahmen vor der ersten Änderung umfassen 40 Ansichten in Chromium, je 1440 und 390 CSS-Pixel bei heller und dunkler Systemeinstellung. Sie liegen lokal in der Prüfablage. Vertrauliche Bildschirmdaten gehören weder ins Repository noch in die Produktoberfläche.

| ID | Ausgangslage und Fall | Ziel und Nachweis |
| --- | --- | --- |
| G1 | home, choice, users · Verwaltung verdrängt Facharbeit | Mandant nach Name wählen und Übersicht zuerst sehen |
| G2 | login, recovery, status, profile · Darstellung erst im Profil | durchgängiger Schalter einschließlich Anmeldung und Flutter-Status |
| G3 | organization, company, configuration, setup · Struktur bleibt schmal | nutzbare Breite und klare Arbeitsschritte |
| G4 | templates, customers, customer-form, customer-detail, addresses, estates, activities, pipeline · lange Abfolge | Listen, Zusammenfassung und Details gliedern |
| G5 | catalog, product, prices, assembly, calculation-form, cost · wenig Platz neben Werten | Vergleich und Bearbeitung in logischen Spalten |
| G6 | documents, document-version, transfers, duplicates, search, empty-search · Einzelschritte schwer auffindbar | Suchwege, Ergebnis und Folgeaktion zusammenführen |
| G7 | quotes, quote-editor, history, edit-version, compare · Zahlen und Fassungen untereinander | deutliche Hierarchie vom Entwurf bis zur Differenz |
| G8 | network, security, roles, audit · Kontofunktionen im täglichen Arbeitsweg | eigene Verwaltungsziele und unveränderte Zugriffsgrenzen |

Die [Prüfung der Arbeitsbereiche](docs/testing/P00-12-WORKSPACES.md) erfasst diese Fälle. Am 17.12.2026 hat der Auftraggeber die Gestaltungsrichtung in der Vorschau bestätigt. Neue Arbeitsbereiche verwenden dasselbe Theme. Die Rückmeldung ersetzt keine Geräteprüfung.

## 10. Angebotsfreigabe und Kundenannahme

Die Büroansicht stellt die gewählte Fassung mit Empfänger, Betrag je Variante und Frist links neben die Freigabe. Unter 48 rem folgt die Aktion auf die Zusammenfassung. Die Mandanten-ID des Betriebs ist in der Freigabe nachlesbar. Die Rücknahme erfordert einen Grund.

Die persönliche Portalansicht zeigt die freigegebenen Angebote des gewählten Betriebs getrennt von den bisherigen Vorgängen. Nach der Auswahl stehen die angebotenen Leistungen und die verbindliche Wahl der Variante nebeneinander, auf schmalen Geräten untereinander. Die interne Kalkulation, Beweggründe und Kontonummern der Bearbeiter fehlen. Name und ausdrückliche Bestätigung sind erforderlich. Eine Zeichnung bleibt optional. Ein Wechsel der Variante entfernt die vorherige Bestätigung und die Zeichnung.

Der Nachweis zeigt den gewählten Leistungsumfang, den bestätigten Betrag, die Erklärung und die Zuordnung zur Fassung. Unterschriftsdaten erscheinen erst im Nachweis. Die Darstellung muss hell und dunkel, per Tastatur, mit Touch bei 390 Pixeln und ohne seitlichen Überlauf bei 320 Pixeln funktionieren.

## Projekte und Aufträge

Die [Projektakte](docs/user/PROJEKTE.md) übernimmt Rahmen, Abstände und Farben des Dashboards. Die Planung verbindet Zeitbalken mit den ausgeschriebenen Daten, Gewerk, Baustelle und Zuständigkeit. Parallel laufende Arbeiten bleiben in getrennten Zeilen. Auf schmalen Geräten ersetzt eine beschriftete Bereichsauswahl die horizontale Navigation innerhalb der Akte. Die gewählte Baustelle steht über dem Vergleich. Unvollständige Zahlen und ausstehende Freigaben bleiben als Text sichtbar. Die Auftragsbestätigung trennt den Inhalt von der Ausgabe und der persönlichen Portalzustellung. Text- und Hintergrundfarbe der Eingaben wechseln beim Umschalten des Farbschemas gleichzeitig.

Im [Terminplan](docs/user/TERMINPLAN.md) gehören Balken, Rauten und Vertragsmarken zu einer gemeinsamen Zeitachse. Jede Vorgangszeile ist als Schaltfläche erreichbar. Vorgänger, Termine und Abweichungen sind zusätzlich als Text verfügbar. Auf dem Handy brechen die Vorgangsnamen um. Die vollständige Bezeichnung steht in der Phasenliste und in der Detailansicht. Auch bei langen Tabellen bleiben Kopfzeile und Farbumschalter erreichbar. Interne Aufgaben verwenden dieselben Tabellen und mobilen Ansichten wie die Kundenhistorie.

## Verträge

[Vertrag und Nachträge](docs/user/NACHTRAEGE.md) verwenden dieselben Flächen, Schriftgrößen, Fokusmarkierungen und Zustandsfarben wie die Projektakte. Der aktuelle Stand und die vorgeschlagene Fassung sind beschriftet und jeweils vollständig lesbar. Die Darstellung wechselt bei knappem Platz von zwei Spalten zu einer und behält die Reihenfolge bei. Preis- und Datumsänderungen stehen in Textform über dem Vergleich. Neue, geänderte und entfallene Positionen werden auch ohne Farbe gekennzeichnet. Die Auswahl einer Entscheidung bestätigt diese noch nicht. Bei einem Wechsel ist die Bestätigung erneut erforderlich.

## Rechnungsausgang

Der [Rechnungsausgang](docs/user/RECHNUNGEN.md) zeigt den Betrieb, vier beschriftete Zähler und eine filterbare Liste. Auf schmalen Geräten stehen jeweils zwei Zähler nebeneinander und die Tabellenzellen erhalten sichtbare Bezeichnungen. Im Vorgang stehen Beträge und Bearbeitung ab 54 rem verfügbarer Breite nebeneinander. In der einspaltigen Ansicht geht die Rechnungsgrundlage der Bestätigung voraus. Der Bruttobetrag der Einzelrechnung steht auch an der Entscheidung. Die Entscheidung lässt sich wechseln, dabei wird die Bestätigung zurückgesetzt. Belegdatei und lokale Empfangskopie sind separat und mit Dateityp benannt.

Bei [Abrechnungsreihen](docs/user/ABSCHLAEGE.md) sind die Zahlen des Belegs und der aktuelle Zahlungsstand einzeln benannt. Der Fortschrittsbalken verwendet dieselben Farben wie die Projektansicht. Die Beträge stehen auch als Text daneben. Das Auftragskonto bleibt über einen direkten Link erreichbar. Auf schmalen Geräten erscheinen die Belege als beschriftete Zeilen untereinander. Die Zahlungsauswahl zeigt die Nummer und nennt den zugehörigen Restbetrag im Formular.

### Steuerprüfung im Rechnungsausgang

Für kurze Einzelrechnungen bleibt die Betragsvorschau beim Bearbeiten neben dem Formular sichtbar. Bei einer Spalte stehen Betrag, Steuer und markierte Arbeitskosten direkt vor der Bestätigung. Positionsnummern und Beträge bleiben der jeweiligen Auswahl zugeordnet. Prüfgrund und persönliche Kennzeichnung stehen im internen Verlauf. Eine befristete Regel zeigt Beginn, Ende und einen Hinweis auf Berichtigungen.

### Rechnungseingang

Ausgang, Eingang und Einkauf teilen die Gesellschaftsauswahl und zeigen nur erlaubte Bereiche. Prüfergebnis und Sperrgrund erscheinen als Text. Die Desktopansicht stellt die erfassten Belegdaten neben Bericht und Übergabe. Auf schmalen Geräten folgen Bericht, Positionen, Summen und Übergabe untereinander. Die Dateien werden als Download angeboten. XML und PDF werden nie in der Seite eingebettet.

### Belegkette

[Storno und Korrektur](docs/user/STORNO.md) zeigen die nummerierten Belege in zeitlicher Reihenfolge. Die aktuelle Forderung hat eine Textmarkierung und einen farbigen Rahmen. In einer Spalte bleibt der Gesamtsaldo über den Einzelbelegen. Pro Beleg stehen Bezeichnung und Betrag in getrennten Spalten. Nach der Ausstellung liegt der Fokus auf der Kette. Für einen Entwurf bleiben Vermerk, Prüfung und Bestätigung im Bearbeitungsbereich.

### Zahlungsstand

[Zahlungen und Mahnwesen](docs/user/ZAHLUNGEN.md) zeigen die vier Beträge auf schmalen Geräten in zwei Spalten. Die nächste Teilzahlung steht mit Termin und Textstatus über den einzelnen Raten. Überfällige Beträge verwenden die Warnfarbe. Zahlungsweg und Mahnstufen stehen auf breiten Geräten nebeneinander, mobil nacheinander. Beim QR-Code bleiben Empfänger, IBAN, Betrag und Verwendungszweck auch als Text lesbar. Die helle Ruhezone bleibt im Dunkelmodus bestehen.

### Leistungsverzeichnisse

Beim [GAEB-Import](docs/user/GAEB.md) stehen Projekt, Verzeichnis, Positionszahl und Austauschphase je nach Breite in vier, zwei oder einer Spalte. Die Vorschau zeigt deutlich, dass die Übernahme noch aussteht. Ein Treffer behält seine übergeordneten Titel. Im Dunkelmodus bleiben Bereich, Nummer und Menge zusätzlich durch Beschriftung und Anordnung unterscheidbar. Auf dem Handy teilen sich Menge und Einheit eine Zeile. Bei der Bearbeitung gehört die vollständige Ordnungszahl zur zugänglichen Beschriftung jedes Feldes.

## Projektabnahmen

Drei auswählbare Bereiche zeigen protokollierte Abnahmen, noch unbestätigte Mängel und Leistungen ohne geklärte Frist. Die Projektakte stellt Protokoll und Umfang beziehungsweise Mangel und Verlauf auf breiten Geräten nebeneinander. Der Fotobeleg öffnet erst auf Anforderung. Die schmale Ansicht stellt die Abschnitte untereinander und verwendet für die erweiterte Projektleiste eine Auswahl. Die Zeichnung bleibt optional. Status und Frist sind immer ausgeschrieben.
