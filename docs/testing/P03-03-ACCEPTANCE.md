# P03-03 · Angebotsversionierung

17.12.2026 · [Issue #87](https://github.com/rygos/CraftOS/issues/87) · [Bedienung](../user/ANGEBOTE.md#fassungen-speichern-und-vergleichen) · [Schnittstelle](../api/QUOTES-V1.md#versionsverlauf)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Versionskette | Bestanden. Teilbeitrag zu REQ-M02-L388. Angebots-ID, Kunde, Bezüge, Varianten und Positionen blieben erhalten. Der zweite Stand änderte die Auswahl, externe Preise und Menge. Der erste Stand und die andere Variante blieben unverändert. Zwei berechtigte Konten erhielten bei gleichzeitigem Speichern gegen Stand 2 genau einmal 200 und einmal 409. |
| Revisionsbindung | Bestanden. Teilbeitrag zu REQ-M02-L389. Gleiche ID und unterschiedliche Revisionsnummern lieferten getrennte PDF-Fassungen auf Deutsch und Englisch. Die Neuausgabe auf den 07.03.2026 mit anderem Titel ergab Stand 4. Beide älteren Dokumenttexte blieben gleich. Der interne Änderungsgrund fehlt im PDF. Noch keine Unterschrift. |
| Wiederholung | Bestanden. Identische Wiedervorlage erzeugte auch nach einer weiteren Änderung keine weitere Zeile. Abweichender Grund, andere Angebots-ID, alte Ausgangsfassung oder Wiederverwendung des Anlageschlüssels ergaben einen Konflikt. |
| Betragsprüfung | Bestanden. Abgewählte Alternativen, gewählter Bedarf und eine neue Menge ergaben zusammen 1.587,63 EUR. Der Betrag der Pauschale und die Menge der Stückliste konnten nicht geändert werden. Pflichtposition, doppelte IDs, leere Änderung, Datumsrücknahme und zusätzliche Betragsangaben geprüft. |
| Zugriffe | Bestanden. Die zweite Person konnte mit Lese- und Druckrecht keine Fassung mit gesperrten Quellen übernehmen. Erst mit den zugehörigen Katalog- und Voranschlagsrechten war eine Änderung möglich. Fremde Gesellschaft, anderer Mandant und entzogene Textfeldfreigabe verhinderten den Zugriff. Nach erneuter Freigabe übernahm Stand 5 weiterhin das ursprüngliche Logo und die ursprünglichen Stücklistenbezüge. |
| Verlauf und Bestand | Bestanden. In einer separaten Probe 28 Fassungen mit unterschiedlichen Fristen gespeichert. 25 und drei Einträge auf zwei Seiten, ohne Lücke oder Wiederholung. Die Angebotsliste zeigte nur Stand 28. Die Datenbank lehnte einen fehlenden Vorgänger, einen leeren Grund und das Entfernen eines referenzierten Standes ab. |

## Nachrechnung und Browser

Ausgangswert 1.251,75 EUR. Im zweiten Stand sind 180 EUR Planung, 1.201,50 EUR für das gewählte Paket, 2,25 m zu 20,50 EUR und 160 EUR Nacharbeit enthalten. Der Zeilenbetrag der Abdeckung wird von 46,125 auf 46,13 EUR gerundet. Das Paket ergibt 1.247,63 EUR. Insgesamt sind es 1.587,63 EUR. Die andere Variante blieb bei 1.640,00 EUR. Die [HTTP-Probe](../../tests/integration/quote_history_smoke.py) kontrolliert Daten und PDF-Texte für jede dieser Änderungen.

Der [Chromium-Fall](../../tests/e2e/activities.spec.ts) hat die erste Variante von 241,00 auf 296,00 EUR geändert, die zweite bei 286,00 EUR belassen, zwei Vorlagen gewählt und eine neue Frist und ein neues Datum gesetzt. Die Übersicht zeigte nur den neuen Titel. Der Vergleich erhielt den Tastaturfokus. Der alte Stand lieferte das ursprüngliche PDF und bot keine weitere Bearbeitung an. Die aktuelle Fassung war erneut bearbeitbar. Automatisierte A/AA-Prüfung bei 320 CSS-Pixeln für Formular und Vergleich. Bei der separaten Sichtprüfung mit 513,00 bzw. 648,00 EUR blieben die geänderten Mengen- und Preisangaben bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung lesbar. Kein seitlicher Überlauf und keine Konsolenfehler.

## Gesamtlauf

215 .NET-Tests und 801 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 32 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 104 Tabellen, 53 Mandanten und 25 Objekte.

Darin enthalten sind [zehn neue Rechen- und Regeltests](../../tests/unit/CraftOS.Host.Tests/QuoteHistoryTests.cs). Die isolierte Angebotsprobe bestand 26 Prüfungen einschließlich zehn neuer Fälle. Architekturprüfung mit 31 Projekten und 80 Kanten sowie vier kompilierte Gegenproben bestanden. Der erste Aufruf der Designprüfungen traf auf den noch geöffneten lokalen Vite-Vorschauserver. Nach Ende der Sichtprüfung liefen die Prüfungen im selben Projekt regulär durch.

## Datenbank, Rückfall und Grenzen

Die neue Route antwortete vor dem Upgrade mit 404. `QuoteHistory` ergänzt zwei optionale Spalten, eine Prüfbedingung, einen zusammengesetzten Fremdschlüssel mit Index und eine Bereitschaftsprüfung. Stand 1 des bestehenden Angebots über 513,00 EUR, die Kalkulation über 369,64 EUR sowie die verglichenen Kunden-, Leistungs-, Vorlagen- und Dokumentdaten blieben erhalten. 21 Prüfungen von Rollen und Datenbankregeln erfolgreich.

Vor dem Wechsel Datenbank, Konfiguration und Objekte gemeinsam sichern. Bei einem Fehler Schreibzugriffe sperren, den geprüften Satz mit passender Anwendung separat wiederherstellen und neu hinzugekommene Fassungen abgleichen. Nach dem Anlegen von Folgefassungen führt ein bloßer Rückbau zu einer unvollständigen Historie.

Die Teilbeiträge zu REQ-M02-L388 und REQ-M02-L389 verbleiben bis zur Umsetzung der [Angebotsfreigabe und Annahme](../project/BACKLOG.md#p03-04) in Arbeit. Kein Versand, keine Unterschrift oder rechtsverbindliche Freigabe. Die manuelle Screenreader-Prüfung bleibt offen.
