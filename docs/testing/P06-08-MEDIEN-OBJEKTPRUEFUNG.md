# P06-08 · Private Medien im isolierten Objektspeicher

[Auftrag #344](https://github.com/rygos/CraftOS/issues/344) · [Bisheriger Teilnachweis](P06-08-MEDIEN-SERVERPRUEFUNG.md)

Der zusätzliche Entwicklertest prüft die unveränderten Adapter `DocumentObjects` und
`ClamScanner` zusammen mit `MediaTransfer`, `MediaDocumentReview` und
`MediaLinkReadback`. Er registriert keinen Endpunkt. Der Quellenstand ist
[`2e88adcf`](https://github.com/rygos/CraftOS/commit/2e88adcfaf40cb0f9b70d43a6bf17b31ff7c66a1).
Die DMS-Zeilen, die bereits vorhandene Zuordnung und die jeweils aktuelle
Berechtigung sind synthetische Eingaben. Der Test speichert keine Quittung
und erteilt keine Rechte.

## Separater Prüflauf

Voraussetzungen im isolierten Linux-amd64-Prüfstand sind ein sauberer
Git-Checkout, das in `global.json` festgelegte .NET SDK, der reguläre
NuGet-Zugang für Wiederherstellung und Audit, Python mit
`tarfile`-Datenfilter (ab 3.11.4), Bubblewrap mit verschachtelten
Benutzernamensräumen und der bereits für den
[Dokumentenscanner](../../tests/integration/document_scanner.py) genutzte
lokale `clamd`. Das normale Testlabor benötigt keine zusätzlichen Programme.

`REVIEWED_COMMIT` ist die erwartete vollständige 40-stellige SHA aus dem
Review. `WEED` bezeichnet die geprüfte Datei `/usr/bin/weed` der Plattform
linux/amd64 aus genau dem [Compose-Image](../../infrastructure/docker/compose.dev.yaml).
Der Starter prüft den Projekt-Pin und die private Kopie der Datei vor
dem Start. Bei einem neuen Pin ist eine neue Prüfung erforderlich.

```sh
python3 -B tests/integration/mobile_media_objects/run.py --commit "$REVIEWED_COMMIT" --weed "$WEED"
```

- OCI-Index `sha256:f26673b1a6c7545d8b68f70513ebe07b71d2c5d1173357039e5b679bcb5ea168`
- Plattformmanifest `sha256:58259df0b7271a0143c8e98f0faf0326a6049d8791cb26bb93457d13fab8c485`
- Programm `sha256:bcb0e46adeb10a502e772e219f448a0ab4cd61617d2b0766296159c5660b5f8e` mit 247791460 Bytes

Der Starter prüft den erwarteten HEAD und lehnt lokale, vorgemerkte und
nicht nachverfolgte Änderungen ab. Er exportiert genau diesen Commit in
ein neues Verzeichnis, prüft den Inhalt gegen Git und gibt Commit und
Baum-ID aus. Ignorierte lokale Buildausgaben werden nicht übernommen.
In einem eigenen Profil mit leerem Paketverzeichnis laufen
`dotnet restore CraftOS.slnx --locked-mode` mit NuGet-Audit aller Pakete und
`NU1900` bis `NU1905` als Fehler sowie der vollständige Release-Build
ohne erneuten Restore.

[Probe.targets](../../tests/integration/mobile_media_objects/Probe.targets)
ergänzt erst danach die bestehende Testassembly für diesen einen Aufruf.
Die Adapter werden aus dem geprüften Quellbaum kompiliert. Vor dem Start
vergleicht der Starter die drei verwendeten AWS-Bibliotheken, Documents,
Documents.Contracts und Context bytegenau mit der frischen Host-Ausgabe.
Auch die Scanner- und Ablaufskripte stammen aus demselben Git-Baum.
Projektdateien, gemeinsame Buildregeln und Paketstände bleiben unverändert.

Die eigentlichen Objekttests verwenden ein eigenes Netzwerk mit
ausschließlich Loopback. SeaweedFS Mini teilt dieses Netz mit dem
Prüfprozess. Der Dienst sieht nur sein flüchtiges Datenverzeichnis,
die geprüfte Programmdatei und eine laufbezogene synthetische
S3-Konfiguration. Kein Hostport und kein Docker-Socket werden eingebunden.
Die Scanner sind nur über ihre jeweiligen privaten Unix-Sockets erreichbar.
Der Test wertet die fünf benannten xUnit-Fälle einzeln aus. Fehlende,
übersprungene und zusätzliche Fälle führen zum Abbruch. Die Rohprotokolle
der Objekttests bleiben in der Wegwerfumgebung.

## Tatsächlich geprüfte Grenzen

| Fall | Beobachtung |
|---|---|
| Übertragung, Quarantäne und Scan | Das synthetische PNG mit SHA-256 `d9f6f55a8231357051d6ae0df016475ae3426902bb2d1c8a25aa6e328320f172` wird nach einem bestätigten 64-KiB-Block und 19 unbestätigten Bytes wieder geöffnet. Ein unvollständiger Stand, veränderte oder verkürzte Quarantänebytes und eine andere Version reichen nicht. Der echte Scanner lehnt die harmlose Testmarke ab. Ohne explizite Testfreigabe gilt die synthetische Signaturdatenbank als nicht verfügbar. Vor dem erfolgreichen Scan entsteht kein Objekt. |
| Abgelehntes PNG | Das PNG mit der harmlosen Textmarke durchläuft dieselbe Übertragung, Wiederaufnahme, Quarantäneprüfung und Scanneranbindung. Der zweite Scanner lehnt es ab. Es gibt kein gespeichertes Ergebnis und keinen S3-Schlüssel für die Reservierung. Der offene Stand erlaubt keinen Verknüpfungsvorschlag. Objektbestand und erfolgreich gespeichertes Vergleichsbild bleiben unverändert. |
| Objekt und Wiederholung | Zweimaliges Speichern desselben Originals erzeugt genau einen neuen Schlüssel `library/{tenant}/{document}/{version}`. Unabhängige S3-Auflistung, Länge, tatsächlicher Inhalt und Digest passen. Ohne freigegebenen Index ist keine Zuordnung möglich. Wiederholung nach neuem Lesen liefert nur die exakt vorgegebene historische Quittung. Pfad-, Versions-, Link-, Digest- und Zeitabweichungen scheitern. Schlüssel, Größe, ETag und Bytes bleiben erhalten. |
| Fehlendes oder beschädigtes Original | Getrennte Testreservierungen mit fehlendem, verkürztem und gleich langem geändertem Objekt ergeben für Zuordnung und Wiederholung jeweils `Unavailable`. Die Prüfung ersetzt kein Objekt. |
| Entzug und Abbruch während der Ein-/Ausgabe | Bei `ResponseHeadersStop` des echten lokalen HTTP-Clients wechselt die synthetische Berechtigung vor Abschluss der Prüfung. Trotz gespeicherter Bytes folgen weder Freigabe noch Vorschlag oder Quittung. Ein verbrauchter Lesevorgang ist nicht wiederverwendbar. Abbruch während des GET für beide Aktionen propagiert den Abbruch. Das Original bleibt lesbar für die isolierte Prüfinstanz. |

### Was die Ablehnung und Wiederholung belegen

Die bestehende harmlose Textmarke umfasst 53 Bytes. Die erste ClamAV-Instanz
meldet dafür `FOUND`. Der mobile Transfer akzeptiert nur PNG. Als Text ist
die Marke unzulässig, als PNG umetikettiert scheitert sie an der Dateiprüfung.
Für ein gültiges PNG mit derselben unveränderten Marke im `tEXt`-Feld meldet
die ursprüngliche Ganzdateisignatur `OK`.

Deshalb verwendet die zweite isolierte Instanz dieselbe Testeinrichtung
mit einer **zusätzlichen, nur für dieses PNG erzeugten Testsignatur**.
Die Prüfeingabe beim Start dieses zweiten Scanners ist das vollständige
131151-Byte-PNG mit SHA-256
`0a594597c65da8c5c5c10fbdd78e2545730602f170911ecc9fd59a3963051b49`.
Das normale Vergleichsbild bleibt für beide Scanner sauber. Der echte
`ClamScanner` liefert das Urteil im unregistrierten Medienpfad. Die Prüfung
belegt weder eine produktive Malware-Erkennung noch eine Datenbanktransaktion.

Zwei aufeinanderfolgende identische Uploads belegen genau einen sichtbaren
kanonischen Schlüssel und die richtigen Bytes. Der Adapter kann mehrfach
auf denselben Schlüssel schreiben. Die Zahl physischer Schreibvorgänge
wird nicht gemessen.
Lokal geprüft mit .NET SDK 10.0.405, SeaweedFS 4.58, ClamAV 1.4.6
und Bubblewrap 0.12.0. Der Lauf verwendet das verifizierte Programm
aus dem gepinnten Image in einem eigenen Namensraum. Ein vollständiger
Compose-Start, ein Scanner mit aktuellen produktiven Signaturen und der
kombinierte PostgreSQL-/Objekt-Restore gehören zu getrennten Prüfungen.

## Koordinierter Anschluss, noch ausstehend

Der Quellenvergleich bezieht sich auf
[main `0cc7ce4a`](https://github.com/rygos/CraftOS/commit/0cc7ce4a46b26e8aee937101504e9422c8cbd5dd),
[#413 `2560ebb5`](https://github.com/rygos/CraftOS/commit/2560ebb5ef029a731cd81fd8609f561a06b0f56f),
[#348 `e4be2934`](https://github.com/rygos/CraftOS/commit/e4be2934cc28877c4dfc61bafbb1dd2fb982a80f)
und den unveränderten #344-Stand `2e88adcf`.
Der gemeinsame Ausgangspunkt von #344 mit allen drei Ständen ist
[`7793ec78`](https://github.com/rygos/CraftOS/commit/7793ec788740e47fb863faa331886b1937550ee0).
#344 hat 18 eigene Commits und gegenüber diesen Ständen jeweils
24, 49 bzw. 74 fehlende Commits. #348 enthält bereits den verglichenen
#413-Stand. Auf main blieb jeder der 16 von #344 geänderten Pfade seit
dem Ausgangspunkt unverändert. Die folgende Tabelle beschreibt nur den
Drei-Wege-Vergleich der Dateiinhalte. Zeilenangaben beziehen sich auf die
jeweiligen Spitzen. Kein zusammengeführter Quellstand wurde abgenommen.

| Gemeinsame Datei | #413 mit #344 | #348 mit #344 | Beim Anschluss erhalten |
|---|---|---|---|
| `infrastructure/docker/host-roles.sql` | gemeinsam, konfliktfrei | Konflikt 738–833 gegen 721–750 | Getrennte Eigentümerprüfungen für TimeTracking, Personal, Identity und Documents mit eigenen Historien- und Präsenzankern sowie Rollenrücksetzung. |
| `src/Host/Migrator/Program.cs` | in #413 unverändert | gemeinsam, konfliktfrei | Die gestufte Identity-/TimeTracking-Reihenfolge aus #348 und die Documents-Prüfung direkt nach der Medienmigration unter deren Eigentümer erhalten. Veralteten Kommentar zum Runtime-Aufruf korrigieren. |
| `tests/integration/host_smoke.py` | gemeinsam, konfliktfrei | gemeinsam, konfliktfrei | Alle Migrationen der drei Pakete einschließlich der siebten Documents-Migration erwarten. Bisherige negativen Zugriffstests erhalten und die veraltete Runtime-Erwartung unten korrigieren. |
| `tests/integration/recovery_smoke.py` | gemeinsam, konfliktfrei | Konflikt 97–101 gegen 97–98 | Tabellenmengen vereinigen. Buchungs-, Baugruppen- und Übertragungsnachweise sowie beide Medienjournale und ihre Prüfsummen behalten. |
| `tools/recovery/source.py` | gemeinsam, konfliktfrei | Konflikt 97–117 gegen 94–98 | Die vier vorhandenen Prüfergebnisse aus #348 und das zusätzliche Documents-Ergebnis jeweils unter der vorgesehenen Rolle exakt verlangen. Beide Medienjournale, sämtliche Objekte und die Quarantäneprüfung erhalten. |

### Reihenfolge und Rechte

1. Nach eigenständiger Abnahme von #413 und Abstimmung mit #348 den
   tatsächlich integrierten Stand neu vergleichen. Die in #348 enthaltenen
   #413-Änderungen nur einmal übernehmen. Die geprüften Quellstände erhalten
   und die koordinierte Zusammenführung auf einem eigenen Zweig vornehmen.
2. Die fünf Dateien fachlich vereinigen. In `host_smoke.py` von #344 sind
   die Annahmen in Zeilen 590–604 und 1037 überholt. Ein erneutes `GRANT`
   des schon erlaubten Rechts erzeugt keine Abweichung. Das dortige
   `REVOKE` würde das erlaubte Recht anschließend entfernen.
   [Genehmigt](https://github.com/rygos/CraftOS/issues/344#issuecomment-8042875776)
   ist ausschließlich nicht weitergebbares `EXECUTE` der bestehenden
   `craftos_host_runtime` auf `documents.mobile_media_private_ok()`.
   Die reine Katalogprüfung bleibt `STABLE SECURITY INVOKER` mit
   `search_path=pg_catalog`. `documents.check_mobile_media_receipt()`
   bleibt ausschließlich dem Eigentümer zugänglich. Keine Geschäftszeilen
   oder zusätzlichen Spalten-, Schema- oder Rollenrechte freigeben.
3. Nach Abstimmung zusätzlich in `src/Host/Web/Program.cs` neben den
   Documents-Prüfungen die genehmigte Boolesche Prüfung verlangen.
   Unter echtem Runtime-Login muss genau der erlaubte Aufruf funktionieren.
   Entzug, Weitergaberecht, Datenzugriff, fehlender Guard, falscher Trigger
   oder ein abweichender Katalog müssen Bootstrap bzw. Readiness scheitern
   lassen. In der separaten Testinstallation nach Wiederherstellung der
   exakten Rechte wieder 200 auf `/health/ready` erwarten. Frischen Stand,
   Upgrade, zweiten Lauf und Wiederherstellung gemeinsam wiederholen.

### Portabler Export und vollständige Wiederherstellung

Die Datei `tools/recovery/tenant.py` ist in beiden Vergleichsständen
identisch. [`tenant_data` in #413](https://github.com/rygos/CraftOS/blob/2560ebb5ef029a731cd81fd8609f561a06b0f56f/tools/recovery/tenant.py#L139-L180)
sperrt den gesamten Export bereits bei vorhandener Markerspalte oder einem
privaten Journal. Diese Sperre bleibt bis zur geprüften Umstellung erhalten,
auch bei leeren Tabellen. Für die koordinierte Abnahme sind folgende
getrennte Prüfungen vorgesehen.

- **Quelle.** Zwei synthetische Mandanten mit einem öffentlichen Original
  und privaten Originalen gleicher Bezeichnung und teils bytegleichen Inhalts
  verwenden. Unter den privaten Fällen auch freigegebene Versionen mit und
  ohne Quittung, Folgeversionen, offene oder nicht verfügbare Quarantäne,
  eine Ablehnung und bereits vor der Freigabe gespeicherte Objekte prüfen.
  Die Auswahl muss anhand von Mandant, Dokument, Marker und exakter
  Reservierung erfolgen. Fehlende, widersprüchliche und fremde Zuordnungen
  müssen vor Erzeugung eines Pakets scheitern. Keine Auswahl nach Titel,
  Digest, aktuellem Versionszeiger oder bloßem Präfix.
- **Geschäftsexport.** Nur nachweislich nicht markierte Dokumentwurzeln
  und deren vollständige zulässige Versionsketten mit `state=ready`
  berücksichtigen. Aus diesem Satz Index, Wiedervorlagen, OCR und kanonische
  Objektschlüssel ableiten. Kein privater Stamm, kein Nachfahre, keine
  Quarantäne, kein Suchsegment, keine Markerspalte (auch kein NULL), kein
  privates Journal und kein reserviertes, verwaistes oder fremdes Objekt
  im Paket. Das öffentliche Vergleichsobjekt mit identischem Inhalt muss
  unter seinem eigenen Schlüssel unverändert erhalten bleiben.
- **Validierung und Staging.** In separaten authentifizierten Testpaketen
  jeweils Marker, Journal, unzulässige Version, fremden Index, OCR,
  Wiedervorlage, Objekt oder unpassenden Digest einsetzen. Ablehnung vor
  Erstellung des Zielverzeichnisses prüfen. Ohne vertrauenswürdige Herkunft
  lässt sich ein vollständig entfernter Marker aus den verbliebenen
  Fachdaten allein nicht rekonstruieren. Deshalb keine Herkunft aus
  Markerabwesenheit ableiten und keine automatische Übernahme erlauben.
  Das vereinbarte `tenant-2`-Profil `crm-assembly-ledger-1` hat 142
  Tabellendateien. Die beiden alten `tenant-1`-Bestände mit 135 bzw.
  139 Dateien bleiben reine Einsicht. Keine Umdeklaration, keine
  Fortsetzungsfreigabe. Bei geänderter Formatbedeutung zuerst das
  Anschlussprofil abstimmen.
- **Vollständige verschlüsselte Sicherung und isolierter Drill.** Am selben
  Datenstand müssen beide privaten Journale, Marker, Nachfahren und jedes
  tatsächlich vorhandene Objekt samt exaktem Pfad, Länge und Digest erhalten
  bleiben. Freigegeben verlangt Objekt und geleerte Quarantäne. Offen und
  nicht verfügbar verlangen exakte Quarantänebytes. Noch ungeschriebene
  Objekte dürfen fehlen. Bei Ablehnung den zulässigen vorhandenen Zustand
  erhalten. Fehlende Pflichtobjekte und veränderte Quarantäne- oder
  Objektbytes müssen scheitern. Nach echter Wiederherstellung sämtliche
  Tabellenfingerabdrücke, Objekte, Rechte und Readiness erneut vergleichen.
  Der portable Export darf diesen vollständigen Satz nicht verkleinern.

Erst danach sind ein koordinierter Entwurf gegen main, unabhängige
Prüfung und alle vier regulären Jobs am genauen Head sinnvoll.
[#420](https://github.com/rygos/CraftOS/issues/420) bleibt maßgeblich.
Die aktuelle Online-Zuweisung unter Sperren, eine atomare Serverquittung,
der mobile Gerätepfad und die Feldabnahme bleiben offen.
