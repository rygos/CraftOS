# Unternehmensstruktur verwalten

Mit den kleinen Fragezeichen **Hilfe: …** öffnen Sie direkt an ausgewählten Bereichen kurze Erläuterungen. Öffnen und schließen per Klick, Touch oder Eingabetaste; Escape schließt die geöffnete Hilfe bei Fokus in ihr. Gruppen, Standort- und Teamzuordnungen sind keine automatische Zugriffsfreigabe.

Wählen Sie [Ihren Betrieb](MANDANTEN.md) und öffnen Sie „Unternehmensstruktur“ in der Navigation. Oben stehen der Mandantenname, der aktuelle Stand und Ihre Berechtigung. Verwenden Sie in der lokalen Testumgebung nur erfundene Daten.

## Gruppen und Gesellschaften

Für einen einzelnen Betrieb benötigen Sie keine Unternehmensgruppe. Legen Sie die Gesellschaft direkt an.

1. Wählen Sie „Neue Gesellschaft“. Geben Sie Firmenname, Rechtsform und Sitz ein.
2. Wählen Sie bei „Unternehmensgruppe“ den Eintrag „Ohne Gruppe“ und anschließend „Gesellschaft speichern“.
3. Öffnen Sie die Firma über ihren Namen. Unter „Gesellschaft bearbeiten“ können Sie die Stammdaten ändern.

**Optional: mehrere Gesellschaften gruppieren.** Eine Unternehmensgruppe dient der organisatorischen Übersicht über mehrere Gesellschaften desselben Mandanten. Wählen Sie „Neue Gruppe“, geben Sie beispielsweise „Montage Nord“ ein und wählen Sie „Gruppe speichern“. Über „Umbenennen“ lässt sich der Name später ändern. Ordnen Sie die gewünschte Gruppe beim Anlegen oder Bearbeiten einer Gesellschaft zu. Wählen Sie „Ohne Gruppe“, um eine Zuordnung wieder zu lösen. Gesellschaft, Niederlassungen und bestehende Lesefreigaben bleiben erhalten. Die Gruppe selbst gewährt keinen Zugriff auf die darin geführten Firmen. Das Anlegen und Umbenennen von Gruppen kann über [Rollen und Rechte](RECHTE.md) gesondert erlaubt werden.

Die Rechtsdaten sind eigenständig gepflegte Angaben. Eine Registerprüfung und die Einrichtung der Buchhaltung sind separate Vorgänge.

## Niederlassungen

Öffnen Sie die Gesellschaft und wählen Sie „Neue Niederlassung“. Tragen Sie den Namen und das Kürzel ein. Innerhalb derselben Gesellschaft darf beispielsweise „HQ“ nur einmal vorkommen. Eine andere Gesellschaft darf dasselbe Kürzel nutzen. Über „Bearbeiten“ ändern Sie den Namen und das Kürzel. Die zugehörige Gesellschaft bleibt fest.

## Abteilungen und Teams

Öffnen Sie zuerst die gewünschte Gesellschaft. Nur die Mandantenverwaltung kann die Struktur ändern. Mit einer Lesefreigabe sehen Sie die Zuordnung unter jedem Eintrag.

1. Wählen Sie „Neue Abteilung“. Tragen Sie zum Beispiel „Service“ ein und wählen Sie die Niederlassung anhand von Kürzel und Name. Speichern Sie die Abteilung.
2. Legen Sie über „Neues Team“ ein Team an und wählen Sie die Abteilung. Im Auswahlfeld steht neben „Service“ auch die Niederlassung. Gibt es dort mehrere gleichnamige Abteilungen, erscheint zusätzlich das Ende der jeweiligen Kennung.
3. Über „Bearbeiten“ ändern Sie den Namen oder die Zuordnung. Wenn eine Abteilung die Niederlassung wechselt, folgen ihre Teams automatisch. Das Fragezeichen **Hilfe: Niederlassung zuordnen** im Abteilungseditor weist beim Bearbeiten eines bestehenden Eintrags darauf hin; Mitarbeitende und Zugriffsrechte werden dadurch nicht neu zugeordnet.

Mit „Gesellschaftsweit“ führen Sie eine Abteilung ohne feste Niederlassung oder ein Team ohne feste Abteilung. Die Gesellschaft bleibt fest. Eine Zuordnung ändert keine Berechtigung und weist keine Mitarbeitenden zu.

## Leserechte

