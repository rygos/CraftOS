# P06-12 · Baustellenchecklisten und technische Unterlagen

[Issue #308](https://github.com/rygos/CraftOS/issues/308) · [M13, Zeilen 698 und 699](../requirements/MASTER-PROMPT.md#L698-L699) · [Abnahmekriterien](../project/feature-backlog/M13.json)

Der [interne Fachkern](../../src/Modules/FieldService/Application/SiteChecklist.cs) prüft eine Montage-, Prüf- oder Wartungsliste im Speicher. Ein erfolgreicher Abschluss liefert einen unveränderlichen fachlichen Stand. Er ändert weder eine Projektaufgabe noch eine Abnahme. P06-12 bleibt bis zur mobilen und serverseitigen Integration offen.

## Beispiel und Listenstand

Eine synthetische Vorlage verlangt einen erledigten Schritt, eine Ja/Nein-Antwort, einen Zahlenwert und einen Text. Der Eintrag „Nein“ beantwortet die Frage, ein Messwert von 0 ist gültig. Ein offener Schritt, ein reiner Leerraum als Text oder ein als Text eingegebener Zahlenwert für ein Zahlenfeld verhindern den Abschluss. Die Zusatzangabe darf fehlen. Die Vorlage bestimmt die Pflichtfelder. Der Kern setzt keine technischen Grenzwerte oder gesetzlichen Prüfkriterien.

- Listen-ID und Revision, Vorlagen-ID und Revision sowie Listentyp gehören zusammen. Ein Entwurf gilt nur für diese Kombination und den exakten Auftragskontext. Leere oder mehrdeutige Definitionen und unbekannte Typen sind ungültig. Ohne eine bekannte, aktuell zugewiesene Liste gibt es keinen Abschluss.
- Der Kontext enthält Mandant, Gesellschaft, Niederlassung, Konto, Mitgliedschaft, Kunde, Projekt und Planrevision sowie Tätigkeit, Arbeitspaket, Auftrag und Standort. Er muss aus der legitimierten Zuweisung kommen. Eine Niederlassung lässt sich nicht aus dem Standort ableiten.
- Felder haben eindeutige IDs. Jede Antwort hat genau einen zum Feld passenden Wert. Ein fehlender Pflichtwert oder ein unerledigter Schritt lässt die Liste offen. Unbekannte oder doppelte Antworten sind ungültig. Ein vollständig leerer Entwurf bleibt auch bei ausschließlich optionalen Feldern offen.

## Dokumentfreigabe

Dieser Schnitt verlangt mindestens ein technisches Dokument je Liste. Jede Zuordnung bindet Dokument-ID, Fassungs-ID, Versionsnummer und Prüfsumme. Eine andere Version desselben Dokuments ersetzt die genannte Fassung nie automatisch. Der gesamte Satz muss zur selben Liste und zum selben Kontext gehören. Doppelte, fehlende, zusätzliche, gesperrte oder abweichende Fassungen sperren Abruf und Abschluss. Die Reihenfolge der Freigaben ist unerheblich.

Für jeden Abruf und Abschluss muss die spätere Anwendung die aktuellen Rechte und den Freigabestand neu ermitteln. Der Kern prüft die übergebenen Entscheidungen für Auftrag, Dokument und Abschluss getrennt und gleicht den Inhalt mit der gebundenen Prüfsumme ab. Ein Leserecht genügt für das Datenblatt. Zum Abschluss muss zusätzlich die Abschlussberechtigung vorliegen. Die Historie enthält Definition, Versionsverweise und Antworten. Sie enthält weder Dokumentbytes noch wiederverwendbare Zugriffsrechte.

[Projects](../../src/Modules/Projects/Contracts/AssignedOrders.cs) liefert die Aufgaben-, Paket-, Auftrags- und Standortbezüge. [WorkStep](../../src/Modules/Projects/Contracts/Schedule.cs) kennt Titel und Erledigung. Die [Dokumentverträge](../../src/Modules/Documents/Contracts/Documents.cs) unterscheiden Dokument und Fassung. Der Test verwendet diese Modelle an der Modulgrenze. Der Fachkern bleibt gemäß [Architektur](../architecture/MODULES.md) von den Implementierungen der anderen Module unabhängig.

## Offline und spätere Integration

Die lokale Vorschau kann höchstens `Provisional` melden. Sie gewährt keinen Dokumentzugriff. Die Freigaben im Test sind synthetische, vertrauenswürdige Eingaben für genau den jeweiligen Aufruf. Sie dürfen niemals aus einem Client-Entwurf oder aus einem früheren Prüfergebnis übernommen werden.

Bei der späteren Anbindung müssen autoritative Quellen Zuweisung, gültige Vorlage, technische Zuordnung und die [Rechte an der exakten indizierten Fassung](../api/DOCUMENTS-V1.md) bestätigen. Der Dateistatus `ready` allein genügt dafür nicht. Bei Widerruf bleibt der Zugriff bis zur erneuten Freigabe gesperrt. Bei Versionskonflikten muss die Anwendung den neuen Stand laden und eine erneute Prüfung verlangen. Ein alter Entwurf darf nicht still auf eine neue Fassung wechseln.

Eine atomare Abschlussprüfung mit dauerhafter Historie und Wiederholschutz, HTTP, mobile Bedienung, Offline-Speicher, Abgleich und Geräteabnahme stehen aus. Es gibt keine neuen Rollen, produktiven Berechtigungen oder Datenbankänderungen.

## Nachweis wiederholen

Die [xUnit-Fälle](../../tests/unit/CraftOS.Host.Tests/SiteChecklistTests.cs) lesen für jeden Typ ein synthetisches UTF-8-Datenblatt. Sie prüfen außerdem Pflichtwerte, abweichende Kontexte, Widerruf nach dem Lesen, eine erneute Freigabe und einen Wechsel von zwei gemeinsam benötigten Dokumenten auf einen neuen Listenstand. Die ältere Historie bleibt vergleichbar.

```sh
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx --configuration Release --no-restore
dotnet test --project tests/unit/CraftOS.Host.Tests --configuration Release --no-build -- --filter-class CraftOS.Host.Tests.SiteChecklistTests
dotnet test --solution CraftOS.slnx --configuration Release --no-build
```
