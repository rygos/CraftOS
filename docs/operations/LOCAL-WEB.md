# Web-App lokal starten

P00-08 · Node.js `24.24.0` und npm `11.21.3` aus der [Technologiebaseline](../project/TECHNOLOGY-BASELINE.md). Die Systeminstallation kann älter sein; dann das geprüfte Node-Archiv im `PATH` verwenden. Docker ist nicht nötig. Im Verzeichnis `apps/web`:

```sh
npm ci --ignore-scripts --engine-strict --registry=https://registry.npmjs.org
npm test
npm run typecheck
npm run build
npm run dev
```

Der Entwicklungsserver und `npm run preview` binden nur das Loopback. Leere `VITE_API_BASE` lässt den Browser die System-API über denselben Ursprung ansprechen. Vite leitet `/api` und `/health` an `http://127.0.0.1:5180` weiter, also an den [lokalen ASP.NET-Core-Host](LOCAL-BACKEND.md). `CRAFTOS_DEV_API_TARGET` darf nur einen HTTP-Loopback mit explizitem Port ersetzen. Der Wert wird nicht in den Build eingebettet; ein gesetztes `VITE_API_BASE` schon.

Die Statusseite unter `/` zeigt Produkt und API-Version ausschließlich, wenn die Antwort genau `CraftOS` und `v1` enthält. Weitere JSON-Felder, Fehlertexte und Weiterleitungsziele werden nicht angezeigt. Das ist ein Verbindungscheck, keine Anmeldung und keine Mandantenfreigabe. Vertrag: [System-API v1](../api/SYSTEM-V1.md).

„Zum Arbeitsbereich“ öffnet `/mandanten`. Dort führen Anmeldung oder Entwicklungskonto zur Auswahl des Betriebs und zum [Dashboard](../user/DASHBOARD.md). Alle Ansichten verwenden das [Designsystem](../architecture/DESIGN-SYSTEM.md). Die [Dashboard-Prüfungen](../testing/P00-12-DASHBOARD.md) und die [Prüfung der Fachansichten](../testing/P00-12-WORKSPACES.md) ergänzen die [Browsertests gegen den realen Host](../testing/TEST-INFRASTRUCTURE.md).

Für die lokale Komponenteninspektion lässt sich der Entwicklungsserver mit `VITE_CRAFTOS_REACT_TOOLS=1 npm run dev` starten. Dies lädt React Grab und React Scan nur im Entwicklungsmodus. Ausschließlich synthetische Daten verwenden. Für die statische Prüfung im Verzeichnis `apps/web` dient `npm exec --offline -- react-doctor . --offline --no-telemetry --yes`. Die Werkzeuge gehören nicht zum Produktbuild.

## Mandantenverwaltung

