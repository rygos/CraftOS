# Billing V1 · Storno und Neuausstellung

Ausgangspunkt ist ein [Rechnungsvorgang](BILLING-V1.md) mit einem unveränderten Einzelbeleg. Das Verfahren ist auf die vollständige Rücknahme und anschließende Preisberichtigung in EUR ausgelegt. Es ändert weder den vereinbarten Vertrag noch die bestehenden Originale. Die [Bedienungsanleitung](../user/STORNO.md) zeigt die Salden.

## Entwurf anlegen oder zurückziehen

`POST /api/v1/tenants/{tenantId}/billing/companies/{companyId}/files/{id}/correction` verlangt den bestehenden Lesezugang, die Gesellschaftszuordnung sowie `billing.invoices.edit` und `billing.invoices.correct`. Für eine Ersatzrechnung mit expliziter [Steuerauswahl](TAX-RULES-V1.md) kommt `billing.tax.assess` hinzu.

| Feld | Bedeutung |
| --- | --- |
| `revision`, `digest` | Aktuelle Aktenfassung und Prüfwert aus dem gelesenen Vorgang. |
| `invoiceId`, `invoiceDigest` | Identität und SHA-256 des zuletzt ausgestellten Originals derselben Akte, auch bei einer Rücknahme des Entwurfs. |
| `action` | `cancel` für einen Stornoentwurf, `replace` für den Neuentwurf nach ausgestelltem Storno oder `withdraw` für die Rücknahme einer unveröffentlichten Korrekturfassung. |
| `netAmounts` | Nur bei `replace`. Ein positiver Nettobetrag je Position in unveränderter Reihenfolge. Dezimalzeichen Punkt, höchstens zwei Nachkommastellen. Mindestens eine Abweichung ist erforderlich. |
| `confirmed`, `reason` | Ausdrückliche Bestätigung und interner Grund bis 300 Zeichen. Das Konto und die Zeit setzt der Host. |

Die Antwort ist der aktuelle `FileState`. Der Server lehnt unzulässige Eingaben mit 400, fehlende Rechte mit 403, unbekannte Vorgänge mit 404 und überholte Stände oder widersprüchliche Übergänge mit 409 ab. Fälle mit abweichender Gesellschaft, falscher Originalreferenz oder verändertem Prüfwert erhalten keine neue Nummer. Kein Zugriff über eine globale Belegnummer.

## Freigabe und Folgen

1. Eine Vorbereitung setzt eine eigene Entwurfsrevision. `terms.correction` enthält `kind`, die verursachende `preparedRevision`, die Quelle mit ID, Nummer, Ausstellungsdatum und Dateiprüfwert, bei Ersatz zusätzlich den Stornobezug und jeweils die auszugebenden Zeilen. Der Vertragsstand in `terms.order` bleibt erhalten. Bei einem Storno werden die Positionen der tatsächlich gültigen Fassung übernommen.
2. Die [bestehenden Aktionen](BILLING-V1.md) gelten einschließlich unabhängiger Freigabe, wenn die Regel sie verlangt. `submit` und `issue` verlangen bei einer Korrektur zusätzlich das Korrekturrecht. Freigabe und Ablehnung erfordern das Prüfungsrecht. Ein freigebendes Konto darf nicht anschließend selbst ausstellen. Eine frühere Freigabe der Quelle wird nicht übernommen.
3. Ein Storno nimmt die damalige vollständige Forderung zurück, auch wenn die Regel später geändert wurde. Die Zustellung prüft weiterhin die damalige Empfängerroute gegen den aktuellen Stand. Eine Neuausstellung vergleicht Auftrag, Empfänger und Regel erneut. Die Steuern werden mit den ursprünglichen Positionszuordnungen neu berechnet. Bei abgelösten Regeln scheitert die Neuausstellung und verlangt Klärung. Ein normales `edit` ist während der Korrektur und am ausgestellten Einzelbeleg gesperrt.
4. Eine Ausstellung fügt der Akte ein Original mit neuer laufender Nummer hinzu. Eine wiederholte identische Ausstellung derselben Fassung durch dasselbe Konto erzeugt keine zweite Nummer. Ein ausgeführter Gegenbeleg setzt den Status auf `cancelled`, ein Ersatz auf `issued`. Ein zurückgezogener Entwurf kehrt zur letzten ausgestellten Fassung zurück und hält den Grund im Verlauf fest.
5. Die Ausgabe einer weiteren PDF-Ausfertigung des stornierten Originals und dessen erstmalige Zustellung sind gesperrt. Bereits erzeugte Kopien bleiben abrufbar. Ein fehlender Empfangsbeleg für eine bereits zugestellte Datei darf nachgeholt werden.

