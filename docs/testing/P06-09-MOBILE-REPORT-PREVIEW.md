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
Die Anzeige zählt die drei gültigen Pflichtangaben und nennt fehlende
Angaben einzeln. Auch bei „3 von 3“ können Pflichtbelege fehlen.
Ein leeres Textfeld bleibt offen. Bei Arbeit oder Ergebnis mit ausschließlich
Leerraum fordert das Formular wie bisher zur Korrektur auf. Der C#-Kern
wertet diesen Pflichttext als unvollständig. Beide verhindern die Vorbereitung.
**Lokal prüfbereit** bedeutet, dass die Eingaben und Belegreferenzen
für die Vorschau vollständig sind. Es wurde nichts gespeichert,
synchronisiert, bestätigt oder abgenommen. Ein Korrekturentwurf zeigt
den bisherigen Berichtsstand und lässt ihn samt Belegfassungen unverändert.

Arbeit und Ergebnis dürfen jeweils 4096 UTF-8-Bytes umfassen, jede
Feststellung 512. Der Zähler berücksichtigt mehrbyteige Zeichen.
Beispielsweise belegen 2048 „ä“ genau 4096 Bytes. Ein weiteres „ä“ führt
zum Kürzungshinweis am Feld. Bei Feststellungen nennt der Hinweis die
erste fehlerhafte Zeile. Steuerzeichen außer Tabulator und Zeilenumbruch
sowie ungepaarte UTF-16-Surrogate sind ungültig. Überschreitet eine
Änderung die Eingabegrenze in UTF-16-Codeeinheiten, wird die ganze Änderung
verworfen. Der vorherige Text bleibt sichtbar und das Feld bleibt bis zur
Korrektur ungültig. Eine reine Überschreitung der Bytegrenze bleibt direkt
im Feld bearbeitbar. Die Vorschau kürzt keinen Text automatisch.

## Reproduzierbare Prüfung

Das Projekt verwendet das in [LOCAL-MOBILE](../operations/LOCAL-MOBILE.md)
festgelegte Flutter-SDK.

```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/work_report_preview_test.dart test/work_report_preview_page_test.dart
flutter --suppress-analytics test --no-pub test/design_system_test.dart
```

Lokal mit Flutter 3.50.3 und Dart 3.14.3 bestanden die gesperrte
Paketauflösung, der Analyzer, sechs Fachtests, sechs Widgettests der
Berichtsvorschau und vier Designsystemtests. Die synthetischen Fälle
umfassen UTF-8-Grenzen, Korrekturen, fehlende Pflichtbelege, Freigabe-
und Revisionswechsel, unveränderte historische Referenzen sowie den
Wechsel in den Hintergrund. Die Widgettests prüfen helle und dunkle
Darstellung, 390 Pixel bei 150 % und 320 Pixel bei 200 % Schriftgröße,
simulierte Bildschirmtastatur, Tabulator, Eingabetaste, Feldsemantik
und die Statusmeldung im Barrierefreiheitsbaum.

Der frühere Lauf zu #340 mit 95 erfolgreichen Flutter-Tests und einem
übersprungenen Live-Test gilt nur für den damaligen Stand.
Echter Dokument-/Auftrags-/Reportadapter, Speicherung, Abgleich, Sprachnotiz,
Nachrichten, Signatur/Abnahme und reale Geräte bleiben offen. P06-09/10/11
nicht als vollständig ausweisen.
