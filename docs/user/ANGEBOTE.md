# Angebote erstellen, freigeben und annehmen

[Kalkulation](KALKULATION.md) · [Vorlagen](VORLAGEN.md) · [Schnittstelle](../api/QUOTES-V1.md) · [Abnahme](../testing/P03-02-ACCEPTANCE.md)

Im Bereich **Angebote** lassen sich auch [Leistungsverzeichnisse einlesen und exportieren](GAEB.md). Eine Kopie der geprüften Positionen kann als Ausgangspunkt für eine Angebotsvariante dienen.

## Gesellschaft und Texte vorbereiten

**Angebot erstellen** und **Ins Angebot übernehmen** prüfen zuerst, ob für die Gesellschaft eine verwendbare Vorlage vorliegt. Wenn die erste Seite nur gesperrte Vorlagen enthält, können Sie mit **Weitere Vorlagen laden** weitersuchen. Erst mit einer verwendbaren Vorlage lädt CraftOS die Kundenauswahl und die freigegebenen Positionsquellen. Kunde und Vorlage wählen Sie selbst.

1. Im gewünschten Mandanten die Gesellschaft einrichten, das Vorlagenmodul aktivieren und einen Briefkopf erfassen. Unter **Dokumentvorlagen** eine deutsche Vorlage veröffentlichen. Die Wortmarke, Akzentfarbe und das optionale Firmenlogo werden in das Angebot übernommen. Das Logo als PNG wählen. Die Vorschau zeigt die auf weißer Fläche eingepasste Grafik.
2. Für feste Texte den Vorlagentext oder veröffentlichte eigene Felder nutzen. `{{feld.SERVICE}}` setzt beispielsweise den freigegebenen Wert des Felds SERVICE ein. Mit `{{text}}` bleibt Platz für eine Nachricht je Angebot. Eingeschränkte oder gesperrte Werte können nicht in ein Angebot übernommen werden.
3. Für eine englische Ausgabe eine eigene Vorlage mit übersetzten Texten veröffentlichen. Falls beide Fassungen gleich aussehen sollen, dieselbe Wortmarke, dasselbe Logo, dieselbe Farbe und denselben Briefkopf verwenden. Texte und Feldwerte übersetzt die Anwendung nicht automatisch.
4. Im **Kundenstamm** den aktiven Kunden und seine Adressauswahl prüfen. Die gewählte Rechnungsanschrift wird im Empfängerfeld verwendet. Ohne diese Anschrift erscheint im Entwurf nur der Kundenname.

## Angebot erfassen

Unter **Angebote** die Gesellschaft wählen und auf **Angebot erstellen** klicken. Kunden, Angebotsdatum, Gültigkeit und Währung festlegen. Deutsche Vorlage auswählen, Titel und gegebenenfalls Nachricht eintragen. Für die zweite Fassung **Englische Ausgabe ergänzen** aktivieren. Englische Bezeichnungen für Varianten, Pakete und alle Positionen einschließlich nicht gewählter Alternativen eintragen.

Jede Variante hat ihren eigenen Namen und ihre eigene Nettosumme. Mit **Variante 1 kopieren** lassen sich die Eingaben übernehmen und beispielsweise einzelne Ausstattungsmerkmale austauschen. Den kopierten Stand vor dem Speichern neu benennen.

| Positionsart | Auswahl und Wirkung |
| --- | --- |
| Pflichtposition | Ist immer enthalten. |
| Alternative | Mindestens zwei Positionen mit demselben Gruppenkürzel anlegen, etwa A. Genau eine davon wählen. Für eine zweite unabhängige Gruppe ein neues Kürzel verwenden. |
| Optional | Zählt nur bei **In die Auswahl aufnehmen**. |
| Auf Bedarf | Menge und Preis beschreiben die mögliche Zusatzarbeit. Nur bei ausdrücklicher Auswahl zählt sie zur Summe. |

