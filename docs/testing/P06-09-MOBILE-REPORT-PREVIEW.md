# P06-09 · Mobile Arbeitsbericht-Vorschau (Teilnachweis)

[#340](https://github.com/rygos/CraftOS/issues/340) ergänzt den isolierten
FieldService-Berichtskern [#330/#333](https://github.com/rygos/CraftOS/pull/333).
Der Flutter-Formularteil ist absichtlich nicht in Navigation, Anmeldung,
Server, Dateizugriff, lokale DB oder Queue eingebunden. Keine Transkription,
Signatur, Freigabe, Fachabnahme oder Veröffentlichung.

Die später integrierende Stelle muss pro Vorschau aktuelle persönliche Session,
Berechtigungen, Auftrag/aktiven Personalstand/Niederlassung, Disposition,
konkrete Projektplan-/Allocation-/Auftragszuordnungsrevisionen und den genauen
Berichtskopf (ID, erwartete Revision, ggf. vorheriger Digest) serverseitig
verifizieren. Die unveränderliche Definition enthält ausschließlich die
exakt ausgewählten Medien-/Checklistenreferenzen; die aktuelle Freigabe muss
jedes ausgewählte und jedes obligatorische Dokument exakt ausweisen (ID,
Version, Digest; Checklisten zusätzlich Kontext, konkrete Vorlagenrevision
und geprüfte abgeschlossene Liste). Keine Dateibytes, keine Hashberechnung,
keine Prüfung von Signaturen oder Berechtigungsentscheidung im Client.
Unbekannte, doppelte, fremde, entzogene oder nicht aktuell geprüfte Referenzen
sperren die gesamte Vorschau. Fehlen ausgewählte obligatorische Referenzen,
bleibt sie offen, auch wenn ihre Freigabe bekannt ist. Im UI erscheinen nur
Anzahlen/Status, keine IDs oder Dokumentinhalte; neue Auswahl ist ein neuer
vertrauenswürdig gelieferter Stand.

Der Entwurf ist unveränderlich an **genau die ursprüngliche Definition und
Freigabe-Identität** gebunden. Auch identische Felder/IDs geben keine Erlaubnis,
Text auf einen geänderten Branch/Personal-/Auftrags-/Bericht-/Foto-/Listenstand
zu übertragen. Auswahlwechsel/Freigabeentzug/Hintergrund verwirft transiente
Eingaben, alte Eingabecallbacks gelten nicht; nach Hintergrund ist erneut ein
aktuelles Snapshot nötig. Historische Pins werden niemals umgeschrieben.

Ausgeführte Arbeit und Ergebnis sind Pflicht. Für offene Feststellungen
muss entweder „Keine offenen Punkte“ oder mindestens eine konkrete
Feststellung gewählt werden (eine je Zeile, maximal 32, leere Zeile ungültig).
Analog zum Fachkern gelten 4096 UTF-8-Bytes und Zeichen je Arbeit/Ergebnis,
512 pro Feststellung; Steuerzeichen außer Tabulator und Zeilenumbruch bzw.
ungepaarte UTF-16-Surrogate sind ungültig. Überlange Eingaben werden nicht
abgeschnitten oder als gültige vorherige Eingabe gewertet, sondern vollständig
verworfen und sichtbar ungültig. Lokaler Status unterscheidet gesperrt,
ungültig, offen und **lokal prüfbereit**. Letzteres ist kein serverseitig
vorbereiteter oder gespeicherter Bericht und keine Abnahme.

## Reproduzierbare Prüfung

Gepinnter Flutter-SDK gemäß [LOCAL-MOBILE](../operations/LOCAL-MOBILE.md):

```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/work_report_preview_test.dart test/work_report_preview_page_test.dart
```

Lokal tatsächlich erfolgreich: Flutter 3.50.3 / Dart 3.14.3, gesperrte
Paketauflösung, Analyzer ohne Befund, sieben gezielte Tests (vier Domain,
drei Widget) sowie 95 erfolgreiche Flutter-Gesamttests und ein bestehender
opt-in Live-Test übersprungen (gepinntes Dart im PATH).
Synthetische Prüfungen: korrekter Text/Feststellungen, UTF-8 und Grenzen,
identische IDs mit neuer Freigabe/Revision, unveränderte historische Pins,
fehlende Pflichtbelege, falsche und entzogene Referenzen sowie 390-px-UI mit
vergrößerter Schrift, Semantik, fokussierte Tastatureingabe und Lifecycle.
Echter Dokument-/Auftrags-/Reportadapter, Speicherung, Abgleich, Sprachnotiz,
Nachrichten, Signatur/Abnahme und reale Geräte bleiben offen. P06-09/10/11
nicht als vollständig ausweisen.
