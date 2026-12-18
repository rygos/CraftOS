# Inventur am Lagerplatz

Öffnen Sie **Einkauf → Lager**, wählen Sie ein Lager und dann **Inventur**. Unter **Offene Differenzen** sehen Sie Zählungen, die noch geprüft werden müssen. **Abgeschlossen** zeigt Übereinstimmungen, verworfene Zählungen und gebuchte Korrekturen.

## Artikel erfassen

1. Wählen Sie **Artikel zählen**. Vergleichen Sie Lager und Lagerplatz mit der Beschriftung am Regal. Für denselben Artikel können an zwei Plätzen unterschiedliche Mengen liegen.
2. Tippen Sie auf **Mit Kamera scannen**, erlauben Sie den Zugriff und halten Sie das Etikett vollständig ins Bild. Nach der Erkennung wird die Kamera geschlossen. Kontrollieren Sie Code und Codeart. Alternativ wählen Sie **Barcode** oder **QR-Code** und geben den Wert mit einem Handscanner oder der Tastatur ein.
3. Wählen Sie **Artikel prüfen**. Vergleichen Sie Artikel, Variante, Einheit und Platz. Ergänzen Sie eine erforderliche Charge oder Seriennummer, wenn diese auf dem Etikett fehlt. Bei einem unbekannten Code prüfen Sie die [Artikelkennzeichnung](ARTIKEL.md) und die Zuordnung zum [Lager](LAGERSTRUKTUR.md).
4. Zählen Sie den Eigenbestand am Platz einschließlich reservierter Ware. Lassen Sie Konsignationsware des Lieferanten aus. Erfassen Sie bei Chargen nur die angegebene Charge und bei Einzelgeräten **vorhanden** oder **fehlt**. Geben Sie auch einen leeren Platz ausdrücklich mit null an.
5. Tragen Sie die Menge und eine kurze Begründung ein. Wählen Sie **Zählung speichern**. Jetzt sehen Sie Soll, Ist und Differenz. Bei Übereinstimmung ist die Zählung abgeschlossen.

Die Webkamera benötigt einen sicheren Browserkontext, etwa HTTPS oder den lokalen Test auf demselben Gerät. Die Bilder werden auf dem Gerät ausgewertet. **Kamera schließen** führt zur Codeeingabe zurück. An den Server gehen bei der Prüfung der ausgewählte Platz, die Codeart und der gelesene Wert. Für die Zählung brauchen Sie eine Verbindung zum Server.

## Abweichungen prüfen

Bei einer Differenz bleibt der Lagerbestand zunächst unverändert. Öffnen Sie den Artikel unter **Offene Differenzen**. Mit **Nachzählen** und **Nachzählung speichern** halten Sie eine erneute Prüfung fest. Die frühere Zählung bleibt im Verlauf sichtbar.

Beispiel mit Rohrschellen am Platz A / 01

| Vorgang | Soll am Platz | Gezählt | Wirkung |
| --- | ---: | ---: | --- |
| Erste Zählung | 24 | 22 | Zwei Stück fehlen laut Zählung. |
| Zwischenzeitlicher Zugang | 27 | – | Die alte Differenz darf nicht mehr gebucht werden. |
| Nachzählung | 27 | 26 | Die offene Differenz beträgt jetzt ein Stück. |
| Unabhängige Freigabe | 26 | – | Im Journal erscheint ein Abgang über ein Stück. |

Hat sich der Bestand des Lagerartikels zwischenzeitlich geändert, aktualisieren Sie die Ansicht und zählen Sie erneut. Bei einer geänderten Serien- oder Chargenführung muss die prüfende Person die alte Zählung verwerfen. Beginnen Sie anschließend mit dem aktuellen Etikett neu.

## Freigeben oder verwerfen

Eine Person mit Freigabe- und Buchungsrecht, die weder gezählt noch nachgezählt hat, prüft die Belege und den Verlauf. Unter **Differenz freigeben** sieht sie die Auswirkung und gibt eine Begründung ein. Erst **Abgang buchen** oder **Zugang buchen** verändert den Lagerbestand. **Zählung verwerfen** schließt einen fehlerhaften Vorgang mit Begründung ohne Bestandsänderung.

Öffnen Sie anschließend die abgeschlossene Zählung. Die Buchungsnummer führt ins [Bewegungsjournal](BESTANDSBEWEGUNGEN.md). Die Begründung enthält die Inventurkennung. Eine gebuchte Korrektur lässt sich bei einem Irrtum durch eine neue Zählung mit erneuter Prüfung berichtigen. Eine direkte Gegenbuchung ist gesperrt.

Bei einer gesperrten Buchung prüfen Sie auch [Reservierungen](RESERVIERUNGEN.md), die Zuordnung von Seriennummern und etwaige Platzfreigaben. Nach einer unterbrochenen Übertragung prüfen Sie zuerst den aktuellen Stand unter **Offene Differenzen** und **Abgeschlossen**. Verwenden Sie für die erneute Übertragung denselben unveränderten Entwurf.