Bei **Eigene Position** Bezeichnung, Menge, Einheit und externen Einzelpreis angeben. Bei **Stückliste oder Leistung** die Fassung wählen und Menge sowie externen Einzelpreis eintragen. Der interne Stand hält die aufgelösten Komponenten fest. Auf dem Angebot erscheint die Hauptposition. Bei **Kostenvoranschlag** die gespeicherte Nettosumme aus derselben Währung als Pauschale übernehmen. Gesperrte Berechnungen stehen nicht zur Verfügung.

Für eine Zwischensumme dieselbe Bezeichnung unter **Ausstattungspaket** für alle zugehörigen Positionen eintragen. Sie ist bereits in der Gesamtsumme enthalten. Bei einer englischen Ausgabe den Paketnamen in allen Positionen gleich übersetzen.

## Auswahl prüfen und drucken

**Entwurf speichern** hält den Stand mit seinen ausgewählten Positionen fest. Die Variantenübersicht zeigt ihre gespeicherten Beträge. In der Detailansicht die Auswahl ändern und **Auswahl berechnen** drücken. Die Vorschau verändert keinen gespeicherten Betrag. **Gespeicherte Auswahl** führt zum ursprünglichen Stand und zu den PDF-Schaltflächen zurück.

Beispiel mit 180 EUR Planung, zwei Sätzen zu 520,50 EUR und 1,5 m Abdeckung zu 20,50 EUR. Mit der Abdeckung ergeben sich 1.251,75 EUR. Bei der anderen Variante sind stattdessen 1.300 EUR für das Anschlusspaket und 160 EUR Nacharbeit gewählt. Mit der Planung ergeben sich 1.640,00 EUR. Die nicht gewählten Preise sind im Dokument ausdrücklich als nicht enthalten gekennzeichnet.

Im heruntergeladenen Dokument Kopf, Anschrift, Gültigkeit, Pflichttexte, Summen, Sprache und letzte Seite prüfen. Die Ausgabe bleibt ein Entwurf ohne Freigabe und enthält Nettobeträge. Änderungen der Stammdaten überschreiben den gespeicherten Stand nicht. Gesperrte Feldzugriffe können den späteren Abruf verhindern. Dann muss eine berechtigte Person die Feldfreigabe klären.

## Fassungen speichern und vergleichen

1. **Angebote** öffnen, Gesellschaft und Angebot wählen. Die Liste zeigt je Angebot die jüngste Fassung. Unter **Versionsverlauf** stehen frühere Stände, Änderungsgründe und Zeitpunkt. **Bearbeitendes Konto** aufklappen, um die Konto-ID zu sehen.
2. In der aktuellen Fassung **Neue Fassung** wählen und den Grund in einem Satz eintragen. Der Grund bleibt intern. Die Vorbelegung stammt aus dem gespeicherten Stand. Vorübergehende Häkchen der Vorschau gehen nicht in das Formular ein.
3. Frist, Positionsauswahl, eigene Mengen und externe Preise anpassen. Eine übernommene Stückliste behält ihre Menge, da ihre Bestandteile für genau diese Menge aufgelöst wurden. Bei einer Pauschale aus der Kalkulation bleiben Menge und Preis fest. Pro Alternativgruppe weiterhin genau eine Position wählen.
4. Zum Ändern des Angebotsdatums **Datum und Vorlagen neu wählen** aufrufen. Dann alle bisher verwendeten Sprachen mit aktuellen Vorlagen, Titel und benötigtem Freitext ausfüllen. So stimmen Datumsangaben im Fließtext und im Kopf überein. Mit **Bisherige Texte und Datum behalten** die Neuauswahl verwerfen. Der Empfänger bleibt in beiden Fällen auf dem Stand des Erstdokuments.
5. **Neue Fassung speichern** erzeugt die nächste Nummer unter derselben Angebots-ID. Bei einem Konflikt die eigenen Änderungen prüfen, abbrechen und **Verlauf aktualisieren** wählen. Die zuletzt gespeicherte Fassung öffnen, vergleichen und nur noch benötigte Änderungen neu eingeben.
6. Im Verlauf **Mit Stand 1 vergleichen** wählen. Die Ansicht zeigt die frühere Fassung links bzw. zuerst, die spätere rechts bzw. danach. Je Variante stehen beide Nettobeträge und ihre Differenz über den geänderten Mengen, Preisen und der Auswahl. Bei geänderten Vorlagen die Sprachzeile aufklappen. Für die damalige Ausgabe **Stand 1 öffnen** und die PDF-Schaltfläche der gewünschten Variante verwenden.

