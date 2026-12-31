# P02-05 · Baugruppennummernkreis

## Einbindung und Prüfstand in [PR #413](https://github.com/rygos/CraftOS/pull/413)

Die Nummernkreisübersicht öffnet `AssemblySeriesSettings` bei vorhandenem
Katalogzugriff. Der Host registriert die zugehörigen Routen. Die Web-Tests und
`assembly-number-series.spec.ts` sind in die regulären Prüfungen eingebunden.

Im [Lauf 51647603858 für `2560ebb5`](https://github.com/rygos/CraftOS/actions/runs/51647603858)
bestanden Web-, PostgreSQL-, Chromium- und Restore-Prüfungen. Der Lauf scheiterte
anschließend bei der Sicherheitsprüfung.

Am 29.12.2026 wurde [#413](https://github.com/rygos/CraftOS/pull/413) in `main` übernommen.
Für den [PR-Stand `78bccb14`](https://github.com/rygos/CraftOS/actions/runs/52435776787)
und den [Main-Stand `22fe7126`](https://github.com/rygos/CraftOS/actions/runs/52441636334)
bestanden jeweils alle vier CI-Jobs. Der [Journalnachweis](../testing/P02-05-ASSEMBLY-NUMBER-LEDGER.md)
grenzt diese Prüfung von der Produktivfreigabe und dem vollständigen Vollbackup-Format 2 ab.

## Historischer Zwischenstand des isolierten Web-Bausteins

Die folgenden Angaben zur fehlenden Einbindung und Testausführung beziehen sich
auf den [Stand `681566c7`](https://github.com/rygos/CraftOS/blob/681566c702afe8ce39471ce938a324c277897b11/docs/project/ASSEMBLY-NUMBER-SERIES-UI.md).

Teil von [#368](https://github.com/rygos/CraftOS/issues/368), noch nicht
in Navigation, Host, Migration oder Wiederherstellung eingebunden.

`AssemblySeriesSettings` verwendet ausschließlich den geplanten,
mandantengebundenen Vertrag `/catalog/number-series/assembly` (GET,
POST `/preview`, PUT). Der Elternbaustein muss die bestehende persönliche
Autorisierung und den konkreten Mandantenkontext benutzen und beim Wechsel
von Mandant, Konto oder Berechtigungsstand die Komponente neu einhängen.
Es gibt keine neue Rechteprüfung, Rolle oder Autorität im Browser.

Ein bereits explizit per GET geladener Stand kann übergeben werden;
andernfalls erscheint zunächst nur die Ladeaktion. Ohne bestätigten
Stand werden weder Modus noch Zähler geraten. Der Server liefert für
reguläre Leser nur Modus/Revision; der Browser zeigt ihnen keine
Administrationsfelder. Nur das serverseitig bestätigte `canChange`
erlaubt die Konfigurationsansicht (bestehender Mandantenersteller).

Der gewünschte nächste Zähler ist optional: leer bedeutet geschützten
Serverstand beibehalten oder aus der vollständigen Historie erhöhen,
nicht Reset. Die Oberfläche bindet die Vorschau lokal exakt an Revision, Eingaben,
Begründung und den vom Server zurückgegebenen Token; jede Änderung
verwirft sie. Der Server-Token bestätigt Konfiguration, Revision,
Sperrstand und Historie, nicht die Begründung. Der Server validiert die
Begründung beim eigentlichen Speichern. Kein Speichern ohne passende aktuelle Vorschau. Automatisch
erschöpfte Zähler bleiben gesperrt; manueller Modus kann die erschöpfte
Historie unverändert erhalten. Der Server bleibt für alle Grenzwerte,
Sperren, Rechte, Historie und tokenbezogene Konflikte verbindlich.

Nach einem nicht bestätigten Speichern wird der alte Stand nicht weiter
benutzt und ein neuer GET verlangt: Der vorherige PUT könnte bereits
erfolgreich gewesen sein. Ein aktueller 401/403 verwirft auch die zuvor sichtbaren Einstellungen,
Zähler, Formulardaten und Vorschau; ein veralteter Fehler darf keine
andere aktuelle Ansicht löschen. Alte asynchrone Antworten eröffnen nach
Verlassen/Unmount keinen neuen Editor. Keine versteckte Reservierung,
kein automatischer Wiederholungsversuch, keine Speicherung von
Geschäftsdaten im Browser außerhalb des laufenden Formulars.

Isolierte Render-/Vertragstests prüfen unbekannten Stand, vorhandene
Leserrechte, sichtbare tatsächliche Einstellungen, ungültige/resetartige
Eingaben, exakte Tokenbindung und Erschöpfung. Diese Tests sind noch
nicht ausgeführt. Vor Produktintegration folgen tatsächliche Web-/Browser-
Tests inkl. verzögertem GET, Abbruch, abgelaufener Vorschau, Konflikt und
Antwortverlust, Mandanten-/Kontowechsel sowie echte PostgreSQL-,
Migrations- und Restore-Nachweise.
