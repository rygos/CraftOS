# Dokumentenspeicher betreiben

[Host starten](LOCAL-BACKEND.md) · [API](../api/DOCUMENTS-V1.md) · [Sicherung](RECOVERY.md) · [Prüfung](../testing/P02-08-ACCEPTANCE.md)

## Quarantäne und Freigabe

Der Host akzeptiert begrenzte PDF-, PNG- und UTF-8-Textdateien sowie einfache ODT-Dokumente. Er prüft Dateiname, Größe und äußere Formatmerkmale. Das ersetzt keine Inhaltsprüfung. Eine eigene Tabelle im Schema `documents` hält die ungeprüften Bytes unter Zeilenschutz. Der Dateidienst übergibt die Bytes in begrenzten Blöcken über einen privaten Unix-Socket an einen separaten ClamAV-Prozess. Er sendet weder Pfad noch Dateinamen oder fachliche Metadaten. Die Trennung orientiert sich an den [OWASP-Empfehlungen für Uploads](https://cheatsheetseries.owasp.org/cheatsheets/File_Upload_Cheat_Sheet.html) und dem [ClamD-Protokoll](https://docs.clamav.net/manual/Usage/ClamdProtocol.html).

Nach dem Scan erfordern ODT-Pakete zusätzlich eine [isolierte Formatprüfung](DOCUMENT-PROCESSING.md). Nur bei einem eindeutigen positiven Prüfabschluss gelangen Dateien nach S3. Der Host liest die geschriebenen Bytes zurück und vergleicht Länge und SHA-256. Erst anschließend veröffentlicht er Version und Titelindex gemeinsam und entfernt den Inhalt aus der Quarantänetabelle. Scanner- und Speicheraufrufe laufen außerhalb der Datenbanktransaktion. Der Server bildet den Schlüssel aus `library/<Mandant>/<Dokument>/<Version>`. Der Betrieb setzt einen privaten Bucket voraus. Der Browser kann keine Objektschlüssel wählen.

| Zustand | Wirkung und Abhilfe |
| --- | --- |
| pending | Noch nicht veröffentlicht. Nach Abbruch dieselbe Version erneut prüfen. |
| unavailable | Fehlender Scanner, ungültige oder alte Signaturdaten, unklare Antwort oder Speicherstörung. Kein Abruf. Dienst, Socket, Uhr, Aktualisierung, Bucket und Rechte kontrollieren. Danach Prüfung wiederholen. |
| rejected | Treffer oder abweichende Quarantäneprüfsumme. Die Inhaltsbytes werden verworfen. Die Statuszeile bleibt zur Zuordnung erhalten. |
| ready | Nur mit Quellen- und Dokumentrechten sichtbar. Jeder Abruf vergleicht die gelesenen Bytes mit dem hinterlegten Hash. Abweichungen sperren die Ausgabe. |

Ein Abbruch nach dem S3-Schreiben kann ein noch nicht veröffentlichtes Objekt hinterlassen. Eine Wiederholung nutzt denselben Schlüssel und dieselben Bytes. Ein S3-Eintrag allein genügt nie zur Freigabe. Vor einer Bereinigung vollständige Sicherung und Referenzabgleich durchführen. Die regelmäßige Prüfung und Aufbewahrung gesperrter Uploads ist Betreiberaufgabe. Die [Artikelmedien](../api/CATALOG-V1.md) behalten ihre Größen- und Speichergrenzen. Sie werden vor der Annahme und erneut vor dem Abruf geprüft, einschließlich des Altbestands. Ein Ausfall sperrt diese Zugriffe mit 503.

## Lokale Konfiguration

Nach [Bootstrap und Migration](LOCAL-BACKEND.md) für den privaten Entwicklungs-Stack zusätzlich vor dem Hoststart setzen. Den Socketpfad dem tatsächlich eingerichteten Prüfdienst anpassen.

```sh
export CRAFTOS_DOCUMENT_S3_URL="http://127.0.0.1:${CRAFTOS_S3_PORT:-18333}"
export CRAFTOS_DOCUMENT_S3_FILE="$PWD/.craftos-dev/s3.json"
export CRAFTOS_DOCUMENT_BUCKET=craftos-dev
export CRAFTOS_DOCUMENT_REGION=us-east-1
export CRAFTOS_CLAMD_SOCKET=/run/clamav/clamd.ctl
```

Der [S3-Adapter](../../src/Host/Web/DocumentObjects.cs) verwendet [AWSSDK.S3](https://www.nuget.org/packages/AWSSDK.S3/4.1.100) und AWSSDK.Core in Version 4.1.100. Beide Pakete deklarieren Apache-2.0. Die Anmeldedatei enthält die Zugangsdaten des ersten Eintrags unter `identities[0].credentials[0]` mit `accessKey` und `secretKey`, wie im lokalen Stack. Nur den konkreten Bucket und den erforderlichen Zugriff zum Schreiben und Lesen zulassen. Keine Schlüssel in Shell-Verlauf, Quelltext oder Browser ablegen. Die Adresse ist eine Betreiberangabe ohne Pfad oder Anmeldedaten. HTTP ist auf die lokale Entwicklungsadresse 127.0.0.1 beschränkt. Außerhalb dieser Umgebung HTTPS verwenden. Der Host folgt keinen Umleitungen. Details zur [S3-Konfiguration](https://docs.aws.amazon.com/sdkfornet/v4/apidocs/items/S3/TS3Config.html).

Den [ClamAV-Dienst](https://docs.clamav.net/manual/Usage/Scanning.html) separat mit eigener Identität, privatem temporärem Bereich und begrenzten Ressourcen betreiben. Kein Netzwerkzugang für den Scanner, kein Zugriff auf Projekt-, Datenbank- oder S3-Zugangsdaten. Die Signaturen getrennt aktualisieren und schreibgeschützt bereitstellen. Für den Dienst UTC, englisches Zeitformat, aktivierte Versionsabfrage und einen zugriffsbeschränkten Unix-Socket vorsehen. Datei- und Streamgrenzen oberhalb von 4 MiB, Meldung von Limitüberschreitungen und verschlüsselten Inhalten aktivieren. Der Client akzeptiert regulär nur einen positiven Datenbankstand mit lesbarem Zeitstempel, höchstens sieben Tage alt und höchstens eine Stunde in der Zukunft. Das Zeitlimit der Prüfung beträgt 15 Sekunden. Ohne konfigurierten Dienst startet der übrige Host weiterhin. Der allgemeine Bereitschaftstest ersetzt keine Probe der Dateiablage.

## Testbetrieb

Die [Testumgebung](../../tests/integration/document_scanner.py) benötigt Linux, `bubblewrap` mit Benutzer-Namensräumen und `clamd`. Sie isoliert den Prozess mit [Bubblewrap](https://github.com/containers/bubblewrap), privaten Namensräumen, ohne Netz und ohne Zugriff auf das Arbeitsverzeichnis. Eine einzelne [Hash-Signatur](https://docs.clamav.net/manual/Signatures/HashSignatures.html) für einen harmlosen Testtext ermöglicht den reproduzierbaren Ablehnungsfall. Nur Development mit lokalen Testkonten und expliziter Testkonfiguration akzeptiert diese signaturarme Testdatenbank ohne CVD-Seriennummer. Sie ist für echte Dateien ungeeignet.

Im lokalen Lauf wird der reale Prüfdienst mit dieser Testsignatur verwendet. Die vorhandenen älteren Systemsignaturen werden nicht als aktueller Schutz gewertet. Eine produktive Abnahme mit aktuellen Signaturen, Betreiberfreigabe, Speichergrenzen und Überwachung steht aus. Die Anwendung liefert keine Aussage über die Schadsoftwarefreiheit einer Datei.