Zuerst die [lokalen Testkonten](LOCAL-BACKEND.md#lokale-testkonten) aktivieren. Dann `http://127.0.0.1:5173/mandanten` öffnen. Die Seite verwendet ausschließlich den eigenen Ursprung mit `/api/v1/tenants`, nicht `VITE_API_BASE`. Die Dateien `.craftos-dev/accounts/a` und `b` enthalten je einen privaten Testzugang. Nur im vorgesehenen lokalen Eingabefeld verwenden, nicht in Skriptargumente, Nachrichten, Tickets oder Screenshots übernehmen. [Anlage, Kontextwechsel und Entzug](../user/MANDANTEN.md).

Auf schmalen Bildschirmen öffnet die Schaltfläche links oben die Navigation. „Mandanten“ zeigt Mitglieder, Rollen, Protokoll und eigene API-Zugänge im jeweiligen Berechtigungsumfang. „Sicherheit“ enthält je nach Anmeldung Sitzungen, Anmeldeverfahren und Plattformverwaltung.

Bei aktivem Mandanten führt „Unternehmensstruktur“ zu [Gesellschaften, Niederlassungen, Abteilungen und Teams](../user/ORGANISATION.md). Dazu die Migrationen bis einschließlich `OrganizationUnits` anwenden.

Nach „Verbinden“ führt das Symbol mit Ihren Initialen oben rechts über „Mein Profil“ zu den [Anzeigeoptionen und der Benutzerverwaltung](../user/BENUTZER.md). Dafür die Identity-Migration und das neue [Entwicklungsmanifest](LOCAL-BACKEND.md#lokale-testkonten) verwenden.

Im ausgewählten Mandanten kann das anlegende Konto den [Einrichtungsassistenten](../user/EINRICHTUNGSASSISTENT.md) aufrufen. Nach der ersten Gesellschaft führt die Unternehmensstruktur zu [Modulen, Briefköpfen und Nummernkreisen](../user/UNTERNEHMENSKONFIGURATION.md).

Für [Meine Daten](../user/DATENSCHUTZ.md) ein persönliches Testkonto aktivieren und mit dem lokalen Passwort anmelden. Der Testausweis allein kann keine Datenauskunft anfordern.

Für die [Angebotsfreigabe](../user/ANGEBOTE.md#im-kundenportal-freigeben) zuerst die Migration `QuoteApprovals` anwenden. Betrieb und Kunde in zwei getrennten Browserprofilen öffnen. Für den Kunden ein eigenes Testkonto ohne Mitgliedschaft aktivieren. Dem Betrieb dessen Konto-ID, dem Kunden die Mandanten-ID mitteilen. Nur Beispieldaten verwenden.

Für ein persönliches Testkonto mit `a` einen [Erstzugang](../user/ANMELDUNG.md) ausstellen. In einem zweiten Browserprofil „Konto aktivieren“ wählen. Vorher `MembershipBinding` und `LoginAccess` anwenden. Alle Aufrufe bleiben auf demselben Ursprung. Die Web-App hält die aktuelle Sitzung im Arbeitsspeicher. Vor dem Schließen des Tabs abmelden.

Mit `AcceptedOrders` im Betrieb am angenommenen Stand **Freigabe und Annahme → Auftrag prüfen** wählen. Vor und nach einem internen Folgeentwurf Variante und Preis vergleichen. Nach einmaligem Anlegen den [Auftrag aus der Kundenhistorie öffnen](../user/ANGEBOTE.md#aus-einer-annahme-einen-auftrag-anlegen).

Für die [Projektverwaltung](../user/PROJEKTE.md) unter **Betrieb → Projekte & Aufträge** eine Gesellschaft, einen aktiven Kunden mit zwei Immobilien und zwei Aufträge verwenden. Die Projektleitung plant Arbeitspakete an beiden Baustellen. Unter **Soll und Ist** eine belegte Abweichung erfassen. Mit einem zweiten Testkonto mit Lese- und Prüfzugriff die Istwerte freigeben. Die Gesamtansicht und den Baustellenfilter in beiden Farbschemata prüfen. Für eine Bestätigung am Auftrag den Ausstellungs- und Portalvorgang getrennt testen. Nur synthetische Empfängerdaten verwenden.

Im [Terminplan](../user/TERMINPLAN.md) eine Prüfliste und einen davon abhängigen Meilenstein anlegen. Die Prognose nach einer Verzögerung mit der ursprünglichen Vertragsfrist vergleichen. Mit dem zweiten Konto eine Friständerung prüfen. Zusätzlich unter **Kundenstamm → Aktivitäten und Vertrieb** aus einer Testnachricht eine interne Aufgabe erstellen und mit dem zuständigen Konto abschließen. Für die Mobilansicht das Ende der Tabellen aufrufen und die Erreichbarkeit von Menü und Farbumschalter prüfen.

Für [Verträge und Nachträge](../user/NACHTRAEGE.md) mit `OrderContracts` einen Auftrag und einen persönlichen Portalvorgang verwenden. In zwei Browserprofilen den Entwurf vorlegen, den Vergleich kontrollieren und annehmen. Im Betrieb den Stand neu laden und beide Fassungen öffnen. In einem zweiten Beispiel erst den Einbehalt und die Bürgschaft erfassen, dann mit einem separaten Prüfzugang ablösen und den Zahlungseingang wieder über das erste Konto belegen. Ausschließlich erfundene Urkundentexte und Belegnummern verwenden.

Für [Rechnungen](../user/RECHNUNGEN.md) unter **Vertrieb** einen aktiven Testkunden mit ausgewählter Rechnungsadresse, einen vereinbarten Vertragsstand und eine gültige Regel einrichten. Eine Person reicht den Entwurf ein. Eine zweite, der Gesellschaft zugewiesene Person mit Rechnungs-, Kunden-, Adress-, Auftrags- und Vertragsleserechten sowie `billing.invoices.approve` prüft die Fassung. Im ersten Fenster **Vorgang aktualisieren**, ausstellen und die beiden Downloads im Testpostfach vergleichen. Nur synthetische Daten verwenden.

Für [Abschläge und Schlussrechnungen](../user/ABSCHLAEGE.md) eine Anzahlung erfassen, ausstellen und über **Zahlung erfassen** einen Teilbetrag zuordnen. **Folgerechnung erstellen** zeigt den Gesamtstand und die früheren Zahlungen. Bei der nächsten Fassung im zweiten Fenster mit dem Prüfkonto die Beträge und den abgezogenen Anteil vergleichen. Das Prüfkonto benötigt dafür kein Recht zur Erfassung von Zahlungseingängen. Auch schmal prüfen, ob der gewählte Beleg und der maximale Betrag vollständig erkennbar bleiben.

Unter **Rechnungen → Rechnungsregeln** die [Steuerbeispiele](../user/STEUERREGELN.md) mit einem befristeten Stand testen. Am Mischsatzentwurf die dritte Position ändern und die Neuberechnung prüfen. Auf einem schmalen Bildschirm eine private Rechnung mit zwei Positionen öffnen. Material und Arbeitskosten zuordnen und den enthaltenen Betrag vor dem Speichern prüfen. Die Pflichtbestätigungen müssen nach einer Änderung erneut gesetzt werden.

Für [elektronische Rechnungen](../user/E-RECHNUNGEN.md) zwei Testgesellschaften anlegen. Eine Firmenrechnung mit Bestellnummer an die zweite Gesellschaft ausstellen. Unter **Ausgestellte Belege** zusätzlich das ZUGFeRD-PDF erstellen. In die zweite Gesellschaft wechseln, **Eingang → E-Rechnung einlesen** wählen und die PDF-Datei prüfen. Das Original erneut herunterladen und vergleichen. Das zweite Format muss die Duplikatsperre auslösen. Mit einem zweiten Testkonto für **Einkauf** ausschließlich die übergebenen Bestellbezüge prüfen.

Für [Storno und Neuausstellung](../user/STORNO.md) eine ausgestellte Einzelrechnung öffnen. Mit dem berechtigten Testkonto **Storno vorbereiten** und die Änderung begründen. Bei aktiver Freigabepflicht das zweite Konto zur Prüfung verwenden. Nach Ausstellung des Stornos eine Position berichtigen und die resultierenden drei Belege sowie den Saldo vergleichen.

Für [Zahlungen und Mahnwesen](../user/ZAHLUNGEN.md) eine ausgestellte Einzelrechnung öffnen. Einen QR-Code mit den angezeigten Testdaten vergleichen und einen Teilbetrag erfassen. Im zweiten Konto den aktualisierten Rest prüfen. Für Mahnstufen zuerst die Fristen festlegen. Das Vorsetzen des Testtags ist nur in der lokalen Entwicklungsumgebung verfügbar.

Unter **Angebote → Gesellschaft → Leistungsverzeichnisse** das [Beispiel Lesegarten](../user/beispiele/Lesegarten.x83) als Datei auswählen. Nach der Prüfung die vier Positionen öffnen, eine Menge ändern und den vorherigen Stand aufrufen. Die [Testanleitung](../user/GAEB.md) führt auch durch den Export und die Übernahme ins Angebot.

## Abnahmen und Nachweise

Zum Testen eine Projektakte mit mindestens einem erledigten Arbeitspaket und aktiver Baustelle öffnen. Die [Anleitung](../user/ABNAHMEN.md) führt durch Teilabnahme, Fotobeleg, Behebung mit zwei Konten und Fristpflege. Für die Ablage nur synthetische Fotos verwenden. Auf schmalen Geräten den Projektbereich über die Auswahlliste wechseln.

## Einkauf

Im Testmandanten eine Gesellschaft anlegen und unter **Einkauf → Lieferanten** einen Lieferanten erfassen. Mit der [Anleitung für Lieferanten](../user/LIEFERANTEN.md) Bewertung und Rabatt am ersten und letzten Vertragstag prüfen. Mit einem zweiten Konto ohne Vertragsleserecht entfällt der gesamte Vertragsbereich. Auf schmalen Geräten öffnet **Menü öffnen** die Navigation.

## Bestellungen

Eine Gesellschaft und einen Lieferanten anlegen. Unter **Artikelstamm** den Lieferantenschlüssel und seine Artikelnummer zuordnen. In **Einkauf → Bestellungen** zwei Bedarfe für unterschiedliche Lagerkürzel speichern und als Sammelbestellung öffnen. Nach der [Anleitung](../user/BESTELLUNGEN.md) die Freigabe und das Szenario mit fehlender Empfangsbestätigung durchspielen. Die Bestellnummer und die Sendereferenz müssen beim Abgleich gleich bleiben.

## Bedarfsermittlung

Unter **Einkauf → Bedarfsermittlung** eine aktive Artikelvariante der Gesellschaft in einem Lager mit 4 Stück Mindestbestand, 10 Stück Meldebestand und 24 Stück Zielbestand einrichten. Ein Zugang von 15 und eine Entnahme von 12 ergeben einen Vorschlag von 21 Stück. Über **Bedarf vorbereiten** eine zugeordnete Bezugsquelle, den Preis und einen Termin festlegen. Nach **Bedarf übernehmen** den offenen Eintrag unter **Bestellungen** prüfen. Siehe [Anleitung](../user/BEDARFSERMITTLUNG.md).

## Lager und Standorte

Unter **Unternehmensstruktur** eine Niederlassung anlegen. Über **Einkauf → Lager** ein Hauptlager mit einem ersten Platz einrichten. Für eine Variante mit aktivem Lieferanten 10 eigene Stück und 8 Stück in Konsignation buchen. Bei der Übernahme von 3 Stück am selben Platz müssen 13 eigene und 5 fremde Stück erscheinen. Vergleichen Sie den Eigenbestand unter **Bedarfsermittlung**. Prüfen Sie Lagerzugriff und die getrennten Freigaben für einen fiktiven Prüfstoff nach der [Anleitung](../user/LAGERSTRUKTUR.md).

### Material verfolgen

Für den [Bewegungsablauf](../user/BESTANDSBEWEGUNGEN.md) eine neue Variante verwenden und vor dem ersten Eingang die Chargenpflicht setzen. An einem Platz 10 Stück zu 2,50 EUR buchen. Die Anzeige bleibt bis zur Preiseingabe offen. Nach der Eingabe müssen 25,00 EUR erscheinen. Sechs Stück auf einen zweiten Platz umlagern, vier davon mit Auftrag ausgeben und zwei als Rest zurücknehmen. Das Journal muss beide Seiten der Umlagerung zeigen. Der Wert beträgt jetzt 20,00 EUR. Auf schmalem Bildschirm auch die Filter für Auftrag und Charge sowie die Navigation zum Preisverlauf prüfen.

Für [Reservierungen](../user/RESERVIERUNGEN.md) einen Auftrag derselben Gesellschaft und einen Artikel mit 20 Stück Eigenbestand verwenden. 12 Stück reservieren, 7 kommissionieren und 2 zurücklegen. Noch sind 20 Stück im Lager. Die Ausgabe von 5 Stück senkt den Bestand auf 15. Nach Freigabe der restlichen 7 Stück sind sämtliche 15 Stück frei. Bei einem Benutzer mit reinen Lagerleserechten sind die Mengen, aber keine Auftragsbezüge sichtbar.

Öffnen Sie **Bestellungen → Wareneingang** für eine versandte Testbestellung über acht Stück. Erfassen Sie drei Stück am passenden Platz und sperren Sie die Ware. Prüfen Sie die verbleibenden fünf Stück unter **Offene Mengen**. Geben Sie die drei Stück frei und übernehmen Sie sie ins Lager. Die [Anleitung zum Wareneingang](../user/WARENEINGANG.md) erklärt Terminänderungen, Teilmengen und Lieferungen zur Baustelle.

Für die [Inventur](../user/INVENTUR.md) am lokalen Rechner **Lager → Inventur → Artikel zählen** öffnen und den Platz wählen. Einen hinterlegten Artikelcode eintippen oder über **Mit Kamera scannen** einlesen. Codeprüfung und Zählung verwenden den gelesenen Wert. Das Kamerabild bleibt lokal. Bei verweigertem Kamerazugriff kann der Wert im Codefeld erfasst werden. Die lokale Vorschau ist an die Loopback-Adresse gebunden. Ein anderes Gerät erreicht sie nicht über dessen eigene Adresse `127.0.0.1`.

Öffnen Sie in einer gebuchten Lieferscheinzeile **Reklamationen**. [Reklamieren](../user/RETOUREN.md) Sie zwei der drei Stücke, buchen Sie den Abgang mit einem Rücksendebeleg und kontrollieren Sie im Lager ein verbliebenes Stück. Zur Gutschrift braucht eine zweite Person neben den Leserechten den Buchungszugriff auf dasselbe Lager und die Berechtigung zur Gutschriftprüfung.

## Fahrzeug- und Baustellenlager

Öffnen Sie ein Fahrzeug unter **Einkauf → Lager**. Bei freiem Bestand unter dem aktiven Ziel erscheinen [Nachfüllvorschläge](../user/NACHFUELLUNG.md). Lassen Sie zunächst nur die Quelle anzeigen und brechen Sie die Vorbereitung ab. Bestätigen Sie dann eine Teilmenge. Prüfen Sie anschließend Restbedarf, beide Bestände und die verknüpften Buchungen. Mit einem zweiten Konto ohne Zugriff auf die Quelle dürfen weder deren Daten noch die Buchungsaktion erscheinen.

## DATANORM 4 und 5

Unter **Datenaustausch → Datenprofil → DATANORM 4 und 5** stehen zwei [Beispieldateien](../user/DATANORM.md) zum Download bereit. Der Webserver muss `/vorlagen/datanorm-4.001` und `/vorlagen/datanorm-5.001` unverändert ausliefern. Beim Beispiel 5 mit 10 % Listenrabatt und 20 % für Gruppe B2 kostet der Pressbogen 5,04 EUR je Stück. Prüfen Sie diesen Wert vor und nach der Übernahme.

## IDS Connect

Unter **Bestellungen → Offene Bedarfe → IDS-Warenkorb** öffnet ein berechtigter Testzugang den [lokalen Testshop](../user/IDS-CONNECT.md). Verwenden Sie für die beiden Beispiele einen aktiven Lieferanten mit den Lieferantenartikeln `IDS-15` und `IDS-22` und den Basiseinheiten `MTR` und `PCE` in EUR. Bei einer offenen Bedarfsauswahl zuerst die Auswahl aufheben. Das Beispiel ergibt 31,84 EUR. Entfernen Sie den zweiten Nettopreis, muss die Übernahme gesperrt bleiben.

Web und API müssen über denselben Ursprung erreichbar sein. Bei einem konfigurierten Shop muss der Webserver die Rückkehrseite `/ids/rueckgabe` an die React-Anwendung und `/api/v1/ids/return/` an den Host leiten. Diese Antwortseite enthält weder Preis- noch Anmeldedaten. Die Prüfung erfolgt im ursprünglichen Einkaufsfenster.

## Lieferantenabfragen

Unter **Bestellungen → Preisabfrage** einen Artikel oder einen offenen Bedarf wählen. Für den [Vergleich](../user/PREISABFRAGE.md) braucht die Variante eine Preisbasis. Mehrere aktive Lieferanten können an demselben Artikel jeweils eine eigene Nummer haben. Im [lokalen Testbetrieb](LOCAL-BACKEND.md#lieferantenabfragen) zeigt die Auswahl, welche Antwort für den ersten gewählten Lieferanten simuliert wird. Die übrigen liefern ihre jeweilige Standardantwort.

Für das Rechenbeispiel einen Artikel mit Basiseinheit `MTR`, Währung `EUR` und dem Gebinde `BUND` mit Faktor 5 verwenden. Hinterlegen Sie aktive Lieferanten mit den Kürzeln `KL`, `NW` und `WH` und die jeweiligen Artikelnummern `KL-CU15`, `IDS-15` und `WH-15`. Mit Menge 12 ergibt sich zunächst 39,00 EUR als günstigste vollständige Lieferung. Eine nachträgliche Änderung der Lieferantenauswahl entfernt den Vergleich. Nach dem Schließen oder Neuladen erneut **Preise abrufen** wählen.

## Lieferantendienste

Im [lokalen Testbetrieb](LOCAL-BACKEND.md#lieferantendienste) wählen Sie als Inhaber unter **Datenaustausch** das Profil **BMEcat 1.2** oder **ELDANORM 0196**. Benötigt werden eine Gesellschaft, ein aktiver Lieferant, ein Hersteller und eine Artikelgruppe. Nutzen Sie ein Beispiel und öffnen Sie nach der Übernahme die interne Artikelnummer. Unter **Lieferantendienste** finden Sie die [Abrufe, Preisangebote und Konfigurationen](../user/LIEFERANTENDIENSTE.md). Die erste Variante eines importierten Artikels genügt für den lokalen Test.

Für den Variantenvergleich der [Prüfdaten](../../tests/integration/trade_fixture.py) verwenden Sie `V-22` mit Lieferant `NW` und Bezugsnummer `IDS-22`. Ergänzen Sie `WAND` mit Bezeichnung „Wandmontage“ und Preisbasis `PCE` in `EUR`. Die lokale Konfiguration liefert zwei Stück mit 16,50 EUR Gesamtpreis. Der Testversand benötigt eine freigegebene Bestellung und eigene Rechte.
