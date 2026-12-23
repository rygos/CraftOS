# P06-07 · Mobiler Material-Prüfentwurf

Bezug [#334](https://github.com/rygos/CraftOS/issues/334) (bestehender
Inventory-Fachkern), [#267](https://github.com/rygos/CraftOS/issues/267),
M13 L696/L697/L706 und [Materialscan-Fachkern](P06-07-MATERIALSCAN.md).

Dieser isolierte Flutter-Baustein ist **ausschließlich für ausdrücklich
synthetische, vom Prüfadapter übergebene Testvorlagen** bestimmt. Keine
registrierte Navigation oder Produktivfunktion. Kein realer Bestand,
kein Barcode-/QR-Kamera- oder Netzwerkzugriff, kein URL-Aufruf, keine
Lagerfreigabe, Bestellung, Reservierung, Queue, Speicherung oder
Serverquittung. Die bestehende Inventory-Fachlogik bleibt unverändert.

Der zukünftige Adapter muss den tatsächlichen aktuellen persönlichen
Auftrag und Mitarbeiter, Gesellschaft **und** Niederlassung, Zugehörigkeit,
Termin, Zuordnung, Besetzung, Plan, Kunde/Auftrag, Aufgabe, Paket, Projekt,
Baustelle und ggf. Team exakt prüfen. Er muss alle Treffer vor der
Berechtigungsfilterung ermitteln; ein zweiter Treffer, auch ein nicht
lesbarer, verweigert. Der synthetische Eingang bindet diesen Kontext mit
allen Revisionen, die genaue Kennzeichnungsart und Zeichenfolge, den
ausdrücklich erlaubten Leser und je eine gesonderte Verbrauchs- und
Fehlmengenfreigabe. Der eindeutige Treffer bindet Lager/Niederlassung,
Platz, Konto, Artikel, Variante, Label, Katalogrevision, Bestandssequenz,
Tracking-/Policy-/Lagerfreigaberevision, Einheit und die bereits fest
zugeordneten Serien- bzw. Chargenreferenzen. Kein Recht oder echte
Verfügbarkeitsinformation wird aus der Testvorlage abgeleitet.

Die manuelle Testkennzeichnung ist ordinal und ohne stilles Trimmen,
genau wie die Begrenzung auf 96 ASCII-Zeichen (Barcode) bzw. 200 (QR).
Eine QR-URL wird nur als Text behandelt. Positive Dezimalmengen verwenden
ausschließlich ASCII-Dezimalpunkt, sechs Nachkommastellen und die vorhandene
Obergrenze 999999999.999999; exakte Ganzzahl-Mikroeinheiten statt
Gleitkomma/Rundung. Die freie Testmenge ist das Minimum der beiden
vorgegebenen Werte (Konto und Label/Platz), keine Schätzung aus einer
Bestandssequenz. Einheit muss genau passen; Serienpflicht erlaubt nur
eine Einheit, Serien-/Chargenreferenzen kommen ausschließlich aus dem
Treffer. Bei Kennzeichnung/Einheit/Grund verwendet diese Vorschau eine
bewusst engere synthetische ASCII-Teilmenge ohne Normalisierung oder
Umdeutung; der echte Inventory-Fachkern bleibt für weitergehende Regeln
maßgeblich.

Synthetische Heizungsreparatur: Dichtung-Barcode, 9 STK Konto, 3 STK Platz,
5 STK Bedarf. Verbrauch bleibt gesperrt mit exakt 2 STK Fehlmenge; es
entsteht keine Teilbuchung. Nur nach eigener expliziter Wahl und gesonderter
Fehlmengenfreigabe kann ein lokaler offener Kandidat mit Bedarf 5 und
Fehlmenge 2 vorbereitet werden. Ohne fehlende Menge ist diese Absicht
ungültig. Verbrauch mit ausreichend freier Testmenge ist eine andere
offene Absicht. Keine Absicht wird gebucht oder bestellt.

Die ausdrückliche Bestätigung friert genau den unveränderlichen Kandidaten
mit ursprünglicher Test-Anfrage-ID, Eingabe, Menge, Grund und Pin ein. Der
gleiche transiente Versuch gibt denselben Kandidaten nur bei genau seiner
ursprünglichen Snapshot-Identität zurück; keine neue ID oder anderer
Vorgang unter derselben Vorbereitung. Die Widget-Lebensdauer verwirft
vorbereitete Daten und verweigert erneut bereits bestätigte Test-IDs sowie
bereits durch Wechsel/Entzug/Hintergrund verworfene Snapshot-Identitäten
(je max. 128, ohne Speicherung der alten Snapshot-Inhalte; danach neue
Widget-Lebensdauer nötig). Ein bewusstes lokales Zurücksetzen ohne bestätigten
Kandidaten darf dieselbe weiterhin aktuelle Vorlage verwenden. Keine dauerhafte Idempotenz
oder tatsächliche Zustellgarantie. Geänderte Kennzeichnung, fehlende oder
abgeänderte Testfreigabe, Wechsel von Zuordnung oder Revision, Verlassen
der App und alte Feldcallbacks dürfen keinen alten Kandidaten anzeigen
oder an neue Kontexte übertragen. Getrennte Eingabe-/Kennzeichnungs-/Formular-
Generationen verhindern alte Actions, einen alten Barcode-Callback nach
Barcode–QR–Barcode und die Bestätigung eines inzwischen geänderten Entwurfs. Rückkehr erfordert eine frisch
bereitgestellte Vorlage. Eingaben werden nicht still abgeschnitten.

## Geplante tatsächliche Prüfung

Gepinnter Flutter-SDK gemäß [LOCAL-MOBILE](../operations/LOCAL-MOBILE.md):

    cd apps/mobile
    flutter --suppress-analytics pub get --enforce-lockfile
    flutter --suppress-analytics analyze --no-pub
    flutter --suppress-analytics test --no-pub test/mobile_material_preview_test.dart test/mobile_material_preview_page_test.dart

Fokussierte Domain-/Widget-Fälle: exakte Mengen und Invalidität, fremde
Niederlassung/revidierter Auftrag/mehrdeutiger oder entzogener Treffer,
getrennte Rechte, Serien-/Chargen- und Einheitenprüfung, unveränderlicher
lokaler Kandidat, Zurücksetzen/Freigabewechsel, Hintergrund mit Zwischenwechsel auf null/andere oder frühere Vorlage, alte
Feld-/Aktions-/Bestätigungs-Callbacks, 390 px/150%-Textgröße, Semantik und Tastaturbedienung.
**Neuer Quellenstand, noch nicht ausgeführt.** Keine erfolgreiche
Ausführung dieser neuen Tests behauptet. Reale Scanner-/Lageradapter,
tatsächliche Autorität und separate Fehlmengen-/Lagerrechte, Konflikte,
SQLCipher-Warteschlange und idempotente Serverquittungen, Wiederanlauf
und tatsächliche Geräte-/Ende-zu-Ende-Abnahme bleiben offen. P06-07 und
der P06-Pilot sind nicht abgeschlossen.
