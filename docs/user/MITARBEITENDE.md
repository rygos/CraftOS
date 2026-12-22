# Mitarbeiterstammdaten

Für die Einsatzplanung genügt ein Eintrag im Personalverzeichnis. Auch eine Person ohne Anmeldekonto kann hier geführt werden.

## Eine Person anlegen

1. Im richtigen Mandanten **Personal & Planung → Mitarbeitende** öffnen. Bei mehreren Gesellschaften die Stammgesellschaft wählen.
2. **Person anlegen** wählen, die dauerhafte Personalnummer, Vor- und Nachnamen sowie die Tätigkeit eintragen. Im Mandanten darf jede Personalnummer nur einmal vorkommen. Kleinbuchstaben werden in Großbuchstaben umgewandelt.
3. Die Niederlassung und bei Bedarf ein Team wählen. **Übergreifend** lässt die Niederlassung offen. Nach einem Wechsel prüft CraftOS, ob das Team weiter passt.
4. Eine Kontoverknüpfung ist optional und nur mit einer eigenen Berechtigung möglich. Sie ersetzt keine Freigabe und ändert weder Passwort noch Zugriffsrechte.
5. Mit **Person speichern** abschließen. Unter **Zum Verzeichnis** den Eintrag prüfen.

## Suchen und ändern

Name, Nummer oder Tätigkeit eingeben, den Status auswählen und **Filtern** drücken. Die beiden Statuszahlen zählen die ganze Gesellschaft. „Angezeigt“ zählt die aktuell geladenen Treffer. **Weitere Personen** lädt die nächste Seite, **Zurücksetzen** zeigt wieder alle.

Mit Schreibrecht öffnet der Name die Bearbeitung. Den Status auf **Inaktiv** setzen, wenn die Person nicht mehr eingesetzt wird. Ihre Nummer und bisherige Zuordnung bleiben erhalten. Einen Anmeldezugang bei Bedarf separat in der Benutzerverwaltung sperren. **Aktiv** hebt die Inaktivität wieder auf.

Falls ein Konto oder eine Personalnummer bereits belegt ist, die Zuordnung prüfen. Wurde der Eintrag zwischenzeitlich geändert oder fehlt die Antwort nach dem Speichern, zuerst **Verzeichnis neu laden** wählen. Dabei verwirft CraftOS offene Eingaben. Anschließend den gespeicherten Stand vergleichen und nur noch fehlende Änderungen eintragen.

Erfassen Sie hier ausschließlich Angaben für die Einsatzplanung. Lohn-, Gesundheits- und Vertragsdaten gehören nicht in diese Felder.

## Qualifikationen pflegen

1. In **Mitarbeitende** die Stammgesellschaft öffnen. Unter **Qualifikationsarten → Art anlegen** einen neutralen Namen wie „Schaltberechtigung“ speichern. Der Katalog gilt im ganzen Mandanten. Namen von Personen, Nachweise und medizinische Angaben gehören hier nicht hinein.
2. Über **Zum Verzeichnis** zurückgehen. Unter der Personalnummer der richtigen Person **Qualifikationen → Qualifikation zuordnen** wählen. Art und Zeitraum eintragen und **Speichern** wählen. **Gültig bis** zählt einschließlich des gesamten Tages in Berlin. Bei einem eintägigen Zeitraum sind beide Daten gleich.
3. Ein falsches Datum über **Korrigieren** berichtigen. Bei falscher Person oder Art **Widerrufen** wählen, Angaben prüfen und **Widerruf bestätigen**. Danach die richtige Zuordnung neu erfassen. Die **Historie** zeigt je Zuordnung den damaligen Namen der Art, die Zeiträume, den Bearbeitungszeitpunkt und die Kennung der bearbeitenden Mitgliedschaft.
4. Nach einer Änderung die [Plantafel](PLANTAFEL.md#pflichtqualifikation) aktualisieren. Betroffene künftige Buchungen bleiben reserviert. Mit erneuter vollständiger Deckung entfällt die Kennzeichnung.

Über **Qualifikationsarten → Bearbeiten** lässt sich die Bezeichnung korrigieren. Entfernen Sie den Haken bei **Für neue Zuordnungen und Einsätze anbieten**, wenn die Art künftig aus der Auswahl verschwinden soll. Das widerruft keine bestehenden Zuordnungen. Für eine fachlich andere Anforderung legen Sie eine neue Art an.

Fehlen Schaltflächen, prüfen Sie die [getrennten Rechte](RECHTE.md#qualifikationen). Bei geänderten oder unbestätigten Daten zuerst **Neu laden** und den Stand vergleichen. Offene Eingaben gehen dabei verloren.

[Technischer Vertrag](../api/MITARBEITENDE-V1.md) · [Prüfprotokoll](../testing/P05-01-ACCEPTANCE.md)
