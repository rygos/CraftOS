# Kundenaktivitäten und Vertrieb

[API und Rechte](../api/ACTIVITIES-V1.md) · [Prüfprotokoll](../testing/P02-04-ACCEPTANCE.md) · [Kundenstamm](KUNDEN.md)

Wählen Sie den Betrieb, öffnen Sie in der Navigation den **Kundenstamm**, wählen Sie den Kunden und anschließend **Aktivitäten und Vertrieb**. Die Auswahl richtet sich nach Ihren Leserechten. Der Bereich **Ansicht aktualisieren** lädt den aktuellen Stand. Nicht gespeicherte Eingaben gehen dabei verloren.

## Kundenhistorie und Gesprächsnotizen

Die Historie beginnt mit dem neuesten Ereignis. Sie zeigt Änderungen des Kundenprofils, berechtigte Adressänderungen, Aufträge, Nachrichten und Gesprächsnotizen. Das Datum richtet sich nach der Zeitzone des Geräts. **Ältere Einträge** lädt die nächsten 25 Einträge. Nur sichtbare Ereignisse zählen. Über einen unterstrichenen Eintrag öffnen Sie das Original. Profilereignisse bezeichnen die jeweilige Änderung, eine frühere Profilfassung wird dabei nicht rekonstruiert.

