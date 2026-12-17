# P01-12 – Einrichtungsassistent

[Issue #51](https://github.com/rygos/CraftOS/issues/51) · Basis [P01-11](https://github.com/rygos/CraftOS/pull/52) auf `92e1ef7` · REQ-M35-L1367 · ausschließlich synthetische Daten.

| Prüfung | Lokales Ergebnis |
| --- | --- |
| Fortsetzung | Bestanden. Neuen Mandanten geöffnet, Gesellschaft vorgemerkt, abgemeldet, Browserseite neu geladen und mit demselben Konto fortgesetzt. Nach Eingabe der Niederlassung den Sitz korrigiert, abgeschlossen und Firmenprofil, Niederlassung und Modulwahl geprüft. |
| Autorisierung | Bestanden. Fremdes Konto ohne Mitgliedschaft und einfaches Mitglied konnten den Entwurf weder lesen noch fortsetzen. Zeilensicht bei anderem Konto leer. Falsche Ablauf-ID, fremder Mandant, Zusatzfelder, fehlender Sitz, ungültiges Kürzel und Abschluss ohne Niederlassung abgewiesen. |
| Konflikte | Bestanden. Bestätigte Schritte können ohne Doppelanlage erneut gesendet werden. Zwei parallele Abschlüsse und eine weitere Wiederholung lieferten dieselbe Quittung. Genau eine Gesellschaft mit einer Niederlassung und einer Folge von Audit-Ereignissen. Alte Korrekturstände abgewiesen. Manuelle Erstanlage sperrt den Assistenten. |
| Transaktion | Bestanden. Erzwungener Fehler beim letzten Audit-Eintrag setzte Gesellschaft, Niederlassung, Modulwahl und Mandantenrevision zurück. Der Entwurf blieb nutzbar. Ohne Lizenz verweigerte der zweite Host die Auswahl und den Abschluss mit M36. Nach Korrektur ohne Modul war der Abschluss möglich. |
| Datenbank | Bestanden. Migration über P01-11 mit Gesellschaften, Niederlassung, Benutzerkonten, Zugängen und Beleg 599. Vorher und nachher identische Vergleichswerte. Leere Entwurfstabelle, gültige Rechte, vorheriger Host weiter bereit. Readiness und Bootstrap lehnen zusätzliche Rechte ab. Keine kopierten Stammdaten in der Abschlussquittung. |
| Oberfläche | Bestanden. Manuell in Chromium die Einrichtung unterbrochen, fortgesetzt und mit aktivierter Nummernvergabe abgeschlossen. Prüfung der Zusammenfassung in beiden Farbschemata bei 320, 390, 1440 und 1920 CSS-Pixeln ohne horizontalen Überlauf oder Konsolenfehler. Der automatisierte Fall prüft zusätzlich Pflichtfeldfokus und axe-Regeln. |

## Reproduktion und Grenzen

[Build und Vorbereitung](TEST-INFRASTRUCTURE.md), danach `python3 -B tests/integration/host_smoke.py --browser --providers`. Mit dem Host aus P01-11 endete die erste neue Abfrage mit HTTP 404. Nach der Umsetzung bestanden 32 .NET-Tests, 294 Hostprüfungen, ein Browserfall vor und 14 nach der Migration sowie ein separater Anbieterlauf. [Integrationstest](../../tests/integration/setup_smoke.py) · [Browser](../../tests/e2e/setup.spec.ts) · [API](../api/SETUP-V1.md) · [Bedienung](../user/EINRICHTUNGSASSISTENT.md).

Der Assistent deckt die erste Gesellschaft und ihre Grundkonfiguration im Web ab. Die Lizenzzuordnung bleibt beim Betreiber. Die Parallelprobe misst keinen Durchsatz. Die manuelle Screenreader-Prüfung sowie fachliche und produktive Freigaben bleiben separat.
