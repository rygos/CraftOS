# Eigene abgeschlossene Anwesenheitszeit: begrenzte mobile Bedienprobe

Teilnachweis für #359 und #267; keine produktive Routenregistrierung oder
P06-Abnahme. Die wiederverwendbare Oberfläche setzt ein bereits ausdrücklich
autorisiertes und an dieselbe persönliche Online-Sitzung gebundenes
`DeviceQueue` voraus. Sie entdeckt keine Profile, legt keine Geräte an,
verlängert keine Freigaben und vergibt keine Rechte. Vor produktiver
Einbindung sind die vertrauenswürdige Auswahl des Geräteprofils, explizite
Erstausstellung/Wiederanmeldung und die Offline-Navigation zu prüfen.

Die Bedienprobe erfasst einen abgeschlossenen Zeitraum (Arbeit, Fahrt oder
Pause) mit exakten UTC-Zeitpunkten. Keine Stempelfolge, Auftragszuordnung,
Abrechnung oder Korrektur. Ein zufälliger Vorgangsbezeichner und die
ursprüngliche Eingabe bleiben bei einem unklaren lokalen Ergebnis gleich.
Nur ein tatsächlich geschützter, unveränderlicher Originalmarker und die
genau passenden Queue-Daten erlauben die Anzeige. Eine generische Zeit- oder
Legacy-Queue-Zeile ist keine neue eigene Anwesenheit. Die geschützte
Einzelabfrage prüft zusätzlich die tatsächliche Sitzungsbindung und
Auswahlgeneration vor lokaler Entschlüsselung und vor Commit.

- **Auf diesem Gerät gespeichert. Übertragung/Prüfung ausstehend:** exakt
  gelesenes wartendes Original.
- **Im Büro angekommen (bestätigte Quittung):** ausschließlich kanonischer,
  zur unveränderlichen Erfassung passender und lokal atomar gespeicherter
  terminaler Serverbeleg; erneute geschützte Einzelabfrage.
- **Klärung nötig:** exakt geprüfter terminaler Konfliktbeleg; das Original
  bleibt erhalten, kein automatisches Wiederholen oder Überschreiben.
- Bei Antwortverlust, Fehler oder nicht prüfbarem Resultat wird kein Erfolg
  behauptet: denselben Vorgang prüfen bzw. unverändert erneut übertragen.
  Beim Verbergen, Sitzungsverlust oder Auswahlwechsel endet die Anzeige;
  ein bereits ausgelöster lokaler/Server-Commit ist nicht rückwirkend
  storniert. Das bisherige Sitzungs-/Offline-Sperrverhalten bleibt maßgeblich.

Die Widget-Testquellen in `attendance_delivery_attempt_test.dart` verwenden
die vorhandene reale private TLS-/SQLCipher-Testfixture mit synthetischen
Daten und ausschließlich testseitig emuliertem Geräteschlüssel/Clock.
Geprüft werden sollen ungültige UTC-Eingaben, unveränderlicher Originalmarker,
Ausschluss generischer Queue-Einträge, alte Auswahlgeneration, Antwortverlust
und exakte Wiederholung, bestätigte Quittung, terminaler Konflikt, Verbergen
der Oberfläche während gehaltener Antwort. Tatsächliche Flutter-CI steht
aus; kein Nachweis nativer bzw. physischer Geräte, produktiver Profile,
vollständiger Offline-Drei-Tage-Ablauf oder Fachabnahme.
