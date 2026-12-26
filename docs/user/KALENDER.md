# Kalender

Unter **Personal & Planung → Kalender** stehen die Termine der gewählten Gesellschaft für 28 Tage. Die Uhrzeit in der Liste bezieht sich auf Berlin. Bei anderen Zeitzonen zeigt der Eintrag zusätzlich die ursprüngliche Ortszeit. **Heute** springt zurück, **Zurück** und **Weiter** wechseln den Zeitraum. Über **Ab dem** und **Zeitraum anzeigen** öffnen Sie ein bestimmtes Datum.

## Anlegen und verschieben

1. **Termin anlegen** öffnen, einen aussagekräftigen internen Titel eingeben und den Betrieb oder eine aktive Person auswählen. Als Einsatzort ist eine Niederlassung möglich.
2. Datum, Beginn, Dauer zwischen 5 und 1.440 Minuten und Zeitzone festlegen. Unterstützt sind Berlin, London und UTC. Die Dauer ist die verstrichene Zeit. Im Frühjahr fehlende und im Herbst doppelte lokale Anfangszeiten sind gesperrt.
3. Bei **Wöchentlich** die Anzahl von 2 bis 52 Terminen und den Abstand von einer bis vier Wochen bestimmen. Die Anfangszeit am Ort bleibt über die Zeitumstellung hinweg erhalten. Ist eine der Zeiten unzulässig oder für dieselbe Person bereits belegt, bleibt die ganze Serie ungespeichert.
4. Über **Im Kalender anzeigen** zum ersten Termin springen. **Bearbeiten** oder **Absagen** betrifft nur den gewählten Termin, auch in einer Serie. Eine Absage verlangt eine Bestätigung und bleibt nachvollziehbar. Eine Verschiebung ändert die Serienposition nicht.

Für zentrale und lokale Einsätze gilt die [Standortfreigabe der Plantafel](PLANTAFEL.md).

## Gebuchte Einsätze

Bei über die [Plantafel](PLANTAFEL.md#pflichtqualifikation) oder die Ressourcenplanung gebuchten Einsätzen zeigt **Bearbeiten** mit Auswahlrecht die **Pflichtqualifikation**. Sie können die Vorgabe beibehalten oder eine aktive Art wählen. Beim Speichern prüft CraftOS auch nach einem Personenwechsel oder einer Verlängerung die gesamte Einsatzdauer. Bei **Qualifikation erneut prüfen** bleiben Zeit und Ressourcen reserviert. Zum Freigeben des Zeitraums **Absagen → Absage bestätigen** wählen.

## Persönliche Zeiten

Die Rechte für Betrieb, eigenen Kalender und Disposition werden getrennt vergeben. Der persönliche Kalender setzt eine aktive Verknüpfung zwischen Personal und eigener Mitgliedschaft voraus. Nur dort lässt sich ein eigener Termin als **Privat** markieren. Die Disposition sieht dann ausschließlich die Belegung der Person. Titel, Empfänger und Bearbeitung bleiben geschützt. Eine spätere Zuordnung zu einem anderen Konto überträgt keinen privaten Titel.

## Kunden informieren

Wer das Versandrecht und Zugriff auf Kunden und Kontakte hat, kann beim Anlegen **Testpostfach** wählen, einen Kunden suchen und einen Kontakt auswählen. Das bestätigt noch keinen Termin. Erst mit dem Status **Bestätigt** wird eine Bestätigung erzeugt. Eine Änderung am bestätigten Termin oder seine Absage erzeugt die passende Folgemeldung.

Die Nachricht nennt nur Vorgang, Datum, Uhrzeit und Zeitzone. Der Testkanal nimmt nur aktuelle Adressen unter `.test` an. Ein deaktivierter Kanal, fehlende Adresse, archivierter Kunde oder veralteter Kontaktstand erzeugt keine ausgehende Nachricht. Die Endung `@unavailable.test` simuliert einen Ausfall. Das Ergebnis steht direkt am Termin. Bei einer fehlenden Antwort zuerst den Kalender neu laden und den Stand prüfen.

[Technischer Vertrag](../api/KALENDER-V1.md) · [Prüfprotokoll](../testing/P05-02-ACCEPTANCE.md)

## Dedizierte Testkalender

Die [Testeinrichtung](../testing/P05-12-KALENDERABGLEICH.md) ist standardmäßig ausgeschaltet. Nur die eingetragene Person mit Inhaberzugang sieht unter der Terminübersicht **Testkalender**. Für echte Konten ist eine gesonderte Freigabe erforderlich. Ausschließlich ein separates Testkonto und den freigegebenen Kalender **CraftOS Test** verwenden.

1. **Verbindungen anzeigen** und den vorgesehenen Anbieter verbinden. Das neue Fenster dient der Einwilligung. Beide Anbieter werden einzeln verbunden und getrennt.
2. Einen einzelnen bestätigten Betriebstermin ohne Person, Ressourcenbuchung oder Kundenkontakt wählen. Den Eintrag für das Ziel freigeben. Erst **Neutralen Termin senden** überträgt die Uhrzeit und den festen Titel „CraftOS Test“. Der örtliche Titel bleibt in CraftOS. Es gibt keine Einladung.
3. Bei **Anlage ungeklärt** nur **Zuordnung nachprüfen** verwenden. Ein erfolgloses Nachsehen kann auch einen verschobenen Termin bedeuten. Keine zweite Kopie von Hand anlegen. Änderungen am lokalen Termin erfordern eine neue fachliche Prüfung.
4. Über **Ab dem** und **Zeitraum anzeigen** den Beginn wählen. **Sieben Tage prüfen** liest eine Woche ab Mitternacht UTC. Die Anzeige verwendet Berliner Ortszeit. Externe Belegungen sind höchstens 15 Minuten gültige Planungshinweise. Sie sperren oder buchen keinen Termin.
5. Bei einer Abweichung die beiden Stände vergleichen. **CraftOS-Termin beibehalten** bestätigt nur die geprüfte Fassung. Der externe Stand bleibt unverändert. Eine weitere Änderung öffnet eine neue Prüfung.
6. Bei abgelaufener Einwilligung dasselbe Testkonto erneut verbinden. Die Zuordnungen bleiben bestehen. Zum Beenden **lokal trennen** und im Testkonto die App-Freigabe entfernen. Bereits angelegte Einträge bleiben dort erhalten.

**Wenn du die Verbindung während des Sendens trennst**, kann der Anbieter den bereits abgeschickten Termin noch anlegen. Das Trennen löscht dort keinen Eintrag. Auch bei einer gesperrten Sitzung oder einem gesperrten Konto kann die Bestätigung in CraftOS fehlen. Nach erneuter Anmeldung und gegebenenfalls erneuter Verbindung mit demselben Testkalender bei **Anlage ungeklärt** nur **Zuordnung nachprüfen** wählen. Bleibt die Suche ergebnislos, den Fall offen lassen und keinen zweiten Eintrag anlegen.
