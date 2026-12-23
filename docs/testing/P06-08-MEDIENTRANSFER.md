# P06-08 · Wiederaufnahme einer Medienübertragung

[Auftrag #310](https://github.com/rygos/CraftOS/issues/310) · [Kern](../../src/Modules/Documents/Infrastructure/MediaTransfer.cs) · [Dateitests](../../tests/unit/CraftOS.Host.Tests/MediaTransferTests.cs) · [M13 L695/L720](../project/feature-backlog/M13.json) · [M14 L736/L738](../project/feature-backlog/M14.json)

Der interne Empfänger prüft, ob die angekommenen Bytes exakt dem vereinbarten PNG-Original entsprechen. Nur `Verify` mit aktuellem Zugriff, vollständigem Prüfstand und passender Datei bestätigt die Übertragung. Weder Dateigröße noch letzter Block allein genügen. Der Kern hat keinen Endpunkt und erteilt keine Freigabe.

## Bindung an den Auftrag

- Der Empfänger erhält für jeden Schritt eine frisch geprüfte, aktive Erlaubnis für **genau dieses Original**. Ab dem Ablaufzeitpunkt oder bei Entzug sind auch Wiederholung und Verifikation gesperrt. Diese synthetische Eingabe muss später aus einem vertrauenswürdigen Serverkontext kommen. Sie wird getrennt vom Fortschritt gehalten.
- Aus der [mobilen Einzelzuordnung](../api/MOBILE-AUFTRAEGE-V1.md) werden Mandant, Gesellschaft, Niederlassung, Konto, Mitgliedschaft, Person mit Revision, Termin und Besetzungsrevision, gegebenenfalls Team, Zuordnung mit Revision sowie Kunde, Projekt mit Revision, Aufgabe, Paket, Auftrag und Baustelle gebunden. Dafür reicht die mobile Leseliste allein nicht. Die Auflösung aller Merkmale und die Prüfung der Schreibberechtigung unter Sperre bleiben beim späteren Host.
- Medien-ID, positive Originalrevision, Format, Länge und SHA-256 des vertrauenswürdigen Originals sind fest. Jeder Block verweist auf dieses vollständige Manifest. Ein anderer Auftrag oder Stand erfordert eine neue geprüfte Bindung mit eigenem Zwischenspeicher. Der Empfänger schreibt ausschließlich an das Ende des ihm exklusiv überlassenen Zwischenstroms. Er erhält keinen Pfad zum Original.

## Grenzen und Wiederanlauf

Für diesen Teilumfang gilt nur PNG mit 45 bis 4.194.304 Bytes. Die Untergrenze folgt der PNG-Signaturprüfung, zusätzlich sind positive Abmessungen, passende Blockgrenzen und Bilddaten erforderlich. Obergrenze, Signatur und SHA-256 folgen den [DMS-Uploadregeln](../../src/Modules/Documents/Infrastructure/DocumentUploads.cs). SHA-256 wird als 64 kleine Hexzeichen angegeben. Die Prüfung auf Übereinstimmung mit dem Original ersetzt weder einen Bilddecoder noch einen Malware-Scan. Ein bereits defektes Ausgangsbild mit passender Prüfsumme muss vor produktiver Verwendung gesondert geprüft werden.

1. Pro Original einen leeren, exklusiven, les- und schreibbaren Zwischenstrom reservieren und den Startstand sichern. Nur ein Schreiber pro Übertragung. Die gespeicherte Position und die Prüfsumme des Präfixes sind empfängerführend.
2. Aufsteigend höchstens 64 Blöcke zu je 65.536 Bytes übertragen. Der letzte Block umfasst exakt den Rest. Lücke, Überlappung, falsche Blockprüfsumme oder abweichende Wiederholung liefern keinen Fortschritt. Eine identische Wiederholung behält die Position.
3. Nach Schreiben, Flush und Rücklesen den zurückgegebenen Stand atomar speichern. Erst dann den Block quittieren. Bei Abbruch den letzten gespeicherten Stand laden und das Präfix erneut prüfen. Liegen bereits Bytes des nächsten Blocks vor, denselben Block erneut senden. Nur bei Übereinstimmung wird der fehlende Rest angehängt. Auch eine vollständig geschriebene Datei ohne letzte Quittung erfordert diese Wiederholung.
4. Bei widersprüchlichem Rest, gekürztem oder beschädigtem Präfix anhalten. Bei einem falschen Gesamtdigest bleibt der letzte Block unbestätigt. Den letzten gültigen Stand nur mit passenden Daten fortsetzen, sonst den fehlerhaften Zwischenstand isolieren und aus dem unveränderten Original neu beginnen. Bei E/A-Fehlern keine Erfolgsmeldung.

Der Kern prüft pro Schritt den gesamten bisherigen Stand erneut. Jeder Dateipuffer ist auf 4 MiB begrenzt, beim Erweitern und Rücklesen entstehen weitere temporäre Kopien. Dieser bewusste Aufwand eignet sich für kleine Dateien. Gleichzeitigkeit, Gesamtkontingente, atomare Speicherung und Bereinigung verwaister Zwischenstände sind Aufgaben der späteren Laufzeit.

## Nachweis und verbleibende Integration

`dotnet test --project tests/unit/CraftOS.Host.Tests --configuration Release -- --filter-class CraftOS.Host.Tests.MediaTransferTests` prüft unter anderem ein synthetisches PNG mit 131.151 Bytes. Die Tests schließen und öffnen die Dateien mit einem deserialisierten Prüfstand nach 0, 19 oder 65.536 unbestätigten Bytes. Sie vergleichen das Original und den vollständigen Empfang bytegenau und prüfen auch den Verlust der letzten Quittung. Die temporären Dateien werden im Testverzeichnis entfernt. Ein Geräteabsturz und dauerhafte Speicherung auf einem Mobilgerät sind damit noch offen.

- [DocumentLinks](../../src/Modules/Documents/Contracts/Documents.cs) bindet aktuell keinen Auftrag. Der DMS-Upload vergibt Dokument- und Versions-ID selbst, schreibt in Quarantäne und prüft Scan und Objektspeicher separat. Die [Folgeversion](../../src/Modules/Documents/Infrastructure/DocumentVersions.cs) verlangt den aktuellen Elternstand. Vor der Anbindung braucht es eine autorisierte, eindeutige und wiederholbare Zuordnung des Originals zur Auftrags- und DMS-Version sowie eine dauerhafte Serverquittung nach erfolgreicher Prüfung.
- Die verschlüsselte mobile Warteschlange (#292/#293) benötigt einen eigenen geschützten Dateipuffer je Profil. Das Original bis zur passenden Serverquittung behalten. Die JSON-Datei der Tests ist kein mobiles Speicherverfahren.
- Vorher- und Nachher-Fotos erhalten getrennte Originalreferenzen. Zeichnungen und Markierungen müssen als eigene abgeleitete Version an das konkrete Original gebunden bleiben. Kamera, Scan, JPEG, Video, reale Geräte und die vollständige Abnahme P06-08 bleiben offen.