### Beispiel

Sechs Ventile zu je 85,50 EUR ergeben 513,00 EUR. Mit einem neuen Satz von 90,50 EUR und 105,00 EUR für die Inbetriebnahme ergibt die zweite Fassung 648,00 EUR. Die PDF-Datei von Stand 1 zeigt weiterhin 513,00 EUR. Beide Fassungen sind Entwürfe. Der Versionswechsel bewirkt keine Freigabe und keinen Versand.

## Im Kundenportal freigeben

1. Im Betrieb die jüngste Fassung öffnen. Unter **Freigabe und Annahme** Namen, Empfängeranschrift, Datum, Gültigkeit und alle Varianten prüfen. Die Freigabe übernimmt nur gespeicherte Positionen. Ein Angebot mit veralteten Kundendaten muss mit den aktuellen Daten neu erstellt werden.
2. Die Partei und ihre Vertretungsberechtigung klären. Der Kunde meldet sich mit seinem persönlichen Konto an und teilt die unter **Mandanten** angezeigte **Konto-ID** über einen vereinbarten Weg mit. Das Konto darf weder dem Freigebenden noch dem letzten Bearbeiter gehören. Eine Mitgliedschaft im Betrieb ist nicht erforderlich.
3. Die Konto-ID eingeben, die Sprache wählen und den Grund für die interne Entscheidung eintragen. Prüfen, ob gerade dieses Konto die angezeigte Fassung annehmen darf. Den Haken setzen und **Im Portal freigeben** wählen. Änderungen am Konto oder der Sprache setzen den Haken zurück.
4. Dem Empfänger die angezeigte **Mandanten-ID des Betriebs** mitteilen. Die Anwendung versendet keine E-Mail. Das Angebot steht in seinem persönlichen Portal bereit. Konto-ID und Mandanten-ID sind zwei unterschiedliche Angaben.

Bis zur Annahme lässt sich eine Veröffentlichung über **Freigabe zurückziehen** mit Angabe eines Grunds beenden. Auch aus der Angebotsliste ist die Aktion über **Verwalten** beim Status erreichbar. Diesen Weg verwenden, falls ein gesperrtes Vorlagenfeld das Öffnen des ursprünglichen Angebots verhindert. Eine spätere Änderung am Kundenstamm oder an der Vorlage nimmt ein bereits freigegebenes Angebot nicht zurück. Bei einem Fehler in der Zuordnung sofort zurückziehen.

Nach der Rücknahme verschwindet das Angebot aus dem Portal. Im Versionsverlauf eine neue Fassung erstellen und gegebenenfalls neu freigeben. Solange die Freigabe besteht, bleibt die Fassung für Änderungen gesperrt. Auch eine abgelaufene Freigabe vor einer Änderung zurückziehen.

## Als Kunde prüfen und annehmen

