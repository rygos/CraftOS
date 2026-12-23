# P06-09 · Revisionsgebundener Arbeitsbericht

[Auftrag #330](https://github.com/rygos/CraftOS/issues/330) · [Kern](../../src/Modules/FieldService/Application/WorkReport.cs) · [Tests](../../tests/unit/CraftOS.Host.Tests/WorkReportTests.cs) · [M13 L694/L704/L705, L700–703](../project/feature-backlog/M13.json) · [M14 L750](../project/feature-backlog/M14.json).

**Interner fachlicher Zwischenschritt, keine angebundene mobile Funktion.**
Der Kern enthält keine Endpunkte, Rollen, zusätzliche Datenspeicherung,
neuen Berechtigungen oder Provider. Der zukünftige Host muss die echte
aktuelle persönliche Sitzung, Personal- und Niederlassungszuordnung,
Buchung, mobile Auftragsfreigabe, Projektplan und alle Belege unter den
zuständigen Sperren selbst erneut prüfen. Ein Client darf weder diesen
autoritativen Kontext noch Leserechte oder Pflichtbelege selbst vorgeben.
Ein Digest ersetzt keinen solchen Nachweis.

## Berichtsfassung

- Der bestehende FieldService-`WorkContext` umfasst Mandant, Gesellschaft,
  Niederlassung, Konto, Mitgliedschaft, Kunde, Projekt, Projektstand,
  Aufgabe, Paket, Auftrag und Baustelle. Hinzu kommen konkrete Personal-ID
  und Personalrevision, Termin, Zuordnungs-ID und -revision, Besetzungsrevision
  und optionales Team. Das Auftragsregister besitzt keinen gesonderten
  veränderlichen Auftragsstand; die vorhandene Projekt- und Zuordnungsrevision
  begrenzen den Auftragsbezug.
- Die manuelle Fassung enthält ausgeführte Arbeit, Ergebnis und offene
  Punkte. Arbeit und Ergebnis sind nichtleer; offene Punkte sind explizit
  als Liste anzugeben, auch wenn sie leer ist. Die Grenzen (je 4096 UTF-8-Bytes
  für Arbeit und Ergebnis, 32 Punkte mit je 512 Bytes, 16 Medien und 16
  Checklisten) sind technische Schutzgrenzen, keine gesetzlichen oder
  fachlichen Prüfpflichten. Punkte behalten ihre Reihenfolge.
- Eine vorbereitete Fassung hat eine stabile Berichts-ID, positive
  fortlaufende Revision und Referenz auf den vorherigen SHA-256-Digest.
  Änderungen erstellen eine neue unveränderliche Fassung. Die alte bleibt im
  Verlauf erhalten. Ein fremder Auftrag oder ein anderer Personen-/Niederlassungs-
  kontext wird nicht als Korrektur übernommen; eine überholte Revision wird
  abgewiesen. Aktualisierte Revisionen desselben stabilen Kontexts müssen
  ausdrücklich autorisiert und dürfen nicht rückläufig sein.
- Der Hash bindet Kontext, sämtliche Revisionsbezüge, Berichts-ID,
  Berichtsrevision, Vorgängerhash, Text, Punkte und die genauen freigegebenen
  Belegfassungen. Format 1 verwendet einen festen Namensraum, kanonische UUID-
  Zeichenketten, little-endian Integer, längenpräfixierte strikte UTF-8-
  Zeichenketten, explizite Listenlängen und Nullable-Marker. Text wird nicht
  stillschweigend normalisiert; die Belegsammlungen werden nach ihren IDs
  geordnet. Checklisten erhalten einen eigenen Hash-Namensraum mit Definition,
  Blattreferenzen und exakten Antworten. Der Prüfer für die spätere Bestätigung
  muss die aktuelle Berichtsreferenz und die weiterhin gültigen Belege erneut
  prüfen. Ein alter Hash oder ein fehlender Nachweis erzeugt keine Bestätigung.
- `Prepared` heißt ausschließlich: eine intern geprüfte konkrete Berichtsfassung
  liegt vor. Offene Punkte bleiben sichtbar, auch wenn der Bericht vorbereitet
  ist. Es gibt keinen Status „abgenommen“, keine Unterschrift und keine
  rechtliche Aussage.

## Belege

Freigegebene Medien verwenden den bestehenden `SheetVersion`-Bezug mit
Dokument-ID, Version-ID, Version und SHA-256. Der zukünftige Adapter darf nur
einen tatsächlich lesbaren, für diesen Auftrag freigegebenen DMS-`ready`-Stand
liefern und muss Zuordnung sowie Dateiintegrität an der zuständigen DMS-Grenze
überprüfen. Der Bericht hält nur die Referenz, keine Dateien oder Rohdaten.

Eine autoritative abgeschlossene Checkliste verwendet die vorhandenen
`SiteChecklist`, `ChecklistCompletion` und `ChecklistAccess`-Verträge. Ihre
Vollständigkeit sowie der freigegebene technische Unterlagenstand werden
erneut geprüft. Ihr Hash enthält auch die konkreten Antworten, nicht nur den
Listenstand. Unterschiedliche Antworten derselben Listenrevision können daher
nicht ausgetauscht werden. Als Pflicht markierte Belege werden ausschließlich
aus dem vertrauenswürdigen aktuellen Prüfkontext übernommen. Unbekannte,
doppelte, fremde, entzogene oder nicht mehr exakt übereinstimmende Belege
werden abgelehnt; fehlende Pflichtbelege melden „Incomplete“. Es wird keine
Zeit- oder Materialbuchung gefälscht oder automatisch hinzugefügt. Deren
revisionstreue Freigabe und durchgängige Integration sind separate Aufgaben.

## Prüfweg

```sh
dotnet build tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj -c Release
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.WorkReportTests
```

Der synthetische Test enthält eine Heizungsprüfung mit offenem Punkt,
konkrete Auftrags-/Personen-/Niederlassungsbezüge, freigegebene Medien und
Checklisten, geänderte Antworten, fremde/revidierte Kontexte, fehlende
Nachweise, ungültigen Text und Revisionshistorie. Ein festes Digest-Beispiel
verankert das Datenformat. [Zusätzliche Abnahme #330](https://github.com/rygos/CraftOS/issues/330#issuecomment-7990738952): Der synthetische Verlauf fixiert Foto A, Checklistenrevision 1 und den offenen Befund; die spätere Freigabe von Foto B und Revision 2 in einem aktualisierten Projektstand erzeugt nur durch ausdrückliche Vorbereitung eine neue Fassung. Die alte Referenz und ihr Inhalt bleiben unverändert. Eine Baustellenanzeigebezeichnung ist kein Feld dieses internen Kerns; historische Anzeige/Reprint und deren aktuelle Zugriffsprüfung müssen im späteren signierten Dokumentenpfad belegt werden. Eine bloß gespeicherte Referenz ist keine Unterschrift. ### Tatsächlicher lokaler Nachweis

Der öffentliche Quellcode-Zwischenstand `f2db5ee1` wurde vollständig anhand
aller 1976 Git-Blob-Prüfsummen verifiziert. Darauf wurde ausschließlich der
zusätzliche historische Test und diese Dokumentation ergänzt. Mit dem
gepinnten, SHA-512-verifizierten .NET SDK 10.0.405 liefen der echte
FieldService-Projekt-Release-Build und der fokussierte xUnit-v3-Lauf
(4.0.4) mit 6/6 erfolgreichen Tests. Der fokussierte Prüflauf kompilierte
die unveränderte tatsächliche FieldService-Projektreferenz und
`WorkReportTests.cs` in einer temporären, nicht eingecheckten Testassembly
mit derselben Assembly-Kennung. Alle 17 aufgelösten Paketversionen und
Content-Hashes entsprechen dem bestehenden Host-Test-Lockfile. Beide
Builds hatten null Warnungen und null Fehler. Vollständiger Host-/Solution-
Build, alle anderen xUnit-Fälle, Integrationslauf und reguläre CI bleiben
noch abzuwarten.

Offen bleiben insbesondere persistente Revisionsverwaltung, Identität und
fachlicher Zugriff aus dem mobilen Auftrag, sichere Nachlieferung, echte
DMS-/Checklisten- und Zeit-/Materialbelege, geprüfte Sprachnotiz und
Transkript, Nachrichten, separate Unterschrift/Abnahme mit Vorbehalt/Nachtrag/
Mangel, erneute Bestätigung nach Änderung, die Abschlussmappe sowie reale
Geräte- und Produktabnahme. Keine externe Transkription, kein Mikrofonzugriff
oder produktive Fachabnahme wurde eingerichtet.
