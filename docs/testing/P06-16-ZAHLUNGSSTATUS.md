# P06-16 · Synthetische Zahlungsanzeige

[#457](https://github.com/rygos/CraftOS/issues/457) bildet ausschließlich den
Vollbetragsfall aus [payment_smoke.py](../../tests/integration/payment_smoke.py)
für `online` und `till` ab. Die unregistrierte Dart-Funktion liest zwei
synthetische Eingaben, den erwarteten Bezug und den zugehörigen aktuellen
Teststand. Beide werden im Test vorgegeben. Sie beweisen weder Zugriff noch
Aktualität einer echten Forderung.

Die Bindung umfasst Mandant, Gesellschaft, Auftrag, Rechnungsakte, ausgestellten
Beleg und Zahlungsstand mit eigenen Revisionen und Prüfwerten sowie Kanal,
Anfrage, letztes Ereignis, Betrag und EUR. Der Entwurf hat noch keinen Beleg
und kein Zahlungskonto. Der Betrag bleibt die unveränderte Dezimalzeichenkette
aus dem Testfall. Es gibt keine Umrechnung, Rundung oder Summierung.

Gemäß [Billing V1](../api/PAYMENTS-V1.md) und
[PaymentHistory](../../src/Modules/Billing/Application/PaymentHistory.cs)
bleibt eine Anfrage auch nach `pending` offen. `declined` beendet sie.
Nur ein bereits vorhandener, genau zugehöriger Testeintrag `receipt` mit
passender Testreferenz und übereinstimmendem vollständig ausgeglichenem
Testkonto ergibt „Testbeleg bestätigt“. Eine Antwort `confirmed` allein,
ein Nullsaldo durch Storno oder ein alter Beleg nach Ersatzanfrage reichen
dafür nicht. Bei unklarem Stand bleiben Betrag und Bezug ausgeblendet.
Wiederholtes Anzeigen liefert denselben Einzelwert ohne neuen Vorgang.

## Lokale Prüfung

Im vorgesehenen mobilen Entwicklungsprojekt mit Dart 3.14.3 und aufgelöstem
Paket `craftos_mobile` laufen die beiden reinen Dart-Dateien ohne weitere
Abhängigkeiten.

```sh
cd apps/mobile
dart analyze --fatal-infos lib/billing/payment_preview.dart tool/payment_preview_probe.dart
dart tool/payment_preview_probe.dart
```

Der Probeaufruf prüft synthetische Positiv- und Negativfälle einschließlich
Wiederholung. Autorisierte aktuelle Serverdaten, vollständige Journalprüfung,
Raten, Skonto, Bankbuchungen, Geräteoberfläche und Offline-Abgleich bleiben
außerhalb dieser Vorschau. Keine Rechnungserstellung, Zahlung, Speicherung,
Signaturprüfung oder Verbindung mit einem Anbieter. #424 bleibt separat.
