# P06-10 · Synthetische Unterschrifts-Erfassung (Teilnachweis)

[#347](https://github.com/rygos/CraftOS/issues/347) ergänzt #330/#333
(interner unveränderlicher Arbeitsbericht) und #342 (mobile Berichtsvorschau),
zu #267 und M13 L700–703. Ausschließlich ein isoliertes Flutter-Testziel für
**erfundene Linien, keine echte Unterschrift oder Kundendaten**. Ohne
Navigation, Anmeldung, Datei-/Datenbankzugriff, Queue, API, Serverkonto,
Signaturdienst, rechtliche Erklärung, Übertragung oder automatische Abnahme.

Die künftige autorisierte Integration muss den tatsächlich vorbereiteten
unveränderlichen `WorkReport.Reference`-Stand (Bericht-ID, positive Revision,
SHA-256-Digest) und die gesamte `ReportAssignment`-Identität exakt prüfen:
Mandant, Gesellschaft **und** Niederlassung, Benutzer/Mitgliedschaft,
Kunde, Projekt/Planrevision, Aufgabe/Paket/Auftrag/Baustelle, aktiver Personal-
und Dispositions-/Zuordnungs-/Ressourcenstand, ggf. Team. Nur ein gegenwärtig
unveränderlicher Bericht mit ausdrücklich bestätigtem synthetischem Fixture,
aktiver persönlicher Session, aktueller Geräte-/Auftragsberechtigung und
gezielter Vorschau-Berechtigung darf von diesem lokalen Formular verwendet
werden. Diese Objekte erteilen keine Rechte; keine lokale Erzeugung eines
Berichtsdigests, keine echte Autoritäts- oder Identitätsprüfung. Das Formular
zeigt nur den vorgegebenen Test-Berichtsstand, keine realen Namen oder Inhalte.

Die abstrakte Unterzeichnerrolle ist ausdrücklich Test-Kunde oder
Test-Vertretung; kein Name, keine Identitätsbehauptung. Maximal 32 Striche mit
je maximal 128 Punkten; normalisierte Ganzzahlen 0–10.000 je Achse,
kein Druck, keine Zeit-/Gerätetelemetrie, keine biometrische Auswertung.
Nur ein einzelner primärer Zeiger im Zeichenfeld; ein Punkt ohne Bewegung,
außerhalb liegende Koordinaten, Geometriewechsel oder zusätzlicher/sekundärer
Zeiger (auch zusätzlich gedrückte zweite Maustaste während einer
Zeigerbewegung) sowie abgebrochene/überlange Striche sind ungültig. Eine ungültige
Zeichnung wird nicht teilweise übernommen oder bestätigt; beim erneuten
Versuch wird die Zeichnung vollständig verworfen. Löschen und Abbruch
verwerfen den Kandidaten. Aktiver Strich und jeder Rollen-/Strichwechsel
machen die vorherige Bestätigung ungültig. Erneute ausdrückliche Bestätigung
ist nötig, nachdem mindestens ein gültiger Strich und eine Testrolle vorliegen.

Ein transienter unveränderlicher Kandidat ist an **genau seine ursprüngliche
Definition und Freigabe-Identität** gebunden. Andere Bericht-ID/Revision/
Digest, geänderter Scope oder eine neue Freigabe dürfen niemals alte Striche
übernehmen. Entzug, Wechsel und Hintergrund verwerfen alle Eingaben;
Rückkehr erfordert neu aktuell bestätigten Snapshot. Alte Pointercallbacks
werden nicht berücksichtigt. Die sichtbare Bestätigung lautet „Nur lokal
prüfbereit. Keine Signatur oder Abnahme.“ Weder Bild-Export noch Digest,
Timestamp, personenbezogene Daten, Signatur oder akzeptierte Abnahme entstehen.

## Reproduzierbare lokale Prüfung

Gepinnter Flutter-SDK gemäß [LOCAL-MOBILE](../operations/LOCAL-MOBILE.md):

```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub
flutter --suppress-analytics test --no-pub test/synthetic_signature_test.dart test/synthetic_signature_page_test.dart
```

Lokal tatsächlich erfolgreich: Flutter 3.50.3 / Dart 3.14.3,
gesperrte Paketauflösung, Analyzer ohne Befund, sechs gezielte Tests
(drei Domain/drei Widget); vollständiger Flutter-Testlauf mit gepinntem
Dart im PATH: 111 erfolgreich, zwei bestehende opt-in Live-/Continuity-
Szenarien übersprungen (keine Tests abgeschaltet).
Synthetische Domain- und Widgetfälle: exakte Bericht-/Scope-/Freigabebindung,
leere und übergroße/ungültige Striche, explizite Rollenwahl und erneute
Bestätigung, Löschen/Wiederholen/Abbruch, echte Flutter-Pointerereignisse
inklusive Abbruch, mehrere/sekundäre Zeiger, zusätzlich gedrückte
Maustaste während einer Zeigerbewegung, primäre Stifteingabe und Punktlimit, 390 px/150% Text, Semantik und
fokussierte Tastaturaktion. Physische Gerätebedienung und alternative
barrierefreie Signaturmöglichkeiten bleiben offen. Produktive Erfassung,
rechtliche Signatur, geprüfte report-/mängel-/nachtragsbezogene Abnahme,
Speicherung und Synchronisation sind getrennte Abnahmeschritte. P06-10/11
nicht als vollständig ausweisen.
