# Rechnungsregeln und Steuerprüfung V1

Zusatz zu [Billing V1](BILLING-V1.md) und [Abrechnungsreihen](PROGRESS-BILLING-V1.md). Quellenabgleich am 17.12.2026. Nur Deutschland, EUR, inländische Stammdaten und die unten beschriebenen Testfälle. Die Rechtsquellen begründen die Auswahl der Prüffälle. Die technische Prüfung ersetzt keine verbindliche Einordnung eines Umsatzes.

## Zeiträume und Veröffentlichung

`POST /api/v1/tenants/{tenant}/billing/companies/{company}/rules` erwartet weiterhin den vollständigen Regelstand einschließlich der letzten Revisionsnummer. Mit `billing.rules.manage` und zusätzlich `billing.tax.publish` kann eine berechtigte Person der Gesellschaft eine befristete Regel veröffentlichen. Die Ergänzung zum bisherigen Auftrag sieht beispielsweise so aus.

```json
{
  "effective": "2027-01-01",
  "version": "Montage Inland A",
  "taxBasisPoints": 1900,
  "policy": {
    "regime": "regular",
    "through": "2027-06-30",
    "source": "Freigegebene Mustervorgabe vom 15.12.2026",
    "requireOrderReference": true,
    "replacesRevision": null
  }
}
```

- Beginn und Ende sind inklusive. Die Beispieltermine sind Testdaten. Es gibt keinen eingebauten gesetzlichen Umstellungstermin. Grundlage, Prüfvermerk, Fachentscheidung, Bestellnummernpflicht und Gültigkeit müssen vor der Veröffentlichung geprüft werden. Der Server ergänzt Fassung, Konto und Zeitpunkt. Er verifiziert keine externen Unterlagen.
- Die unbefristete Grundform ohne `policy` ist für die bisherige Ein-Satz-Konfiguration verfügbar, solange die Gesellschaft noch keine befristete Regel hat. Der erste Zeitraum darf nicht vor einer späteren Grundregel beginnen. Bei gleichem Beginn entscheidet die höhere Revision. Nach Ablauf einer befristeten Regel gibt es keinen Rückgriff auf eine ältere Grundregel. Ein Datum ohne Regel liefert 409.
- Eindeutige Versionsbezeichnungen für neue Zeiträume. Die Berichtigung referenziert mit `replacesRevision` genau eine noch gültige Fassung desselben Intervalls. Überschneidungen, veraltete Revisionen und eine erneute Ablösung derselben Fassung liefern 409. Der Dienst liest die Historie unter der vorhandenen Gesellschaftssperre. Er verändert die gespeicherten Zeilen nicht.
- Maßgeblich ist das Leistungsdatum oder der geplante Leistungstag bei Anzahlungen. Für einen Abrechnungsplan werden die Anforderungen je Fälligkeit neu geprüft. Wechsel der Besteuerungsart, fehlende Pflichtbestellnummer oder nicht mehr gültige Nachweise können einen Lauf stoppen. Die gesamte betroffene Charge bleibt dann unausgestellt. Am Entwurf wird die Regel bei Einreichung, Freigabe und Ausstellung abgeglichen. Der Beleg enthält den verwendeten Stand auch nach späterer Berichtigung.

## Angaben am Entwurf

Mit `billing.invoices.edit` und `billing.tax.assess` wird `draft.tax` für die manuelle Prüfung ergänzt. Ohne diese Zusatzberechtigung kann die Zuordnung auch beim Bearbeiten nicht entfernt werden. Bei der Rückkehr zur Grundregel ist `reason` am Bearbeitungsauftrag erforderlich. Fehlende Rechte ergeben 403. Eine reguläre Rechnung ohne Zusatzangaben nutzt den Standardsatz. Ein Kleinunternehmerstand erfordert die ausdrückliche Auswahl `small`.

```json
{
  "mode": "regular",
  "lines": [
    { "position": 1, "basisPoints": 1900, "cost": "labor" },
    { "position": 2, "basisPoints": 1900, "cost": "material" }
  ],
  "reason": "Aufteilung laut vereinbartem Leistungsverzeichnis",
  "confirmed": true
}
```

Alle Positionen genau einmal in Vertragsreihenfolge ab 1 angeben. Die Beträge stammen aus dem Vertrag. Eine Abrechnungsstufe besitzt genau eine zusammengefasste Leistung mit `cost: "other"`, bei regulärer Steuer mit dem Standardsatz. Im offenen Abschnitt müssen Verfahren, Befreiung und gegebenenfalls Empfänger-ID zusammenpassen. Die Summen und der Steueranteil einer Zahlung bei Befreiung berücksichtigen den Steuerfall des Belegs.