## Saldo und Buchhaltungsbezug

`corrections.entries` ordnet die ausgestellten Einzelbelege nach Nummernfolge. Jeder Eintrag enthält die Beleg-ID, Nummer, Datum, Art, Bezugsnummer und vorzeichenrichtige Netto-, Steuer- und Bruttosummen sowie den Zwischensaldo. `activeId` benennt den gültigen Beleg oder ist nach Vollstorno leer. Der Belegsaldo ist unabhängig von Zahlungseingängen und Erstattungen. Abrechnungsreihen und Serien verwenden diese Funktion nicht. Sie benötigen eine gesonderte Prüfung der abhängigen Vorgänge.

Die Migration `InvoiceCorrections` erweitert `billing.issued_invoice` um `source_id`. Der Fremdschlüssel bindet Quelle und Folgedokument an denselben Mandanten, dieselbe Gesellschaft und dieselbe Akte. Ein partieller eindeutiger Index erlaubt je Quelle nur ein Storno und einen Ersatz. Der Anwendungspfad prüft zusätzlich die Reihenfolge. Die [Richtlinien für Zeilenzugriff](https://www.postgresql.org/docs/18/sql-alterpolicy.html) erweitern den Lese- und Anfügekontext. Die Transaktionssperre der Gesellschaft serialisiert Ausstellungen mit Zustellung und Formatablage. Ein direktes Überschreiben des Originals bleibt ausgeschlossen.

Für die Buchhaltung müssen die drei Belegidentitäten, Datumsangaben, Quelle, Referenz auf den Gegenbeleg, Summen, Steuerschlüssel, Originale, Empfangsnachweise sowie die internen Entscheidungen zusammen abgleichbar bleiben. Diese Daten stehen im Vorgang und in den getrennten Downloads zur Verfügung. Kontierung, Steuerperiode, Rückzahlung und Verbuchung sind keine Ergebnisse dieser API.

## Formate und Prüfgrenze

Die Referenzierung orientiert sich an [§ 31 Abs. 5 UStDV](https://www.gesetze-im-internet.de/ustdv_1980/__31.html). [Änderungen der Bemessungsgrundlage](https://www.gesetze-im-internet.de/ustg_1980/__17.html) und [unrichtiger oder unberechtigter Steuerausweis](https://www.gesetze-im-internet.de/ustg_1980/__14c.html) erfordern eine eigene fachliche Beurteilung. Die Anwendung trifft diese Einordnung nicht.

Die [UBL-Codeauswahl](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-peppol/DE-R-017/) verwendet hier `381` mit [CreditNote](https://docs.peppol.eu/poacc/billing/3.0/syntax/ubl-creditnote/) für das Vollstorno und `384` mit Invoice für die Ersatzrechnung. Beide tragen [BillingReference](https://docs.peppol.eu/poacc/billing/3.0/syntax/ubl-invoice/cac-BillingReference/) mit Nummer und Datum. Die Korrektur nennt zusätzlich den Stornobeleg. Betragsfelder der CreditNote sind positiv, im Saldo wird der Betrag genau einmal abgezogen. PDF-Stornos enthalten negative Beträge und keine Überweisungsaufforderung. Interne Gründe erscheinen in keinem Original. Die unabhängigen [Belegprüfungen](../testing/P03-13-ACCEPTANCE.md) sind Stichproben. Eine produktive Einlieferung beim Empfänger bleibt gesondert nachzuweisen.
