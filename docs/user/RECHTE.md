# Rollen und persönliche Rechte

Wählen Sie den Betrieb und öffnen Sie [Mandanten](MANDANTEN.md). Wer diesen Betrieb angelegt hat, findet unter „Rollen und Rechte“ die Zuweisungen für die aktuellen Mitglieder. Prüfen Sie die vollständige Konto-ID vor jeder Änderung.

Die Fragezeichen in der Rechteverwaltung erklären Rollenbündel, getrennten Gesellschaftszugriff und persönliche Freigaben/Sperren. Öffnen per Klick, Touch oder Eingabetaste; Escape schließt die Hilfe, ohne die Auswahl zu speichern.

## Rolle anlegen und zuweisen

1. Nehmen Sie die Person als Mitglied auf. Eine Mitgliedschaft ermöglicht zunächst nur das Lesen des Mandantenstamms und der Gruppen. Gesellschaftsdaten erfordern eine eigene [Lesefreigabe](ORGANISATION.md).
2. Legen Sie mit „Neue Rolle“ etwa die Rolle „Koordination“ an. Wählen Sie „Mandant umbenennen“ und dann „Rolle speichern“.
3. Wählen Sie unter „Mitglied auswählen“ die vorgesehene Konto-ID. Setzen Sie das Häkchen bei „Koordination“. Mit „Rechte speichern“ wird die Zuweisung wirksam. Die Zeile „Aktuell wirksam“ zeigt den gespeicherten Stand.
4. Über „Bearbeiten“ ändern Sie den Namen oder die Rechte der Rolle für alle zugewiesenen Mitglieder dieses Mandanten. Zum Entzug entfernen Sie die Zuweisung und prüfen weitere Rollen und persönliche Freigaben.

## Einzelne Rechte finden

„Rechte filtern“ durchsucht Bezeichnungen und Bereichsnamen. „Kalkulation und Angebote“ zeigt zum Beispiel alle Rechte dieses Bereichs. Der Zähler zeigt an, wie viele Rechte gerade sichtbar sind.

Die Suche verändert Ihre Auswahl nicht. Auch ausgeblendete Häkchen, persönliche Erlaubnisse und Sperren werden gespeichert. Mit „Filter löschen“ prüfen Sie vor dem Speichern die gesamte Auswahl. Die Eingabetaste im Suchfeld speichert die Rolle nicht.

## Auftragsunterlagen

Melden Sie sich als Mandantenverwaltung persönlich an. Wählen Sie unter „Rollen und Rechte“ ein anderes Mitglied und filtern Sie nach „Auftragsunterlagen“. Wählen Sie bei „Auftragsunterlagen veröffentlichen und entziehen“ die Option „Persönlich erlauben“ und dann „Rechte speichern“. Prüfen Sie die Anzeige „Zugewiesen“. Zum Entziehen wählen Sie „Nicht erteilt“ und speichern erneut.

Das Einzelrecht ist in keiner Rolle enthalten. Es bereitet die spätere Veröffentlichung vor. Die Zuweisung selbst veröffentlicht keine Unterlagen und erlaubt keinen Download.

## Eigene Zeiten

Suchen Sie unter **Rollen und Rechte** nach „Zeiterfassung“. **Eigene Zeiten lesen** öffnet die Übersicht und die eigenen Details. **Eigene Zeiten erfassen (Leserecht erforderlich)** ermöglicht zusätzlich das Speichern. Wählen Sie beide Rechte gezielt, wenn ein Mitglied [eigene Zeiten erfassen](EIGENE-ZEITEN.md) soll. Bestehende Rollen bleiben unverändert.

Das Mitglied braucht Zugriff auf die Gesellschaft. Eine dazu berechtigte Person verknüpft im [Personalverzeichnis](MITARBEITENDE.md) genau einen aktiven Eintrag der Gesellschaft mit dem Konto. Das gilt auch für Eigentümer. Diese beiden persönlichen Rechte geben keinen Zugriff auf die Personalverwaltung oder Zeiten anderer Personen.