| Verfahren | Prüfung und Ausgabe |
| --- | --- |
| `regular` | Regel und Zeilen erlauben 700 oder 1900 Basispunkte. Netto je Satz addieren, dann je Gruppe auf zwei Dezimalstellen runden, bei halben Cent vom Nullpunkt weg. UBL-Kategorie `S`. Bei mehreren Gruppen ist `totals.rate` der Text `mixed`. |
| `exempt` | Auf diesem inländischen Pfad eine Befreiung aus § 4 UStG. `exemption` enthält einen konkreten Verweis beginnend mit § 4 Nr. oder § 4 Nummer und der Ziffer sowie UStG. Die Prüfung kontrolliert die Form. Die materielle Einordnung obliegt dem Fachprüfer. Der Beleg erhält Kategorie `E` und einen begründeten Hinweis. |
| `small` | Nur mit `regime: "small"` und einer Regel mit 0 Basispunkten. Kategorie `E` und eigener Kleinunternehmerhinweis. Umsatzgrenzen, Verzicht und andere Voraussetzungen werden außerhalb des Dienstes geprüft. |
| `construction` und `cleaning` | Nur regulärer Stand und direkte inländische Firmenroute. `reverse` enthält `vatId`, `certificate`, `from`, `through` und `recipientChecked: true`. Andere deutsche USt-IdNr. als beim Verkäufer. Die Geltung beginnt spätestens am Leistungstag und reicht mindestens bis dahin, höchstens bis zum Tag vor dem dritten Jahrestag des Beginns. Kategorie `AE`, Empfängerkennung, `VATEX-EU-AE` und Pflichttext mit Fallgruppe. |

Alle drei Sonderverfahren ohne gesonderten Steuerbetrag verlangen 0 Basispunkte je Zeile. Widersprüche, doppelte oder fehlende Positionen und fehlende Bestätigungen ergeben 400. In `terms.tax` stehen die geprüfte Auswahl, Gruppen mit Netto und Steuer, optionale Arbeitskosten und Prüfzeitpunkt mit Konto. Die Historie zeigt bei den zugehörigen Bearbeitungsschritten Regelnummer, Verfahren, Begründung, Gesamtbetrag und markierte Positionen. Nur erforderliche öffentliche Belegfelder fließen in PDF oder XML. Die internen Nachweise sind für zum Lesen dieses Vorgangs berechtigte Personen sichtbar.

`labor` ist nur bei privaten Rechnungsempfängern auf dem privaten Kanal zulässig. Arbeitsnetto und zugehörige Umsatzsteuer werden je Gruppe aus den markierten Positionen berechnet. Bei `material` und `other` erfolgt keine Zuordnung. Das PDF nennt die betroffenen Positionen. Der Dienst ermittelt keinen persönlichen Steuervorteil.

## Fachliche Grundlagen und Abgrenzung

- [§ 12 UStG](https://www.gesetze-im-internet.de/ustg_1980/__12.html) und [Anlage 2](https://www.gesetze-im-internet.de/ustg_1980/anlage_2.html) für das Beispiel mit gedruckten Fachbüchern. [§ 4 UStG](https://www.gesetze-im-internet.de/ustg_1980/__4.html) für den gesonderten Mietfall. Kein Automatismus anhand von Artikeltexten.
- [§ 19 UStG](https://www.gesetze-im-internet.de/ustg_1980/__19.html) und [§ 34a UStDV](https://www.gesetze-im-internet.de/ustdv_1980/__34a.html) für den Kleinunternehmerhinweis. Der Testpfad verlangt weiterhin einen Aussteller mit deutscher USt-IdNr.
- [§ 13b UStG](https://www.gesetze-im-internet.de/ustg_1980/__13b.html), Abs. 2 Nr. 4 und 8 sowie Abs. 5, und [§ 14a Abs. 5 UStG](https://www.gesetze-im-internet.de/ustg_1980/__14a.html) für Bau und Gebäudereinigung. Reine Planungs- und Überwachungsleistungen sind kein unterstützter Baufall. Der Testpfad verlangt einen dokumentierten Nachweis nach dem [Muster USt 1 TG](https://www.bundesfinanzministerium.de/Content/DE/Downloads/BMF_Schreiben/Steuerarten/Umsatzsteuer/2026-04-10-bescheinigung-USt-1-TG.pdf?__blob=publicationFile&v=4). Weitere gesetzliche Fallgruppen und alternative Nachweiswege sind nicht abgebildet.
- [§ 35a EStG](https://www.gesetze-im-internet.de/estg/__35a.html) und [amtliche Erläuterungen zum Ausweis der Arbeitskosten](https://usth.bundesfinanzministerium.de/esth/2025/B-Anhaenge/Anhang-27b/II/inhalt.html). Haushaltsbezug, Zahlungsart, Förderungen, Höchstbeträge und individuelle Anrechenbarkeit bleiben Gegenstand einer separaten Prüfung.
- [§ 14 UStG](https://www.gesetze-im-internet.de/ustg_1980/__14.html) und [§ 27 UStG](https://www.gesetze-im-internet.de/ustg_1980/__27.html) für Rechnungsanforderungen und die gesondert zu beurteilenden Übergänge. UBL-Abgleich mit [BR-S-08](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-tc434/BR-S-08/), [BR-E-10](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-tc434/BR-E-10/), [BR-AE-02](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-tc434/BR-AE-02/) und [BR-AE-10](https://docs.peppol.eu/poacc/billing/3.0/rules/ubl-tc434/BR-AE-10/). Der [technische Test](../testing/P03-11-ACCEPTANCE.md) belegt keine Freigabe für Peppol oder einen externen Empfänger.
