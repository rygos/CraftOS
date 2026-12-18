# Eine Lieferung reklamieren und zurücksenden

Öffnen Sie **Einkauf → Bestellungen → Wareneingang**. Wählen Sie die Position und suchen Sie unter **Eingänge und Prüfung** die betroffene Lieferscheinzeile. Ist die Bestellung schon vollständig eingetroffen, verwenden Sie **Vollständig geliefert**. Sie können auch direkt in der Bestellung über die Position einsteigen.

**Reklamationen** steht bei abgewiesener Ware und nach dem gebuchten Zugang zur Verfügung. Bei einem Artikel ohne Lagerkonto genügt die Freigabe der Qualitätsprüfung. Fehlt die Schaltfläche, prüfen Sie den [Prüf- und Buchungsstand](WARENEINGANG.md) und Ihre Rechte für Reklamationen.

## 1. Menge und Mangel erfassen

Vergleichen Sie Belegnummer und Zeile, Lagerplatz, Charge oder Seriennummer mit der Ware. Wählen Sie **Reklamation erfassen**, geben Sie die betroffene Menge und den Grund ein und speichern Sie. Für Geräte mit Seriennummer ist die Menge eins vorgegeben.

| Anzeige | Bedeutung |
| --- | --- |
| Angeliefert | Menge auf dieser Lieferscheinzeile, einschließlich abgewiesener Stücke |
| In Klärung | Reklamierte Menge, die noch nicht zurückgesendet oder zurückgezogen wurde |
| Zurückgesendet | Menge mit bestätigter Rücksendung, auch bei noch offener Gutschrift |
| Reklamierbar | Angeliefert abzüglich der beiden vorigen Mengen. Die tatsächliche Verfügbarkeit prüft das Lager bei der Rücksendung. |

Beispiel mit sechs Montageschienen. Eine ist schon zurückgesendet und zwei sind in Klärung. Sie können noch drei reklamieren. Eine Reklamation reserviert keine Stücke. Die Schaltfläche zum Erfassen entfällt, sobald die ganze Zeile belegt ist.

## 2. Rücksendung bestätigen

Öffnen Sie den Vorgang über den Grund. Solange er offen ist, können Sie ihn mit Begründung **zurückziehen**. Die betroffene Menge wird wieder reklamierbar. Möchten Sie nur einen Teil einer bereits erfassten Reklamation zurückschicken, ziehen Sie den offenen Vorgang zurück und erfassen Sie die Teilmengen einzeln.

Wählen Sie **Rücksendung erfassen** und tragen Sie den Rücksendebeleg ein, etwa `RS-542`. Prüfen Sie vor der Bestätigung, welche Wirkung angezeigt wird.

- **Abgang buchen** entfernt die reklamierte Menge endgültig aus dem ursprünglichen Zugang. Der Verlauf zeigt die Buchungsnummer. Im [Bewegungsjournal](BESTANDSBEWEGUNGEN.md) sehen Sie die Herkunft. Ein späterer Zugang derselben Charge kann fehlende Stücke aus der ursprünglichen Lieferung nicht ersetzen. Prüfen Sie bei einem Konflikt auch die [Reservierungen](RESERVIERUNGEN.md).
- **Rücksendung bestätigen** dokumentiert die Rückgabe von Ware, die nie ins Lager gebucht wurde. Bei abgewiesener Ware wurde die Menge bereits wieder als offen gezählt.

Der ursprüngliche Eingang bleibt erhalten. Eine Rücksendung erzeugt keine neue Bestellung beim Lieferanten. Prüfen Sie Ersatzbedarf separat. Das Erfassen verschickt weder eine E-Mail noch ein Paket.

## 3. Gutschrift unabhängig prüfen

Erst nach der Rücksendung ist **Gutschrift erfassen** möglich. Tragen Sie die Gutschriftsnummer des Lieferanten, den Nettobetrag in EUR und eine Begründung ein. Wählen Sie **Zur Prüfung vorlegen**.

Eine andere berechtigte Person prüft im Vorgang den Rücksendebeleg, die Menge und die vorgelegte Gutschrift. Sie wählt **Gutschrift freigeben** oder **Gutschrift ablehnen** und bestätigt ihre Entscheidung mit einer Begründung. Nach einer Ablehnung kann eine korrigierte Fassung zur Prüfung vorgelegt werden. Die frühere Fassung bleibt im Verlauf sichtbar. Nach Freigabe ist die Entscheidung endgültig. Sie löst keine Zahlung aus.

## Bei einer Unterbrechung

Prüfen Sie über **Abbrechen → Aktualisieren** den Verlauf. Fehlt der Schritt, wiederholen Sie ihn mit denselben Daten. Eine andere Belegnummer kann eine bereits gebuchte Rücksendung nicht ändern. Nach einer Entscheidung in einem zweiten Fenster sehen Sie den neuen Stand mit **Aktualisieren**.
