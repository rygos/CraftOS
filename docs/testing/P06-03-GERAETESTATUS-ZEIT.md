# P06-03 · Zeitangaben im persönlichen Geräteverzeichnis

Der [persönliche Geräteabruf](P06-03-OWN-DEVICE-DIRECTORY.md) beobachtet eine
ganze Seite zu einem einzigen Serverzeitpunkt. Die Prüfung in
`PersonalOnlineSession._ownDevicePage` verwirft die gesamte Antwort, wenn
für mindestens ein Gerät der gemeldete Zustand zu dieser Zeit unmöglich ist.
Eine ungültige Antwort allein belegt keinen Widerruf. Die Ansicht löscht beim
fehlgeschlagenen Neuladen die alte Zeilenauswahl und den alten Serverstand.

## Vertrag

[OfflineAccess.Read und View](../../src/Modules/Identity/Infrastructure/OfflineAccess.cs)
verwenden für alle Zeilen dasselbe UTC-`serverTime`. Der Server prüft zusätzlich
die ausstellende Sitzung und den Arbeitsplatz. Ein reguläres Ende der
Online-Laufzeit verkürzt eine begrenzte Offline-Freigabe für sich allein
nicht. Der Client kann die serverinternen Merkmale aus einer Seite nicht
ermitteln. Er akzeptiert nur damit vereinbare Beobachtungen.

| Gemeldeter Zustand | Zulässige Zeitangaben |
| --- | --- |
| `active` | `recordedAt <= serverTime < expiresAt` |
| `expired` | `serverTime >= expiresAt`, einschließlich Gleichheit |
| `reauthorization-required` | `serverTime < expiresAt`, auch bei zurückgestellter Uhr vor `recordedAt` |
| `revoked` | `expiresAt == null`, unabhängig vom Zeitvergleich |

Für jede vorhandene Ablaufzeit bleibt die bisherige Schranke
`0 < expiresAt - recordedAt <= 720 h` erhalten. Die aktuell gemeldete
Richtlinie `hours` ändert keine früheren Intervalle. Der Vergleich erfolgt
mit den vorhandenen streng gelesenen UTC-Mikrosekunden. Weder die lokale
Geräteuhr noch die aktuelle Richtlinie erzeugt einen Status.

## Nachweis

Im Verzeichnis `apps/mobile` führt
`flutter test --no-pub test/own_device_observation_time_test.dart`
drei Tests über den bestehenden isolierten TLS-Testserver aus.

- Alle vier Zustände werden je eine Mikrosekunde vor der Erfassung, bei der
  Erfassung, eine Mikrosekunde vor Ablauf, bei Ablauf und unmittelbar danach
  verglichen.
- Eine widersprüchliche zweite Zeile verhindert die Ausgabe auch der ersten.
  Ein erneut geladener, genau 720 Stunden langer Eintrag bleibt darstellbar.
- Die tatsächliche Geräteansicht verwirft bei einer widersprüchlichen
  Aktualisierung die vorherige Auswahl. Ein bewusster neuer Abruf funktioniert
  in derselben Sitzung und übernimmt keine alte Auswahl.

Zwei weitere Tests in `test/attendance_delivery_attempt_test.dart` prüfen
an einer bereits gebundenen, synthetischen SQLCipher-Warteschlange mit
ausstehender Zeitbuchung die erneute Serverbeobachtung. Bei unveränderter
lokaler Uhr muss eine echte Ablaufmeldung exakt am Ablauf das Restbudget
auf null setzen und den Kontinuitätsnachweis sperren. Eine um eine
Mikrosekunde vor die Ausstellung zurückgestellte Serveruhr mit
`reauthorization-required` verhindert die Aktivierung und lässt das
Budget, die Datenbankdatei und den Kontinuitätsnachweis unverändert.
Beide Fälle erhalten Buchung und Erfassungsbeleg und führen nach dem
Testaufbau zu keiner neuen Ausstellung, Signatur oder Zustellung.

Die Tests verwenden synthetische Geräte und ausschließlich GET für das
Verzeichnis. Die gemeinsame Formprüfung von Quittungen und die getrennte
Freigabeverarbeitung bleiben unverändert. Eine konsistente Anzeige begründet
keinen lokalen Besitznachweis und keine neue Berechtigung. Die bisherigen
Prüfungen für erneute Auswahl, bekannte Sperre und verschlüsselte ausstehende
Daten gelten weiterhin. Kein Nachweis für ein physisches Gerät, Prozessneustart
oder 72-Stunden-Abnahme.
