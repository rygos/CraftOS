# P06-12 · Mobile Checklisten-Vorschau (Teilnachweis)

[#336](https://github.com/rygos/CraftOS/issues/336) ergänzt den isolierten
FieldService-Fachkern [#308/#309](https://github.com/rygos/CraftOS/pull/309).
Separates Flutter-Testziel, nicht in der App-Navigation registriert. Keine
Änderung an Anmeldung, Auftragsrechten, Dokumentabruf, Speicherung oder Sync.

Die umgebende, künftig berechtigte Integration muss eine **aktuelle**, exakt
passende, unveränderliche Definition und Freigabe übergeben. Vollständiger
Auftragskontext (Mandant, Gesellschaft, Niederlassung, Benutzer/Mitgliedschaft,
Kunde, Projekt, Planstand, Aufgabe, Paket, Auftrag, Standort), Listen- und
Vorlagenrevision sowie Dokument-ID, konkrete Version und SHA-256 gehören zum
Bündel. Ausschließlich genau die aktuelle Definition und alle freigegebenen,
lesbaren Unterlagen gelten für diese lokale Vorschau; keine Mischung alter
Freigaben. Der Integrator muss vorher echte Rechte, Session, Zuweisung und
Dateiintegrität serverseitig verifizieren. Lokale Klassen sind keine Autorität;
keine Dokumentbytes, Dateiöffnungsfunktion oder neue Serververträge vorhanden.
Ein unveränderlicher Entwurf ist an exakt seine ursprüngliche Definition und
Freigabe gebunden. Auch gleiche Feld-IDs erlauben keine Übertragung auf
einen neuen Stand. Andere Definition oder Freigabewechsel verwirft die
transienten Eingaben; bei Hintergrundwechsel wird auch das alte Snapshot
gesperrt, bis der Integrator eine neue aktuelle Freigabe übergibt.

Die Fachsemantik aus `SiteChecklist.Preview`: ausgeführter Schritt muss Ja
sein (auch ein ausdrücklich als Nein angegebener optionaler Schritt bleibt
offen); fehlende Pflichtwerte sind offen. Bei einer Ja/Nein-Frage ist Nein
ein ausdrücklich gültiger Wert, bei einer Zahl ist 0 ausdrücklich gültig.
Komma/Punkt als Dezimalzeichen, kein Exponent/NaN/implizite Null oder binäre
Rundung; konservativ exakt in System.Decimal-Bereich/Skala. Leere optionale
Eingabe entfällt, nichtleere ungültige optionale Eingaben verhindern Vorschau.
Text begrenzt auf 1000 Zeichen, Feldtitel auf 200, Vorlage/Unterlagen auf je
100 Elemente; diese rein lokalen Grenzen werden nicht als Servernorm behauptet.
Zu lange UI-Eingaben werden vollständig verworfen und sichtbar als ungültig
markiert, nicht abgeschnitten oder als gültiger vorheriger Wert übernommen.
Die Oberfläche unterscheidet gesperrt, ungültig, offen und **lokal prüfbereit**.
Letzteres ist weder Speicherung noch Serverabschluss noch Fachabnahme.

## Reproduzierbare lokale Prüfung

Mit dem gepinnten Flutter-SDK gemäß [LOCAL-MOBILE](../operations/LOCAL-MOBILE.md):

```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/checklist_preview_test.dart test/checklist_preview_page_test.dart
```

Lokal mit Flutter 3.50.3 / Dart 3.14.3: gesperrte Paketauflösung, Analyzer
ohne Befund und die acht gezielten Tests (fünf Domain-, drei Widget-Tests)
tatsächlich erfolgreich; vollständiger Flutter-Testlauf mit gepinntem Dart
im PATH: 96 erfolgreich, 1 bestehender opt-in Live-Test übersprungen.
Synthetische Fälle decken drei Typen, Pflicht-/optionale Werte, Zahlgrenzen,
Version/Scope/Widerruf, unveränderliche Definition, sichtbare Sperre, 390 px
mit vergrößerter Schrift, Semantik und Hintergrund-/Freigabewechsel ab.
Die tatsächliche Dokumentvorschau, Live-Autorisierung, Speicherung, Konflikte,
Sync, physische Geräte-/Screenreaderprüfung und echte Abnahme bleiben offen.
P06-12 und M13 L698/L699 nicht als vollständig ausweisen.

## Ergänzung: Pflichtfortschritt und Hinweise je Feld (#440)

Die isolierte Vorschau zeigt nur bei **derselben aktuell freigegebenen
Definition** den lokalen Eingabefortschritt: gültige Pflichtangaben von
allen Pflichtangaben, ausdrücklich offene Schritte und ungültige Angaben.
Eine einzelne Auswertung liefert sowohl die bisherigen vier
Vorschau-Zustände als auch die Feldhinweise.

- **Pflichtangabe fehlt**: kein Wert angegeben; **Optional nicht ausgefüllt**:
  keine freiwillige Angabe.
- **Schritt offen**: ausdrückliches Nein bei einem Arbeitsschritt, auch bei
  einem optionalen Schritt. Bei einer echten Ja/Nein-Frage ist Nein dagegen
  eine gültige Antwort.
- **Ungültige Eingabe**: eingegebener Wert ist nicht im vorgesehenen Typ,
  zu lang oder außerhalb der bisherigen Format-/Wertebereichsregeln.
  Ein zurückgewiesener zu langer Eingabeversuch bleibt ungültig.
- **Angabe gültig**: nur die lokale Eingabeprüfung ist erfüllt. Die Zahl
  Null ist dabei eine gültige Zahlenangabe. Auch wenn alle Pflichtangaben
  gültig sind, kann die Vorschau wegen eines offenen optionalen Schritts
  oder einer ungültigen freiwilligen Angabe noch offen oder ungültig
  sein. Eine Liste mit ausschließlich optionalen Feldern ohne irgendeine
  Antwort bleibt wie bisher offen.

Die angezeigten Erklärungen verändern die Fachregeln nicht. Es gelten
weiterhin die oben beschriebenen exakten Dezimalgrenzen (maximal 31
Zeichen, 28 Nachkommastellen und ein Ganzzahlkoeffizient von höchstens
79228162514264337593543950335). Die lokal dargestellte Feldreihenfolge
entspricht exakt der unveränderlichen Vorlage. Die Semantik-ID der
Editierfelder nutzt ausschließlich den Index dieser Vorlage und enthält
keine Kunden-/Auftrags-/Feld-ID. Nach fehlender oder entzogener Freigabe,
Hintergrundwechsel oder nicht passender Definition verschwinden die
Feldtitel und sämtliche Fortschrittszahlen; alte Eingabecallbacks gelten
nicht mehr. Die bestehende Sperr- und Freigabeprüfung bleibt unverändert.

Vorgesehene zusätzliche Regressionen:
`test/checklist_review_test.dart` und `test/checklist_review_page_test.dart`
neben den bestehenden acht gezielten Fällen. Sie prüfen insbesondere die
Unterscheidung der Feldzustände, exakt gebundene Freigabe, unbekannte und
verworfen lange Antworten, unveränderliche Reihenfolge und 100 Felder,
320 Pixel bei 200 Prozent Schriftgröße und eindeutige Editiersemantik.
Ergebnisse sind mit dem exakten geprüften Quellstand und tatsächlichem
Runner gesondert nachzuweisen. Kein Navigationsanschluss, keine Speicherung,
keine Offline-Auftragsveröffentlichung, keine echte Abnahme oder Gerätefreigabe.
