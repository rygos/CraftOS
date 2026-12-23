# Auftragsnummern: Vorbereitung für sichere Fortsetzung

[#369](https://github.com/rygos/CraftOS/issues/369) · Teil von [#365](https://github.com/rygos/CraftOS/issues/365) und P03-06. Reine Berechnung ohne Laufzeitanbindung, keine fachliche Umstellung, Migration, neue Berechtigung oder neue Importfunktion.

## Bestehende Regeln

- Ohne eigene Edition: direkte Anlage kann manuell erfolgen oder automatisch mit `AU-{NR}` und sechs Mindeststellen. Nach Einrichtung eines eigenen Nummernkreises ist die Anlage derzeit ausschließlich automatisch.
- Direkte Auftragsanlage, Übernahme eines angenommenen Angebots sowie die bediente Kundenakte/Projektübersicht verwenden denselben Gesellschaftsbezug. Die unveränderliche, eindeutige Auftragsnummer ist bereits eine dauerhafte Reservierung; kein zweites Nummernregister erforderlich.
- Projektnummern selbst bleiben eigenständige manuelle Gesellschaftsnummern. Angebot, Rechnung, Vertragsstände und externe Belegreferenzen behalten ihre separaten fachlichen Regeln.

## Berechnung

`OrderNumberContinuation` nutzt ausschließlich das bestehende validierte Format aus `OrderNumbers`. Literalzeichen, genau ein `{NR}`, optional `{JJJJ}` oder `{JJ}` und `{MM}` bleiben unverändert. Ausgabelänge und feste Breiten bestimmen die einzige mögliche Position des Zahlentokens, auch ohne Trennzeichen. Nur kanonische, vollständige ASCII-Format-Rückprüfung zählt; unzulässige Monatswerte, Jahr 0000, abweichende Auffüllung und beliebige Fremdnummern werden nicht als Folge interpretiert. Ein zweistelliges Jahr wird nur für die Formatprüfung auf 2000–2099 abgebildet; daraus wird kein historisches Datum abgeleitet. Jahres- und Monatswechsel setzen keine Folge zurück.

Ein nächster Mindestwert wird aus bisherigem Start, höchster echter Zuweisung und höchster echter Angebotsübernahme gebildet. Je eine vorhandene Auftragsnummer kann gegen das bisherige und das vorgeschlagene Format gefaltet werden. Dies speichert keine Historienliste, reserviert nichts und läuft pro Nummer über höchstens die vorhandene Format- und Nummernlänge. Nicht passende vorhandene Nummern bleiben dennoch durch die unveränderliche Auftragsidentität reserviert. Der Wert 1000000000000 markiert ausdrücklich Erschöpfung (keine vergebbare Nummer). Er kann nicht zurückgesetzt werden; der spätere Aufrufer muss die Erschöpfung vor jeder Vergabe oder Vorschau abweisen.

## Noch offen

Eine spätere Anwendung muss beide tatsächlichen Erzeugungswege (direkte Anlage und Angebotsübernahme), Revision/Konfigurationsrechte/M36, bestehende Gesellschaftssperre, alle betroffenen Masken (Einstellungen, Projektübersicht, Kundenakte, Angebotsgrundlage) gemeinsam umstellen. Konfigurationsprüfung muss unter der bestehenden Sperre alle autorisierten Auftragswurzeln in begrenzten Seiten prüfen; Voransicht ist keine Reservierung. Ein manuell benummerter neuer Auftrag aus einem Angebot darf keinen vorgetäuschten automatischen Serienverbrauch erzeugen; dafür sind Modus und Herkunftsmodell samt geschützter Migration gesondert zu prüfen. Legacy-Editionen und bestehende unveränderliche Zuweisungen bleiben unverändert. Eigene Projektnummerneinstellungen erfordern eine eigene fachliche Berechtigungsentscheidung. Keine neue allgemeine Nummernkreisberechtigung, keine Änderung steuerlicher Belege, keine externe Auftragsimportfunktion.

Erforderliche spätere Prüfungen: tatsächliche PostgreSQL-Parallelität, Scope und Rechte, Moduswechsel/Umschalten, konkurrierende direkte Anlage und Übernahme, Wiederholung/abweichender Inhalt, unveränderte Annahmedaten, historische Nummern, Erschöpfung, Migration und Wiederherstellung sowie echte API-/Browserprüfungen. Dieser Kern allein erfüllt #369 nicht.
