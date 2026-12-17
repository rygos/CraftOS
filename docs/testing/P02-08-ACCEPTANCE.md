# P02-08 · Dokumentenspeicher

17.12.2026 · [Issue #73](https://github.com/rygos/CraftOS/issues/73) · REQ-M28-L1134, L1135, L1147, L1148, L1151 und L1156 · [Anleitung](../user/DOKUMENTE.md) · [API](../api/DOCUMENTS-V1.md) · [Betrieb](../operations/DOCUMENT-STORAGE.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Zentrale Ablage | Bestanden. Ein über den privaten Socket geprüfter Beleg ließ sich nach dem Schreiben und Rücklesen aus SeaweedFS unverändert herunterladen. Die Textvorschau gab Markup als Text aus. Bei fehlenden oder veränderten Objektbytes entstand kein neuer bestätigter Sicherungssatz. |
| Zuordnungen | Bestanden. Kunde, Objekt, Projekt und Anlage verwiesen auf dieselbe Dokument- und Versions-ID. Fremde Zuordnungen wurden verworfen. Der Entzug des Anlagenrechts verbarg das Dokument auch in der Kundenmappe. |
| Klassifizierung | Bestanden. Ohne Klasse waren Abschluss und Termin gesperrt. Zwei konkurrierende Klassifikationen ergaben genau eine gespeicherte Revision und einen Konflikt. |
| Wiedervorlagen | Bestanden. Nur die zuständige Mitgliedschaft sah die fällige Meldung ohne Titel oder Inhalt. Nach Entzug des Projektrechts verschwand sie. Abschluss mit aktueller Revision entfernt die Aufgabe. Ein noch nicht fälliger Vertrag erschien nicht. |
| Automatische Mappen | Bestanden. Das Hochladen in die Projektmappe genügte für den Fund in der Kundenmappe. Die gleiche ID blieb beim Wechsel erhalten. Der Entzug des Teamrechts entfernte den Eintrag aus der Projektmappe. |
| Isolierte Prüfung | Bestanden. Ein eigener ClamAV-Prozess ohne Netzwerk erkannte den harmlosen Testfingerabdruck. Treffer und Scannerstillstand gaben weder Inhalt noch Indexeintrag frei. Beim erneuten Prüfen nach Dienststart wurde dieselbe ausstehende Version genau einmal veröffentlicht. Die Anwendung konnte ohne Prüfkontext keine Quarantänedaten lesen. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/DocumentRuleTests.cs) · [Hostprüfung](../../tests/integration/documents_smoke.py) · [Scanner](../../tests/integration/document_scanner.py) · [Browserablauf](../../tests/e2e/activities.spec.ts) · [Wiederherstellung](../../tests/integration/recovery_smoke.py)

143 .NET-Tests und 632 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 25 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 93 Tabellen, 38 Mandanten und 8 Objekte.

Im gesonderten Upgradeversuch war die Dokumentliste vor der Migration nicht vorhanden (HTTP 404). Nach Bootstrap, ProjectDirectory und DocumentStorage blieben die verglichenen Organisations-, Kunden-, Objekt-, Vertriebs- und Artikeldaten einschließlich Preisen, Stückliste und Montagezeit unverändert. Alle 13 geprüften Rechtefunktionen lieferten wahr. Der Host war bereit. Der Mandantenexport enthielt die fünf freigegebenen Bibliotheksdateien des Testmandanten und keine Quarantäneinhalte.

Im [ersten PR-Lauf](https://github.com/rygos/CraftOS/actions/runs/49993154666) konnte Bubblewrap auf dem Ubuntu-Runner das isolierte Loopback-Gerät nicht anlegen. Die CI setzt für eine eigene schreibgeschützte Programmkopie die [unter Ubuntu 24.04 dokumentierte AppArmor-Regel für Benutzer-Namensräume](https://documentation.ubuntu.com/release-notes/24.04/) ein. Der Vorabtest prüft im neuen Namensraum, dass keine effektiven Linux-Capabilities verbleiben. Der eigentliche Scannerlauf mit Netztrennung bleibt verpflichtend.

Im Chromium-Durchlauf enthielten die Mappen der Werkstatt Nord GmbH und des Projekts P-216 dasselbe Protokoll. Die heruntergeladene Datei stimmte bytegenau mit der Eingabe überein. Das Protokoll vom 1. Dezember wurde am 8. Dezember fällig und ließ sich abschließen. Die Detailansicht bestand die automatisierten A/AA-Prüfungen bei 320 CSS-Pixeln. Beim manuellen Durchlauf kein horizontaler Überlauf bei 320, 390, 1440 oder 1920 CSS-Pixeln in heller und dunkler Darstellung und keine Konsolenfehler.

## Grenzen und Rückfall

Die Testsignatur belegt den Ablauf mit einem echten Scanner. Sie belegt keine Erkennungsrate. Die vorhandenen veralteten Systemsignaturen wurden nicht als Schutz freigegeben. Der normale Betrieb prüft zusätzlich Datenbankstand und Alter. Produktionsprüfung mit aktuellen Signaturen, Betrieb der isolierten Dienste und manuelle Screenreader-Prüfung bleiben offen. Das Projektverzeichnis dient der Zuordnung. Die weitergehende Projektplanung folgt separat.

Vor dem Upgrade Datenbank und Objekte zusammen sichern. Bootstrap und Migrator ausführen und die [Ablage konfigurieren](../operations/DOCUMENT-STORAGE.md). Für den Rückfall Anwendung, Datenbank und Objekte aus dem gleichen vorherigen Stand isoliert wiederherstellen. Eine Rückwärtsmigration würde Dokumente, Zuordnungen und Wiedervorlagen verlieren.
