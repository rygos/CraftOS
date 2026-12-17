# Compliance-Register (P00-15)

Stand der Ersterfassung: 2026-12-16. Das [maschinenlesbare Register](compliance-register.json) deckt [§ 9.4 der Anforderungsbaseline](../requirements/MASTER-PROMPT.md#L1616-L1660) ab. Es beschreibt, welche Anforderungen je CraftOS-Modul zu prüfen sind, und trennt verifizierte Teilbefunde von geplanten Kontrollen. Es ist **keine Rechtsberatung, Zulassung, Zertifizierung, Rechtskonformitätsaussage oder Produktivfreigabe**.

Der [technische Nachweis für Steuerregeln](../testing/P03-11-ACCEPTANCE.md) ergänzt CMP-04 und CMP-05 um konkrete Ausgangsbelege und den Arbeitskostenausweis. Die steuerfachliche Prüfung und die Gewinnermittlung bleiben offen.

Die [technische Prüfung elektronischer Rechnungen](../testing/P03-12-ACCEPTANCE.md) ergänzt CMP-06 bis CMP-09 für einen abgegrenzten Ausschnitt von XRechnung und ZUGFeRD. Bei zwei Anzahlungen ist ein Prüfhinweis zum leeren Lieferabschnitt dokumentiert. Die unabhängige fachliche Beurteilung bleibt offen.

Die [Prüfung der Rechnungskorrekturen](../testing/P03-13-ACCEPTANCE.md) erweitert CMP-04 und CMP-08 um UBL-Gegenbelege und Ersatzrechnungen. Buchungszeitpunkt und Steuerfolgen bedürfen der fachlichen Prüfung.

## Register lesen

| Felder | Bedeutung |
| --- | --- |
| `id`, `baselineLine`, `title` | Stabile lokale Referenz `CMP-xx`, Originalzeile und Thema. Mehrere Einträge dürfen auf dieselbe Zeile verweisen, z. B. XRechnung und ZUGFeRD. |
| `sources`, `scope`, `modules` | Quellen, vorläufiger Geltungsbereich und betroffene Produktmodule gemäß [Modulregister](../architecture/MODULES.md). Die Zuordnung ist eine Prüfannahme, kein Anwendbarkeitsbescheid. |
| `validity` | `start`: Beginn der beschriebenen Vorschrift, Stufe oder Fassung. `edition`: Datum des Referenzstands, kein Rechtsstichtag. `case_specific`: `date` bleibt `null`, bis die maßgebliche Fassung anhand konkreter Fall-/Vertrags-, Steuer- oder Programmparameter feststeht. `basis` begründet die Auswahl und benennt Einschränkungen. |
| `implementation` | `planned`: fachliche Funktion fehlt; `conditional`: Anwendbarkeit noch zu entscheiden, keine Implementierung zugesagt; `partial`: begrenzte technische Evidenz; `implemented`: vollständige Implementierung im bezeichneten Umfang, nicht automatisch freigegeben. `followUp` verweist auf den [Backlog](../project/BACKLOG.md). |
| `testEvidence` | `executed` verweist auf eine benannte Ergebniszeile (`result`) im Prüfprotokoll (`path`) und nennt deren Aussagegrenzen (`limits`). `acceptance` beschreibt noch zu prüfende Fälle. Ein leerer Nachweis bedeutet „nicht ausgeführt“, nicht „bestanden“. |
| `review`, `openQuestions` | Prüferrolle, benannte Person (`assignee`, initial `null`), Status, letzter Quellenabgleich und letzte dokumentierte Fachprüfung (`null`, solange offen), plus Fall- oder Freigabefragen. Quellenabgleich ersetzt kein Fachreview. |

## Pflege und Freigabe

1. Die Projektleitung benennt je Prüfbereich eine fachlich geeignete prüfende Person. Bis dahin steht der Eintrag auf `pending`; kein Fachnachweis darf daraus abgeleitet werden. Aufzeichnungen mit personenbezogenen Testdaten gehören nicht ins Repository.
2. Die zuständigen Modulverantwortlichen prüfen das Register vor Implementierung, bei geänderter Rechtslage/Norm/Förderung, bei neuen Anwendungsfällen oder Vertriebsmodellen und vor jedem Produktrelease. Auch ohne Änderungen sichtet die Projektleitung offene Einträge mindestens quartalsweise. Veraltete Entscheidungen werden `needs_recheck`; bestehende IDs bleiben stabil.
3. Für jeden anwendbaren Fall Quellenfassung, Stichtag und Entscheidung dokumentieren. Begründet nicht anwendbare Fälle und Bedingungen für eine erneute Prüfung festhalten. Tests an gepinnte Quellenstände, synthetische oder freigegebene Referenzdaten und nachvollziehbare Ergebnisse binden. Testnachweise und externe Prüffreigaben getrennt verlinken; `lastExpertReviewOn` erst nach dokumentierter Prüfung setzen.
4. Kein betroffener Produktumfang wird allein anhand dieses Registers ausgeliefert. Offene Freigabefragen, erforderliche externe Verfahren und unklare Lizenzen beim [Release-Prüftor](../project/RELEASE-CRITERIA.md) vorlegen. Gekaufte Normtexte, Herstellerdaten und nicht zur Verteilung freigegebene Unterlagen nicht einchecken; stattdessen Referenz, Fassung, Rechteentscheidung und internen Nachweisort dokumentieren.

## Besondere Prüfpunkte

Für die technischen Funktionen aus P01-13 siehe [Datenschutzverfahren](DATENSCHUTZVERFAHREN.md) mit Grenzen und Verantwortlichkeiten sowie [Prüfprotokoll](../testing/P01-13-ACCEPTANCE.md).

- **Steuer/E-Rechnung**: GoBD-Änderung vom Juli 2025 mit sofortiger Wirkung als Referenz erfassen.[37]
  B2B-E-Rechnung ab 1. Januar 2025 und Übergänge je Fall getrennt vom B2G-Kanal prüfen.[6]
  Die EN-16931-Migration separat vom nationalen B2B-Stichtag bewerten.[29]
  KoSIT-Validatorstand und FeRD-Profil sind getrennt zu versionieren; der Registerstand ist keine Zusage unterstützter Versionen.[30][9]
- **Gebäude, Förderung, Kältemittel**: GEG ist der historische Begriff der Baseline; die amtliche Fassung führt die geänderte Bezeichnung GModG seit dem 29. Juli 2026.[17] Die F-Gas-Verordnung trat am 11. März 2024 in Kraft; die Auswahl einzelner Pflichten hängt von Anlage, Tätigkeit und Zeitpunkt ab.[34]
- **Datenschutz und KI**: DSGVO-Anwendungsbeginn ist 25. Mai 2018.[33] Die EU-KI-Verordnung hat gestaffelte Fristen und geänderte Übergänge; der allgemeine Anwendungsbeginn allein entscheidet keinen konkreten KI-Einsatz.[35] [Bedrohungsmodell](../security/THREAT-MODEL.md) und [Risikoregister](../security/risk-register.json) liefern Prüfanlässe, insbesondere TM-07/TM-10/TM-11/TM-12 (Datenschutz) und TM-08 (Integration/KI), aber keine Rechtsfreigabe.
- **Distribution**: Die Kommission unterscheidet beim CRA den Beginn der Meldepflichten (11. September 2026) von der allgemeinen Anwendung (11. Dezember 2027).[36] TM-09 und [Drittanbieter-Lizenzen](THIRD-PARTY-LICENSES.md) sind getrennte Arbeitseingaben. Monitoring-Images sind derzeit Entwicklungsartefakte; [Scanbefunde und Lizenzprüfung](../testing/P00-13-ACCEPTANCE.md#image-evidenz-entwicklungsprofil) bleiben vor einem produktiven Einsatz bzw. einer Verteilung offen.

## Quellenbelege

[6] https://www.bundesfinanzministerium.de/Content/DE/FAQ/e-rechnung.html
    > "Seit dem 1. Januar 2025 liegt eine E‑Rechnung nur noch dann vor"
[9] https://ferd-net.de/en/downloads/publications/details/zugferd-252-deutsch
    > "ZUGFeRD 2.5.2 ist ab dem 1. September 2026 gültig."
[17] https://www.gesetze-im-internet.de/geg/BJNR172810020.html
    > "Überschrift: IdF d. Art. 1 Nr. 1 G v. 23.7.2026 I Nr. 226 mWv 29.7.2026"
[29] https://ec.europa.eu/digital-building-blocks/sites/spaces/DIGITAL/pages/467108661/European+Standard+and+Specifications
    > "The 2017 version will, however, remain compliant during the migration period."
[30] https://github.com/itplr-kosit/validator-configuration-xrechnung/releases
    > "Validator Configuration 2026-08-31 compatible with XRechnung 3.0"
[33] https://ec.europa.eu/commission/presscorner/api/files/attachment/855439/DP-business_factsheet%20final.pdf
    > "(GDPR) – which applies as of 25 May 2018"
[34] https://climate.ec.europa.eu/areas-action/fluorinated-greenhouse-gases/documentation/f-gas-legislation_en
    > "which entered into force on 11 March 2024"
[35] https://digital-strategy.ec.europa.eu/en/policies/regulatory-framework-ai
    > "The AI Act entered into force on 1 August 2024 and became applicable on 2 August 2026, with some exceptions:"
[36] https://digital-strategy.ec.europa.eu/en/policies/cyber-resilience-act
    > "The main obligations introduced by the Act will apply from 11 December 2027, with reporting obligations to apply as of 11 September 2026."
[37] https://www.bundesfinanzministerium.de/Content/DE/Downloads/BMF_Schreiben/Weitere_Steuerthemen/Abgabenordnung/2025-07-14-GoBD-2-aenderung.pdf?__blob=publicationFile&v=1
    > "vom 11. März 2024, BStBl I S. 374, mit sofortiger Wirkung wie folgt geändert:"
