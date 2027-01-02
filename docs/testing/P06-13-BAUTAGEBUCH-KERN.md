# P06-13 · Interner Bautagebuch-/Tagesberichtskern

**Abgrenzung:** [#422](https://github.com/rygos/CraftOS/issues/422), [M14 L735/L746/L747](../requirements/MASTER-PROMPT.md#L735-L747). [Interner Fachkern](../../src/Modules/FieldService/Application/ConstructionDiary.cs). Erste reine interne Fachgrundlage für den späteren mobilen Entwurf. Keine neue API, Datenbank, Berechtigung, Offline-Speicherung, Übertragung, Zustellung oder fachliche bzw. rechtliche Bestätigung; keine Abnahme von P06-13.

## Fachlicher Umfang

- Ein Tagesentwurf ist an die **genaue** vorhandene persönliche Auftragszuordnung, den Mandanten, die Gesellschaft und Niederlassung, den Kunden, das Projekt inkl. Planrevision, Aufgabe/Paket, Auftrag und Baustelle sowie Mitarbeiter-, Termin-, Zuteilungs- und Zuordnungsrevisionen gebunden. Der spätere Adapter muss hierfür eine ausdrücklich zulässige Baustellen-/Tagesberichtsbearbeitung prüfen und diesen Kontext sowie den aktuellen Berichtskopf unabhängig aus autorisierter Quelle ermitteln; die Auftragszuordnung allein begründet kein neues Recht. Der Entwurf selbst begründet keine Rechte. Fehlende, unklare oder abweichende Basis lässt keinen Kandidaten entstehen. Die Korrektur bleibt bei genau demselben Tag, Baustellen- und persönlichen Zuordnungskontext; nur monotone Revisionsfortschritte desselben Kontexts sind zulässig.
- Der hier isolierte deutsche Pilot verwendet dieselbe Berliner Mitternachtskonvention und Datumsspanne (2000 bis 2199) wie die vorhandene Arbeitszeitauswertung. Die UTC-Grenzen müssen zum angegebenen Kalenderdatum genau passen und werden im Kandidaten festgehalten. Ein Tag kann bei Zeitumstellung 23 oder 25 Stunden umfassen. Andere Baustellenzeitzonen sind keine implizite Annahme dieser Grundlage.
- Ein Tagesbericht enthält eine nicht leere Zusammenfassung (maximal 4096 UTF-8-Bytes) und ausdrücklich keine oder bis zu 64 Behinderungsbeobachtungen mit eindeutiger ID, Ursache (512 Bytes), Auswirkung (1024 Bytes) und exaktem halboffenem UTC-Intervall `[Beginn, Ende)` innerhalb des Tages. Fehlende Dauer, lokaler/undefinierter Zeittyp, leeres oder über Tagesgrenzen hinausragendes Intervall wird nicht als gültig übernommen. Für mehrere Tage muss später ein ausdrücklicher Erfassungsweg definiert werden; hier keine automatische Teilung. Noch nicht beendete Behinderungen werden in diesem Modell nicht als abgeschlossene Zeitspanne erfunden. Die eingegebenen Beobachtungszeiten sind damit noch keine bestätigten Geräte-/Serverzeiten oder Nachweise des tatsächlichen Ereignisses.
- Überlappende einzelne Beobachtungen sind möglich, z. B. blockierter Zugang und fehlender Baustrom zur selben Zeit. Keine Summierung, Vergütung, Mehrarbeitsberechnung, Projekt-Istzeit, Rechnung oder automatische Folgeterminplanung. Chronologische Anzeigeordnung: UTC-Beginn, UTC-Ende, ID. Eingabereihenfolge ändert den Kandidatendigest nicht.
- Optional kann der Entwurf eine **manuelle, unbestätigte** Wetterbeobachtung enthalten (M14 L747). Die Quelle ist durch den Eingabetyp festgelegt. Der erwartete Kopf und der vollständige Tages- und Auftragskontext einschließlich Baustelle müssen übereinstimmen. Der ausdrücklich eingegebene UTC-Zeitpunkt liegt ab Tagesbeginn bis ausschließlich Tagesende. Der Beschreibungstext verwendet die vorhandene Textprüfung mit 512 UTF-8-Bytes.
- Ohne passende vollständige Beobachtung bleibt das Wetter **unbekannt**. Das allein sperrt den Bericht nicht. Die bisherige Kodierung für unbekanntes Wetter bleibt identisch. Bei einer manuellen Angabe gehen zusätzlich zum Status die UTC-Ticks und der unveränderte Beschreibungstext in den Digest ein. Bei einer Korrektur gilt eine alte Beobachtung mit altem Kopf nicht für die neue Revision. Weder Geräteuhr noch Standortdienste, Dispositionsdaten oder Wetterdienste liefern Angaben. Räume, Bauteile, verdeckte Leitungen, Dokument- und Planrevisionen sowie Medien bleiben separat.
- Korrekturen erzeugen einen neuen unveränderlichen Kandidaten mit genau erwarteter Revision und Vorgängerdigest. Alte Kandidaten bleiben erhalten; die interne SHA-256-Kodierung dient nur der Integritätsprüfung, nie als Signatur, Zeiterfassungsnachweis oder Beleg der Zustellung.

## Synthetische Prüfungen

`tests/unit/CraftOS.Host.Tests/ConstructionDiaryTests.cs` enthält Tests für:

1. Vorläufigen synthetischen Tagesbericht und tatsächliche Behinderungsdaten, unbekanntes Wetter, unveränderliche Korrekturhistorie, stale/gefälschte Kopfversion.
2. Exakte Berliner UTC-Tagesgrenzen für Sommer-/Winterzeit, getrennte doppelte lokale 02:30-Zeit, Datumsgrenzen.
3. Halboffene Grenzfälle (100 ns), angrenzende/überlappende Beobachtungen, kanonische Reihenfolge und Digests, UTC-Kind.
4. Fehlende/abweichende Basis für jede vorhandene Kontext-ID und Revision, falsche Tagesgrenzen, ungültige Zuordnung; keine akteurs- oder baustellenübergreifende Korrektur.
5. Leere/fehlende Sammlung, UTF-8-Bytegrenzen und Unicode-/Steuerzeichen, fehlende Ursache/Auswirkung, doppelte IDs, Mengenbegrenzung, Wetter unbekannt und explizit ohne Behinderung.
6. Ungültige Referenz, Revision und Digest.
7. Manuelle Quelle, Tagesgrenzen, Fehlzuordnung, ungültige Zeit und Texte, unveränderter v1-Digest ohne Wetter, Korrektur und Erhalt des Originals.

Gezielter Testlauf in der vorgesehenen .NET-Entwicklungsumgebung:

```sh
dotnet restore CraftOS.slnx --locked-mode
dotnet build CraftOS.slnx --configuration Release --no-restore
dotnet test --project tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj --configuration Release --no-build --no-restore --filter-class CraftOS.Host.Tests.ConstructionDiaryTests
```

Der Befehl muss in einer geeigneten autorisierten Build-Umgebung ausgeführt werden, nicht als zusätzliche Installation auf dem Kunden-/Testlaborhost. Tatsächlicher C#-Build und Testlauf sowie unabhängiges Review sind vor Integration nachzuweisen. Das spätere Produkt benötigt zusätzlich serverseitige Autorität und Historien-/Transaktionssicherung, Mobile-Offline-Sync mit Wiederholung/Entzug/Konflikt, Baustellen-/DMS-Zuordnung und Feldabnahme; kein Nachweis davon durch diesen reinen Entwurf.
