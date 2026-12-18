# Wareneingang prüfen und buchen

Unter **Einkauf → Bestellungen → Wareneingang** sehen Sie die Liefertermine Ihrer Gesellschaft. Haben Sie gerade Bedarfe ausgewählt, wählen Sie zuerst **Auswahl aufheben**. Alternativ öffnen Sie in einer gesendeten oder bestätigten Bestellung die gewünschte Position über **Wareneingang**.

## Liefertermine überwachen

**Offene Mengen** zeigt die noch erwarteten Positionen nach Liefertermin. **Überfällig** schränkt die Liste auf Rückstände vor dem heutigen Geschäftstag ein. Auch für **Vollständig geliefert** kann die Qualitätsprüfung noch ausstehen. Öffnen Sie eine Position über den Artikelnamen. Prüfen Sie Bestellnummer, Position, Ziel und Einheit.

Für eine neue Zusage wählen Sie **Liefertermin ändern**. Geben Sie das Datum und die Begründung ein. Nach **Termin speichern** bleibt der ursprüngliche Bedarf sichtbar. Die bisherigen Zusagen stehen unter **Terminverlauf**. Wenn nur ein Teil angekommen ist, bezieht sich die neue Zusage auf den Rest.

## Teillieferung erfassen

1. Wählen Sie **Lieferung erfassen**. Tragen Sie Lieferschein, Zeile, Eingangsdatum und Menge ein. Eine Lieferscheinzeile kann pro Lieferant in derselben Gesellschaft nur einmal erfasst werden. Bei Serienführung erfassen Sie je Gerät eine eigene Zeile.
2. Prüfen Sie den Zielplatz. Bei einem Lagerbedarf muss das Lagerkürzel passen. Für eine Lieferung zur Baustelle muss die Projektnummer der Zuordnung am Baustellenlager entsprechen. Bei einer Artikelvariante brauchen Sie dort einen Lagerartikel mit derselben Einheit. Bei nur einem passenden beschreibbaren Platz ist dieser vorausgewählt.
3. Ergänzen Sie bei Bedarf einen Hinweis und wählen Sie **Eingang speichern**. Der Rückstand sinkt sofort. In den Bestand gelangt die Ware erst nach Prüfung und Buchung.

Sind zum Beispiel zwölf Schienen bestellt und wurden davon sechs angeliefert, bleiben sechs offen. Wurden die Schienen in zwei Lieferzeilen zu vier und zwei Stück erfasst, können Sie vier freigeben und zwei sperren. Jede Entscheidung gilt für die gesamte gewählte Zeile.

## Qualität entscheiden

Wählen Sie **Qualität prüfen**, prüfen Sie den richtigen Lieferschein und geben Sie eine Begründung ein. Bestätigen Sie Sperre oder Freigabe mit **Prüfung speichern**. Bei einer Abweisung steht auf der roten Schaltfläche **Lieferung abweisen**.

| Ergebnis | Folge |
| --- | --- |
| Sperren | Die Ware bleibt gesperrt. Später können Sie sie erneut prüfen. |
| Freigeben | Endgültige Entscheidung. Bei einem Lagerartikel steht die Übernahme in den Bestand noch aus. |
| Abweisen | Endgültige Entscheidung. Die Menge wird wieder beim Lieferanten erwartet. Der Rückstand steigt entsprechend. |

Bei Abweisung der beiden gesperrten Schienen sind wieder acht offen. Der **Prüfverlauf** enthält die bisherigen Entscheidungen, deren Begründung sowie Zeit und Konto. Details zu Plätzen ohne eigenen Lesezugang bleiben ausgeblendet. Die Summen oben beziehen sich auf die gesamte Bestellposition.

## Zugang im Lager buchen

Wählen Sie für die vier freigegebenen Schienen **Bestand übernehmen**. Kontrollieren Sie Lager, Platz, Lieferschein und Menge. Tragen Sie je nach Kennzeichenregel Charge oder Seriennummer ein. **Zugang buchen** erhöht den Eigenbestand am Ziel und zeigt die Buchungsnummer. Diese finden Sie auch im [Bewegungsjournal](BESTANDSBEWEGUNGEN.md). Erfassen Sie dafür keinen zusätzlichen manuellen Zugang. Ohne Lagervariante endet der Vorgang nach der dokumentierten Qualitätsprüfung.

Ungeprüfte und gesperrte Mengen fehlen auch in der [Bedarfsermittlung](BEDARFSERMITTLUNG.md) als erwarteter Zugang. Die freigegebene Menge zählt bis zur Buchung als erwarteter Zugang, anschließend als Bestand. **Freigegeben** in der Übersicht umfasst auch bereits gebuchte Mengen. Den Buchungsstand jeder Zeile sehen Sie unter **Eingänge und Prüfung**.

## Wenn etwas fehlt

- Fehlt ein Ziel, prüfen Sie Gesellschaft, Lagerzuordnung, Berechtigungen, Variante und Einheit. Die Rechte für Eingang, Qualitätsprüfung und Bestandsbuchung sind getrennt. Zur Buchung müssen zusätzlich die Lager- und Platzfreigaben passen.
- Bei Überlieferung oder doppelter Belegzeile bleiben die Eingaben erhalten. Vergleichen Sie Beleg und offene Menge. Ist der Stand inzwischen veraltet, wählen Sie **Abbrechen** und **Aktualisieren**.
- Nach Verbindungsabbruch zuerst den Beleg mit **Aktualisieren** erneut öffnen. Prüfen Sie auch **Vollständig geliefert**. Ist die Buchungsnummer vorhanden, ist der Zugang bereits erfolgt. Andernfalls übernehmen Sie die freigegebene Zeile mit denselben Kennzeichen erneut. Ändern Sie eine Belegnummer niemals nur zum Umgehen einer Dublettenmeldung.

Der Testversand bleibt im lokalen Testpostfach. Der Wareneingang löst keine Zahlung aus.

## Reklamation nach der Prüfung

Öffnen Sie **Reklamationen** an einer abgewiesenen oder bereits gebuchten Zeile. Bei Ware ohne Lagerkonto reicht die Freigabe. Die [Anleitung zu Retouren](RETOUREN.md) beschreibt Rücksendung und unabhängige Prüfung der Lieferantengutschrift.
