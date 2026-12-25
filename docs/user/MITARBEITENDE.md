# Mitarbeiterstammdaten

Für die Einsatzplanung genügt ein Eintrag im Personalverzeichnis. Auch eine Person ohne Anmeldekonto kann hier geführt werden.

## Eine Person anlegen

1. Im richtigen Mandanten **Personal & Planung → Mitarbeitende** öffnen. Bei mehreren Gesellschaften die Stammgesellschaft wählen.
2. **Person anlegen** wählen, die dauerhafte Personalnummer, Vor- und Nachnamen sowie die Tätigkeit eintragen. Im Mandanten darf jede Personalnummer nur einmal vorkommen. Kleinbuchstaben werden in Großbuchstaben umgewandelt.
3. Die Niederlassung und bei Bedarf ein Team wählen. **Übergreifend** lässt die Niederlassung offen. Nach einem Wechsel prüft CraftOS, ob das Team weiter passt.
4. Eine Kontoverknüpfung ist optional und nur mit einer eigenen Berechtigung möglich. Sie ersetzt keine Freigabe und ändert weder Passwort noch Zugriffsrechte.
   Die Hilfe „Zugangskonto“ erläutert direkt im Formular den Unterschied zur [Benutzerverwaltung](BENUTZER.md). Auch „Niederlassung und Team“ und bei vorhandenen Personen „Status der Person“ bieten kurze Hinweise per Klick, Berührung oder Eingabetaste. Escape schließt die Hilfe; sie speichert nichts.
5. Mit **Person speichern** abschließen. Unter **Zum Verzeichnis** den Eintrag prüfen.

## Suchen und ändern

Name, Nummer oder Tätigkeit eingeben, den Status auswählen und **Filtern** drücken. Die beiden Statuszahlen zählen die ganze Gesellschaft. „Angezeigt“ zählt die aktuell geladenen Treffer. **Weitere Personen** lädt die nächste Seite, **Zurücksetzen** zeigt wieder alle.

Mit Schreibrecht öffnet der Name die Bearbeitung. Den Status auf **Inaktiv** setzen, wenn die Person nicht mehr eingesetzt wird. Ihre Nummer und bisherige Zuordnung bleiben erhalten. Einen Anmeldezugang bei Bedarf separat in der Benutzerverwaltung sperren. **Aktiv** hebt die Inaktivität wieder auf.

Falls ein Konto oder eine Personalnummer bereits belegt ist, die Zuordnung prüfen. Wurde der Eintrag zwischenzeitlich geändert oder fehlt die Antwort nach dem Speichern, zuerst **Verzeichnis neu laden** wählen. Dabei verwirft CraftOS offene Eingaben. Anschließend den gespeicherten Stand vergleichen und nur noch fehlende Änderungen eintragen.

Erfassen Sie hier ausschließlich Angaben für die Einsatzplanung. Lohn-, Gesundheits- und Vertragsdaten gehören nicht in diese Felder.

## Wochenmodelle pflegen

Legen Sie unter **Wochenmodelle** die sieben Sollwerte und die Regeln für die Anrechnung fest. Über **Wochenmodell** bei einer aktiven Person können Sie eine [bestimmte Version für einen Zeitraum zuordnen](WOCHENMODELLE.md#eine-version-zuordnen-oder-wechseln).

## Abwesenheiten pflegen

1. Unter **Mitarbeitende** die Gesellschaft und bei der gewünschten Personalnummer **Abwesenheiten** öffnen. Dafür sind die [Fachrechte](RECHTE.md#abwesenheiten) erforderlich.
2. **Abwesenheit erfassen** wählen. Nur eine bereits wirksame Abwesenheit eintragen. **Urlaub**, **Krankheit** und **Berufsschule** sind fest vorgegeben. Die Art bleibt in der Personalverwaltung. Für medizinische Angaben oder Dokumente ist diese Funktion nicht vorgesehen.
3. Unter **Von** und **Bis** die Tage eintragen. Bei **Ganztägig** zählt der letzte Tag einschließlich. Für einen Teilzeitraum das Häkchen entfernen und beide Uhrzeiten in Berlin angeben. Bei einem Ende um 10 Uhr darf der nächste Einsatz um 10 Uhr beginnen. Doppelte oder ausfallende Ortszeiten bei der Zeitumstellung sind gesperrt.
4. Mit **Speichern** wird die Sperre sofort berücksichtigt. Über **Korrigieren** können Sie Art und Zeit ändern. **Widerrufen → Widerruf bestätigen** beendet diesen Eintrag endgültig. Frühere Fassungen mit Zeitpunkt und bearbeitender Mitgliedschaft bleiben unter **Historie** sichtbar.
5. Bei einem geänderten Stand **Neu laden** und die aktuelle Fassung prüfen. Jede weitere überlappende Sperre gilt unabhängig. Kontrollieren Sie die [betroffenen Einsätze](RESSOURCEN.md#verfügbarkeit-erneut-prüfen) mit der zuständigen Disposition.

Die Erfassung löst weder eine Antragstellung noch eine Änderung an Urlaubs- oder Arbeitszeitkonten aus.

## Qualifikationen pflegen

1. In **Mitarbeitende** die Stammgesellschaft öffnen. Unter **Qualifikationsarten → Art anlegen** einen neutralen Namen wie „Schaltberechtigung“ speichern. Der Katalog gilt im ganzen Mandanten. Namen von Personen, Nachweise und medizinische Angaben gehören hier nicht hinein.
2. Über **Zum Verzeichnis** zurückgehen. Unter der Personalnummer der richtigen Person **Qualifikationen → Qualifikation zuordnen** wählen. Art und Zeitraum eintragen und **Speichern** wählen. **Gültig bis** zählt einschließlich des gesamten Tages in Berlin. Bei einem eintägigen Zeitraum sind beide Daten gleich.
3. Ein falsches Datum über **Korrigieren** berichtigen. Bei falscher Person oder Art **Widerrufen** wählen, Angaben prüfen und **Widerruf bestätigen**. Danach die richtige Zuordnung neu erfassen. Die **Historie** zeigt je Zuordnung den damaligen Namen der Art, die Zeiträume, den Bearbeitungszeitpunkt und die Kennung der bearbeitenden Mitgliedschaft.
4. Nach einer Änderung die [Plantafel](PLANTAFEL.md#pflichtqualifikation) aktualisieren. Betroffene künftige Buchungen bleiben reserviert. Mit erneuter vollständiger Deckung entfällt die Kennzeichnung.

Über **Qualifikationsarten → Bearbeiten** lässt sich die Bezeichnung korrigieren. Entfernen Sie den Haken bei **Für neue Zuordnungen und Einsätze anbieten**, wenn die Art künftig aus der Auswahl verschwinden soll. Das widerruft keine bestehenden Zuordnungen. Für eine fachlich andere Anforderung legen Sie eine neue Art an.

Fehlen Schaltflächen, prüfen Sie die [getrennten Rechte](RECHTE.md#qualifikationen). Bei geänderten oder unbestätigten Daten zuerst **Neu laden** und den Stand vergleichen. Offene Eingaben gehen dabei verloren.

[Technischer Vertrag](../api/MITARBEITENDE-V1.md) · [Prüfprotokoll](../testing/P05-01-ACCEPTANCE.md)
