# P06-16 · Zahlungsstatus mit Testbelegen

Die unregistrierte Flutter-Komponente `PaymentStatusDemo` bietet acht
voneinander unabhängige Beispiele zu [#457](https://github.com/rygos/CraftOS/issues/457).
Die Auswahl wechselt ausschließlich das Beispiel. Sie startet keine
Zahlung und erzeugt keinen Beleg. Grundlage ist die unveränderte
[synthetische Anzeigeprüfung](P06-16-ZAHLUNGSSTATUS.md).

„Entwurf“, „Ausstehend“, „Abbruch“ und „Mit Testbeleg“ zeigen jeweils
den vom Modell gelieferten Status. Beim Wechsel von „Mit Testbeleg“ zu
„Nachweis fehlt“, „Veralteter Stand“, „Andere Auswahl“ oder „Falsche
Referenz“ verschwinden Betrag, Belegnummer, Revisionen und Bestätigung
sofort. Jede Variante hat einen eigenen Bezug. Die Anzeige behält nur
die Auswahl und liest alle Belegangaben aus dem aktuellen Prüfergebnis.

## Fokussierte Prüfung

```sh
cd apps/mobile
flutter --suppress-analytics pub get --enforce-lockfile
flutter --suppress-analytics analyze --no-pub lib/billing/payment_demo_samples.dart lib/billing/payment_status_demo.dart test/payment_status_demo_test.dart
flutter --suppress-analytics test --no-pub --reporter expanded test/payment_status_demo_test.dart
```

Die Tests prüfen auch ein ungültiges Geschäftsdatum, Touch, Tastatur,
Statusansage und die schmale dunkle Darstellung bei doppelter Schriftgröße.
Es gibt keinen Anschluss an Navigation, Kontodaten, Speicherung oder
Anbieter. Prüfung echter Berechtigungen, aktuelle Servernachweise,
Geräteabnahme und P06-16 bleiben offen.
