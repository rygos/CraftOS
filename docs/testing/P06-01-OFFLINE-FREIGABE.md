# P06-01 · Serverseitige Freigabe eines eigenen Geräts

[Auftrag #293](https://github.com/rygos/CraftOS/issues/293) · [HTTP-Vertrag](../api/OFFLINE-ACCESS-V1.md) · [Verlust eines Geräts](../user/OFFLINE-ZUGANG.md) · [Persönliche mobile Aufträge](P06-02-MOBILE-AUFTRAEGE.md)

## Zuständigkeit

Die [V1-Endpunkte](../../src/Api/OfflineEndpoints.cs) verarbeiten nur persönliche Sitzungen. Der [Host](../../src/Host/Web/OfflineDirectory.cs) prüft mit den existierenden Verträgen den aktuellen Zugriff auf die Gesellschaft und eine eindeutige aktive Person mit passender Niederlassung. Der [Identity-Dienst](../../src/Modules/Identity/Infrastructure/OfflineAccess.cs) prüft Sitzung und Mitgliedschaft, den [signierten Kontext](../../src/Modules/Identity/Infrastructure/OfflineProof.cs), den letzten Freigabestand sowie die verfügbare Frist.

Das [Journal](../../src/Modules/Identity/Infrastructure/Migrations/20261223071013_OfflineDevices.cs) speichert Freigaben und Stilllegungen unveränderlich. Die Hostrolle erhält an den zwölf Feldern nur die erforderlichen Lese- und Einfügerechte. Die Rollenprüfung kontrolliert auch die beiden vollständigen Policy-Ausdrücke, ihre Kommandos und Rollen. Erzwungene Zeilenisolierung gilt auch nach Wiederherstellung; ein Rückbau darf die Journalstände nicht löschen. Der [vollständige Wiederanlauf](../operations/RECOVERY.md#offline-geräte) enthält den Serverstand. Private Geräteschlüssel und ausstehende Änderungen bleiben lokal.

## Reproduzierbare Fälle

Der reguläre [Host-Test](../../tests/integration/host_smoke.py) führt [diese Fälle](../../tests/integration/offline_access_smoke.py) mit flüchtigen Schlüsseln und synthetischen Konten über HTTP aus. Die [Wiederherstellungsprüfung](../../tests/integration/recovery_smoke.py) prüft die Journalzeilen im vollständigen Sicherungssatz sowie die Trennung vom selektiven Export.

| Fall | Erwarteter Befund |
|---|---|
| Reguläre Anmeldung | Eindeutige aktive Person, Gesellschaft und alle sechs bestehenden Leserechte erforderlich. Entwicklungsidentität und API-Zugang erhalten keine Gerätefreigabe. |
| Getrennte Kontexte | Zwei Gesellschaften und ein weiterer Betrieb sind für dasselbe Konto erreichbar. Die persönlichen Gerätebelege und die Gültigkeit der Bestätigung bleiben auf ihren jeweiligen Kontext beschränkt. |
| Erstausgabe | Parallele Wiederholung derselben Bestätigung führt zu einer Revision und derselben exklusiven Frist nach genau 72 Stunden. |
| Erneute Anmeldung | Sitzungsverlängerung und Wiederholung erzeugen keine neue Laufzeit. Bei Widerruf der Anmeldung verlangt der Stand die erneute Autorisierung. |
| Aktueller Personalbezug | Eine Änderung unter der gemeinsam verwendeten Sperre wird nach dem Warten berücksichtigt. Die Freigabe unterbleibt bei fehlendem aktiven Bezug. Niederlassungswechsel, Rückwechsel und Wechsel der zugeordneten Person lassen alte Belege nicht wieder aktiv werden. Eine vorherige, noch ungenutzte Anmeldung ist ebenfalls kein neuer Nachweis. Nur eine Anmeldung nach der gespeicherten Personalrevision und der unveränderte Geräteschlüssel erlauben eine neue Revision; die Stilllegung bleibt möglich. |
| Fristgrenze | Ein synthetischer Datenbankstand mit einer vollständig verstrichenen 72-Stunden-Frist bleibt bei signierter Wiederholung abgelaufen. |
| Geräteverlust | Der Nutzer kann ein eigenes Profil ohne das verlorene Gerät stilllegen. Wiederholung der Stilllegung bleibt eindeutig. Für Ersatz sind eine neue Anmeldung, Gerätekennung und Schlüssel erforderlich. |
| Gleichzeitige Registrierung | Zwei verschiedene Anfragen für dasselbe Ersatzgerät und denselben Ausgangsstand liefern genau einmal Erfolg und einmal 409. Die Wiederholung bestätigt die angenommene Anfrage mit derselben Geräte-ID. |
| Datenhaltung | Der Verlauf der vier Revisionen bleibt vollständig. Ohne eigenen Kontext liefert die Hostrolle keine Gerätezeilen. Vorübergehend abweichende Richtlinien werden abgelehnt und die Testtransaktionen zurückgerollt. |

## Ausführung und Grenzen

Geprüft lokal auf Basis von [56f09b48](https://github.com/rygos/CraftOS/commit/56f09b48bae7f763ae5ac0d371769195a5aec890) mit [#303](https://github.com/rygos/CraftOS/pull/303) und [#306](https://github.com/rygos/CraftOS/pull/306) mit .NET SDK 10.0.405, EF Core 10.0.16 und PostgreSQL 18.7. Gesperrte Paketauflösung mit Audit und Release-Build waren erfolgreich. Keine ausstehende Modelländerung. Alle 843 xUnit-Fälle bestanden im direkten Lauf der Release-Testassembly mit `dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll`. Die Prüfung der kompilierten Modulgrenzen erfasste 47 Projekte mit 145 Verbindungen.

Der bisherige Migrator aus [#303](https://github.com/rygos/CraftOS/commit/9bf9a471ff369c72198cdf1605f1e5d48abc34c0) legte ein frisches Testschema an. Das Upgrade fügte genau eine Identity-Migration hinzu. Wiederholung, erneuter Rollenabgleich, die drei OpenAPI-Operationen und die obigen HTTP-Fälle bestanden. Die Hostkonfiguration lehnte leere, nicht numerische, negative, zu große Werte und null Stunden ab.

Ein vollständiger PostgreSQL-Dump wurde in einem zweiten lokalen Cluster eingespielt. Das reguläre Tabelleninventar und die Prüfsummen sämtlicher 195 Tabellen stimmten vor und nach der Wiederherstellung überein. Die Rollenprüfung blieb erfolgreich. Der separate Mandantenexport mit der regulären Bereitstellung enthielt den Mandantenstamm und ließ Freigabejournal, Anmeldezugänge und Konten aus. Das stillgelegte Profil blieb gesperrt. Die Umstellung auf 24 Stunden änderte das bereits bestätigte 72-Stunden-Profil nicht. Eine frische Anmeldung erhielt die neue Dauer.

Beim ersten Geräteabruf nach dem Restore überschritt ein lokaler Lauf mit parallelem Flutter-Test die fünf Sekunden des Testclients. Der getrennte Wiederholungslauf mit unverändertem Limit benötigte für den ersten Abruf 2,474 Sekunden und bestand vollständig. Die Ursache des ersten Timeouts ist damit nicht abschließend geklärt.

Die lokale Umgebung verweigerte der .NET-Teststeuerung den Zugriff auf System-Sockets. Die separate Architekturprobe mit neu erzeugten Projektkopien lief mit einem Prozess nach 120 Sekunden ins Zeitlimit. Die lokalen Prüfungen liefern dafür keinen Erfolgsausweis.

Reguläre Befehle für die Gesamtabnahme sind `dotnet test --solution CraftOS.slnx --configuration Release --no-build`, `python3 -B tests/architecture/compiled_dotnet_boundaries.py` und `/usr/bin/python3 tests/integration/host_smoke.py --browser --providers --recovery`. Die isolierte Prüfung ersetzt weder diese CI noch die Freigabe am integrierten Stand.

Zusätzlich wurde die Grenze zwischen Server und einem getrennten lokalen Flutter-Entwurf auf Linux mit derselben Ausgangsversion geprüft. Ein echter HTTPS-Testhost und SQLCipher verwendeten ausschließlich synthetische Daten. Bei unverändertem Konto, Mitgliedschaft, Profil und Auftrag folgten auf eine simulierte 72-Stunden-Sperre die erneute persönliche Anmeldung und die Prüfung derselben Zuordnung. Der Entzug über ein getrenntes Dispositionskonto ließ die Liste der Aufträge leer und den lokalen Bericht ausstehend. Die Probe verwendete einen temporären Testschlüssel und simulierte Uhrproben. Der Flutter-Entwurf ist nicht Bestandteil dieser Serveränderung. Es gab keinen fachlichen Schreibversuch und keine Synchronisationsquittung.

Der Nachweis betrifft die Serverfunktion. Ein Gerätebeleg erlaubt keine fachliche Auftragsänderung. Vor jeder Übertragung bleiben die aktuelle Zuweisung und der betroffene Versionsstand maßgeblich. Entzug darf weder eine erfolgreiche Übertragung vortäuschen noch einen ausstehenden Eintrag verwerfen. Serverseitiges Stilllegen ist keine Fernlöschung. Bei fehlendem Netz kann die ursprüngliche Restlaufzeit bestehen bleiben.

## Wiederholung am synchronisierten Integrationsstand

Der Serveränderungssatz wurde erneut auf [05306154](https://github.com/rygos/CraftOS/commit/05306154ea4c985d19b0e4f1f9eac0f16d736b36) geprüft. Ein Release-Build der Solution endete ohne Warnungen und Fehler; der direkte xUnit-Lauf bestätigte 875/875 Tests. Baseline, 137 Projektprüfungen, 43 Architekturtests, 47 kompilierte Projekte mit 145 Verbindungen sowie Workflow-Pin- und Secret-Prüfung bestanden. Ein bytegleich vorbereiteter Prüfbaum bestand den isolierten HTTP- und PostgreSQL-Lauf mit Upgrade, Wiederholung, Berechtigungsprüfung, freier Gerätekennung, konkurrierender Quittierung, unveränderter 72-Stunden-Frist sowie getrennten Kontexten. Nach dem vollständigen Dump und Restore waren sämtliche 195 Tabellenfingerprints identisch; der erste erneute authentisierte Abruf benötigte 1,606 Sekunden. Gerätewiderruf und neue Freigabe mit 24 Stunden liefen auch im wiederhergestellten Cluster. Die vorhandene 72-Stunden-Freigabe blieb dabei unverändert. Die flüchtigen Prüfdaten wurden bereinigt. Der lokale Test ist kein Nachweis der realen mobilen Schlüssel- oder Geräteabnahme.

Die vorgenannten lokalen Ergebnisse betreffen den früheren Serverstand. Die nachgeschärfte Arbeitsplatzbindung und Richtlinienprüfung wurden nach einem Reset der Entwicklungsumgebung rekonstruiert und müssen mit den vollständigen Build-, PostgreSQL-, HTTP- und Restore-Prüfungen erneut nachgewiesen werden.

## Vor der physischen Abnahme

Vor dem [Dreitagestest](https://github.com/rygos/CraftOS/issues/267#issuecomment-7982048887) den [signierten Start ohne Kabel und Debugger](https://github.com/rygos/CraftOS/issues/267#issuecomment-7983688361) prüfen. Für iOS muss zuerst die erfolgreiche Offline-Fortsetzung nach einem App-Prozessneustart bei nachgewiesen unverändertem Gerätestart belegt sein. Solange der Startnachweis fehlt, bleibt die erneute Online-Anmeldung erforderlich.

Für die erste Erteilung und die erneute Autorisierung nach exakt 72 Stunden denselben freigegebenen, persistenten HTTPS-Testhost mit synthetischem Einsatz verwenden. Datenbank, persönliches Konto, Mitgliedschaft, Geräteprofil und Auftrags-ID müssen von der Erteilung bis zum abschließenden Abgleich erhalten bleiben. Ein frischer persönlicher Login liefert eine neue Sitzung. Die Zuordnung für den Entzugsfall wird gesondert beendet. Ein Laborzugang mit einer Stunde Laufzeit, ein Reset oder ein Wechsel der Datenbank eignet sich dafür nicht.

Keine Einrichtung eines dauerhaften Servers durch diese Stufe. Keine Freigabe für echte Daten, produktive Nutzung oder eine Verteilung der App. P06-01, P06-04 und P06-17 bleiben offen.
