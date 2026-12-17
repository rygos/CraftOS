# Lokale Dokumentverarbeitung

[Dokumentenspeicher](DOCUMENT-STORAGE.md) · [API](../api/DOCUMENTS-V1.md) · [Bedienung](../user/VERSIONEN.md) · [Prüfung](../testing/P02-09-ACCEPTANCE.md)

## Aufgaben und Einrichtung

Der [Vermittlungsprozess](../../tools/document_processing/server.py) nimmt Daten über einen privaten Unix-Socket an. Er startet für jede Verarbeitung einen eigenen [Arbeitsprozess](../../tools/document_processing/worker.py). ODT-Dateien werden nach dem ClamAV-Lauf noch in Quarantäne geprüft. PDF- und PNG-Inhalte gelangen nur auf Anforderung nach Freigabe und Hashabgleich zur Erkennung. Die Dienste greifen weder auf S3 noch auf die Fachdatenbank zu.

Für die lokale Prüfung auf Linux werden Python 3, Bubblewrap mit funktionsfähigen Benutzer-Namensräumen, Tesseract mit deutschen und englischen Daten, Poppler und für Hybridrechnungen qpdf mit JSON-Version 2 benötigt. Die Ubuntu-CI verwendet `bubblewrap`, `tesseract-ocr`, `tesseract-ocr-deu`, `tesseract-ocr-eng` sowie `poppler-utils` und `qpdf`. Die Tests erzeugen eigene Druckmuster mit Ghostscript und den URW-Basisschriften. Für die manuelle Office-Prüfung wurde LibreOffice Writer verwendet. Es ist keine Office-Installation im Webserver erforderlich.

In einem eigenen Terminal im Projektordner einen kurzlebigen lokalen Dienst starten. Den angezeigten Pfad für den Host übernehmen.

```sh
umask 077
dienst=$(mktemp -d /tmp/craftos-prozessor.XXXXXXXX)
printf '%s\n' "$dienst/processor.sock"
python3 -IB tools/document_processing/server.py --socket "$dienst/processor.sock"
```

