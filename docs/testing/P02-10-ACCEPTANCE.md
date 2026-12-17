# P02-10 · Dokumentenvorlagen

17.12.2026 · [Issue #77](https://github.com/rygos/CraftOS/issues/77) · REQ-M28-L1140, L1141, L1142 und REQ-M36-L1382 · [Anleitung](../user/VORLAGEN.md) · [API und Betrieb](../api/TEMPLATES-V1.md)

## Prüfung

| Prüfung | Lokaler Befund |
| --- | --- |
| Vorlagen | Bestanden. M36 getrennt je Gesellschaft aktiviert. Unbekannte, unvollständige und interne Platzhalter sowie leere Pflichtangaben abgewiesen. Zwei gleichzeitige Veröffentlichungen ergaben genau eine neue Ausgabeversion. Alte Versionsnummern erhielten HTTP 409. |
| Briefkopf | Bestanden. Nordlicht Ausbau GmbH und Südwerk GmbH erhielten jeweils die eigene Wortmarke, Anschrift und Durchwahl. Die andere Gesellschaft konnte weder den Briefkopf auswählen noch die Vorlage öffnen. Deaktivieren wirkte nur in der betroffenen Gesellschaft. |
| PDF | Bestanden. Private PDF-Anhänge mit gültigem Anfang und Ende, A4 und zwei eingebetteten DejaVu-Sans-Teilmengen mit Unicode-Zuordnung. Poppler las Empfänger, Datum, Betreff, Text und Seitennummern. Mit pdftoppm beide Einzelseiten und vier Seiten des langen Briefs angesehen. Kopf und Abschluss blieben getrennt, die 110. Zeile vollständig sichtbar. |
| Unternehmensfelder | Bestanden. Das freigegebene eigene Feld ließ sich ausgeben. Die letzte Einschränkung blendete die betroffene Vorlage aus, zusätzliches Feldrecht zeigte den aktuellen Wert. Der vollständige Entzug verhinderte auch die Ausgabe durch die Leitung. Sitz und Rechtsform wurden erst mit den jeweiligen Leserechten eingesetzt. Ohne Kontext sah die Laufzeitrolle keine eigenen Vorlagenfelder. |

[Regeltests](../../tests/unit/CraftOS.Host.Tests/TemplateRuleTests.cs) · [HTTP und PDF](../../tests/integration/templates_smoke.py) · [Browserablauf](../../tests/e2e/settings.spec.ts) · [Wiederherstellung](../../tests/integration/recovery_smoke.py)

164 .NET-Tests und 683 Hostprüfungen erfolgreich. Der Browserlauf umfasst einen Fall vor der Migration, 27 danach und einen separaten Anbietertest. Beide Web-Typprüfungen, 10 Vitest-Tests, sechs Designprüfungen, Modellabgleich und zeitpunktbezogene Wiederherstellung bestanden. Die Wiederherstellung verglich 96 Tabellen, 42 Mandanten und 16 Objekte.

Vor dem Upgrade lieferte die Vorlagenroute HTTP 404. Nach Bootstrap, PublicationRead und DocumentTemplates blieben die verglichenen Stammdaten, Vertriebsdaten, Preise, Stücklisten und beide Fassungen des Protokolls (64 und 111 Byte) mit der Zuordnung, Vorgängerbindung und Begründung erhalten. Alle 16 geprüften Rechtefunktionen lieferten wahr, der Host war bereit.

Im Browser ein Feld freigegeben, einen ungültigen Platzhalter abgewiesen, den Text berichtigt und die Vorlage veröffentlicht. Der Download hieß `Brief-20261217.pdf` und begann mit der PDF-Kennung. Automatisierte A/AA-Prüfung bei 320 CSS-Pixeln bestanden. Manuelle Sichtprüfung der Vorlagenpflege und des ausgefüllten Briefs. Kein horizontaler Überlauf bei 320, 390, 1440 und 1920 CSS-Pixeln in heller und dunkler Darstellung. Keine Konsolenfehler.

## Gehosteter Erstlauf

Im [ersten PR-Lauf](https://github.com/rygos/CraftOS/actions/runs/50001511020) erreichte die serielle Reihe nach 26 bestandenen Fällen die frühere Gesamtdauer von 60 Sekunden. Der letzte Kontoverwaltungstest kam nicht mehr zum Zug. Das Zeitbudget der gesamten Reihe beträgt jetzt vier Minuten. Die Grenzen je Test und die Anzahl der Testfälle bleiben unverändert. Die CI muss den Folgecommit vollständig prüfen.

Ein isolierter Aufruf gegen eine leere Testumgebung hatte zu wenige Ereignisse für die zweite Auditseite. Im anschließenden Hostlauf ohne Wiederherstellung trafen die HTTP- und Browserfälle dasselbe Anmeldelimit. Die Browserreihe nutzt nun einen eigenen Prozess mit denselben produktseitigen Limits und der über HTTP vorbereiteten Datenbank.

## Grenzen und Rückfall

Das geprüfte Ausgabeprofil umfasst A4-Geschäftsbriefe mit Wortmarke, vier Akzentfarben und lateinischer Schrift auf einem Linux-Host mit DejaVu Sans. Kein automatischer Versand und keine Archivierung der Ausgabe. PDF/A, PDF/UA, digitale Signatur, fachliche Rechnungsprüfung, manuelle Screenreader-Prüfung und Betrieb im Produktionsimage sind nicht nachgewiesen.

Vor Installation Datenbank und Objektbestand gemeinsam sichern, Schriften bereitstellen, Bootstrap und Migrator ausführen. Für einen Rückfall Anwendung, Datenbank und Objektbestand vom selben Sicherungsstand isoliert wiederherstellen. Eine Rückwärtsmigration würde veröffentlichte Vorlagen und Felder verlieren.
