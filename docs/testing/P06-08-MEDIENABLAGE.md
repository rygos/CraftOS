# P06-08 · Verschlüsselte lokale Medienablage

[Auftrag #313](https://github.com/rygos/CraftOS/issues/313) · [Implementierung](../../apps/mobile/lib/offline/media_spool.dart) · [Tests](../../apps/mobile/test/media_spool_test.dart) · [M13 L695/L720](../project/feature-backlog/M13.json) · [M14 L736/L738](../project/feature-backlog/M14.json)

## Was lokal zugesichert ist

Der isolierte Dart-Baustein nimmt eine PNG-Repräsentation in den vorhandenen [SQLCipher-Tresor](P06-04-SQLCIPHER.md) auf. Die App-Oberfläche ändert sich nicht. Eine künftige Aufnahme oder Auswahl darf erst nach erfolgreicher Rückkehr von `ingestPng` als lokal gesichert gelten. Der Baustein übernimmt die gelieferten Bytes unverändert. Eine zuvor umgewandelte Datei hat damit nur die Identität dieser importierten Fassung. Es wird keine URI gespeichert.

Wie bei der [Offline-Warteschlange](P06-05-OFFLINE-QUEUE.md) prüft [ProfileStore](../../apps/mobile/lib/offline/profile_store.dart) die Frist nach dem Erwerb der Schreibsperre und vor dem Commit. Maßgeblich sind das bestehende Profil, der vorhandene Schlüssel und die übergebene vertrauenswürdige Uhr. Die Medienablage stellt weder eine Freigabe aus noch verlängert sie eine. Bei einer unklaren Startkontinuität bleibt der Tresor gesperrt.

Die erste berechtigte Nutzung ergänzt die Tabelle `media_spool` in derselben verschlüsselten Datei. Eine Zeile enthält die Bytes, ihren SHA-256-Wert, die stabile Medien-ID, die positive Originalrevision, den exakten Kontext und den offenen Bearbeitungsstand. Die Zeile selbst ist der Arbeitsvorrat. Eine zweite, unabhängig quittierbare Operation ist unnötig. Der bisherige Paketstand von [crypto 3.0.8](https://pub.dev/packages/crypto/versions/3.0.8) wird für SHA-256 direkt verwendet.

Den Kontext liefert später die autorisierte [mobile Auftragsauswahl](../api/MOBILE-AUFTRAEGE-V1.md). Die Bindung umfasst Mandant, Gesellschaft, Konto, Geräteprofil, Mitgliedschaft, Niederlassung, Person und Stand, Termin, Besetzungsstand, gegebenenfalls Team, Zuordnung und Stand, Kunde, Projekt und Stand, Aufgabe, Paket, Auftrag und Baustelle. Der lokale Vergleich prüft die exakte Übereinstimmung. Die Echtheit und fortbestehende Freigabe eines Auftrags müssen zusätzlich am Server geprüft werden.

## Wiederanlauf und Grenzen

- Dieselbe ID je Profil mit identischem Kontext, identischer Revision und bytegleicher Datei liefert den bisherigen Stand. Abweichungen werden abgewiesen. Nach einem unklaren Ausgang den ursprünglichen Bezug wiederverwenden. `pendingMedia` findet die Einträge für genau diesen Kontext, `readPng` prüft Größe und Digest erneut.
- Pro Bild sind bis zu 4 MiB zulässig. Die begrenzte PNG-Strukturprüfung entspricht dem [Transportkern #312](https://github.com/rygos/CraftOS/pull/312). CRC, vollständiges Decodieren und Malware-Prüfung bleiben getrennte Aufgaben. Metadaten werden weder ausgewertet noch entfernt. Aus einer Stempelerlaubnis folgt keine Freigabe für Fotostandorte.
- Der Prüfstand begrenzt die Ablage auf **16 Bilder und 16 MiB Bilddaten je Profil**. Tabellen, temporäres verschlüsseltes Journal und Speicher für Bytekopien kommen hinzu. Bei Erreichen einer Grenze bleiben vorhandene Daten erhalten und identische Wiederholungen möglich. Es gibt keine automatische Verdrängung oder Löschung.

| Zustand | Nachweis und Bedeutung |
| --- | --- |
| `local` | Der Import ist im Profil gespeichert. Die Übertragung bleibt offen. |
| `awaitingReview` | `markTransferred` verarbeitet im Test ein exakt passendes Übertragungsmanifest. Die Bytes bleiben lokal erhalten, auch bei Wiederholung oder wenn das DMS das Objekt noch sperrt. |
| `linked` | Für eine spätere verifizierte Endquittung reserviert. Weder die aktuelle Tabelle noch ein lokaler Aufruf können diesen Zustand setzen. |

Eine allgemeine Warteschlangenquittung oder HTTP 200 kann keine Auftragszuordnung bestätigen. Die [spätere Abnahme](https://github.com/rygos/CraftOS/issues/310#issuecomment-7987083644) verlangt `file.state == "ready"`, eine genau einmal angelegte, weiterhin berechtigte Zuordnung und eine dauerhafte, nach Antwortverlust wieder abrufbare Quittung. Vorher, Nachher und Markierungen brauchen getrennte Referenzen.

## Prüfweg

Unter Linux in `apps/mobile` mit dem gepinnten SDK ausführen.

```sh
flutter pub get --enforce-lockfile
flutter analyze --no-pub
flutter test --no-pub test/media_spool_test.dart
flutter test --no-pub
```

Die Tests prüfen echte SQLCipher-Dateien mit synthetischen PNGs, herkömmliches SQLite, Profile und Schlüssel, Auftrags- und Revisionswechsel, Ablauf und Startwechsel, Größen- und Mengenlimits sowie Wiederholungen. Ein [eigener Testprozess](../../apps/mobile/test/fixtures/media_worker.dart) endet vor oder direkt nach dem Commit ohne Aufräumen. Nach Wiederöffnung ist entweder kein Eintrag oder genau ein vollständiges Bild mit dem erwarteten Digest vorhanden. Die Tests prüfen auch temporäre Datenbankdateien auf synthetische Klartextmarker und entfernen ihr eigenes Testverzeichnis.

Der isolierte Nachweis verwendet eine vorgegebene Frist und synthetische Zeitproben. Die tatsächliche Kopplung von [Gerätekanal](P06-04-GERAET.md), Serverfreigabe #293 und Auftragsauswahl, reale Prozess- und Gerätewechsel auf Android und iOS, Kamera, Picker, DMS und Synchronisierung bleiben offen. Es gibt keinen neuen Netz-, Schlüssel- oder Backup-Pfad.