Für [Auftragszeiten](EIGENE-ZEITEN.md#arbeit-einer-tätigkeit-zuordnen) weisen Sie zusätzlich zu **Eigene Zeiten lesen** gezielt **Eigene Auftragszeiten einsehen und Arbeit zuordnen** zu. Das Mitglied braucht außerdem Lesezugriff auf Kunden, Objekte, Projekte und Aufträge sowie die jeweilige Baustelle. Für neue Zuordnungen sind auch **Eigene Zeiten erfassen (Leserecht erforderlich)** und **Abrechenbarkeit bei eigener Zuordnung festlegen** nötig. Die beiden neuen Rechte erweitern keine Standardrolle. Die [Rechtetabelle](../api/AUFTRAGSZEITEN-V1.md#zugriff) nennt die einzelnen Kennungen.

## Wochenmodelle

Die Rechte für [Wochenmodelle, Tagesauswertung und Warnungen](WOCHENMODELLE.md) werden gezielt zugewiesen. Standardrollen bleiben unverändert.

- Zum Lesen im Personalverzeichnis **Mitarbeiter und Einsatzbereiche lesen** und **Wochenmodelle und Zuordnungshistorie lesen** auswählen.
- Für Änderungen zusätzlich **Mitarbeiter anlegen, bearbeiten und deaktivieren** und **Wochenmodelle und Zuordnungen pflegen (Lese- und Stammdatenrechte erforderlich)** auswählen.
- Für eigene Tage genügen **Eigene Zeiten lesen** und **Eigene Tage mit dem Wochenmodell auswerten (Leserecht erforderlich)**. Die [aktive Kontoverknüpfung](#eigene-zeiten) ist auch für Eigentümer erforderlich. Die Tagesansicht gibt keinen Zugriff auf die HR-Pflege oder fremde Zeiten.
- Für die [Prüfung von Warnungen](WOCHENMODELLE.md#arbeitszeitwarnungen-prüfen) unter **Zeiterfassung** einer zweiten HR-Person **Eigene Zeiten lesen** und **Arbeitszeitwarnungen der eigenen Niederlassung lesen** zuweisen. Nur für die Bestätigung zusätzlich **Kenntnisnahme fremder Warnungen bestätigen (Leserecht erforderlich)** auswählen. Eine Zuordnung zum selben Team oder die Eigentümerstellung reicht nicht aus.

## Zeitkorrekturen

Weisen Sie unter **Zeiterfassung** zusätzlich zu **Eigene Zeiten lesen** nur die Rechte für den jeweiligen [Arbeitsschritt](ZEITKORREKTUREN.md) zu.

- **Eigene Zeitkorrekturen einsehen und mit Schreibrecht beantragen** öffnet den eigenen Verlauf. Für den Antrag und seine [Rücknahme](ZEITKORREKTUREN.md#eigenen-offenen-antrag-zurücknehmen) ist auch **Eigene Zeiten erfassen (Leserecht erforderlich)** nötig.
- **Korrekturanträge der eigenen Niederlassung lesen** öffnet die Liste fremder Anträge.
- **Über fremde Zeitkorrekturen entscheiden (Leserecht erforderlich)** erlaubt die Entscheidung zusammen mit dem Leserecht für Korrekturanträge.

Die [Rechtetabelle](../api/ZEITKORREKTUREN-V1.md#zugriff) nennt die Kennungen. Für eine Entscheidung benötigen beide Personen je eine eindeutige aktive Verknüpfung in derselben Gesellschaft und Niederlassung. Die Eigentümerkonvention bleibt bestehen. Eigene Anträge sind für die Entscheidung immer gesperrt. Kein Standardprofil erhält zusätzliche Rechte.

## Monatszeiten

Für die [Monatsfreigabe](MONATSZEITEN.md) ist **Eigene Zeiten lesen** die Grundlage. Unter **Zeiterfassung** sind drei zusätzliche Einzelrechte verfügbar.

- **Eigene Monatszeiten einreichen und Verlauf lesen** umfasst den eigenen Monatsstand, seine Versionen und die Rücknahme selbst eingereichter offener Anträge.
- **Monatsanträge der eigenen Niederlassung lesen** öffnet die Prüfliste.
- **Über fremde Monatszeiten entscheiden (Leserecht erforderlich)** erlaubt zusammen mit dem Leserecht für Monatsanträge die Entscheidung.

Es gelten die [Voraussetzungen](../api/MONATSZEITEN-V1.md#zugriff) für Gesellschaft, Niederlassung und getrennte Personen auch für Eigentümer. Standardrollen bleiben unverändert.

Für die [Monatsübergabe](MONATSUEBERGABE.md) vergeben Sie die beiden Empfangsrechte getrennt. Suchen Sie nach „Monatszeiten“ unter **Lohn** und nach „Auftragszeiten“ unter **Aufträge und Projekte**. Für den Projekteingang sind die [Leserechte](../api/MONATSUEBERGABE-V1.md#berechtigung-und-umfang) für Projektzeiten, Projekte, Aufträge, Kunden und Objekte erforderlich. Die Übernahme öffnet keine eigenen oder fremden Zeitaufzeichnungen.

## Abwesenheiten

Unter **Rollen und Rechte** nach „Abwesenheiten“ filtern. Nur fachlich zuständigen Mitgliedern der Personalverwaltung zuweisen. Das Leserecht umfasst die vertrauliche Art einschließlich Krankheit und die Historie.

- **Abwesenheiten mit Art und Historie lesen** erfordert auch **Mitarbeiter und Einsatzbereiche lesen**.
- **Abwesenheiten erfassen, korrigieren und widerrufen** erfordert beide Leserechte und **Mitarbeiter anlegen, bearbeiten und deaktivieren**.

Der Mandanteneigentümer behält den bisherigen Zugriff. Die Standardrollen und ihre Zuweisungen bleiben unverändert. Für die [Planung](RESSOURCEN.md#verfügbarkeit-erneut-prüfen) sind diese beiden Fachrechte nicht erforderlich.

## Mobile Aufträge

Unter **Rollen und Rechte** nach „mobile Aufträge“ filtern. Die beiden Rechte für die [serverseitige Zuordnung](../api/MOBILE-AUFTRAEGE-V1.md) lassen sich einzeln vergeben. Keine Standardrolle erhält sie automatisch. Der bisherige Eigentümerzugriff bleibt bestehen.

- **Eigene mobile Aufträge lesen** verlangt auch **Eigenen Kalender ansehen** und eine aktive Mitarbeiterbindung mit Niederlassung. Selbst bei Teamaufträgen muss die Person ausdrücklich für den gebuchten Einsatz freigegeben sein.
- **Mobile Aufträge zuweisen und entziehen** verlangt zusätzlich **Projekte anlegen und planen**, **Teamkalender einsehen**, **Einsätze disponieren**, **Ressourcen und Auslastung lesen** und **Teams und Ressourcen buchen**. Eine örtliche Disposition bleibt auf die eigene Niederlassung beschränkt.

Beide Wege brauchen **Kunden lesen**, **Immobilien lesen**, **Projektstamm lesen** und **Aufträge lesen**. Diese bisherigen Fachrechte können in den allgemeinen Ansichten mehr Daten zeigen als die mobile Auswahl. Vor einer Vergabe auch diesen Umfang prüfen. Die mobile Bedienung und Geräteabnahme stehen noch aus.

## Qualifikationen

Nach „Qualifikation“ filtern und die Aufgaben je Rolle gezielt auswählen. Bestehende Rollen erhalten keine neuen Häkchen. Der bisherige Eigentümerzugriff bleibt bestehen.

- **Qualifikationsarten und persönliche Zuordnungen lesen** erfordert auch **Mitarbeiter und Einsatzbereiche lesen**.
- Für Änderungen im [Personalverzeichnis](MITARBEITENDE.md#qualifikationen-pflegen) zusätzlich **Mitarbeiter anlegen, bearbeiten und deaktivieren** und das jeweilige Fachrecht wählen. **Qualifikationen zuordnen, korrigieren und widerrufen** betrifft Personen der erlaubten Gesellschaft. **Qualifikationsarten für alle Gesellschaften verwalten** betrifft den gemeinsamen Katalog. Die beiden Aufgaben sind unabhängig.
- **Pflichtqualifikation für Einsätze auswählen** ergänzt **Teamkalender einsehen** und **Ressourcen und Auslastung lesen**. Zum Buchen und Ändern sind auch **Einsätze disponieren** und **Teams und Ressourcen buchen** erforderlich. Für die [Disposition](PLANTAFEL.md#pflichtqualifikation) genügen diese Planungsrechte. Sie geben keinen Einblick in die persönlichen Zuordnungen.

## Angebote und Kundennachweise

„Angebote freigeben und zurückziehen“ sowie „Annahmenachweise mit Unterschrift lesen“ sind getrennte Rechte unter „Kalkulation und Angebote“. Für die Freigabe zusätzlich die Druckrechte für Vorlagen und Angebote vergeben. Zum Zurückziehen genügt das Freigaberecht zusammen mit dem Lesezugang. Das Nachweisrecht nur Personen geben, die unterzeichnete Daten einsehen müssen. Die [Bedienung](ANGEBOTE.md#im-kundenportal-freigeben) beschreibt den Ablauf.

## Vorrang und Beispiele

Jede zugewiesene Rolle darf weitere Rechte ergänzen. „Persönlich erlauben“ gibt das ausgewählte Recht unabhängig von den Rollen. „Sperren“ entzieht es auch bei mehreren erlaubenden Rollen. „Aus Rollen übernehmen“ entfernt die persönliche Ausnahme. Ohne eine Freigabe bleibt die Aktion gesperrt.

| Aktion | Mitglied ohne Zusatzrecht | Koordination | Koordination mit persönlicher Sperre für den Namen und Freigabe für Gruppen | Mandantenverwaltung |
| --- | --- | --- | --- | --- |
| Mandantenstamm lesen | ja | ja | ja | ja |
| Mandant umbenennen | nein | ja | nein | ja |
| Gruppe anlegen und umbenennen | nein | nein | ja | ja |
| Mitglieder und Rechte verwalten | nein | nein | nein | ja |
| Gesellschaften verwalten | nein | nein | nein | ja |

Die geschützte Mandantenverwaltung bleibt beim anlegenden Konto. Rechte dieses Mandanten ändern weder die Plattformverwaltung noch Freigaben in anderen Betrieben. API-Lesezugänge bleiben auf ihren festen Umfang begrenzt. Das Bearbeiten einzelner Angaben erfolgt über die getrennten [Feldrechte](ORGANISATION.md#feldrechte).

Nach dem Speichern gelten die Rechte für die nächste Anfrage. Im anderen Browser „Aktualisieren“ wählen. Beim Wiedereintritt ist eine neue Zuweisung nötig. Zeigt die Anwendung einen Konflikt, laden Sie die Ansicht erneut und prüfen die aktuelle Mitgliedschaft und Rechte vor dem Speichern.

## Netzregeln der Plattform

Die Plattformverwaltung öffnet **Sicherheit → Netzregeln**. Die Regeln gelten für Anmeldungen und geschützte API-Aufrufe aller Betriebe. Sperren haben Vorrang. „Erlaubte Netze“ leer zu lassen erlaubt alle nicht gesperrten Netze. Andernfalls müssen Verbindungen aus mindestens einem erlaubten Netz kommen. Die aktuelle Verbindung muss nach der Änderung zulässig bleiben.

Vor jeder Änderung die [Betriebsgrenzen und den Wiederzugang](../operations/NETWORK-POLICY.md) prüfen. Die lokale Web-Vorschau verbindet sich selbst über die Loopback-Adresse zum Host. Verwenden Sie für die Prüfung verschiedener Adressen den direkten API-Test im [Prüfprotokoll](../testing/P01-06-ACCEPTANCE.md).