Für **Auftrag erfassen** wählen Sie eine Gesellschaft und geben einen Titel ein. Für die automatische Nummer lassen Sie das Feld Auftragsnummer leer. Eine manuelle Nummer ist nur vor der ersten eigenen Konfiguration möglich. Öffnen Sie am Original die [Auftragsbestätigung](PROJEKTE.md#aufträge-bestätigen). Das Auftragsregister bildet den Eingang ab. Für ein bereits angenommenes Angebot nutzen Sie stattdessen die [Übernahme ins Auftragsregister](ANGEBOTE.md#aus-einer-annahme-einen-auftrag-anlegen). Beim zugehörigen Auftrag können Sie dann die Auftragsgrundlage öffnen. **Nachricht dokumentieren** legt ein Original im Kommunikationsmodul an, ohne einen Versand auszulösen. Wählen Sie den Geltungsbereich ausdrücklich aus. Für mandantenweite Nachrichten werden zusätzliche Rechte benötigt. Bei einer Gesellschaft müssen Sie zu dieser zugelassen sein. Nutzen Sie **Nur ich** für persönliche Nachrichten und **Berechtigtes Team** für gemeinsame Einträge. Die Sichtbarkeit kann nach dem Speichern nicht erweitert werden.

Über **Aufgabe aus Nachricht** können Sie einen eigenen Titel, die Zuständigkeit und eine Fälligkeit erfassen. Unter **Interne Aufgaben** sehen Sie eigene und zugewiesene Aufgaben, bei Bedarf auch die erledigten. [Anleitung und Leserechte](TERMINPLAN.md#aus-einer-nachricht-eine-aufgabe-machen).

Unter **Notizen** hält der Vertrieb Gesprächsnotizen getrennt von Nachrichten fest. Sie beginnen privat. Eine Teamnotiz ist für berechtigte Personen desselben Mandanten lesbar. Keine vertraulichen Preis- oder Zugangsdaten in Freitext übernehmen. Nach Archivierung bleibt die Historie lesbar. Neue Einträge und neue Portalfreigaben werden abgelehnt.

## Konditionen

1. **Gruppe anlegen** speichert Kürzel und Bezeichnung für den Mandanten. Unter **Gruppe zuordnen** legen Sie das Wirksamkeitsdatum fest. Am Stichtag zählt die letzte bis dahin gültige Zuordnung. **Ohne Gruppe** beendet ab diesem Tag die Verwendung der Gruppe.
2. **Kondition anlegen** erfasst den Preis für den einzelnen Kunden oder für eine Gruppe. Verwenden Sie einen stabilen Leistungscode, eine Währung, einen nichtnegativen Einzelpreis und einen Rabatt zwischen 0 und 100 Prozent. Preise haben bis zu vier Nachkommastellen, Rabatte bis zu zwei. Die Währung wird nicht umgerechnet.
3. Der Beginn gehört zur Laufzeit, das optionale Enddatum bereits zur nächsten Periode. Gleiche Zeiträume für dieselbe Kombination aus Ziel, Leistungscode und Währung dürfen sich nicht überschneiden. Der Einstieg erfasst feste Zeiträume. Ohne Ende lässt sich noch keine Folgeperiode anlegen.
4. **Preis prüfen** zeigt für einen Stichtag beide Fundstellen. Die individuelle Kondition ersetzt den gesamten Gruppenwert einschließlich Rabatt. Rabatte werden nicht addiert. Ohne Treffer ist kein Preis bestimmt. Diese Abfrage erstellt weder einen Rechnungsbetrag noch eine Preiszusage.

## Verkaufschancen und Wiedervorlagen

Wählen Sie für einen Interessenten **Pipeline → Verkaufschance anlegen**. Erfassen Sie Vorhaben und Wiedervorlagedatum. Die Chance gehört Ihrer aktuellen Mitgliedschaft. Beim Übergang von **Neu** zu **Qualifiziert** beschreiben Sie Bedarf oder nächsten Schritt. Danach kann die Chance in die **Angebotsphase** und von dort zu **Gewonnen** wechseln. **Verloren** beendet jede offene Phase. In derselben Phase lässt sich nur der Wiedervorlagetermin ändern.

**Wiedervorlagen suchen** zeigt die eigenen offenen Chancen dieses Kunden bis einschließlich des gewählten Tages. Termine sind Kalendertage. Archivierte Kunden und abgeschlossene Chancen sind von der Fälligkeitssuche ausgenommen. Ein veralteter Stand verlangt erneutes Laden. Eine Neuaufnahme in den Mandanten überträgt keine früheren Verkaufschancen.

## Rückmeldungen und Kundenportal

**Bewertungen** trennt direkt erfasstes Feedback und Rückmeldungen zu freigegebenen Aufträgen. Jede Liste zeigt Anzahl und arithmetischen Mittelwert für den zuletzt vom Server gelieferten Lesebereich dieses Kunden, getrennt nach direktem Feedback im Mandanten und Portalrückmeldungen zu den beim Abruf berücksichtigten Gesellschaften. Die Zahl der geladenen Einträge steht separat; sie kann durch die Seiteneinteilung kleiner sein. Null Bewertungen bedeutet kein Mittelwert; eine nicht verfügbare Portalansicht ist dagegen keine Nullbewertung. Mit **Ansicht aktualisieren** laden Sie den Stand erneut. Ein Punkt bedeutet sehr unzufrieden, fünf Punkte sehr zufrieden. Kommentare sind optional. Es gibt keine öffentliche Anzeige.

1. Das Kundenkonto benötigt eine eigene Anmeldung. Prüfen Sie die Zuordnung zum Kunden vor der Freigabe. Unter **Historie** öffnen Sie den Auftrag und tragen die geprüfte Konto-ID sowie eine für Kunden geeignete Bezeichnung ein. Teilen Sie dem Kunden die Mandanten-ID des Betriebs auf dem vereinbarten Weg mit. Das Konto braucht dafür keine Firmenmitgliedschaft.
2. Nach Anmeldung öffnet der Kunde im **Kundenportal** über die Mandanten-ID seine Vorgänge. Das Portal zeigt nur freigegebene Bezeichnungen, Zeitpunkt und Bewertungsstatus. Pro aktiver Freigabe ist eine Bewertung möglich. Sie lässt sich nicht nachträglich überschreiben.
3. Das CRM zeigt die Rückmeldung über **Bewertungen → Auftrag anzeigen** am Original. **Freigabe aufheben** beendet den Zugriff des Kunden. Die bereits abgegebene Rückmeldung bleibt intern erhalten. Prüfen und widerrufen Sie nicht mehr benötigte Freigaben auch bei Archivierung des Kunden.

## Optionale Bonitätsprüfung

Im Auslieferungszustand ist kein Dienst aktiv. Nur eine Entwicklungsinstanz mit `CRAFTOS_DEMO_CREDIT=synthetic-v1` bietet die lokale Testfunktion an. Der Mandantenersteller dokumentiert zwei getrennte synthetische Prüfreferenzen, etwa `REVIEW-123` und `BASIS-123`, sowie die maximale Testaufbewahrung von 1 bis 30 Tagen. **Testadapter aktivieren** schaltet die Testanfrage für berechtigte Mitarbeiter frei. **Testadapter deaktivieren** löscht die Konfiguration aus dem aktiven Profil.

Der Aufruf gibt nur die feste Testreferenz `DEMO-OK` an einen Adapter im selben Prozess. Er speichert weder Anfrageinhalt noch Ergebnis oder Score. Ein Ereignis dokumentiert erfolgreiche Ausführung, Benutzer und Zeit. Bei Ausfall gibt es keine Bewertung, Wiederholung oder Vertragsentscheidung. Die eingegebenen Referenzen werden formal geprüft und sind keine fachliche Freigabe.

Für einen realen Anbieter bleiben insbesondere Zweck und Datenumfang, einschlägige Rechtsgrundlage, gegebenenfalls Einwilligung und Widerruf, Anbieterprüfung, Information, Löschfristen, Betroffenenrechte sowie die Grenzen automatisierter Entscheidungen fachlich zu klären. Prüfgrundlagen sind [DSGVO, insbesondere Art. 5, 6 und 22](https://eur-lex.europa.eu/eli/reg/2016/679/oj/deu) und die [Einordnung von § 31 BDSG](https://www.gesetze-im-internet.de/bdsg_2018/__31.html). Es gibt keinen konfigurierbaren externen Endpunkt und keine Produktivfreigabe.

Für Änderungen an einem bestehenden Auftrag öffnen Sie [Vertrag und Nachträge](NACHTRAEGE.md). Die Portalbewertung ist von der Entscheidung über einen Nachtrag getrennt.

Nach dem vereinbarten Vertragsstand folgt die [Rechnung](RECHNUNGEN.md). Prüfen Sie zuvor die ausgewählte Rechnungsanschrift im Kundenstamm und gegebenenfalls die Geschäftsrolle des abweichenden Empfängers.
