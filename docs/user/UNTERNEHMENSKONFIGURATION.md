# Eine Gesellschaft einrichten

Wählen Sie unter **Mandantenverwaltung** den Mandanten aus. Öffnen Sie **Unternehmensstruktur**, dann die gewünschte Gesellschaft und **Unternehmenskonfiguration**. Prüfen Sie vor dem Bearbeiten den Firmennamen und den Stand. Zugang hat die Mandantenverwaltung mit Zugriff auf diese Gesellschaft.

Die Fragezeichen bei Modulen, Briefköpfen und Nummernkreisen zeigen kurze kontextbezogene Erklärungen, ohne die Eingabe zu verändern. Öffnen per Klick, Touch oder Eingabetaste; Escape schließt die Hilfe, solange sie fokussiert ist.

## Module und Briefköpfe

1. Aktivieren Sie **Nummernkreise und Rechenbelege**. Bei „Keine Lizenz“ fehlt die Freischaltung für diese Gesellschaft. Eine Lesefreigabe ersetzt keine Lizenz.
2. Geben Sie unter **Neuer Briefkopf** bis zu sechs Zeilen mit zusammen höchstens 600 Zeichen ein. Verwenden Sie für die lokale Prüfung nur erfundene Firmendaten. Speichern Sie mit **Briefkopf hinzufügen**.
3. Wählen Sie **Neuer Nummernkreis** und vergeben Sie ein eindeutiges Präfix, etwa `NW`. Die erste Nummer kann zum Beispiel 41 sein. Wählen Sie den Briefkopf und das für das Belegdatum passende Länderprofil. Prüfen Sie die Vorschau, geben Sie einen Grund an, bestätigen Sie den Startwert und wählen Sie **Nummernkreis speichern**.
4. Zum Ändern wählen Sie den bestehenden Kreis aus. Das Präfix bleibt fest. Legen Sie für einen anderen Briefkopf eine neue Fassung an und ordnen Sie sie dem Kreis zu. Setzen Sie die nächste Nummer nur bewusst höher, denn übersprungene Nummern werden anschließend nicht mehr vergeben.

## Automatisch oder manuell vergeben

Bei bisherigen Kreisen bleibt **Automatisch** mit Bindestrich und mindestens sechs Stellen erhalten. Die Übersicht zeigt das gespeicherte Muster. Die Vorschau im Formular zeigt Ihre Änderungen vor dem Speichern. Keine Vorschau reserviert eine Nummer.

1. Für einen neuen Testkreis wählen Sie etwa `N-1`, **Manuell**, **Mit Punkt**, fünf Mindeststellen und als nächste Nummer 41. Die Vorschau zeigt `N-1.00041`. Bestätigen und speichern Sie die Fassung.
2. Beim Erstellen geben Sie die vollständige Nummer einschließlich Großbuchstaben und führender Nullen ein. Mit `N-1.00120` überspringen Sie 41 bis 119 endgültig. Die früheste nächste Nummer lautet `N-1.00121`.
3. Wechseln Sie bei gleicher Form zu **Automatisch**, bestätigen Sie den Stand 121 und speichern Sie mit einem neuen Grund. Der nächste Beleg erhält `N-1.00121`. Die alten Nummern, Briefköpfe und Regelstände bleiben erhalten.

Die Mindestbreite füllt links mit Nullen auf und schneidet keine Ziffer ab. Nach 999999999 können Sie die Belege weiterhin anzeigen. Für neue Belege brauchen Sie dann ein neues Präfix. Gleichen Sie bei Übernahme oder Wiederherstellung den Startwert vorher mit allen bereits vergebenen Nummern ab. CraftOS kennt keine unbekannten externen Altbestände.

Ein [geprüfter Mandantenexport](../operations/RECOVERY.md#nur-einen-mandanten-bereitstellen)
dokumentiert den gespeicherten Stand zum Sicherungszeitpunkt. Die Prüfung
übernimmt keine Nummern in das laufende System und erteilt kein Fortsetzungsrecht.
Gleichen Sie einen möglichen späteren Startwert separat mit den tatsächlich
vergebenen Nummern ab; eine dafür vorgesehene Übernahme benötigt ihre eigene Freigabe.

## Einen Beleg prüfen

Geben Sie einen Vorgang, das Belegdatum und den Nettobetrag ein. Mit **Rechenbeleg erstellen** wird die Nummer verbindlich vergeben. Bei **Belege anzeigen** sehen Sie die gespeicherten Fassungen. Die neueste steht oben. Mit zusätzlicher Lizenz und Aktivierung für **Belegkopien** lässt sich die gespeicherte Fassung als JSON herunterladen. Bewahren Sie heruntergeladene Dateien geschützt auf.

| Beispiel | Gesellschaft Nord | Gesellschaft Süd |
| --- | --- | --- |
| Präfix und Start | NW, 41 | SO, 41 |
| Vergebene Nummer | NW-000041 | SO-000041 |
| Briefkopf | Nord GmbH, Bremen | Süd GmbH, Kiel |

Für den deutschen Referenzfall ergeben 100,00 Euro netto am 20. März 2026 bei 19 Prozent einen Prüfwert von 119,00 Euro brutto. Der Fall prüft ausschließlich den [Regelsteuersatz nach § 12 Abs. 1 UStG](https://www.gesetze-im-internet.de/ustg_1980/__12.html). Die Belege dienen der internen Prüfung. Sie sind keine Rechnungen. Unter **Regelversionen und Nachweise** stehen die Gültigkeitsdaten und der offene Fachstatus. Verwenden Sie XZ ausschließlich zum Testen.

Das Deaktivieren sperrt den Zugriff und erhält die Daten. Nach erneuter Aktivierung sehen Sie dieselben Belege und den zuletzt gespeicherten Zähler. Bei einem Konflikt laden Sie den Stand über **Aktualisieren** neu und vergleichen ihn mit Ihren Änderungen. Prüfen Sie bei einem Verbindungsabbruch zuerst, ob der Beleg bereits in der Liste steht.

[Regelversionen, Grenzen und Betrieb](../api/COMPANY-SETTINGS-V1.md) · [Protokolle](PROTOKOLLE.md)
