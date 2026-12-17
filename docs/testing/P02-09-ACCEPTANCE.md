# P02-09 · Versionierung und OCR

17.12.2026 · [Issue #75](https://github.com/rygos/CraftOS/issues/75) · REQ-M28-L1136, L1138 und L1150 · [Anleitung](../user/VERSIONEN.md) · [API](../api/DOCUMENTS-V1.md) · [Betrieb](../operations/DOCUMENT-PROCESSING.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Versionen | Bestanden. Zwei gleichzeitige Einreichungen führten zu einem Erfolg und HTTP 409. Je ein Original pro freigegebener Fassung, unveränderte historische Downloads, eindeutige Vorgänger-ID, Versionscursor und getrennte Übergabe nachgewiesen. Die neue Freigabe entfernte den früheren Termin. |
| Texterkennung | Bestanden. Tesseract 5.5.5 erkannte die PNG-Texte HALLE NORD 472 und HALLE WEST 835 mit mittleren Wortwerten 94 und 93. Die gerasterte PDF-Seite ergab HALLE OST 586 mit 91. Text und SHA-256 gehörten zur jeweiligen Versions-ID. Eine leere Seite lieferte keinen Text und ließ die Originalbytes unberührt. |
| Office | Bestanden. LibreOffice Writer 26.8.3.1 erzeugte lokal eine ODT-Datei. Die aus CraftOS heruntergeladene Arbeitskopie wurde in Writer als flaches ODF geöffnet und gespeichert, der Text im Testdokument ergänzt und mit Writer als ODT zurückgeschrieben. Die Rückgabe ergab Version 2. Beide Downloads waren bytegleich zu ihren jeweiligen Eingaben. Die alte Arbeitskopie erhielt HTTP 409. |
| Sichtbarkeit | Bestanden. Eine lesende Teammitgliedschaft konnte Ergebnisse lesen, aber weder Versionen einstellen noch eine Erkennung starten. Andere Mandanten, abweichende Dokument-IDs und nicht freigegebene Versions-IDs lieferten keine geschützten Inhalte. Ohne Kontext sah die Laufzeitrolle keine Erkennungstexte. |
| Unterbrechung | Bestanden. Bei getrenntem Socket blieb das PDF verfügbar und die Office-Datei gesperrt. Abgewiesene Pakete verdrängten keine gültige Version. Bei Scannerstillstand blieb der Vorgänger abrufbar. Nur die Wiederholung mit der richtigen Versions-ID gab die ausstehende Folgefassung frei. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/RecognitionTests.cs) · [HTTP-, Office- und OCR-Prüfungen](../../tests/integration/versions_smoke.py) · [Browserablauf](../../tests/e2e/activities.spec.ts) · [Wiederherstellung](../../tests/integration/recovery_smoke.py)

153 .NET-Tests und 659 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 26 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 94 Tabellen, 40 Mandanten und 16 Objekte.

Vor dem Upgrade lieferte der Versionsverlauf HTTP 404. Nach Bootstrap und DocumentVersions blieben die verglichenen Stammdaten, der Vertrieb, Preise, Stücklisten sowie der zugeordnete Beleg mit 64 Byte, Version 1, Revision 2 und Termin 08.12.2026 unverändert. Alle 14 geprüften Rechtefunktionen lieferten wahr. Der Host war bereit. Die Wiederherstellung umfasste auch eine ausstehende Folgeprüfung. Der Mandantenexport enthielt nur freigegebene Versionen mit zugehörigen Texten und keine fremden Dateien oder zurückgebliebene Bearbeitungssperre.

In Chromium wechselte die Textanzeige zwischen zwei separat erkannten Scanversionen. Der Download der ersten Fassung stimmte bytegenau. Automatisierte A/AA-Prüfung bei 320 CSS-Pixeln bestanden. Beim manuellen Durchlauf erschien die ergänzte Datei mit 111 Byte über dem ersten Protokoll mit 64 Byte. Kein horizontaler Überlauf bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung. Keine Konsolenfehler.

## Grenzen und Rückfall

Die Testmuster belegen den Ablauf und keine Erkennungsquote für reale Belege. Einfache ODT-Textdokumente, lokale Bearbeitung und explizite Rückgabe. Online-Bearbeitung, weitere Office-Formate, Fachfreigabe, Produktionsbetrieb und manuelle Screenreader-Prüfung sind nicht nachgewiesen.

Vor Installation Datenbank und Objektbestand gemeinsam sichern. Bootstrap und Migrator ausführen und den lokalen Dienst konfigurieren. Im Rückfall vorherige Anwendung, Datenbank und Objektbestand aus demselben Stand isoliert wiederherstellen. Eine Rückwärtsmigration kann Erkennungstexte und Vorgängerbezüge verlieren und bei bereits gespeicherten ODT-Dateien scheitern.
