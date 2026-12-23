# Eine Gesellschaft einrichten

Wählen Sie unter **Mandantenverwaltung** den Mandanten aus. Öffnen Sie **Unternehmensstruktur**, dann die gewünschte Gesellschaft und **Unternehmenskonfiguration**. Prüfen Sie vor dem Bearbeiten den Firmennamen und den Stand. Zugang hat die Mandantenverwaltung mit Zugriff auf diese Gesellschaft.

Die Fragezeichen bei Modulen, Briefköpfen und Nummernkreisen zeigen kurze kontextbezogene Erklärungen, ohne die Eingabe zu verändern. Öffnen per Klick, Touch oder Eingabetaste; Escape schließt die Hilfe, solange sie fokussiert ist.

## Module und Briefköpfe

1. Aktivieren Sie **Nummernkreise und Rechenbelege**. Bei „Keine Lizenz“ fehlt die Freischaltung für diese Gesellschaft. Eine Lesefreigabe ersetzt keine Lizenz.
2. Geben Sie unter **Neuer Briefkopf** bis zu sechs Zeilen mit zusammen höchstens 600 Zeichen ein. Verwenden Sie für die lokale Prüfung nur erfundene Firmendaten. Speichern Sie mit **Briefkopf hinzufügen**.
3. Wählen Sie **Neuer Nummernkreis** und vergeben Sie ein eindeutiges Präfix, etwa `NW`. Die erste Nummer kann zum Beispiel 41 sein. Wählen Sie den Briefkopf und das für das Belegdatum passende Länderprofil. Wählen Sie **Nummernkreis speichern**.
4. Zum Ändern wählen Sie den bestehenden Kreis aus. Das Präfix bleibt fest. Legen Sie für einen anderen Briefkopf eine neue Fassung an und ordnen Sie sie dem Kreis zu. Setzen Sie die nächste Nummer nur bewusst höher, denn übersprungene Nummern werden anschließend nicht mehr vergeben.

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
