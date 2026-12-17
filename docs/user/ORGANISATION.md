# Unternehmensstruktur verwalten

Wählen Sie unter [Mandantenverwaltung](MANDANTEN.md) den Betrieb und dann „Unternehmensstruktur“. Oben stehen der Mandantenname, der aktuelle Stand und Ihre Berechtigung. Verwenden Sie in der lokalen Testumgebung nur erfundene Daten.

## Gruppen und Gesellschaften

1. Wählen Sie „Neue Gruppe“, geben Sie beispielsweise „Montage Nord“ ein und speichern Sie. Über „Umbenennen“ lässt sich der Name später ändern.
2. Legen Sie über „Neue Gesellschaft“ eine Firma mit Firmenname, Rechtsform und Sitz an. Wählen Sie die passende Unternehmensgruppe oder „Ohne Gruppe“. Sie können mehrere Gesellschaften einer Gruppe zuweisen.
3. Öffnen Sie eine Firma über ihren Namen. Unter „Gesellschaft bearbeiten“ können Sie die Stammdaten ändern. Wählen Sie „Ohne Gruppe“, um die Zuordnung zu lösen. Gesellschaft, Niederlassungen und bestehende Lesefreigaben bleiben erhalten.

Die Gruppe dient der Organisation. Sie gewährt keinen Zugriff auf die darin geführten Firmen. Die Rechtsdaten sind eigenständig gepflegte Angaben. Eine Registerprüfung und die Einrichtung der Buchhaltung sind separate Vorgänge. Das Anlegen und Umbenennen von Gruppen kann über [Rollen und Rechte](RECHTE.md) gesondert erlaubt werden.

## Niederlassungen

Öffnen Sie die Gesellschaft und wählen Sie „Neue Niederlassung“. Tragen Sie den Namen und das Kürzel ein. Innerhalb derselben Gesellschaft darf beispielsweise „HQ“ nur einmal vorkommen. Eine andere Gesellschaft darf dasselbe Kürzel nutzen. Über „Bearbeiten“ ändern Sie den Namen und das Kürzel. Die zugehörige Gesellschaft bleibt fest.

## Abteilungen und Teams

Öffnen Sie zuerst die gewünschte Gesellschaft. Nur die Mandantenverwaltung kann die Struktur ändern. Mit einer Lesefreigabe sehen Sie die Zuordnung unter jedem Eintrag.

1. Wählen Sie „Neue Abteilung“. Tragen Sie zum Beispiel „Service“ ein und wählen Sie die Niederlassung anhand von Kürzel und Name. Speichern Sie die Abteilung.
2. Legen Sie über „Neues Team“ ein Team an und wählen Sie die Abteilung. Im Auswahlfeld steht neben „Service“ auch die Niederlassung. Gibt es dort mehrere gleichnamige Abteilungen, erscheint zusätzlich das Ende der jeweiligen Kennung.
3. Über „Bearbeiten“ ändern Sie den Namen oder die Zuordnung. Wenn eine Abteilung die Niederlassung wechselt, folgen ihre Teams automatisch.

Mit „Gesellschaftsweit“ führen Sie eine Abteilung ohne feste Niederlassung oder ein Team ohne feste Abteilung. Die Gesellschaft bleibt fest. Eine Zuordnung ändert keine Berechtigung und weist keine Mitarbeitenden zu.

## Leserechte

Nehmen Sie das Konto zuerst in der Mandantenverwaltung auf. Öffnen Sie anschließend die Gesellschaft und klappen Sie „Lesefreigaben für diese Gesellschaft“ auf. Prüfen Sie die Konto-ID und wählen Sie „Lesen erlauben“. Das Mitglied sieht nach „Aktualisieren“ diese Firma samt Rechtsdaten, Niederlassungen, Abteilungen und Teams. Andere Gesellschaften müssen Sie einzeln freigeben.

„Freigabe entziehen“ nimmt dieses Leserecht zurück. Entfernen Sie das Mitglied aus dem Mandanten, verliert es alle zugehörigen Gesellschaftsfreigaben. Nach einem Wiedereintritt müssen Sie sie neu erteilen. Bereits angezeigte Angaben werden bei der nächsten Abfrage neu geprüft.

Wenn eine Änderung wegen eines belegten Kürzels scheitert, korrigieren Sie die Eingabe direkt. Hat jemand den Stand zwischenzeitlich geändert, wählen Sie „Aktualisieren“ und prüfen Sie die gespeicherten Werte, bevor Sie erneut bearbeiten.
