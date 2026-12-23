# P06-07 · Revisionsgebundener Materialscan (Fachkern)

[Auftrag #334](https://github.com/rygos/CraftOS/issues/334) · [Kern](../../src/Modules/Inventory/Application/MobileMaterial.cs) · [Tests](../../tests/unit/CraftOS.Host.Tests/MobileMaterialTests.cs) · [M13 L696/L697/L706](../project/feature-backlog/M13.json).

**Noch kein produktiver Scan-, Verbrauchs- oder Bestellweg.** Der reine Inventory-
Fachkern ist nicht im Host registriert. Keine Änderung von Routen, Rollen,
Datenbank, Gerätezugriff oder Offline-Warteschlange. Die späteren echten
Zugangs-, Auftrags-, Lager- und Einkaufsprüfungen müssen von den zuständigen
Modulen unter den gemeinsamen Sperren nachgewiesen werden. Ein QR-Code ist
nur eine exakte Zeichenfolge, kein Link, Befehl oder externer Dienst.

## Identität und Belegstand

- Aus dem tatsächlich zugewiesenen mobilen Auftrag kommen Mandant,
  Gesellschaft, Niederlassung, Konto, Mitgliedschaft, Personal-ID, konkrete
  Buchung/Zuordnung, Kunde/Auftrag aus `MovementOrder`, Projekt, Aufgabe,
  Paket, Einsatzort, optionales Team und die aktuellen Personal-, Zuordnungs-,
  Besetzungs- und Projektrevisionen. Kein Rückschluss des Auftrags aus dem
  Scan oder aus der Auftragsnummer. Ein fremder/mangelhaft gebundener Kontext
  bleibt unzugänglich, auch wenn ein QR-Code bekannt ist.
- Das bestehende [Kataloglabel](../../src/Modules/Catalog/Contracts/Products.cs)
  wird wie bei der Inventur exakt ausgewertet: `barcode` bis 96 druckbare
  ASCII-Zeichen, `qr` bis 200, keine stillen Normalisierungen oder URL-Aufrufe.
  Der vertrauenswürdige Adapter muss **sämtliche** Treffer vor der
  Berechtigungsfilterung feststellen und die aktive Variante prüfen. Null,
  mehrere Treffer, nicht lesbare oder in einer anderen Niederlassung
  befindliche Positionen führen neutral zu keinem Ergebnis. Kein automatischer
  Ersatzartikel, Lager- oder Platzwechsel.
- Der freigegebene Kandidat bindet konkrete Lager-, Niederlassungs-, Platz-,
  Bestandskonto-, Produkt-, Varianten- und Label-ID sowie Einheit, Katalog-,
  Bestandssequenz-, Tracking-, Bestandsrichtlinien- und Lagerfreigaberevision.
  Serien-/Chargenreferenzen folgen den bestehenden Tracking-Regeln, nicht
  Angaben aus einer neuen Anfrage. Die aktuell freie Menge des konkreten
  Lagerplatzes/Labels wird mit der freien Menge des Bestandskontos begrenzt.
  Beide Mengen sind Teil des erwarteten Stands, da sich Reservierungen auch
  ohne neue Bestandssequenz ändern können.

## Offener Kandidat, nicht gebuchte Bewegung

Der Benutzer wählt ausdrücklich `Consume` oder `ReportShortage`. Der Kern
verwendet exakt die bestehenden `StockRules`/`MovementRules`: positive
Dezimalmengen mit höchstens sechs Nachkommastellen, maximal
999999999.999999, kanonische Einheit, Seriennummer genau eine Einheit,
Chargen-/Serienpflicht gemäß tatsächlich aufgelöstem Stand. Einheiten werden
nicht konvertiert. Ein angegebener Grund wird nach denselben Regeln wie im
Bestandsjournal normalisiert. Kein Preis, keine Lieferantenauswahl.

| Ergebnis | Bedeutung |
| --- | --- |
| `Ready` | Nur eine derzeit eindeutig lesbare Position wird angezeigt. |
| `Pending` | Genau ein offener, ausdrücklich gewählter Kandidat wurde vorbereitet. Keine Reservierung, Abbuchung, Bestellung oder Serverquittung. |
| `Shortage` | Gewünschter Verbrauch übersteigt den verfügbaren Bestand. Die fehlende Menge wird exakt angezeigt; kein Teilverbrauch und kein automatisch erzeugter Bestellvorgang. |
| `Conflict` | Stand/Revision/freie Menge oder bereits verwendete Anfrage-ID weicht ab, oder eine ausdrücklich gemeldete Fehlmenge liegt nicht mehr vor. Eine spätere manuelle Klärung wird benötigt. |
| `Unavailable` / `Invalid` | Kontext, Berechtigung, Identifikation oder Eingabe unbrauchbar; keine Buchung. |

Die separate Fehlmengenabsicht braucht eine eigene vom Adapter bestätigte
Berechtigung, unabhängig vom Verbrauchsrecht. Sie enthält benötigte und
fehlende Menge, aber keine Bestellung oder Reservierung. Ein gleiches lokales
Anfrage-ID-Replay ist nur mit demselben kanonischen Befehl und weiterhin
aktueller exakt gleicher Position zulässig. Keine zweite Absicht oder
rückwirkende Veränderung der Historie. Unterschiedliche Anfrage-IDs können
mehrere offene Absichten referenzieren; der Kern reserviert nichts und
aktualisiert keinen Bestand. Die tatsächliche spätere Zustellung muss daher
pro Vorgang die Berechtigungen, freie Menge und Belegrevision erneut prüfen,
Bestandskonflikte manuell behandeln und dauerhafte idempotente Quittungen
sicherstellen. Anfrage-IDs müssen in der späteren persistenten Sync-Schicht
über alle Kontexte eindeutig kontrolliert werden.

## Prüfweg

```sh
dotnet build tests/unit/CraftOS.Host.Tests/CraftOS.Host.Tests.csproj -c Release
dotnet tests/unit/CraftOS.Host.Tests/bin/Release/net10.0/CraftOS.Host.Tests.dll -class CraftOS.Host.Tests.MobileMaterialTests
```

Synthetische Fälle decken Barcode/QR, fremde/mehrdeutige/entzogene Treffer,
jeden Auftrags- und Personalbezug, Lager/Niederlassung, alle Standrevisionen,
Bestands-/Platzverfügbarkeit auch ohne Sequenzwechsel, Dezimalgrenzen,
Tracking/Serien-/Chargenpflicht und separate Verbrauchs-/Fehlmengenvorgänge
ab. Die Historie zeigt nur unveränderliche offene Absichten. Das spätere
physische Scannen, Geräte-/Serverzugänge, autorisierte Lager-/Einkaufswege,
Datenhaltung und Ende-zu-Ende-Synchronisation einschließlich P06-05/06 bleiben
offen. Kein Produktionsbestand oder reales Gerät wird verwendet.

### Tatsächliche lokale Prüfung

Der öffentliche Ausgangsbaum `02e1237e` wurde anhand aller 2070 Git-Blob-
Prüfsummen vollständig verifiziert. Mit dem gepinnten, SHA-512-verifizierten
.NET SDK 10.0.405 liefen der echte Inventory-Projekt-Release-Build nach
gesperrtem Restore und ein fokussierter xUnit-v3.4.0.4-Lauf mit dem unveränderten
Testquelltext und der echten Inventory-Projektreferenz in einer temporären,
nicht eingecheckten Testassembly: **7/7 erfolgreich**, beide Builds 0 Warnungen
und 0 Fehler. Alle 17 aufgelösten Paketversionen und Content-Hashes stimmen
mit dem bestehenden Host-Lockfile überein. Vollständiger Host-/Solution-Build,
andere xUnit-Fälle, reguläre CI und unabhängige Prüfung stehen aus.