Im Terminal für den Host vor dem Start zusätzlich zur [Konfiguration der Ablage](DOCUMENT-STORAGE.md#lokale-konfiguration) den tatsächlichen Pfad setzen.

```sh
export CRAFTOS_DOCUMENT_PROCESSOR_SOCKET=/tmp/craftos-prozessor.XXXXXXXX/processor.sock
```

Der lokale Start setzt dieselbe Benutzerkennung für Vermittlung und Host voraus. Für einen getrennten Betrieb die Zugriffsrechte der beiden Dienstidentitäten und die Bereitstellung des Sockets vorab festlegen. Der Vermittlungsprozess bindet ausschließlich in einem privaten Verzeichnis und ersetzt keinen bestehenden Socket. Nach einem Abbruch den alten Prozess prüfen und ein neues privates Verzeichnis verwenden. Nur den eigenen, beendeten Testdienst und dessen Verzeichnis bereinigen.

## Datenfluss und Grenzen

- Der [Host-Adapter](../../src/Host/Web/LocalDocumentProcessor.cs) übergibt eine Formaterkennung als einzelnes Byte (`O`, `P`, `D`, `Z`, `X`), vier Byte Länge in Netzwerkreihenfolge und 8 bis 4.194.304 Nutzbytes. Die Antwort enthält vier Byte Länge und höchstens 262.144 Byte UTF-8-JSON für ODT und Texterkennung, 4.194.304 Byte für die Verpackung und 786.432 Byte für die Extraktion einer Rechnung. Die Verbindung endet nach einem Auftrag. Keine Speicheradresse und kein Zugriffsmerkmal werden übertragen.
- [Bubblewrap](https://github.com/containers/bubblewrap) trennt Netzwerk, Prozesse und Dateisystem. Der Prozess sieht Systemsoftware unter `/usr` und das Prüfprogramm schreibgeschützt sowie ein leeres temporäres Dateisystem mit 128 MiB. Er erhält keine Umgebungsvariablen des Hosts. Prozessgrenzen umfassen 768 MiB Adressraum, 64 offene Dateien und 32 MiB pro Ausgabedatei. Die Vermittlung bricht einen Arbeitsprozess nach 40 Sekunden ab, der Host wartet höchstens 45 Sekunden. Der Dienst bearbeitet jeweils einen Auftrag. Für Produktionslasten sind Kapazität, Betriebssystemgrenzen, Abbruchverhalten und Überwachung vorab zu prüfen.
- Der ODT-Prüfer erlaubt ein eingeschränktes [OpenDocument-Textpaket](https://docs.oasis-open.org/office/OpenDocument/v1.3/os/part2-packages/OpenDocument-v1.3-os-part2-packages.html). Er begrenzt die Einträge auf bekannte Namen, insgesamt 8 MiB entpackt und 4 MiB je Eintrag. Keine Extraktion in vom Inhalt gewählte Pfade. Er prüft Medientyp, Manifest und Textkörper und lehnt unter anderem verschlüsselte Einträge, unbekannte Mitglieder, DTD-Deklarationen, Skripte und externe Verweise ab. Hintergrund zu [ZIP-Archiven](https://docs.python.org/3/library/zipfile.html) und [XML-Verarbeitung](https://docs.python.org/3/library/xml.html). Diese Einschränkung ersetzt weder die Virenprüfung noch die lokale Office-Sicherheitskonfiguration.
- PDF wird seitenweise mit Poppler bis 2.400 Pixel längster Seite gerastert. Es gibt keinen Rückgriff auf im PDF eingebetteten Text. Die [Tesseract-Ausgabe](https://tesseract-ocr.github.io/tessdoc/Command-Line-Usage.html) enthält Wortwerte und Zeilenzuordnung. Der Dienst verwendet `deu+eng` und den Einzelblockmodus. Er bildet einen gerundeten arithmetischen Mittelwert über alle Wörter und speichert höchstens 131.072 UTF-8-Byte. Leere Seiten, unlesbare Inhalte und zu große Ausgaben erzeugen kein Teilergebnis.
- Bei Ausfall bleiben die Originale abrufbar, gespeicherte Ergebnisse unverändert und neue ODT-Dateien bis zur Prüfung gesperrt. Bei Störungen zuerst Socket, Prozess, Prozessgrenzen, Sprachdaten, Dateiformat und Namensräume überprüfen. Keine Inhalte in Betriebsprotokolle kopieren.

Die Wiederherstellung erfasst Erkennungstexte und alle freigegebenen Originale. Im Mandantenexport wird jede Prüfsumme gegen die zugehörige freigegebene Fassung abgeglichen. Der Export enthält keine Bearbeitungssperre einer ausgeschlossenen Quarantänefassung.

## Hybridrechnungen

Für [ZUGFeRD](../api/ELECTRONIC-INVOICES-V1.md) müssen `server.py`, `worker.py` und [hybrid.py](../../tools/document_processing/hybrid.py) aus demselben Stand nebeneinander liegen. Die bisherige Isolation und die Grenzen für ODT und Texterkennung bleiben erhalten. Bei `Z` übergibt der Host ausschließlich intern erzeugte PDF-Druckdaten, XML und das sRGB-Profil der Druckbibliothek als JSON mit Base64-Werten. Bei `X` liefert die vorgelagerte Dateiprüfung ein PDF als Bytes. Ausschließlich der fest benannte Anhang wird extrahiert. Der Prozess gibt die Ausfertigung bis 3.000.000 Byte oder die Rechnungsdaten bis 524.288 Byte als Base64 zurück. Fehlerhafte Container liefern den Status `rejected`. Für die Prüfläufe siehe [Testinfrastruktur](../testing/TEST-INFRASTRUCTURE.md#zugferd-und-eingang).