Nehmen Sie das Konto zuerst in der Mandantenverwaltung auf. Öffnen Sie anschließend die Gesellschaft und klappen Sie „Lesefreigaben für diese Gesellschaft“ auf. Prüfen Sie die Konto-ID. Für vollen Lesezugriff wählen Sie „Lesen erlauben“. Für eine begrenzte Freigabe gehen Sie direkt zu den Feldrechten. Das Mitglied sieht nach „Aktualisieren“ diese Firma samt Rechtsdaten, Niederlassungen, Abteilungen und Teams. Andere Gesellschaften müssen Sie einzeln freigeben.

„Freigabe entziehen“ nimmt dieses Leserecht zurück. Entfernen Sie das Mitglied aus dem Mandanten, verliert es alle zugehörigen Gesellschaftsfreigaben. Nach einem Wiedereintritt müssen Sie sie neu erteilen. Bereits angezeigte Angaben werden bei der nächsten Abfrage neu geprüft.

## Feldrechte

Die Mandantenverwaltung legt die Freigabe für jedes Mitglied und jede Gesellschaft getrennt fest. Prüfen Sie unter „Lesefreigaben für diese Gesellschaft“ die Konto-ID.

1. Wählen Sie bei „Zugriff auf Rechtsform“ und „Zugriff auf Sitz“ jeweils „Verbergen“, „Lesen“ oder „Lesen und bearbeiten“.
2. Wählen Sie direkt „Feldrechte speichern“. Das Mitglied erhält in einem Schritt den Zugriff auf die Gesellschaft mit genau diesen Feldrechten. Verwenden Sie „Lesen erlauben“ nur, wenn beide Felder lesbar sein sollen.
3. Das Mitglied öffnet die Unternehmensstruktur und die freigegebene Gesellschaft. Bei verborgenem Feld erscheint keine Angabe. Bei Schreibrecht steht ein eigenes Eingabefeld bereit, beispielsweise „Sitz ändern“. „Sitz speichern“ ändert allein den Sitz.

Beispiel für die Planung. Bei der Firma „Südbetrieb“ darf das Mitglied den Sitz von Erfurt nach Jena ändern. Die Rechtsform ist verborgen. Die Planung sieht Name und organisatorische Zuordnung samt Niederlassungen, Abteilungen und Teams. Die Rechtsform kann sie weder sehen noch überschreiben. Ein anderes Unternehmen im selben Verbund braucht eine eigene Freigabe.

Für den vollständigen Entzug „Freigabe entziehen“ wählen. „Verbergen“ für beide Angaben lässt Name und Struktur sichtbar. Konflikte durch zwischenzeitliche Änderungen erfordern eine Aktualisierung und erneute Prüfung.

## Suchen und exportieren

In der Unternehmensstruktur ohne geöffnete Firma unter „Gesellschaften suchen“ einen Teil des Namens, der Rechtsform oder des Sitzes eingeben. „Suchen“ prüft bis zu 25 zugängliche Gesellschaften pro Seite. Auch eine leere Trefferseite kann eine Fortsetzung haben. „Weitere Gesellschaften durchsuchen“ prüft den nächsten Abschnitt. „Aktualisieren“ führt zurück zur Übersicht.

Über „Stammdaten exportieren“ in einer Gesellschaft laden Sie deren ID, Namen und aktuell sichtbare Angaben zu Sitz und Rechtsform als JSON-Datei herunter. Der Server prüft den Zugriff bei jeder Ausgabe erneut. Ein Entzug wirkt bei der nächsten Anfrage. Bereits heruntergeladene Dateien müssen Sie selbst geschützt aufbewahren und nach den betrieblichen Vorgaben löschen.

Der Dateiname enthält die Kennung der ausgewählten Gesellschaft. Prüfen Sie vor der Weitergabe, ob die Datei zur gewünschten Gesellschaft gehört. Bei vorübergehender Überlastung können Sie den Export wiederholen. Öffnen Sie bei einem Wechsel der Zugriffsrechte zuerst die Gesellschaft erneut.

Wenn eine Änderung wegen eines belegten Kürzels scheitert, korrigieren Sie die Eingabe direkt. Hat jemand den Stand zwischenzeitlich geändert, wählen Sie „Aktualisieren“ und prüfen Sie die gespeicherten Werte, bevor Sie erneut bearbeiten.

Die Mandantenverwaltung kann in der gewählten Gesellschaft [Module, Briefköpfe und Nummernkreise einrichten](UNTERNEHMENSKONFIGURATION.md).
