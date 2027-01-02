# P06-03 · Eigene Geräteprofile im persönlichen Online-Bereich (#359)

Nach persönlicher Anmeldung, Mandanten- und Gesellschaftswahl öffnet
**Eigene Geräteprofile** eine leere Ansicht. Erst **Geräteprofile laden**
fragt den Server. Der Server liefert keine Gerätenamen und kennzeichnet
dieses Gerät nicht. Deshalb zeigt jede Zeile die vollständige Geräte-ID,
den beim Laden gemeldeten Status und gegebenenfalls den Ablauf in UTC.
**Serverstand (UTC)** datiert die Momentaufnahme. Eine Zeile auswählen
oder die Auswahl aufheben ändert nur die sichtbare Markierung.

## Was die Liste belegt (P06-01, #267)

Auch nach einem Neustart lässt sich aus „serverseitig aktiv“ keine lokale
Erstregistrierung ableiten. Das [Verzeichnis](../api/OFFLINE-ACCESS-V1.md)
enthält weder die Anfragekennung noch ein Merkmal für dieses Gerät.
Ging die erste Antwort vor der lokalen Einrichtung verloren, darf die App
[den ersten Beleg nicht nachträglich installieren](P06-01-WIEDERANMELDUNG.md#review-nachtrag-sperre-und-verlorener-neuer-beleg).
Die Anzeige behauptet weder einen fehlgeschlagenen Versuch noch einen Erfolg.
Das Öffnen der Liste und die Auswahl lösen keine Registrierung oder
Wiederholung aus.

Nur auf einer leeren ersten Seite ohne Folgeseite erscheint **Dieses Gerät
registrieren**. Die Vorschau lässt sich mit **Abbrechen** ohne Speicherung
und Versand verlassen. **Gerätecode bestätigen** bereitet nur diesen
einen Versuch vor. Danach in derselben Sitzung Mandant und Gesellschaft
erneut ausdrücklich wählen und **Geräteprofile laden** drücken. Ein Wechsel
oder Neustart übernimmt keine frühere Bestätigung. Die erneute Auswahl
sendet keine Registrierung. Erst **Erstregistrierung bestätigen** prüft denselben
persönlichen Kontext nochmals online und startet bei weiter leerer Liste
den [geschützten Erstversuch](P06-01-WIEDERANMELDUNG.md#geschützter-erstversuch-267).
Eine belegte lokale Reservierung kann den Versand auch bei leerer Liste
verhindern. Der Hinweis auf eine bestätigte Einrichtung gilt nur für die
unmittelbar zurückgelesene Quittung und verschwindet bei neuem Laden.

## Lesegrenze

- Der bestehende persönliche HTTPS-GET liest ausschließlich
  `/api/v1/tenants/{tenantId}/identity/companies/{companyId}/offline-access`.
  Die erste Seite hat keine Query. **Weitere Geräteprofile** verwendet
  ausschließlich den bestätigten `after`-Cursor der angezeigten Seite.
  Höchstens 25 streng aufsteigende Geräte-IDs und 32 KiB je Antwort.
- Die bestehenden Serverprüfungen binden die Sitzung an die eigene aktive
  Mitgliedschaft und den Arbeitsplatz. Die Anmeldung selbst liefert keine
  Konto- oder Mitgliedschafts-ID. Die erste gültige Antwort bindet beide
  intern für diese Gesellschaftsauswahl. Auch beim Neuladen muss der
  vollständige Kontext übereinstimmen. Die IDs erscheinen nicht im Bild.
- Beim Neuladen verschwinden die vorherigen Zeilen und die Markierung.
  Abbruch, Wechsel, Hintergrund, Sitzungsverlust oder eine ungültige Antwort
  hinterlassen keine auswählbare alte Seite. Bei 401 greift die bestehende
  Sitzungssperre. **Eigene Aufträge** öffnet wieder die Liste. Der separate
  Detailabruf bleibt an die ausdrücklich ausgewählte Zuordnung gebunden.

## Prüfung und offene Grenzen

Die synthetischen Loopback-TLS-Tests in `personal_session_test.dart` und
`own_device_profiles_page_test.dart` prüfen unter anderem Antwortstruktur,
Cursor, veraltete Aktionen, gleichzeitige Anfragen, Loginwechsel, 401,
Hintergrund und den Wechsel von einem geöffneten Auftrag zur Geräteansicht.
Sie gehören zum regulären `flutter test --no-pub`. Der bisherige
[Auftrags-Walkthrough](P06-02-MOBILE-ANSICHT.md) bleibt unverändert.

Die Listenbeobachtung erlaubt keine lokale Nutzung. Sie prüft weder Schlüssel
noch Tresor oder Restlaufzeit. Der separate Erstversuch bietet keine
Verlängerung, Übernahme, Warteschlangenaktion oder Zeiterfassung.
Die Abnahme des nativen Dialogs, der Offline-Betrieb und der Feldtest sind offen.