1. Persönlich anmelden und **Kundenportal → Meine Angebote** öffnen. Die Mandanten-ID des Betriebs einfügen und **Meine Angebote anzeigen** wählen. Die lokale Entwicklungsanmeldung des Betriebs ist kein Kundenzugang.
2. Den Titel öffnen. Unter **Absender und Empfänger** die Angaben prüfen. Die gewünschte Variante wählen und alle enthaltenen Leistungen, Preise, Texte und die Gültigkeit prüfen. Die Beträge sind netto. Einzelne Positionen können Sie hier nicht neu zusammenstellen. Bei Änderungsbedarf wenden Sie sich vor der Annahme an den Betrieb.
3. Vor- und Nachnamen eingeben. Auf Wunsch mit **Zeichnung ergänzen** per Finger, Stift oder Maus unterschreiben. Eine einzelne Linie lässt sich rückgängig machen. **Ohne Zeichnung fortfahren** verwirft alle Linien. Der Name und die ausdrückliche Bestätigung genügen, auch bei reiner Tastaturbedienung.
4. Die Erklärung mit Titel, Stand, Variante und Betrag lesen und bestätigen. Ein Variantenwechsel leert alle Eingaben zur Unterschrift. **Angebot verbindlich annehmen** speichert die Entscheidung abschließend. Bei einer unterbrochenen Verbindung zuerst die Liste neu öffnen und den Stand prüfen.
5. Über **Annahmenachweis als PDF** den Nachweis speichern. Nach der Annahme führt ein erneuter Klick auf den Titel zum Nachweis. Die Auswahl bleibt auch nach Fristende sichtbar. Heruntergeladene Dokumente enthalten persönliche Daten und gehören an einen geschützten Speicherort.

Im Betrieb **Freigabe und Annahme → Status aktualisieren → Annahmenachweis öffnen** wählen. Der Nachweis erfordert ein eigenes Leserecht. Die PDF-Schaltflächen am ursprünglichen Entwurf liefern weiterhin die damalige Entwurfsausgabe. Unter **Konto, Fassung und Prüfsumme** stehen die eindeutigen Kennungen und die Prüfsumme der freigegebenen Angebotsdaten.

Diese Funktion erfasst eine einfache elektronische Unterschrift. Sie prüft weder die reale Vertretungsmacht der Person noch gesetzliche Formanforderungen und erzeugt keine qualifizierte elektronische Signatur. Vor dem produktiven Einsatz sind Vertragsart, Pflichtangaben, Steuern, Datenschutz und Aufbewahrung fachlich zu klären. [Technische Prüfung und Grenzen](../testing/P03-04-ACCEPTANCE.md).

## Aus einer Annahme einen Auftrag anlegen

1. Im Betrieb **Angebote** und die Gesellschaft wählen. Das angenommene Angebot öffnen. Gibt es inzwischen einen internen Folgeentwurf, führt **Angenommenen Stand öffnen** mit der angezeigten Nummer zur vereinbarten Fassung.
2. Unter **Freigabe und Annahme → Auftrag prüfen** die gewählte Variante, Leistungen, Nettobetrag und Adressen kontrollieren. Die Paketsummen sind schon enthalten. Bei einer Abweichung zur aktuellen Anschrift im Kundenstamm erst die Klärung im Betrieb abwarten. Die Übernahme verwendet die damaligen Daten.
3. **Auftrag anlegen** vergibt die nächste freie Nummer für die Gesellschaft. Mit reinem Leserecht sehen Sie die Auftragsgrundlage ohne diese Aktion. Ein erneuter Aufruf zeigt denselben Auftrag. Das System verschickt keine Bestätigung.
4. Über **Kundenstamm → Kunde → Aktivitäten und Vertrieb → Historie** den Eintrag mit der Auftragsnummer öffnen und **Auftragsgrundlage öffnen** wählen. Unter **Verknüpfungen und Prüfsumme** stehen die Kennungen von Angebot, Freigabe, Annahme und Auftrag sowie das anlegende Konto. Für den unterschriebenen Nachweis ist weiterhin das gesonderte Recht im Angebot erforderlich.

### Spätere Änderungen prüfen

Nach der Annahme lässt sich über **Versionsverlauf → Internen Folgeentwurf anlegen** zum Beispiel eine teurere Ausführung durchrechnen. Die neue Fassung bleibt intern und lässt sich nicht im Portal freigeben. Der angenommene Stand bleibt unverändert. Auch wenn der Auftrag erst später angelegt wird, zählt der vereinbarte Preis. Zur Kontrolle im **Versionsverlauf** beide Stände vergleichen. Eine Vertragsänderung muss gesondert vereinbart werden.

[Technische Prüfung und Grenzen](../testing/P03-05-ACCEPTANCE.md)
