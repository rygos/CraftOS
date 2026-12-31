# Projekte und Aufträge

Unter **Betrieb → Projekte & Aufträge** finden Sie die Akten Ihrer Gesellschaften. Suchen Sie nach Nummer oder Titel. Auf dem Handy öffnen Sie zuerst das Menü. In einer Akte wechselt **Projektbereich** zwischen Planung, Soll und Ist, Fremdleistungen, Dokumenten und Abschluss. Am großen Bildschirm stehen die Bereiche nebeneinander. Was zur Auswahl steht, hängt von Ihren Rechten ab.

Sie können auch dann mit Projekten und direkten Aufträgen arbeiten, wenn die Übersicht **Angebote sind deaktiviert** anzeigt. Für Angebote und eigene Nummernkreise kann die Mandantenleitung M36 in der Unternehmensstruktur aktivieren, sofern das Modul für die Gesellschaft freigeschaltet ist.

## Aufträge bestätigen

1. Wählen Sie **Aufträge**. Übernehmen Sie ein [angenommenes Angebot](ANGEBOTE.md#aus-einer-annahme-einen-auftrag-anlegen) oder wählen Sie **Neuer Auftrag**. Bei direkter Anlage wählen Sie den Kunden und die Gesellschaft und geben den Titel ein. Die Nummer wird beim Speichern vergeben.
2. Öffnen Sie die Bestätigung in der Auftragsliste. Prüfen Sie Empfänger, Nummer und Inhalt. Bei einem Angebot gilt die angenommene Variante mit den damaligen Positionen und Nettopreisen. Bei einem direkten Auftrag stehen nur die erfassten Angaben zur Verfügung. Ein fehlender Preis bleibt offen.
3. **Bestätigung ausstellen** hält diesen Stand fest. Sie können ihn als PDF herunterladen. Spätere Änderungen an Stammdaten oder Angebotsentwürfen ändern das Schreiben nicht.
4. Für die Zustellung benötigen Sie gesonderte Rechte. Wählen Sie einen freigegebenen Portalvorgang oder geben Sie einen neuen für das richtige Kundenkonto frei. Prüfen Sie unter **Konto prüfen** die Identität und den Inhalt. Erst **Im Portal bereitstellen** macht die Bestätigung dort abrufbar. Es geht keine E-Mail heraus.
5. Der Kunde wählt **Kundenportal → Meine Vorgänge anzeigen → Auftragsbestätigung als PDF**. Der Entzug der Vorgangsfreigabe beendet den künftigen Abruf. Bereits heruntergeladene Kopien bleiben beim Empfänger.

**Nummernkreise** gelten je Gesellschaft. Für eigene Formate muss M36 freigeschaltet und aktiv sein. Öffnen Sie bei den Aufträgen den Nummernkreis, wählen Sie etwa `BW-{JJJJ}-{NR}`, vier Mindeststellen und den nächsten freien Zähler. Bei 75 im Jahr 2027 ergibt das `BW-2027-0075`. Die Vorschau reserviert keine Nummer. Der Zähler läuft bei einem Format- oder Jahreswechsel weiter. Speichern Sie die Änderung mit Begründung. Bei automatischer Anlage ohne eigenen Kreis vergibt CraftOS AU-Nummern. Eine neue manuelle Auftragsnummer in der Kundenakte ist nur vor der ersten eigenen Konfiguration möglich (siehe [Vertrieb](VERTRIEB.md)). Wird M36 nach Einrichtung eines eigenen Kreises deaktiviert, ist die weitere Auftragsanlage für diese Gesellschaft gesperrt; es gibt keinen stillen Wechsel auf das Standardformat. Das Fragezeichen bei **Auftragsnummern** erläutert diese Unterscheidung.

## Einen Bauablauf planen

1. Legen Sie die Immobilien im Kundenstamm an. Erfassen Sie die benötigten Aufträge für denselben Kunden und dieselbe Gesellschaft.
2. Wählen Sie **Neues Projekt**, Kunde und Gesellschaft. Geben Sie eine Projektnummer und einen aussagekräftigen Namen ein, zum Beispiel „Werkstattausbau am Hafen“.
3. Wählen Sie **Leitung bestimmen**. Über **Teilauftrag zuordnen** verbinden Sie jeden Auftrag mit der zuständigen Person. Eine spätere Änderung gilt ab dem Speichern. Sie verleiht keine zusätzlichen Zugriffsrechte.
4. Unter **Baustelle hinzufügen** wählen Sie eine Immobilie des Kunden. Eine leere Personenauswahl lässt alle fachlich Berechtigten zu. Bei eingeschränktem Zugang sehen nur ausgewählte Berechtigte und der Mandantenersteller diese Baustelle. Prüfen Sie die Auswahl, bevor Sie vertrauliche Unterlagen zuordnen.
5. **Arbeitspaket planen** verbindet einen Teilauftrag mit einer Baustelle. Geben Sie Gewerk, Zeitraum und Verantwortung an. So können Sanitärarbeiten in der Halle und Elektroarbeiten im Nebengebäude gleichzeitig laufen. Der Bauablauf zeigt die Abschnitte mit Anfangs- und Enddatum. Über den Namen ändern Sie Termine, Verantwortung und Erledigungsstand. Baustelle und Teilauftrag bleiben fest.
6. Mit **Baustellenansicht** grenzen Sie den Bauablauf und Vergleich ein. Wechseln Sie für die Gesamtplanung auf **Alle sichtbaren Baustellen**. Bei eingeschränkter Sicht sind die Summen Teilergebnisse und die Gesamtakte bleibt für Änderungen gesperrt.

Im [Terminplan](TERMINPLAN.md) gliedern Sie die Arbeiten in Phasen, Aufgaben, Checklisten und Meilensteine. Das Gantt-Diagramm zeigt, welche Schritte aufeinander aufbauen. Halten Sie vereinbarte Fristen und gemeldete Verzögerungen getrennt fest.

Unter **Dokumente** stehen die für Sie freigegebenen Projektunterlagen. Verwenden Sie für vertrauliche Baustellenunterlagen in der Dokumentenablage zusätzlich die passende Immobilie. Allgemeine Projektunterlagen gelten für die gesamte Akte. Die Vergabe einer Aufgabe oder die Beauftragung eines Partners gibt diesem keinen Dokumentzugriff.

Öffnen Sie über den **Dokumenttitel** die Leseansicht mit Dateiname, Version, Prüfstatus und Wiedervorlage. Für verknüpfte **Objekte** und **Anlagen** sehen Sie dort auch Nummer und Namen. **Herunterladen** startet den Download separat. **Zurück zu den Projektdokumenten** lädt die Akte und die erste Seite der freigegebenen Dokumente erneut. Hat sich die Fassung beim Öffnen geändert oder fehlt der Zugriff, bleibt die Detailansicht gesperrt. Für Änderungen nutzen Sie wie bisher die [Dokumentablage](DOKUMENTE.md).

## Soll und Ist vergleichen

Wählen Sie unter **Vergleich für** im Abschnitt **Zeiten nach Teilauftrag** den gewünschten Auftrag. Pro sichtbarem Arbeitspaket sehen Sie Sollstunden, freigegebene Iststunden, die Differenz und die Zeitquellen. Die Baustellenauswahl gilt weiter. Die Übersicht erscheint mit Lesezugriff auf Aufträge und Projektzeiten und zeigt ausschließlich Projektwerte. Zum Bearbeiten wechseln Sie zurück zum einzelnen Arbeitspaket.

- Wählen Sie **Kalkulation übernehmen**, um die internen Kosten, Arbeitsstunden und Materialmengen einer geeigneten EUR-Kalkulation als Soll für ein Paket zu übernehmen. Prüfen Sie zuerst die Zuordnung. Das geht einmal je Kalkulation im Projekt und nur vor der ersten Soll-Erfassung des Pakets. Übernommene Zeilen bleiben fest.
- Alternativ wählen Sie **Wert erfassen**. Tragen Sie für jedes Paket Stunden, Material mit Einheit und Nettokosten ein. Geben Sie eine eindeutige Belegposition an, etwa „Stundenzettel KW 14 / Zeile 3“. Erfassen Sie zu den Sollwerten die Istwerte mit übereinstimmender Materialbezeichnung und Einheit.
- Beim [Rechnungsabgleich](RECHNUNGSABGLEICH.md) erfasst CraftOS die Nettokosten einer Projektposition automatisch. Unter **Quellen und Freigaben** stehen dazu Bestellung, Rechnung, Auftrag und Lieferscheinzeilen. Dieser Eintrag bleibt an die Originale gebunden. Erfassen Sie ihn nicht noch einmal von Hand.
- Eine zweite berechtigte Person prüft unter **Quellen und Freigaben** die Istwerte und wählt **Freigeben**. Bis dahin bleibt die betroffene Summe offen. Leere Angaben werden nicht als Null gerechnet. Verwenden Sie eine belegte Null nur, wenn tatsächlich kein Verbrauch oder Aufwand angefallen ist.
- Die Abweichung ist Ist minus Soll. Aus 10 geplanten und 11,5 geleisteten Stunden werden +1,5 Stunden. Filtern Sie auf ein Paket und öffnen Sie die Quellen der Zeile. Falls ein erfasster Wert falsch ist, wählen Sie **Korrigieren** und begründen die Änderung. Korrigierte Istwerte müssen erneut geprüft werden.

## Fremdleistungen dokumentieren

Wählen Sie unter **Fremdleistungen** einen Geschäftspartner aus dem Kundenstamm, das Arbeitspaket und den Leistungsumfang. Die Anfrage mit vereinbarter Nettosumme bleibt intern. Unter **Beauftragung erfassen** tragen Sie die Referenz ein. Nach Ausführung geben Sie unter **Leistung abrechnen** die Rechnungsposition und den tatsächlichen Nettobetrag an. Das legt einen Istwert zur Prüfung an. Erfassen Sie die Kosten nicht ein zweites Mal. Noch offene Vorgänge können Sie stornieren. Einkauf und Rechnungsbuchung folgen getrennt.

## Abschließen

Prüfen Sie unter **Abschluss** die offenen Punkte. Jede Friständerung muss entschieden, jeder Vorgang und jedes Arbeitspaket erledigt, jede Fremdleistung abgeschlossen oder storniert und jeder Vergleich vollständig sein. Kontrollieren Sie die Quellen und erfassen Sie auch noch ausstehende Kosten vor dem Abschluss.

**Projekt abschließen** speichert mit Ihrem Vermerk die Nachkalkulation samt Datenstand für das Projekt und die einzelnen Arbeitspakete. Dieser Schritt sperrt weitere Planungs- und Wertänderungen. Nachgereichte Belege können Sie separat ablegen. Melden Sie Kosten, die erst später bekannt werden, zur fachlichen Klärung. Die bisherige Nachkalkulation bleibt erhalten.

[Technische Beschreibung](../api/PROJECTS-V1.md) · [Auftragsbestätigung und Berechtigungen](../api/ORDERS-V1.md)

## Verträge am Auftrag

Unter **Aufträge → Vertrag** finden Sie [Vertragsstände, Nachträge und Sicherheiten](NACHTRAEGE.md). Der Auftrag behält seine Nummer. Die Kundenantwort aktualisiert die Vereinbarung, ohne bereits ausgestellte Bestätigungen zu ändern.

## Leistungen abrechnen

Bei einem Auftrag aus einem angenommenen Angebot öffnen Sie unter **Aufträge → Vertrag → Rechnungsentwurf ansehen** den gespeicherten Entwurf zum geltenden Vertragsstand. Sie benötigen Leserechte für Angebot, Auftrag, Vertrag und Rechnung. Der Einstieg erscheint bei einem aktiven Kunden mit Vertrag in Euro, wenn die geöffnete Vertragsakte keinen offenen Nachtrag zeigt. Vor der Anzeige prüft CraftOS nochmals den zuletzt angenommenen Vertragsstand und den Empfänger. Ein inzwischen begonnener Nachtrag wird erst beim Aktualisieren der Vertragsakte sichtbar. **Zurück zum Vertrag** schließt die Anzeige. Das Öffnen erstellt, genehmigt oder versendet keine Rechnung.

Unter **Vertrieb → Rechnungen** können Sie einen Auftrag mit vereinbartem Vertragsstand [abrechnen](RECHNUNGEN.md). Die Auswahl übernimmt die Leistungspositionen und den geprüften Empfänger. Die Projektwerte für Plan und Ist bleiben separat.

## Abnahmen und Mängel

Unter **Abnahmen & Mängel** Teilabnahmen protokollieren, Fotobelege einer konkreten Leistung zuordnen und die Behebung getrennt bestätigen. Die [Anleitung zu Abnahmen und Gewährleistung](ABNAHMEN.md) erklärt auch, wie Sie einen Fristbezug später berichtigen.
